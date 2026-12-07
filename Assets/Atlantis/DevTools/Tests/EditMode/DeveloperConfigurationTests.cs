using System;
using System.IO;
using System.Linq;
using Atlantis.Persistence;
using NUnit.Framework;
using UnityEngine;

namespace Atlantis.DevTools.Tests
{
    public sealed class DeveloperConfigurationTests
    {
        [Serializable]
        private sealed class AssemblyDefinition
        {
            public string[] defineConstraints = null;
        }

        [Test]
        public void DeveloperAssemblyRequiresEditorOrDeveloperBuild()
        {
            string path = Path.Combine(Application.dataPath, "Atlantis/DevTools/Runtime/Atlantis.DevTools.asmdef");
            var definition = JsonUtility.FromJson<AssemblyDefinition>(File.ReadAllText(path));
            Assert.That(definition.defineConstraints, Is.EqualTo(new[] { "UNITY_EDITOR || ATLANTIS_DEV" }));
        }

        [Test]
        public void RegistryDefinesAllFiveCategories()
        {
            Assert.That(DevSession.Tabs.Select(entry => entry.Tab),
                Is.EqualTo(new[] { DevTab.Economy, DevTab.Creatures, DevTab.Player, DevTab.World, DevTab.Save }));
        }

        [Test]
        public void LaunchParsesTabCaptureAndRepeatedCommandsInOrder()
        {
            string[] args = { "-atlantisDevCommand", "money.add.100000", "-atlantisDevPanel", "creatures",
                "-atlantisDevCommand", "creatures.crab.level.3", "-atlantisCapture", "devpanel_creatures", "shot", "2", "1",
                "-atlantisCaptureFixed", "-atlantisDevCommand", "world.teleport.largeDig" };
            Assert.That(DevLaunchOptions.Requested(args), Is.True);
            Assert.That(DevLaunchOptions.TryParse(args, out var options, out string error), Is.True, error);
            Assert.That(options.Tab, Is.EqualTo(DevTab.Creatures));
            Assert.That(options.Capture, Is.True);
            Assert.That(options.Commands, Is.EqualTo(new[] { "money.add.100000", "creatures.crab.level.3", "world.teleport.largeDig" }));
            int capture = Array.IndexOf(options.Args, "-atlantisCapture");
            Assert.That(options.Args.Skip(capture + 1).Take(4),
                Is.EqualTo(new[] { "devpanel_creatures", "2", "1", "-atlantisCaptureFixed" }));
        }

        [TestCase("-atlantisDevPanel", "missing")]
        [TestCase("-atlantisDevPanel", "0")]
        [TestCase("-atlantisDevCommand", "-atlantisCapture")]
        [TestCase("-atlantisDevPanel=save", "save")]
        public void MalformedDeveloperArgumentsAreRejected(string flag, string value)
        {
            string[] args = { flag, value };
            Assert.That(DevLaunchOptions.Requested(args), Is.True);
            Assert.That(DevLaunchOptions.TryParse(args, out _, out string error), Is.False);
            Assert.That(error, Is.Not.Empty);
        }

        [Test]
        public void DefaultAndExplicitLivePathsDoNotEnableDeveloperMode()
        {
            string parent = Path.Combine(Path.GetTempPath(), "AtlantisDevGuard-" + Guid.NewGuid().ToString("N"));
            string live = Path.Combine(parent, "Live");
            Assert.That(SaveManager.IsolatedRootRequested(Array.Empty<string>(), live), Is.False);
            Assert.That(SaveManager.IsolatedRootRequested(new[] { "-atlantisSaveRoot", live }, live), Is.False);
            Assert.That(SaveManager.IsolatedRootRequested(new[] { "-atlantisSaveRoot", Path.Combine(live, "Nested") }, live), Is.False);
            Assert.That(SaveManager.IsolatedRootRequested(new[] { "-atlantisSaveRoot", Path.Combine(parent, "Separate") }, live), Is.True);
        }
    }
}
