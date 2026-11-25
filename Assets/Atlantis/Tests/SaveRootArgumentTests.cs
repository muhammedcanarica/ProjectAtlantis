using System;
using System.IO;
using Atlantis.Persistence;
using NUnit.Framework;

namespace Atlantis.Tests.EditMode
{
    public sealed class SaveRootArgumentTests
    {
        private string testDirectory;

        [SetUp]
        public void SetUp() =>
            testDirectory = Path.Combine(Path.GetTempPath(), "Atlantis-save-root-" + Guid.NewGuid().ToString("N"));

        [TearDown]
        public void TearDown()
        {
            if (!Directory.Exists(testDirectory))
                return;

            foreach (string directory in Directory.GetDirectories(testDirectory))
                Directory.Delete(directory);
            Directory.Delete(testDirectory);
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
        public void FpsProbeRequiresAnExplicitIsolatedSaveRoot()
        {
            string fallback = Path.Combine(testDirectory, "saves");
            string isolated = Path.Combine(testDirectory, "probe");
            Assert.That(SaveManager.ResolveSaveRoot(new[] { "-atlantisFpsProbe", "15" }, fallback), Is.Null);
            Assert.That(SaveManager.ResolveSaveRoot(new[] { "-atlantisFpsProbe" }, fallback), Is.Null);
            Assert.That(SaveManager.ResolveSaveRoot(
                new[] { "-atlantisFpsProbe", "15", "-atlantisSaveRoot", fallback }, fallback), Is.Null);
            Assert.That(SaveManager.ResolveSaveRoot(
                new[] { "-atlantisSaveRoot", isolated, "-atlantisFpsProbe", "15" }, fallback), Is.EqualTo(isolated));
            Assert.That(Directory.Exists(fallback), Is.False);
            Assert.That(Directory.GetFileSystemEntries(isolated), Is.Empty);
        }

        [Test]
        public void OverrideAcceptsDistinctDirectoriesAndRemovesMarkers()
        {
            string live = Directory.CreateDirectory(Path.Combine(testDirectory, "saves")).FullName;
            string isolated = Directory.CreateDirectory(Path.Combine(testDirectory, "probe")).FullName;

            Assert.That(SaveManager.ResolveSaveRoot(new[] { "-atlantisSaveRoot", isolated }, live), Is.EqualTo(isolated));
            Assert.That(Directory.GetFileSystemEntries(isolated), Is.Empty);
            Assert.That(Directory.GetFileSystemEntries(live), Is.Empty);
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
                Path.Combine(fallback, "world.prototype_coral_gardens"),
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
