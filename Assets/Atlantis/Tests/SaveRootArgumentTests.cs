using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using Atlantis.Core;
using Atlantis.Persistence;
using Atlantis.Player;
using NUnit.Framework;

namespace Atlantis.Tests.EditMode
{
    public sealed class SaveRootArgumentTests
    {
        private const string WorldId = "world.prototype_coral_gardens";
        private string testDirectory;

        [SetUp]
        public void SetUp() =>
            testDirectory = Path.Combine(Path.GetTempPath(), "Atlantis-save-root-" + Guid.NewGuid().ToString("N"));

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(testDirectory))
                Directory.Delete(testDirectory, recursive: true);
        }

        [Test]
        public void SaveRootUsesDefaultOrNormalizesAbsoluteOverride()
        {
            string fallback = Path.Combine(testDirectory, "saves");
            string requested = Path.Combine(testDirectory, "Atlantis smoke", "..", "Atlantis QA");
            Assert.That(SaveManager.ResolveSaveRoot(new[] { "Atlantis.exe", "-logFile", "smoke.log" }, fallback),
                Is.EqualTo(fallback));
            Assert.That(SaveManager.ResolveSaveRoot(new[] { "Atlantis.exe", "-atlantisSaveRoot", requested }, fallback),
                Is.EqualTo(Path.GetFullPath(requested)));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("  ")]
        [TestCase("relative/folder")]
        [TestCase("-logFile")]
        public void ExplicitInvalidSaveRootDisablesSaving(string path)
        {
            string[] args = path == null ? new[] { "-atlantisSaveRoot" } : new[] { "-atlantisSaveRoot", path };
            Assert.That(SaveManager.ResolveSaveRoot(args, Path.GetTempPath()), Is.Null);
        }

        [Test]
        public void ProbesRequireAnExplicitIsolatedSaveRoot()
        {
            string fallback = Path.Combine(testDirectory, "saves");
            string isolated = Path.Combine(testDirectory, "probe");
            Assert.That(SaveManager.ResolveSaveRoot(new[] { "-atlantisFpsProbe", "15" }, fallback), Is.Null);
            Assert.That(SaveManager.ResolveSaveRoot(new[] { "-atlantisFpsProbe" }, fallback), Is.Null);
            Assert.That(SaveManager.ResolveSaveRoot(new[] { "-atlantisDigProbe", "discovery" }, fallback), Is.Null);
            Assert.That(SaveManager.ResolveSaveRoot(new[] { "-atlantisSedimentProbe", "420", "4" }, fallback), Is.Null);
            Assert.That(SaveManager.ResolveSaveRoot(new[] { "-atlantisSedimentProbe=420" }, fallback), Is.Null);
            Assert.That(SaveManager.ResolveSaveRoot(new[] { "-atlantisEquipmentProbe", "cutter" }, fallback), Is.Null);
            Assert.That(SaveManager.ResolveSaveRoot(new[] { "-atlantisEquipmentProbe=cutter" }, fallback), Is.Null);
            Assert.That(SaveManager.ResolveSaveRoot(
                new[] { "-atlantisFpsProbe", "15", "-atlantisSaveRoot", fallback }, fallback), Is.Null);
            Assert.That(SaveManager.ResolveSaveRoot(
                new[] { "-atlantisSaveRoot", isolated, "-atlantisFpsProbe", "15" }, fallback), Is.EqualTo(isolated));
            Assert.That(Directory.Exists(fallback), Is.False);
            Assert.That(Directory.Exists(isolated), Is.False);
        }

        [Test]
        public void WheelProbeRejectsInvalidSceneSlotsAndRequiresAnExplicitSaveRoot()
        {
            const string flag = SceneArgument.WheelProbeArgument;
            var coral = new[] { flag, "1" };
            var playground = new[] { flag, "4" };
            Assert.That(SceneArgument.TryParseWheelProbe(coral, 3, out int coralSlot), Is.True);
            Assert.That(coralSlot, Is.EqualTo(1));
            Assert.That(SceneArgument.TryParseWheelProbe(playground, 9, out int playgroundSlot), Is.True);
            Assert.That(playgroundSlot, Is.EqualTo(4));
            Assert.That(SceneArgument.TryParseWheelProbe(Array.Empty<string>(), 0, out int absent), Is.True);
            Assert.That(absent, Is.EqualTo(-1));
            Assert.That(SceneArgument.TryParseWheelProbe(playground, 3, out _), Is.False);
            Assert.That(SceneArgument.TryParseWheelProbe(coral, 0, out _), Is.False);
            Assert.That(SceneArgument.TryParseWheelProbe(new[] { flag, "-1" }, 9, out _), Is.False);
            Assert.That(SceneArgument.TryParseWheelProbe(new[] { flag }, 9, out _), Is.False);
            Assert.That(SceneArgument.TryParseWheelProbe(new[] { flag + "=1" }, 9, out _), Is.False);
            Assert.That(SceneArgument.TryParseWheelProbe(new[] { flag, "1", flag, "2" }, 9, out _), Is.False);

            string fallback = Path.Combine(testDirectory, "saves");
            string isolated = Path.Combine(testDirectory, "wheel");
            Assert.That(SaveManager.ResolveSaveRoot(coral, fallback), Is.Null);
            Assert.That(SaveManager.ResolveSaveRoot(new[] { flag + "=1" }, fallback), Is.Null);
            Assert.That(SaveManager.ResolveSaveRoot(new[] { flag, "1", "-atlantisSaveRoot", isolated }, fallback),
                Is.EqualTo(isolated));
        }

        [Test]
        public void OverrideAcceptsDirectRootAndWorldDirectories()
        {
            string live = Directory.CreateDirectory(Path.Combine(testDirectory, "saves")).FullName;
            string isolated = Directory.CreateDirectory(Path.Combine(testDirectory, "probe")).FullName;
            string world = Directory.CreateDirectory(Path.Combine(isolated, WorldId)).FullName;

            Assert.That(SaveManager.ResolveSaveRoot(new[] { "-atlantisSaveRoot", isolated }, live), Is.EqualTo(isolated));
            Assert.That(Directory.GetFileSystemEntries(isolated), Is.EqualTo(new[] { world }));
            Assert.That(Directory.GetFileSystemEntries(world), Is.Empty);
            Assert.That(Directory.GetFileSystemEntries(live), Is.Empty);
        }

        [TestCase("root")]
        [TestCase("parent")]
        [TestCase("world")]
        public void OverrideRejectsJunctionInSavePath(string location)
        {
            if (Path.DirectorySeparatorChar != '\\')
                Assert.Ignore("Creating a test junction requires Windows.");

            string live = Path.Combine(testDirectory, "saves");
            string liveWorld = Directory.CreateDirectory(Path.Combine(live, WorldId)).FullName;
            string junction = Path.Combine(testDirectory, "alias");
            string requested = junction + Path.DirectorySeparatorChar;
            if (location == "parent")
                requested = Path.Combine(junction, "probe");
            else if (location == "world")
            {
                requested = Directory.CreateDirectory(Path.Combine(testDirectory, "probe")).FullName;
                junction = Path.Combine(requested, WorldId);
            }

            CreateJunctionOrIgnore(junction, liveWorld);
            try
            {
                Assert.That(SaveManager.ResolveSaveRoot(new[] { "-atlantisSaveRoot", requested }, live), Is.Null);
                Assert.That(SaveManager.ResolveSaveRoot(Array.Empty<string>(), requested), Is.EqualTo(requested));
                Assert.That(Directory.GetFileSystemEntries(liveWorld), Is.Empty);
            }
            finally
            {
                Directory.Delete(junction);
            }
        }

        [Test]
        public void DefaultRootStoreLoadsAndWritesThroughJunction()
        {
            if (Path.DirectorySeparatorChar != '\\')
                Assert.Ignore("Creating a test junction requires Windows.");

            string targetWorld = Directory.CreateDirectory(Path.Combine(testDirectory, "target", WorldId)).FullName;
            string defaultRoot = Path.Combine(testDirectory, "saves");
            CreateJunctionOrIgnore(defaultRoot, Path.GetDirectoryName(targetWorld));
            try
            {
                var original = new SaveData { schemaVersion = SaveData.CurrentSchema, worldId = WorldId, saveSequence = 4 };
                string main = Path.Combine(targetWorld, SaveFileStore.MainFile);
                string payload = UnityEngine.JsonUtility.ToJson(original);
                File.WriteAllText(main, payload);

                string resolvedRoot = SaveManager.ResolveSaveRoot(Array.Empty<string>(), defaultRoot);
                var store = new SaveFileStore(Path.Combine(resolvedRoot, WorldId),
                    data => UnityEngine.JsonUtility.ToJson(data), SaveData.ParseJson, data => data.worldId == WorldId);
                Assert.That(SaveFileStore.IsDirectDirectoryPath(Path.Combine(resolvedRoot, WorldId)), Is.False);
                Assert.That(store.Load(out SaveData loaded), Is.EqualTo(SaveLoadResult.LoadedMain));
                Assert.That(loaded.saveSequence, Is.EqualTo(4));
                store.Write(loaded);

                Assert.That(SaveData.ParseJson(File.ReadAllText(main)).saveSequence, Is.EqualTo(5));
                Assert.That(File.ReadAllText(Path.Combine(targetWorld, SaveFileStore.BackupFile)), Is.EqualTo(payload));
                Assert.That(Directory.GetFiles(targetWorld, SaveFileStore.TemporaryFile + "*"), Is.Empty);
            }
            finally
            {
                Directory.Delete(defaultRoot);
            }
        }

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        [Test]
        public void OverrideRejectsLiveRootJunctionTargetAndItsChild()
        {
            string target = Directory.CreateDirectory(Path.Combine(testDirectory, "target")).FullName;
            string live = Path.Combine(testDirectory, "saves");
            CreateJunctionOrIgnore(live, target);
            try
            {
                Assert.That(SaveManager.ResolveSaveRoot(new[] { "-atlantisSaveRoot", target }, live), Is.Null);
                string child = Path.Combine(target, "new-probe");
                Assert.That(SaveManager.ResolveSaveRoot(new[] { "-atlantisSaveRoot", child }, live), Is.Null);
                Assert.That(Directory.Exists(child), Is.False);
            }
            finally
            {
                Directory.Delete(live);
            }
        }

        [Test]
        public void OverrideRejectsParentOfLiveWorldJunctionTarget()
        {
            string requested = Path.Combine(testDirectory, "probe");
            string target = Directory.CreateDirectory(Path.Combine(requested, "target")).FullName;
            string live = Directory.CreateDirectory(Path.Combine(testDirectory, "saves")).FullName;
            string liveWorld = Path.Combine(live, WorldId);
            CreateJunctionOrIgnore(liveWorld, target);
            try
            {
                Assert.That(SaveManager.ResolveSaveRoot(new[] { "-atlantisSaveRoot", requested }, live), Is.Null);
            }
            finally
            {
                Directory.Delete(liveWorld);
            }
        }
