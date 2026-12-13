using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Atlantis.Core;
using Atlantis.Creatures;
using Atlantis.Player;
using UnityEngine;
using UnityEngine.SceneManagement;
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
#endif

namespace Atlantis.Persistence
{
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(300)]
    public sealed class SaveManager : MonoBehaviour
    {
        public const float AutosaveSeconds = 120f;
        private const double RetryDelaySeconds = 2d;
        private const string LocalPlayerId = "player.local";
        private const string SaveRootArgument = "-atlantisSaveRoot";
        private const string FpsProbeArgument = "-atlantisFpsProbe";
        private const string DefaultWorldId = "world.prototype_coral_gardens";

        [SerializeField] private string worldId = DefaultWorldId;
        [SerializeField] private int contentVersion = 1;
        [SerializeField] private Vector3[] legacyCheckpoints = Array.Empty<Vector3>();

#if UNITY_EDITOR
        // Set before loading a test scene. An empty value disables disk access.
        public static string TestSaveRoot { get; set; }
#endif

        private PlayerInventory inventory;
        private SalvageWorld salvageWorld;
        private PlayerExploration exploration;
        private PlayerVitals vitals;
        private PlayerInputReader input;
        private ResourceNode[] nodes;
        private MantaCreature[] mantas;
        private SharkCreature[] sharks;
        private PlanPickup[] pickups;
        private SaveFileStore store;
        private ExcavationSite[] excavationSites;
        private ExcavationTool excavationTool;
        private CuttableBarrier[] cutBarriers;
        private SedimentStock sedimentStock;
        private BoatSedimentProcessor sedimentProcessor;
        private SedimentProcessingSaveData loadedProcessing;
        private ExcavationSaveData[] absentRegions = Array.Empty<ExcavationSaveData>();
        private SedimentSaveData loadedSediment;
        private CompanionSedimentSaveData[] loadedCompanionSediment;
        private FleetSaveData loadedFleet;
        private bool pending;
        private bool reportSuccess;
        private int attemptedFrame = -1;
        private double retryAt;
        private double nextAutosave;
        private bool exiting;
        private bool switchingProfile;
        private Vector3[] checkpoints;
        private Vector3 initialCheckpoint;
        private Vector3 legacyCheckpointTarget;

        public double WorldClock { get; private set; }
        public long SaveSequence { get; private set; }
        public SaveLoadResult? LoadResult { get; private set; }
        public string WorldId => worldId;
#if UNITY_EDITOR || ATLANTIS_DEV
        public string ResolvedSaveRoot { get; private set; }
        public bool IsIsolatedSaveRoot { get; private set; }
        public bool CanUseDeveloperMode => IsIsolatedSaveRoot && store != null;
        public bool CanUseDeveloperAutomation => developerAutomation && IsIsolatedSaveRoot &&
            LoadResult.HasValue && LoadResult != SaveLoadResult.NewerVersion;
        private static bool developerAutomation;
        private string defaultSaveRoot;

        public static void ConfigureDeveloperAutomation(bool active) => developerAutomation = active;

        public bool ValidateDeveloperAutomationRoot() => CanUseDeveloperAutomation && RevalidateDeveloperRoot();

        public void StartDeveloperPanelCapture(string[] args, ExcavationSite site)
        {
            if (!ValidateDeveloperAutomationRoot())
            {
                Debug.LogError("[DevMode] capture failed: a valid isolated -atlantisSaveRoot is required.");
                Application.Quit(1);
                return;
            }
            GameViewCapture.TryStart(this, args, ResolvedSaveRoot, site, quitWhenDone: true);
        }

        public static bool IsolatedRootRequested(string[] args, string defaultRoot, string worldId = DefaultWorldId) =>
            IsIsolatedRoot(ResolveSaveRoot(args, defaultRoot, worldId), defaultRoot);

        public bool SaveDeveloperWorld()
        {
            if (!CanUseDeveloperMode || !RevalidateDeveloperRoot())
                return false;
            SaveOnExit();
            return !pending;
        }

        public AsyncOperation ResetDeveloperWorld(Func<AsyncOperation> startReload)
        {
            if (!CanUseDeveloperMode || !RevalidateDeveloperRoot())
                return null;

            string root = ResolvedSaveRoot;
            string liveRoot = defaultSaveRoot;
            string directory = Path.Combine(root, worldId);
            string retiredId = null;
            try
            {
                if (Directory.Exists(directory))
                {
                    retiredId = "reset-" + Guid.NewGuid().ToString("N");
                    Directory.Move(directory, Path.Combine(root, retiredId));
                }
            }
            catch (Exception error) when (IsSaveError(error))
            {
                Debug.LogWarning($"Developer save reset failed: {error.Message}", this);
                return null;
            }

            SaveFileStore previousStore = store;
            bool wasPending = pending;
            bool wasReportingSuccess = reportSuccess;
            store = null;
            pending = false;
            reportSuccess = false;

            AsyncOperation reload = null;
            try
            {
                reload = startReload();
                if (reload == null)
                    Debug.LogWarning("Developer save reset failed: scene reload did not start.", this);
            }
            catch (Exception error)
            {
                Debug.LogWarning($"Developer save reset failed to start the scene reload: {error.Message}", this);
            }

            if (reload != null)
            {
                if (retiredId != null)
                    reload.completed += _ => DeleteRetiredDeveloperWorld(root, liveRoot, retiredId);
                return reload;
            }

            try
            {
                if (retiredId != null)
                {
                    if (!RevalidateDeveloperRoot() ||
                        !IsolatedRootRequested(new[] { SaveRootArgument, root }, liveRoot, retiredId))
                        throw new IOException("The world directories are no longer direct isolated paths.");
                    Directory.Move(Path.Combine(root, retiredId), directory);
                }
                store = previousStore;
                pending = wasPending;
                reportSuccess = wasReportingSuccess;
            }
            catch (Exception error) when (IsSaveError(error))
            {
                Debug.LogWarning($"Developer save reset rollback left {retiredId}: {error.Message}", this);
            }
            return null;
        }

        private static void DeleteRetiredDeveloperWorld(string root, string liveRoot, string retiredId)
        {
            try
            {
                if (!IsolatedRootRequested(new[] { SaveRootArgument, root }, liveRoot, retiredId))
                    throw new IOException("The retired world is no longer inside a direct isolated directory.");
                string directory = Path.Combine(root, retiredId);
                if (!Directory.Exists(directory))
                    return;

                var uncheckedDirectories = new Stack<string>();
                uncheckedDirectories.Push(directory);
                while (uncheckedDirectories.Count > 0)
                {
                    foreach (string child in Directory.EnumerateDirectories(uncheckedDirectories.Pop()))
                    {
                        if ((File.GetAttributes(child) & FileAttributes.ReparsePoint) != 0)
                            throw new IOException("The retired world contains a directory link.");
                        uncheckedDirectories.Push(child);
                    }
                }
                Directory.Delete(directory, recursive: true);
            }
            catch (Exception error) when (IsSaveError(error))
            {
                Debug.LogWarning($"Developer save reset cleanup left {retiredId}: {error.Message}");
            }
        }

        private bool RevalidateDeveloperRoot() =>
            IsolatedRootRequested(new[] { SaveRootArgument, ResolvedSaveRoot }, defaultSaveRoot, worldId);
#endif

        private static bool IsIsolatedRoot(string root, string defaultRoot) =>
            root != null && !string.Equals(root, defaultRoot, StringComparison.OrdinalIgnoreCase);

        // Null disables saving, including probes without an explicit isolated root.
        public static string ResolveSaveRoot(string[] args, string defaultRoot, string worldId = DefaultWorldId) =>
            ResolveSaveRoot(args, defaultRoot, worldId, null);

        private static string ResolveSaveRoot(string[] args, string defaultRoot, string worldId, string testRoot)
        {
            if (Array.Exists(args, arg => arg != null && arg.StartsWith(SaveRootArgument + "=", StringComparison.Ordinal)))
                return null;

            int index = Array.IndexOf(args, SaveRootArgument);
            if (index < 0)
            {
                // An Editor test root is validated exactly like an explicit override.
                if (testRoot != null)
                    return ResolveSaveRoot(new[] { SaveRootArgument, testRoot }, defaultRoot, worldId, null);
                return IsProbeRun(args) ? null : defaultRoot;
            }
            if (index + 1 >= args.Length || Array.LastIndexOf(args, SaveRootArgument) != index)
                return null;

            string path = args[index + 1];
            try
            {
                if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
                    return null;

                string effectiveRoot = testRoot ?? path;
                if (!Path.IsPathFullyQualified(effectiveRoot))
                    return null;

                string fullPath = Path.GetFullPath(effectiveRoot);
                char separator = Path.DirectorySeparatorChar;
                string candidate = fullPath.TrimEnd(separator, Path.AltDirectorySeparatorChar);
                string root = Path.GetPathRoot(fullPath).TrimEnd(separator, Path.AltDirectorySeparatorChar);
                if (candidate.Equals(root, StringComparison.OrdinalIgnoreCase))
                    return null;
                // Windows device paths can spell the same directory using a different prefix.
                if (separator == '\\' && (fullPath.StartsWith(@"\\?\", StringComparison.Ordinal) ||
                    fullPath.StartsWith(@"\\.\", StringComparison.Ordinal) ||
                    candidate.Split(separator).Any(segment => segment.EndsWith(".") || segment.EndsWith(" "))))
                    return null;

                string live = Path.GetFullPath(defaultRoot);
                if (DirectoriesOverlap(candidate, live.TrimEnd(separator, Path.AltDirectorySeparatorChar)) ||
                    !IsValidWorldId(worldId))
                    return null;

                string world = Path.Combine(candidate, worldId);
                if (!IsDirectDirectoryPath(world))
                    return null;

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
                string physicalRoot = ResolvePhysicalDirectory(candidate);
                string physicalWorld = ResolvePhysicalDirectory(world);
                string physicalLiveRoot = ResolvePhysicalDirectory(live);
                string physicalLiveWorld = ResolvePhysicalDirectory(Path.Combine(live, worldId));
                if (DirectoriesOverlap(physicalRoot, physicalLiveRoot) || DirectoriesOverlap(physicalRoot, physicalLiveWorld) ||
                    DirectoriesOverlap(physicalWorld, physicalLiveRoot) || DirectoriesOverlap(physicalWorld, physicalLiveWorld))
                    return null;
#endif

                return fullPath;
            }
            catch (Exception error) when (IsSaveError(error) || error is DllNotFoundException || error is EntryPointNotFoundException)
            {
                return null;
            }
        }

        private static string CharacterPreferencePath()
        {
            string testRoot = null;
#if UNITY_EDITOR
            testRoot = TestSaveRoot;
#endif
            string root = ResolveSaveRoot(Environment.GetCommandLineArgs(),
                Path.Combine(Application.persistentDataPath, "saves"), DefaultWorldId, testRoot);
            return root != null ? Path.Combine(root, "character-selection.txt") : null;
        }

        public static string ReadCharacterPreference()
        {
            try
            {
                string path = CharacterPreferencePath();
                return path != null && File.Exists(path) && new FileInfo(path).Length < 96
                    ? File.ReadAllText(path).Trim() : null;
            }
            catch (Exception error) when (IsSaveError(error))
            {
                Debug.LogWarning($"[SaveManager] Character selection could not be read: {error.Message}");
                return null;
            }
        }

        public static void WriteCharacterPreference(string id)
        {
            string temp = null;
            try
            {
                string path = CharacterPreferencePath();
                if (path == null)
                    return;

                Directory.CreateDirectory(Path.GetDirectoryName(path));
                temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                File.WriteAllText(temp, id);
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
                // Rename on the same volume without copying the replaced file's ACL metadata.
                const uint replaceExisting = 1;
                const uint writeThrough = 8;
                if (!MoveFileExW(temp, path, replaceExisting | writeThrough))
                    throw new IOException($"Character selection rename failed (Win32 error {Marshal.GetLastWin32Error()}).");
#else
                if (File.Exists(path))
                    File.Replace(temp, path, null);
                else
                    File.Move(temp, path);
#endif
            }
            catch (Exception error) when (IsSaveError(error))
            {
                Debug.LogWarning($"[SaveManager] Character selection could not be written: {error.Message}");
                try
                {
                    if (temp != null)
                        File.Delete(temp);
                }
                catch (Exception cleanupError) when (IsSaveError(cleanupError))
                {
                    Debug.LogWarning($"[SaveManager] Character selection temporary file: {cleanupError.Message}");
                }
            }
        }

        private static bool IsWithin(string path, string directory) =>
            path.Equals(directory, StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith(directory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

        private static bool DirectoriesOverlap(string first, string second) =>
            IsWithin(first, second) || IsWithin(second, first);

        internal static bool IsDirectDirectoryPath(string path) => SaveFileStore.IsDirectDirectoryPath(path);

        private static FileAttributes? GetDirectoryPathAttributes(string path)
        {
            try
            {
                return File.GetAttributes(path);
            }
            catch (IOException error) when (error is FileNotFoundException || error is DirectoryNotFoundException)
            {
                return null;
            }
        }

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        private const uint FileFlagBackupSemantics = 0x02000000;
        private const uint VolumeNameNt = 0x2;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        private static extern bool MoveFileExW(string source, string destination, uint flags);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        private static extern SafeFileHandle CreateFileW(string path, uint access, FileShare share, IntPtr security,
            FileMode disposition, uint flags, IntPtr template);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        private static extern uint GetFinalPathNameByHandleW(SafeFileHandle handle, StringBuilder path, uint capacity, uint flags);

        private static string ResolvePhysicalDirectory(string path)
        {
            // Resolve the nearest existing ancestor so a missing directory can be checked before creation.
            var missing = new Stack<string>();
            for (var directory = new DirectoryInfo(path); directory != null; directory = directory.Parent)
            {
                FileAttributes? attributes = GetDirectoryPathAttributes(directory.FullName);
                if (!attributes.HasValue)
                {
                    missing.Push(directory.Name);
                    continue;
                }

                if ((attributes.Value & FileAttributes.Directory) == 0)
                    throw new IOException($"Save path is not a directory: {directory.FullName}");

                string nativePath = directory.FullName;
                if (!nativePath.StartsWith(@"\\?\", StringComparison.Ordinal))
                    nativePath = nativePath.StartsWith(@"\\", StringComparison.Ordinal)
                        ? @"\\?\UNC\" + nativePath.Substring(2)
                        : @"\\?\" + nativePath;

                using SafeFileHandle handle = CreateFileW(nativePath, 0, FileShare.Read | FileShare.Write | FileShare.Delete,
                    IntPtr.Zero, FileMode.Open, FileFlagBackupSemantics, IntPtr.Zero);
                if (handle.IsInvalid)
                    throw new IOException($"Could not open save directory (Win32 error {Marshal.GetLastWin32Error()}).");

                // NT volume names allow comparisons across drive-letter aliases and mount points.
                var buffer = new StringBuilder(260);
                uint length = GetFinalPathNameByHandleW(handle, buffer, (uint)buffer.Capacity, VolumeNameNt);
                if (length >= buffer.Capacity)
                {
                    buffer = new StringBuilder(checked((int)length));
                    length = GetFinalPathNameByHandleW(handle, buffer, (uint)buffer.Capacity, VolumeNameNt);
                }

                if (length == 0 || length >= buffer.Capacity)
                    throw new IOException($"Could not resolve save directory (Win32 error {Marshal.GetLastWin32Error()}).");

                string physical = buffer.ToString().TrimEnd(Path.DirectorySeparatorChar);
                // A loopback share can name a local folder through the network redirector; saves stay on local disks.
                if (physical.StartsWith(@"\Device\Mup\", StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Save paths on network shares are not supported.");
                return missing.Count == 0 ? physical : physical + Path.DirectorySeparatorChar +
                    string.Join(Path.DirectorySeparatorChar.ToString(), missing);
            }

            throw new DirectoryNotFoundException($"Could not find an existing parent for save path: {path}");
        }
#endif

        private static bool IsValidWorldId(string id) =>
            !string.IsNullOrWhiteSpace(id) && id != "." && id != ".." &&
            id.All(character => char.IsLetterOrDigit(character) || character == '.' || character == '_' || character == '-');

        // Tool selections, growth comparisons and malformed launches only inspect the isolated world.
        internal static bool SedimentProbeIsReadOnly(string[] args) => SedimentLoopProbe.Requested(args) &&
            (SedimentLoopProbe.RequestsTool(args) || EquipmentProbe.RequestsGrowthLevel(args) ||
                !SedimentLoopProbe.TryParseSyntax(args, out _, out _));

        private static bool IsProbeRun(string[] args) => Array.IndexOf(args, FpsProbeArgument) >= 0 ||
            Array.IndexOf(args, "-atlantisDigProbe") >= 0 || SedimentLoopProbe.Requested(args) ||
            EquipmentProbe.Requested(args) || SceneArgument.RequestsWheelProbe(args);

        private void Start()
        {
            string testRoot = null;
#if UNITY_EDITOR
            testRoot = TestSaveRoot;
#endif
            Initialize(Environment.GetCommandLineArgs(), Path.Combine(Application.persistentDataPath, "saves"), testRoot);
        }

        private void Initialize(string[] args, string defaultRoot, string testRoot)
        {
            salvageWorld = SalvageWorld.Find(gameObject.scene);
            inventory = InScene<PlayerInventory>().SingleOrDefault();
            if (inventory == null || inventory.Content == null ||
                !inventory.TryGetComponent(out exploration) || !inventory.TryGetComponent(out vitals) ||
                vitals.Vitals == null)
                return;

            inventory.TryGetComponent(out input);
            if (EquipmentPlayground.IsPlayground(gameObject.scene))
                worldId = EquipmentPlayground.WorldId;
            inventory.TryGetComponent(out excavationTool);
            sedimentProcessor = InScene<BoatSedimentProcessor>().SingleOrDefault(processor => processor.isActiveAndEnabled);
            if (gameObject.scene.name == DigProfileArgument.SceneName)
            {
                if (input == null || input.ProfileSite == null)
                {
                    Debug.LogError("Regenerate Test_Excavation with Atlantis/Build Test_Excavation Scene to enable profile saves.", this);
                    return;
                }
                worldId = DigProfileArgument.WorldId(input.ProfileSite.ProfileChoice);
                input.PauseOptionSelected += SwitchExcavationProfile;
            }

            if (testRoot == string.Empty)
            {
                SetProfileSaveWarning("Bu test oturumunda kayıt kapalı.");
                return;
            }

            bool developerRun = false;
#if UNITY_EDITOR || ATLANTIS_DEV
            developerRun = developerAutomation;
#endif
            int wheelSlot = -1;
            if (!developerRun && !SceneArgument.TryParseWheelProbe(args, input != null ? input.EquipmentSlotCount : 0, out wheelSlot))
            {
                Debug.LogError($"{SceneArgument.WheelProbeArgument} requires one zero-based equipment slot in this scene.", this);
                Application.Quit(1);
                return;
            }
            bool wheelProbe = wheelSlot >= 0;
            bool digProbe = !developerRun && Array.IndexOf(args, "-atlantisDigProbe") >= 0;
            bool equipmentProbe = !developerRun && EquipmentProbe.Requested(args);
            bool sedimentProbe = !developerRun && SedimentLoopProbe.Requested(args);
            bool regionDigProbe = !developerRun && ExcavationTool.RequestsRegionDigProbe(args);
            bool readOnlyProbe = !developerRun && (wheelProbe || digProbe || equipmentProbe || SedimentProbeIsReadOnly(args));
            bool readOnly = developerRun || readOnlyProbe;
            if (equipmentProbe && sedimentProbe)
            {
                Debug.LogError("Equipment and sediment probes require separate runs.", this);
                Application.Quit(1);
                return;
            }
            if (wheelProbe)
            {
                if (equipmentProbe || digProbe || sedimentProbe ||
                    Array.IndexOf(args, FpsProbeArgument) >= 0)
                {
                    Debug.LogError($"{SceneArgument.WheelProbeArgument} must run separately from other probes.", this);
                    Application.Quit(1);
                    return;
                }
                Application.runInBackground = true;
                input.HoldEquipmentWheelForProbe(wheelSlot);
            }

            if (input != null)
            {
                input.ManualSavePressed += SaveFromInput;
                input.ControlledExitPressed += ExitFromInput;
            }

            string resolvedRoot = null;
            try
            {
                string root = resolvedRoot = ResolveSaveRoot(args, defaultRoot, worldId, readOnlyProbe ? null : testRoot);
                bool isolatedRoot = IsIsolatedRoot(root, defaultRoot);
#if UNITY_EDITOR || ATLANTIS_DEV
                defaultSaveRoot = defaultRoot;
                ResolvedSaveRoot = root;
                IsIsolatedSaveRoot = isolatedRoot;
                if (root != null && !IsIsolatedSaveRoot)
                {
                    ReportSaveDisabled("Gerçek kayıt — geliştirici modu kapalı");
                    return;
                }
#endif
                if (root == null)
                {
                    bool probe = IsProbeRun(args);
                    string probeName = Array.IndexOf(args, FpsProbeArgument) >= 0 ? "FPS" :
                        sedimentProbe ? "Sediment" :
                        equipmentProbe ? "Equipment" :
                        wheelProbe ? "Wheel" : "Dig";
                    ReportSaveDisabled(probe ? "Ölçüm oturumunda kayıt kapalı."
                        : "Geçersiz kayıt dizini. Bu oturumda kayıt kapalı.");
                    if (probe)
                        Debug.Log(readOnly
                            ? $"[SaveManager] {probeName} probe requires an isolated {SaveRootArgument} for capture output. World saves are read-only."
                            : $"[SaveManager] {probeName} probe saves are disabled. Pass {SaveRootArgument} with an isolated absolute path to enable them.", this);
                    else
                        Debug.LogWarning($"{SaveRootArgument} requires an absolute directory isolated from the live save tree. Saving is disabled.", this);
                    if (!developerRun && Array.IndexOf(args, GameViewCapture.Argument) >= 0 &&
                        !sedimentProbe &&
                        !equipmentProbe)
                        Debug.LogError($"{GameViewCapture.Argument} requires a valid save root.", this);
                    if (wheelProbe)
                        Application.Quit(1);
                    if (!developerRun)
                    {
                        SedimentLoopProbe.TryStart(this, args, inventory, sedimentProcessor, null);
                        EquipmentProbe.TryStart(this, args, inventory, null);
                    }
                    return;
                }
                if (!IsValidWorldId(worldId))
                    throw new InvalidDataException("Invalid save world ID.");

                string worldDirectory = Path.Combine(root, worldId);
                if (!readOnly && isolatedRoot)
                    Directory.CreateDirectory(worldDirectory);

                nodes = InScene<ResourceNode>();
                mantas = InScene<MantaCreature>();
                sharks = InScene<SharkCreature>();
                pickups = InScene<PlanPickup>();
                initialCheckpoint = vitals.CheckpointPosition;
                RefillZone[] refills = InScene<RefillZone>();
                legacyCheckpointTarget = refills.FirstOrDefault(zone => zone.IsCamp)?.RespawnPoint.position ?? initialCheckpoint;
                checkpoints = refills.Select(zone => zone.RespawnPoint.position)
                    .Append(initialCheckpoint).ToArray();
                excavationSites = InScene<ExcavationSite>().Where(site => site.gameObject.activeInHierarchy).ToArray();
                cutBarriers = InScene<CuttableBarrier>();
                sedimentStock = excavationTool?.Stock;
                if (excavationSites.Any(site => site.State == null || sedimentStock == null || site.Stock != sedimentStock))
                    throw new InvalidDataException("All active excavation regions must use the local player's sediment stock.");
                SaveValidator validator = MakeValidator();
                var loadStore = new SaveFileStore(worldDirectory, save => JsonUtility.ToJson(save),
                    SaveData.ParseJson, save => validator.Validate(save).Count == 0, readOnly: readOnly,
                    strictLinks: isolatedRoot);
                store = readOnly ? null : loadStore;
                var loadWatch = System.Diagnostics.Stopwatch.StartNew();
                LoadResult = loadStore.Load(out SaveData data);
                if (data != null)
                {
                    Restore(data);
                    excavationTool?.RefreshComparisonProbeAfterLoad(args);
                }
                else
                    foreach (ExcavationSite site in excavationSites)
                        if (site.IsOceanPatch)
                            site.RebuildAll();
                // Measurement runs only: load time and save size for the performance report.
                if (Array.IndexOf(args, FpsProbeArgument) >= 0)
                {
                    string mainFile = Path.Combine(worldDirectory, SaveFileStore.MainFile);
                    Debug.Log($"[SaveManager] {LoadResult} in {loadWatch.Elapsed.TotalMilliseconds:0.0} ms, " +
                        $"main {(File.Exists(mainFile) ? new FileInfo(mainFile).Length : 0)} bytes");
                }

                switch (LoadResult)
                {
                    case SaveLoadResult.NewerVersion:
                        store = null;
                        ReportSaveDisabled("Kayıt daha yeni bir sürüme ait. Bu oturumda kayıt kapalı.");
                        break;
                    case SaveLoadResult.LoadedBackup:
                        inventory.Report("Yedek kayıt yüklendi");
                        break;
                    case SaveLoadResult.Corrupt:
                        inventory.Report("Kayıt bozuk — korundu, yeni oyun");
                        break;
                }
                if (regionDigProbe && LoadResult != SaveLoadResult.NewerVersion)
                    excavationTool?.StartRegionDigProbe(args, excavationSites, site => ReportDigProbeSave(site, worldDirectory));
                if (!developerRun && !EquipmentProbe.RequestsGrowthAudio(args))
                    GameViewCapture.TryStart(this, args, root, excavationTool?.RegionProbeSite ?? excavationTool?.HomeSite, wheelProbe);
            }
            catch (Exception error) when (IsSaveError(error))
            {
                store = null;
                resolvedRoot = null;
#if UNITY_EDITOR || ATLANTIS_DEV
                ResolvedSaveRoot = null;
                IsIsolatedSaveRoot = false;
#endif
                ReportSaveDisabled("Kayıt açılamadı. Bu oturumda kayıt kapalı.");
                Debug.LogWarning($"Save load failed: {error.Message}", this);
                if (wheelProbe)
                    Application.Quit(1);
                if (equipmentProbe)
                {
                    Application.Quit(1);
                    return;
                }
            }

            if (store != null)
            {
                excavationTool?.RestrictDiggingToSavedSites(excavationSites.Select(site => site.State));
                sedimentProcessor?.RequireSavedResults(true);
                inventory.SaveRequested += RequestSave;
                vitals.CheckpointReached += RequestSave;
                vitals.Respawned += RequestSave;
                nextAutosave = WorldClock + AutosaveSeconds;
            }
            if (!developerRun)
            {
                SedimentLoopProbe.TryStart(this, args, inventory, sedimentProcessor, resolvedRoot);
                EquipmentProbe.TryStart(this, args, inventory, resolvedRoot);
            }
        }

        private void ReportDigProbeSave(ExcavationSite site, string worldDirectory)
        {
            try
            {
                string loadedFile = LoadResult == SaveLoadResult.LoadedBackup ? SaveFileStore.BackupFile : SaveFileStore.MainFile;
                string path = Path.Combine(worldDirectory, loadedFile);
                long saveFileBytes = File.Exists(path) ? new FileInfo(path).Length : 0;
                int snapshotBytes = Encoding.UTF8.GetByteCount(JsonUtility.ToJson(Capture()));
                Debug.Log(FormattableString.Invariant($"[ExcavationProbe] region={site.RegionId} load={LoadResult} coldLoadSceneToPublishMs={site.FirstSurfaceSceneMs:F3} saveFileBytes={saveFileBytes} postRunSnapshotBytes={snapshotBytes} worldSaveReadOnly=true"));
            }
            catch (Exception error) when (IsSaveError(error))
            {
                Debug.LogWarning($"[ExcavationProbe] Could not measure the save: {error.Message}", this);
            }
        }

        private void ReportSaveDisabled(string reason)
        {
            SetProfileSaveWarning(reason);
            inventory.Report(reason);
        }

        private void SetProfileSaveWarning(string reason)
        {
            if (input != null && input.ProfileSite != null)
                input.ProfileSwitchSaveWarning = reason;
        }

        private void OnDestroy()
        {
            if (input != null)
            {
                input.ManualSavePressed -= SaveFromInput;
                input.ControlledExitPressed -= ExitFromInput;
                input.PauseOptionSelected -= SwitchExcavationProfile;
            }
            if (inventory != null)
                inventory.SaveRequested -= RequestSave;
            if (vitals != null)
            {
                vitals.CheckpointReached -= RequestSave;
                vitals.Respawned -= RequestSave;
            }
        }

        private void SwitchExcavationProfile(int row)
        {
            if (row != PlayerInputReader.ProfilePauseOption || switchingProfile || input.Menu != PlayerMenu.Pause ||
                input.ProfileSite is not ExcavationSite site)
                return;
            string scene = gameObject.scene.name;
            if (!Application.CanStreamedLevelBeLoaded(scene))
            {
                inventory.Report("Kazı test sahnesi yüklenemedi");
                return;
            }

            if (store != null)
                SaveOnExit();
            if ((store == null || pending) && !input.ProfileSwitchConfirmable)
            {
                input.AwaitingProfileSwitchConfirmation = true;
                return;
            }

            switchingProfile = true;
            input.CloseMenu(PlayerMenu.Pause);
            DigProfileArgument.Select(DigProfileArgument.Next(site.ProfileChoice));
            SceneManager.LoadScene(scene);
        }

        private void Update()
        {
            if (store == null)
                return;

            WorldClock += Time.deltaTime;
            if (WorldClock >= nextAutosave)
            {
                nextAutosave = WorldClock + AutosaveSeconds;
                RequestSave();
            }

        }

        private void SaveFromInput() => RequestManualSave();

        private void ExitFromInput()
        {
            SaveOnExit();
            if (store != null && pending)
                return;
#if !UNITY_EDITOR
            exiting = true;
            Application.Quit();
#endif
        }

        public bool RequestManualSave()
        {
            if (inventory == null)
                return false;
            if (store == null)
            {
                inventory.Report("Bu oturumda kayıt kapalı");
                return false;
            }
            if (!vitals.IsRefilling || vitals.Depth > vitals.Vitals.SafeDepth)
            {
                inventory.Report("Manuel kayıt için güvenli ikmal noktasına dön");
                return false;
            }

            reportSuccess = true;
            RequestSave();
            return true;
        }

        private void RequestSave() => pending = true;

        private void LateUpdate() => FlushPending();

        private void OnApplicationQuit()
        {
            if (!exiting)
                SaveOnExit();
        }

        public void SaveOnExit()
        {
            RequestSave();
            FlushPending(force: true);
        }

        private void FlushPending(bool force = false)
        {
            if (store == null || !pending ||
                (!force && (attemptedFrame == Time.frameCount || Time.unscaledTimeAsDouble < retryAt)))
                return;

            attemptedFrame = Time.frameCount;
            try
            {
#if UNITY_EDITOR || ATLANTIS_DEV
                if (IsIsolatedSaveRoot && !RevalidateDeveloperRoot())
                    throw new InvalidDataException("The developer save directory is no longer isolated.");
#endif
                SaveData snapshot = Capture();
                store.Write(snapshot);
                sedimentProcessor?.MarkSavedResults(snapshot.sedimentProcessing);
                SaveSequence = snapshot.saveSequence;
                pending = false;
                retryAt = 0;
                if (input != null && input.ProfileSwitchSaveWarning != null)
                {
                    SetProfileSaveWarning(null);
                    input.AwaitingProfileSwitchConfirmation = false;
                }
                if (reportSuccess)
                    inventory.Report("Kaydedildi");
                reportSuccess = false;
            }
            catch (Exception error) when (IsSaveError(error))
            {
                retryAt = Time.unscaledTimeAsDouble + RetryDelaySeconds;
                SetProfileSaveWarning("Kayıt yazılamadı.");
                inventory.Report("Kayıt yazılamadı");
                Debug.LogWarning($"Save write failed: {error.Message}", this);
            }
        }

        private SaveValidator MakeValidator()
        {
            InventoryState startingInventory = inventory.State;
            DiverVitals startingVitals = vitals.Vitals;
            int startingToolTier = startingInventory.ToolTier;
            int startingBagCapacity = startingInventory.Bag.Capacity;
            var slots = mantas.Select(manta => (manta.State.Id, manta.EquipmentSlot))
                .Concat(sharks.Select(shark => (shark.State.Id, shark.EquipmentSlot)))
                .ToDictionary(creature => creature.Id, creature => creature.EquipmentSlot);
            GameContent content = inventory.Content;
            ItemDefinition[] items = content.items;
            SalvageObject[] fixedSalvage = InScene<SalvageObject>().Where(item => !item.Spawned).ToArray();
            return new SaveValidator
            {
                WorldId = worldId,
                ContentVersion = contentVersion,
                PlayerId = LocalPlayerId,
                RegionId = exploration.RegionId,
                Resources = Ids(items.Where(item => item.kind == ItemKind.Resource).Select(item => item.id)),
                Equipment = Ids(items.Where(item => item.kind is ItemKind.Equipment or ItemKind.Upgrade)
                    .Select(item => item.id)),
                Plans = Ids(items.Where(item => item.kind == ItemKind.Plan).Select(item => item.id)),
                Signals = Ids(InScene<SonarSignal>().Select(signal => signal.signalId)),
                LocationJournals = InScene<ExplorationSite>().ToDictionary(site => site.LocationId,
                    site => site.JournalEntryId),
                FindingJournals = InScene<TabletPickup>().ToDictionary(tablet => tablet.FindingId,
                    tablet => tablet.JournalEntryId),
                JournalEntries = Ids(content.journalEntries.Select(entry => entry.id)),
                NodeStocks = nodes.ToDictionary(node => node.NodeId, node => node.Stock),
                CreatureSlots = slots,
                IsCheckpoint = point => checkpoints.Contains(ToVector(point)) || legacyCheckpoints.Contains(ToVector(point)),
                SalvageDefinitions = Ids((content.salvage ?? Array.Empty<SalvageDefinition>())
                    .Where(salvage => salvage != null).Select(salvage => salvage.id)),
                InventoryOnlySalvageIds = Ids(fixedSalvage
                    .Where(item => item.Definition != null && item.Definition.methods == SalvageTransport.Inventory)
                    .Select(item => item.SalvageId)),
                UpgradeMaxLevels = content.UpgradeMaxLevels(),
                FleetSpeciesMaxLevels = (content.creatureGrowth ?? Array.Empty<CreatureGrowthDefinition>())
                    .Where(growth => growth != null).ToDictionary(growth => growth.id, growth => growth.MaxLevel),
                IsDigAreaValid = area =>
                    (Array.Find(excavationSites, site => site != null && site.isActiveAndEnabled && site.RegionId == area.regionId)
                        ?.ContainsRectangle(area.x, area.z, area.sizeX, area.sizeZ) ?? true) &&
                    (sedimentProcessor != null ? sedimentProcessor.AllowsAreaSize(area.sizeX, area.sizeZ) :
                        area.sizeX >= DigArea.DefaultMinSize && area.sizeX <= DigArea.DefaultMaxSize &&
                        area.sizeZ >= DigArea.DefaultMinSize && area.sizeZ <= DigArea.DefaultMaxSize),
                GrowthOwnershipRequirements = (content.creatureGrowth ?? Array.Empty<CreatureGrowthDefinition>())
                    .Where(growth => growth != null && growth.ownership != null)
                    .ToDictionary(growth => growth.id, growth => (growth.ownership.id, CreatureGrowthDefinition.OwnershipLevel)),
                CompanionCapacities = (content.creatureGrowth ?? Array.Empty<CreatureGrowthDefinition>())
                    .Where(growth => growth != null)
                    .SelectMany(growth => Enumerable.Range(1, growth.MaxLevel)
                        .Where(level => growth.role == CreatureRole.Hauler ? growth.At(level)?.swimSpeed > 0f :
                            level >= CreatureGrowthDefinition.CommandLevel && growth.At(level)?.commandable == true)
                        .Select(level => (key: (growth.id, level), capacity: growth.At(level).CompanionCapacityGrams)))
                    .ToDictionary(entry => entry.key, entry => entry.capacity),
                SedimentOutputs = Ids(items.OfType<SedimentMineralDefinition>().Select(item => item.id)),
                SluiceUpgradeId = content.FindUpgrade(UpgradeStat.SedimentProcessing)?.id,
                IsSedimentProcessingValid = sedimentProcessor != null ? sedimentProcessor.IsValidSave : null,
#if UNITY_EDITOR || ATLANTIS_DEV
                AllowDeveloperSedimentSupply = IsIsolatedSaveRoot,
#endif
                SpawnPoints = Ids(InScene<SalvageSpawnPoint>().Select(point => point.PointId)),
                PointsOfInterest = Ids(InScene<PointOfInterest>().Select(point => point.Id)),
                Clues = Ids(InScene<PointOfInterest>().Where(point => point.Clue != null).Select(point => point.Clue.id)),
                Digs = Ids(InScene<BuriedSalvage>().Select(buried => buried.BuriedId)
                    .Concat(InScene<BuriedExcavationObject>().Select(item => item.LegacyBuriedId)
                        .Where(id => !string.IsNullOrEmpty(id)))),
                CutBarrierDurations = cutBarriers.ToDictionary(barrier => barrier.Id, barrier => barrier.CutSeconds),
                SalvageBarriers = fixedSalvage.Where(item => item.AccessBarrier != null && !item.AccessBarrier.StartsOpen)
                    .ToDictionary(item => item.SalvageId, item => item.AccessBarrier.Id),
                BalloonLiftRequirements = fixedSalvage.Where(item => item.Definition != null &&
                    (item.Definition.methods & SalvageTransport.Balloon) != 0)
                    .ToDictionary(item => item.SalvageId, item => item.Definition.requiredLiftKg),
                SalvageSockets = fixedSalvage.Where(item => item.HasLiftSockets)
                    .ToDictionary(item => item.SalvageId,
                        item => (IReadOnlyCollection<string>)item.Definition.liftSockets.Select(socket => socket.id).ToArray()),
                SocketExcavationRegions = fixedSalvage.Where(item => item.HasLiftSockets)
                    .Select(item => (item.SalvageId, burial: item.GetComponent<BuriedExcavationObject>()))
                    .Where(item => item.burial != null && item.burial.Site != null)
                    .ToDictionary(item => item.SalvageId, item => item.burial.Site.RegionId),
                IsExcavationValid = data => Array.Find(excavationSites, site => site.RegionId == data.regionId)
                    ?.IsValidSave(data, shared: true) ?? true,
                IsPlayerProgressionValid = (save, player) =>
                {
                    int capacity = startingBagCapacity;
                    float oxygen = startingVitals.Settings.oxygenCapacity;
                    float depth = startingVitals.Settings.safeDepth;
                    // Shop upgrades raise bag and oxygen to at least their owned level.
                    foreach (UpgradeLevelSaveData owned in save.economy?.upgrades ?? Array.Empty<UpgradeLevelSaveData>())
                    {
                        EquipmentUpgradeDefinition upgrade = content.upgrades?.FirstOrDefault(item => item != null && item.id == owned.upgradeId);
                        float value = upgrade?.At(owned.level)?.value ?? 0f;
                        if (upgrade?.stat == UpgradeStat.BagCapacity)
                            capacity = Mathf.Max(capacity, Mathf.RoundToInt(value));
                        if (upgrade?.stat == UpgradeStat.OxygenCapacity)
                            oxygen = Mathf.Max(oxygen, value);
                        if (upgrade?.stat == UpgradeStat.SafeDepth)
                            depth = Mathf.Max(depth, value);
                        if (owned.level >= 2 && upgrade != null && upgrade.grantsItem != null &&
                            !player.equipment.Contains(upgrade.grantsItem.id))
                            return false;
                    }
                    foreach (RecipeDefinition recipe in content.recipes)
                    {
                        if (!player.equipment.Contains(recipe.output.id))
                            continue;
                        if (!string.IsNullOrEmpty(recipe.requiredPlanId) && !player.plans.Contains(recipe.requiredPlanId))
                            return false;
                        if (recipe.effect == RecipeEffect.BagCapacity)
                            capacity = Mathf.Max(capacity, recipe.bagCapacity);
                        if (recipe.effect == RecipeEffect.DepthTier)
                        {
                            oxygen = Mathf.Max(oxygen, recipe.oxygenCapacity);
                            depth = Mathf.Max(depth, recipe.safeDepth);
                        }
                    }

                    return player.toolTier == startingToolTier && player.bagCapacity == capacity &&
                        player.oxygenCapacity == oxygen && player.safeDepth == depth &&
                        Mathf.Max(0f, startingVitals.Settings.waterSurfaceY - ResolveCheckpoint(player.checkpoint).y) <= depth;
                }
            };
        }

        private SaveData Capture()
        {
            InventoryState state = inventory.State;
            var companions = excavationTool?.ExistingCompanions;
            var regions = excavationSites.Select(site => site.Capture(shared: true))
                .Concat(absentRegions).OrderBy(region => region.regionId, StringComparer.Ordinal).ToArray();
            return new SaveData
            {
                schemaVersion = SaveData.CurrentSchema,
                contentVersion = contentVersion,
                worldId = worldId,
                worldClock = WorldClock,
                exploration = exploration.ToSaveData(),
                tutorial = exploration.Tutorial.ToSaveData(),
                recoveredSalvage = salvageWorld?.RecoveredIds() ?? Array.Empty<string>(),
                economy = salvageWorld?.CaptureEconomy(),
                fleet = companions != null ? companions.CaptureFleet() : loadedFleet,
                expedition = salvageWorld?.Expedition.ToSaveData(),
                salvagePositions = salvageWorld?.CapturePositions() ?? Array.Empty<SalvagePositionSaveData>(),
                goals = salvageWorld?.Goals.ToSaveData() ?? Array.Empty<string>(),
                excavationRegions = regions,
                cutBarriers = cutBarriers.Select(barrier => barrier.Capture()).Where(data => data != null).ToArray(),
                sedimentProcessing = sedimentProcessor?.State.Capture() ?? loadedProcessing,
                campBank = Amounts(state.Bank.Items),
                nodeStates = nodes.Select(node => new NodeSaveData { nodeId = node.NodeId, stock = node.Stock }).ToArray(),
                playerStates = new[]
                {
                    new PlayerSaveData
                    {
                        stablePlayerId = LocalPlayerId,
                        selectedTool = excavationTool?.SelectedToolForSave,
                        companionSediment = companions != null ? companions.CaptureSediment() : loadedCompanionSediment,
                        sediment = new SedimentSaveData
                        {
                            carriedGrams = sedimentStock?.Grams ?? loadedSediment?.carriedGrams ?? 0,
                            depositedGrams = sedimentStock?.DepositedGrams ?? loadedSediment?.depositedGrams ?? 0,
                            dispersedGrams = sedimentStock?.DispersedGrams ?? loadedSediment?.dispersedGrams ?? 0,
                            carriedRegions = sedimentStock?.CaptureRegions() ?? loadedSediment?.carriedRegions
                        },
                        checkpoint = ToSavePosition(vitals.CheckpointPosition),
                        bag = Amounts(state.Bag.Items),
                        atRisk = Amounts(state.AtRisk),
                        equipment = state.Equipment.ToArray(),
                        plans = state.Plans.ToArray(),
                        toolTier = state.ToolTier,
                        bagCapacity = state.Bag.Capacity,
                        oxygenCapacity = vitals.Vitals.OxygenCapacity,
                        safeDepth = vitals.Vitals.SafeDepth
                    }
                },
                creatureStates = mantas.Select(manta => CaptureCreature(manta.State))
                    .Concat(sharks.Select(shark => CaptureCreature(shark.State))).ToArray(),
                recoveryBags = InScene<RecoveryBag>().Where(bag => !GameplayRules.LegacySystems || bag.gameObject.activeInHierarchy)
                    .Select(bag =>
                    {
                        bag.StampCreation(WorldClock);
                        return new RecoveryBagSaveData
                        {
                            id = bag.Id,
                            position = ToSavePosition(bag.transform.position),
                            resources = Amounts(bag.Resources),
                            createdAt = bag.CreatedAt
                        };
                    }).ToArray()
            };
        }

        private CreatureSaveData CaptureCreature(CreatureState state) => new()
        {
            creatureId = state.Id,
            // Existing gameplay owners are scene instances. The local persistence identity survives reloads.
            ownerId = state.IsBonded
                ? state.OwnerId == inventory.GetEntityId().ToString() ? LocalPlayerId : state.OwnerId
                : string.Empty,
            equipped = state.Equipped.ToArray()
        };

        private void Restore(SaveData save)
        {
            WorldClock = save.worldClock;
            SaveSequence = save.saveSequence;
            PlayerSaveData player = save.playerStates[0];
            inventory.RestoreInventory(InventoryState.FromSaveData(player, save.campBank));
            exploration.LoadSaveData(save.exploration);
            RestoreExcavation(save, player.sediment);
            var cutProgress = (save.cutBarriers ?? Array.Empty<CutBarrierSaveData>()).ToDictionary(barrier => barrier.id);
            foreach (CuttableBarrier barrier in cutBarriers)
                barrier.Restore(cutProgress.TryGetValue(barrier.Id, out CutBarrierSaveData progress) ? progress : null);
            salvageWorld?.RestoreSave(save.recoveredSalvage, save.economy, save.expedition, save.salvagePositions,
                save.goals, save.MigratedFromBeforeSchemaSeven, save.excavationRegions);
            if (save.MigratedFromBeforeSchemaSix && excavationTool != null && excavationTool.VacuumUpgrade != null)
            {
                var upgrade = excavationTool.VacuumUpgrade;
                salvageWorld?.Economy.TryPurchase(upgrade.id, 2, upgrade.MaxLevel, 0);
            }
            if (!GameplayRules.LegacySystems && salvageWorld != null)
            {
                var crab = inventory.Content.FindGrowth(ExcavationToolKind.Shovel);
                if (crab != null && salvageWorld.Economy.Level(crab.id) > 1)
                    salvageWorld.Goals.Mark("upgrade_crab");
                var snail = inventory.Content.FindGrowth(ExcavationToolKind.Vacuum);
                if (snail != null && snail.IsOwned(salvageWorld.Economy))
                    salvageWorld.Goals.Mark("buy_snail");
            }
            loadedCompanionSediment = player.companionSediment;
            loadedFleet = save.fleet;
            Vector3 checkpoint = ResolveCheckpoint(player.checkpoint);
            vitals.RestoreCheckpoint(checkpoint, player.oxygenCapacity, player.safeDepth);
            if (excavationTool != null && (loadedFleet != null || loadedCompanionSediment?.Length > 0 ||
                excavationTool.ExistingCompanions != null))
                excavationTool.Companions.RestoreFleet(loadedFleet, loadedCompanionSediment, excavationSites);
            excavationTool?.RestoreSelectedTool(player.selectedTool);
            if (!checkpoint.Equals(ToVector(player.checkpoint)))
                RequestSave();
            exploration.RestoreTutorial(save.tutorial);

            var stocks = save.nodeStates.ToDictionary(node => node.nodeId);
            foreach (ResourceNode node in nodes)
            {
                if (save.MigratedFromVersionOne)
                    exploration.Tutorial.RecordHarvest(node.ItemId, node.Stock - stocks[node.NodeId].stock);
                node.RestoreStock(stocks[node.NodeId].stock);
            }

            var creatures = save.creatureStates.ToDictionary(creature => creature.creatureId);
            foreach (MantaCreature manta in mantas)
                manta.ApplySavedState(inventory, creatures[manta.State.Id]);
            foreach (SharkCreature shark in sharks)
                shark.ApplySavedState(inventory, creatures[shark.State.Id]);
            foreach (PlanPickup pickup in pickups)
                pickup.RestorePickup(inventory);
            if (save.recoveryBags.Length > 0)
                Physics.SyncTransforms();
            foreach (RecoveryBagSaveData bag in save.recoveryBags)
                RecoveryBag.Restore(vitals, bag.id, ToVector(bag.position), bag.resources, bag.createdAt);
            if (save.MigratedFromVersionOne)
                RestoreLegacyTutorial(save);
            if (exploration.Discovery.HasFinding("finding.first_tablet") && exploration.Tutorial.Complete("tablet"))
                RequestSave();
        }

        private void RestoreExcavation(SaveData save, SedimentSaveData sediment)
        {
            loadedSediment = sediment;
            loadedProcessing = save.sedimentProcessing;
            sedimentProcessor?.State.Restore(loadedProcessing, save.MigratedFromBeforeSchemaSix);
            sedimentProcessor?.MarkSavedResults(loadedProcessing);
            var carriedRegions = sediment?.carriedRegions;
            if (sediment?.carriedGrams > 0 && (carriedRegions == null || carriedRegions.Length == 0))
            {
                // Schema 4 had only one shared amount. Attribute it against each region's
                // collected mass in stable order. The D02.0 Coral save has only the west cache.
                long unassigned = sediment.carriedGrams;
                var assigned = new List<SedimentRegionMass>();
                foreach (var region in save.excavationRegions.OrderBy(region => region.regionId, StringComparer.Ordinal))
                {
                    long grams = Math.Min(unassigned, region.removedGrams - region.dispersedGrams);
                    if (grams > 0)
                        assigned.Add(new SedimentRegionMass { regionId = region.regionId, grams = grams });
                    unassigned -= grams;
                    if (unassigned == 0)
                        break;
                }
                carriedRegions = assigned.ToArray();
                sediment.carriedRegions = carriedRegions;
            }
            sedimentStock?.Restore(sediment?.carriedGrams ?? 0, sediment?.depositedGrams ?? 0,
                sediment?.dispersedGrams ?? 0, carriedRegions);
            var regions = (save.excavationRegions ?? Array.Empty<ExcavationSaveData>()).ToDictionary(region => region.regionId);
            foreach (ExcavationSite site in excavationSites)
                if (regions.Remove(site.RegionId, out ExcavationSaveData data))
                    site.Restore(data, shared: true, publish: false);
            absentRegions = regions.Values.ToArray();

            var digs = (save.expedition?.digs ?? Array.Empty<DigSaveData>()).ToDictionary(dig => dig.buriedId, dig => dig.progress);
            var moved = Ids((save.salvagePositions ?? Array.Empty<SalvagePositionSaveData>()).Select(item => item.id));
            foreach (var item in InScene<BuriedExcavationObject>())
                if (GameplayRules.LegacySystems && !string.IsNullOrEmpty(item.LegacyBuriedId))
                {
                    digs.TryGetValue(item.LegacyBuriedId, out int progress);
                    string id = item.GetComponent<SalvageObject>().SalvageId;
                    item.ApplyLegacyDig(progress, moved.Contains(id) && !item.Site.IsExposed(id));
                }
            Physics.SyncTransforms();
            // Publish every surface before any legacy placement or saved dropped load uses the restored ground.
            foreach (ExcavationSite site in excavationSites)
                site.RebuildAll(notify: false);
            foreach (ExcavationSite site in excavationSites)
                site.RefreshPublishedWorld();
        }

        private void RestoreLegacyTutorial(SaveData save)
        {
            TutorialState tutorial = exploration.Tutorial;
            if (exploration.Map.Markers.Count > 0)
                tutorial.Complete("marker");
            if (inventory.State.Equipment.Contains("item.saddle"))
                tutorial.Complete("saddle");
            if (inventory.State.Equipment.Contains("item.shark_sonar"))
                tutorial.Complete("sonar");
            if (mantas.Any(manta => manta.State.IsBonded))
                tutorial.Complete("manta");
            if (mantas.Any(manta => manta.State.Equipped.Contains("item.saddle")))
                tutorial.Complete("equip_saddle");
            if (sharks.Any(shark => shark.State.IsBonded))
                tutorial.Complete("shark");
            if (sharks.Any(shark => shark.HasSonar))
                tutorial.Complete("equip_sonar");
            if (exploration.Discovery.HasSignal("signal.tablet_cave"))
                tutorial.Complete("scan");
            if (exploration.Discovery.HasLocation("location.crystal_cave"))
                tutorial.Complete("crystal_cave");
            if (exploration.Discovery.HasLocation("location.tablet_cave"))
                tutorial.Complete("tablet_cave");
            tutorial.RecoverBag = save.recoveryBags.Length > 0;
        }

        private T[] InScene<T>() where T : Component =>
            FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(component => component.gameObject.scene == gameObject.scene).ToArray();

        private static HashSet<string> Ids(IEnumerable<string> ids) => new(ids);
        private static ItemAmount[] Amounts(IReadOnlyDictionary<string, int> resources) =>
            resources.Select(item => new ItemAmount(item.Key, item.Value)).ToArray();

        private static Vector3 ToVector(SavePosition point) => new(point.x, point.y, point.z);
        private Vector3 ResolveCheckpoint(SavePosition point)
        {
            Vector3 position = ToVector(point);
            return !checkpoints.Contains(position) && legacyCheckpoints.Contains(position) ? legacyCheckpointTarget : position;
        }
        private static SavePosition ToSavePosition(Vector3 point) => new() { x = point.x, y = point.y, z = point.z };

        private static bool IsSaveError(Exception error) =>
            error is IOException || error is UnauthorizedAccessException || error is ArgumentException ||
            error is InvalidOperationException || error is OverflowException || error is InvalidDataException ||
            error is NotSupportedException;
    }
}
