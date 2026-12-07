using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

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
        private readonly bool strictLinks;
        private bool writesBlocked;
        private long sequence;

        private string MainPath => Path.Combine(directory, MainFile);
        private string BackupPath => Path.Combine(directory, BackupFile);

        public SaveFileStore(string directory, Func<SaveData, string> serialize,
            Func<string, SaveData> parse, Func<SaveData, bool> isValid, bool readOnly = false, bool strictLinks = false)
        {
            this.directory = directory;
            this.serialize = serialize;
            this.parse = parse;
            this.isValid = isValid;
            this.readOnly = readOnly;
            this.strictLinks = strictLinks;
        }

        public SaveLoadResult Load(out SaveData save)
        {
            save = null;
            RequireDirectDirectory();
            CheckExistingFile(Path.Combine(directory, TemporaryFile));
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

            RequireDirectDirectory();
            CheckExistingFile(Path.Combine(directory, TemporaryFile));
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
            RequireDirectDirectory();
            string temporary = Path.Combine(directory, $"{TemporaryFile}-{Guid.NewGuid():N}");
            string payload = serialize(save);
            bool ownsTemporary = false;
            try
            {
                RequireDirectDirectory();
                using (var stream = OpenNewTemporaryFile(temporary))
                {
                    ownsTemporary = true;
                    byte[] bytes = Encoding.UTF8.GetBytes(payload);
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(flushToDisk: true);
                }

                RequireDirectDirectory();
                if (Read(temporary, out SaveData verified, payload) != FileState.Valid || verified.saveSequence != next)
                    throw new InvalidDataException("The temporary save did not pass verification.");

                CheckExistingFile(MainPath);
                CheckExistingFile(BackupPath);
                if (main == FileState.Corrupt)
                    PreserveCorrupt(MainPath);
                if (backup == FileState.Corrupt)
                    PreserveCorrupt(BackupPath);
                PreserveOlderSchema(main == FileState.Valid ? MainPath : backup == FileState.Valid ? BackupPath : null);

                if (main == FileState.Valid)
                    File.Replace(temporary, MainPath, BackupPath);
                else
                    File.Move(temporary, MainPath);

                ownsTemporary = false;
                sequence = next;
            }
            finally
            {
                if (ownsTemporary)
                {
                    try
                    {
                        if (!strictLinks || IsDirectDirectoryPath(directory))
                            File.Delete(temporary);
                    }
                    catch (Exception error) when (error is IOException || error is UnauthorizedAccessException) { }
                }
            }
        }

        internal static FileStream OpenNewTemporaryFile(string path) =>
            new(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);

        private FileState Read(string path, out SaveData save, string expectedPayload = null)
        {
            save = null;
            CheckExistingFile(path);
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
            if (expectedPayload != null && !string.Equals(json, expectedPayload, StringComparison.Ordinal))
                return FileState.Corrupt;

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
            if (schema < SaveData.CurrentSchema)
            {
                CheckExistingFile(copy);
                if (!File.Exists(copy))
                    File.Copy(path, copy);
            }
        }

        private void RequireDirectDirectory()
        {
            if (strictLinks && !IsDirectDirectoryPath(directory))
                throw new IOException("The save directory must not contain reparse points.");
        }

        public static bool IsDirectDirectoryPath(string path)
        {
            for (var part = new DirectoryInfo(path); part != null; part = part.Parent)
            {
                FileAttributes? attributes = GetAttributes(part.FullName);
                if (attributes.HasValue &&
                    (attributes.Value & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory)
                    return false;
            }
            return true;
        }

        private static FileAttributes? GetAttributes(string path)
        {
            try { return File.GetAttributes(path); }
            catch (IOException error) when (error is FileNotFoundException || error is DirectoryNotFoundException) { return null; }
        }

        private void CheckExistingFile(string path)
        {
            if (!strictLinks)
                return;

            FileAttributes? attributes = GetAttributes(path);
            if (!attributes.HasValue)
                return;
            if ((attributes.Value & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0)
                throw new IOException($"Save file is not a direct file: {Path.GetFileName(path)}");
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                return;

            string nativePath = Path.GetFullPath(path);
            if (!nativePath.StartsWith(@"\\?\", StringComparison.Ordinal))
                nativePath = nativePath.StartsWith(@"\\", StringComparison.Ordinal)
                    ? @"\\?\UNC\" + nativePath.Substring(2)
                    : @"\\?\" + nativePath;
            // Metadata access works even when another reader holds the file open.
            using SafeFileHandle handle = CreateFileW(nativePath, 0, FileShare.ReadWrite | FileShare.Delete,
                IntPtr.Zero, FileMode.Open, 0x00200000, IntPtr.Zero); // FILE_FLAG_OPEN_REPARSE_POINT
            if (handle.IsInvalid || !GetFileInformationByHandle(handle, out var info))
                throw new IOException($"Could not inspect save file {Path.GetFileName(path)} (Win32 error {Marshal.GetLastWin32Error()}).");
            if (info.NumberOfLinks != 1 || (info.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0)
                throw new IOException($"Save file is linked: {Path.GetFileName(path)}");
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct FileInformation
        {
            internal FileAttributes Attributes;
            private System.Runtime.InteropServices.ComTypes.FILETIME creationTime, lastAccessTime, lastWriteTime;
            private uint volumeSerialNumber, fileSizeHigh, fileSizeLow;
            internal uint NumberOfLinks;
            private uint fileIndexHigh, fileIndexLow;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        private static extern SafeFileHandle CreateFileW(string path, uint access, FileShare share, IntPtr security,
            FileMode disposition, uint flags, IntPtr template);

        [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetFileInformationByHandle(SafeFileHandle file, out FileInformation information);

        public static string OlderSchemaFile(int schema) => $"world.v{schema}.json";

        private static void PreserveCorrupt(string path) =>
            File.Move(path, path + $".corrupt-{DateTime.UtcNow:yyyyMMddTHHmmssfffffffZ}-{Guid.NewGuid():N}");
    }
}