#endif

#if UNITY_EDITOR
        [Test]
        public void OverrideRejectsEditorTestSaveRootEqualToLiveRoot()
        {
            string live = Directory.CreateDirectory(Path.Combine(testDirectory, "saves")).FullName;
            string requested = Path.Combine(testDirectory, "probe");
            string previousTestRoot = SaveManager.TestSaveRoot;
            try
            {
                SaveManager.TestSaveRoot = live;
                MethodInfo resolve = typeof(SaveManager).GetMethod("ResolveSaveRoot", BindingFlags.NonPublic | BindingFlags.Static);
                var args = new[] { "-atlantisSaveRoot", requested };
                Assert.That(resolve.Invoke(null, new object[] { args, live, WorldId, SaveManager.TestSaveRoot }), Is.Null);
                // Without the argument the Editor test root must pass the same isolation check.
                Assert.That(resolve.Invoke(null, new object[] { Array.Empty<string>(), live, WorldId, SaveManager.TestSaveRoot }), Is.Null);
                string isolated = Path.Combine(testDirectory, "editor-isolated");
                Assert.That(resolve.Invoke(null, new object[] { Array.Empty<string>(), live, WorldId, isolated }), Is.EqualTo(isolated));
            }
            finally
            {
                SaveManager.TestSaveRoot = previousTestRoot;
            }
        }
