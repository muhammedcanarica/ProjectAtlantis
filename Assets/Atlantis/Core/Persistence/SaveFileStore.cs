using System;
using System.IO;
using System.Text;

namespace Atlantis.Core
{
    public enum SaveLoadResult { Missing, LoadedMain, LoadedBackup, Corrupt, NewerVersion }

    public sealed class SaveFileStore
    {
        public const string MainFile = "world.json";
        public const string BackupFile = "world.json.bak";
        public const string TemporaryFile = "world.json.tmp";

        private enum FileState { Missing, Valid, Corrupt, Newer }

        private readonly string directory;
        private readonly Func<SaveData, string> serialize;
        private readonly Func<string, SaveData> parse;
        private readonly Func<SaveData, bool> isValid;
        private readonly bool readOnly;
        private bool writesBlocked;
        private long sequence;

        private string MainPath => Path.Combine(directory, MainFile);
        private string BackupPath => Path.Combine(directory, BackupFile);

        public SaveFileStore(string directory, Func<SaveData, string> serialize,
            Func<string, SaveData> parse, Func<SaveData, bool> isValid, bool readOnly = false)
        {
            this.directory = directory;
            this.serialize = serialize;
            this.parse = parse;
            this.isValid = isValid;
            this.readOnly = readOnly;
        }

        public SaveLoadResult Load(out SaveData save)
        {
            save = null;
            FileState main = Read(MainPath, out SaveData primary);
            FileState backup = Read(BackupPath, out SaveData fallback);
            if (main == FileState.Newer || backup == FileState.Newer)
            {
                writesBlocked = true;
                // A valid main is still playable if only the backup requires a newer schema.
                if (main == FileState.Valid)
                    save = primary;
                return SaveLoadResult.NewerVersion;
            }

            if (main == FileState.Valid || backup == FileState.Valid)
            {
                save = main == FileState.Valid ? primary : fallback;
                sequence = Math.Max(primary?.saveSequence ?? 0, fallback?.saveSequence ?? 0);
                return main == FileState.Valid ? SaveLoadResult.LoadedMain : SaveLoadResult.LoadedBackup;
            }

            if (main == FileState.Missing && backup == FileState.Missing)
                return SaveLoadResult.Missing;

            if (!readOnly)
            {
                if (main == FileState.Corrupt)
                    PreserveCorrupt(MainPath);
                if (backup == FileState.Corrupt)
                    PreserveCorrupt(BackupPath);
            }
            return SaveLoadResult.Corrupt;
        }

        public void Write(SaveData save)
        {
            if (readOnly || writesBlocked)
                throw new InvalidOperationException("Saving is disabled for this file set.");

            FileState main = Read(MainPath, out SaveData primary);
            FileState backup = Read(BackupPath, out SaveData fallback);
            if (main == FileState.Newer || backup == FileState.Newer)
            {
                writesBlocked = true;
                throw new InvalidOperationException("A newer save schema occupies this file set.");
            }

            long next = checked(Math.Max(sequence,
                Math.Max(primary?.saveSequence ?? 0, fallback?.saveSequence ?? 0)) + 1);
            save.saveSequence = next;
            Directory.CreateDirectory(directory);
            string temporary = Path.Combine(directory, TemporaryFile);
            string payload = serialize(save);
            using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                byte[] bytes = Encoding.UTF8.GetBytes(payload);
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(flushToDisk: true);
            }

            if (!string.Equals(File.ReadAllText(temporary, Encoding.UTF8), payload, StringComparison.Ordinal) ||
                Read(temporary, out SaveData verified) != FileState.Valid || verified.saveSequence != next)
                throw new InvalidDataException("The temporary save did not pass verification.");

            if (main == FileState.Corrupt)
                PreserveCorrupt(MainPath);
            if (backup == FileState.Corrupt)
                PreserveCorrupt(BackupPath);
            PreserveOlderSchema(main == FileState.Valid ? MainPath : backup == FileState.Valid ? BackupPath : null);

            if (main == FileState.Valid)
                File.Replace(temporary, MainPath, BackupPath);
            else
                File.Move(temporary, MainPath);

            sequence = next;
        }

        private FileState Read(string path, out SaveData save)
        {
            save = null;
            string json;
            try
            {
                json = File.ReadAllText(path, Encoding.UTF8);
            }
            catch (FileNotFoundException)
            {
                return FileState.Missing;
            }
            catch (DirectoryNotFoundException)
            {
                return FileState.Missing;
            }

            SaveData parsed;
            try
            {
                parsed = parse(json);
            }
            catch (Exception error) when (error is ArgumentException || error is FormatException ||
                error is InvalidDataException)
            {
                return FileState.Corrupt;
            }

            if (parsed?.schemaVersion > SaveData.CurrentSchema)
                return FileState.Newer;
            parsed = SaveData.Migrate(parsed);
            if (parsed == null || !isValid(parsed))
                return FileState.Corrupt;

            save = parsed;
            return FileState.Valid;
        }

        // The first write in a newer schema keeps an untouched copy of the older file (e.g. world.v2.json); the
        // .bak rotation alone would overwrite it after two saves.
        private void PreserveOlderSchema(string path)
        {
            if (path == null)
                return;
            int schema;
            try
            {
                schema = parse(File.ReadAllText(path, Encoding.UTF8))?.schemaVersion ?? SaveData.CurrentSchema;
            }
            catch (Exception error) when (error is IOException || error is ArgumentException ||
                error is FormatException || error is InvalidDataException)
            {
                return;
            }
            string copy = Path.Combine(directory, OlderSchemaFile(schema));
            if (schema < SaveData.CurrentSchema && !File.Exists(copy))
                File.Copy(path, copy);
        }

        public static string OlderSchemaFile(int schema) => $"world.v{schema}.json";

        private static void PreserveCorrupt(string path) =>
            File.Move(path, path + $".corrupt-{DateTime.UtcNow:yyyyMMddTHHmmssfffffffZ}-{Guid.NewGuid():N}");
    }
}
