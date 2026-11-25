using System.IO;
using Atlantis.Persistence;
using NUnit.Framework;

namespace Atlantis.Tests.EditMode
{
    public sealed class SaveRootArgumentTests
    {
        [Test]
        public void SaveRootUsesDefaultOrNormalizesAbsoluteOverride()
        {
            string fallback = Path.Combine(Path.GetTempPath(), "Atlantis-default");
            string requested = Path.Combine(Path.GetTempPath(), "Atlantis smoke", "..", "Atlantis QA");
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
            string fallback = Path.Combine(Path.GetTempPath(), "Atlantis-default");
            string isolated = Path.Combine(Path.GetTempPath(), "Atlantis-probe");
            Assert.That(SaveManager.ResolveSaveRoot(new[] { "-atlantisFpsProbe", "15" }, fallback), Is.Null);
            Assert.That(SaveManager.ResolveSaveRoot(new[] { "-atlantisFpsProbe" }, fallback), Is.Null);
            Assert.That(SaveManager.ResolveSaveRoot(
                new[] { "-atlantisFpsProbe", "15", "-atlantisSaveRoot", fallback }, fallback), Is.Null);
            Assert.That(SaveManager.ResolveSaveRoot(
                new[] { "-atlantisSaveRoot", isolated, "-atlantisFpsProbe", "15" }, fallback), Is.EqualTo(isolated));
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
            string parent = Path.Combine(Path.GetTempPath(), "Atlantis-persistent");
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