#endif

        private static void CreateJunctionOrIgnore(string junction, string target)
        {
            var startInfo = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"),
                "/d /v:off /c mklink /J \"%ATLANTIS_TEST_JUNCTION%\" \"%ATLANTIS_TEST_TARGET%\"")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            startInfo.EnvironmentVariables["ATLANTIS_TEST_JUNCTION"] = junction;
            startInfo.EnvironmentVariables["ATLANTIS_TEST_TARGET"] = target;

            try
            {
                using var process = Process.Start(startInfo);
                string output = process.StandardOutput.ReadToEnd();
                string error = process.StandardError.ReadToEnd();
                process.WaitForExit();
                if (process.ExitCode != 0)
                    Assert.Ignore($"mklink /J exited with code {process.ExitCode}. {(error + output).Trim()}");
            }
            catch (Win32Exception error)
            {
                Assert.Ignore($"Could not start mklink /J. {error.Message}");
            }
        }

        [Test]
        public void OverrideRejectsAlternateSpellingsOfLiveDirectory()
        {
            string live = Directory.CreateDirectory(Path.Combine(testDirectory, "saves")).FullName;
            foreach (string path in new[]
            {
                live + Path.DirectorySeparatorChar,
                Path.Combine(testDirectory, ".", "saves"),
                Path.Combine(testDirectory, "SAVES")
            })
                Assert.That(SaveManager.ResolveSaveRoot(new[] { "-atlantisSaveRoot", path }, live), Is.Null, path);

            Assert.That(Directory.GetFileSystemEntries(live), Is.Empty);
        }

        [Test]
        public void RepeatedSaveRootDisablesSaving()
        {
            string root = Path.GetTempPath();
            Assert.That(SaveManager.ResolveSaveRoot(
                new[] { "-atlantisSaveRoot", root, "-atlantisSaveRoot", root }, root), Is.Null);
        }

        [Test]
        public void MalformedExplicitOverrideNeverUsesDefault()
        {
            string root = Path.GetTempPath();
            Assert.That(SaveManager.ResolveSaveRoot(new[] { "-atlantisSaveRoot=" + root }, root), Is.Null);
            Assert.That(SaveManager.ResolveSaveRoot(new[] { "-atlantisSaveRoot", root + "\0invalid" }, root), Is.Null);
        }

        [Test]
        public void OverrideRejectsLiveSaveTreeAndFilesystemRoot()
        {
            string parent = testDirectory;
            string fallback = Path.Combine(parent, "saves");
            foreach (string path in new[]
            {
                Path.Combine(parent, "other", "..", "saves") + Path.DirectorySeparatorChar,
                Path.Combine(fallback, WorldId),
                parent,
                Path.GetPathRoot(fallback)
            })
                Assert.That(SaveManager.ResolveSaveRoot(new[] { "-atlantisSaveRoot", path }, fallback), Is.Null, path);

            string sibling = Path.Combine(parent, "saves-smoke");
            Assert.That(SaveManager.ResolveSaveRoot(new[] { "-atlantisSaveRoot", sibling }, fallback),
                Is.EqualTo(sibling));
        }
    }
}
