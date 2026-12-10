using System.Collections.Generic;
using BS.SDKEditor.Setup;
using NUnit.Framework;
using UnityEngine;

namespace BS.SDKEditor.Tests
{
    /// <summary>
    /// The Setup panel's SDK update check: which version an editor can install, which registry scopes cover a
    /// package, and the scopes it adds to Packages/manifest.json so an update's new dependencies can install.
    /// </summary>
    public class SdkUpdatesTests
    {
        [TestCase("com.sidequest.flexabody", true)]
        [TestCase("com.sidequest.creator-sdk", true)]
        // A scope is a namespace too: the installer's list never named the UI kit, and it installs.
        [TestCase("com.sidequest.creator-sdk.ui-kit", true)]
        [TestCase("com.sidequest.creator-sdkx", false)]
        [TestCase("com.gator-dragon-games.jigglephysics", false)]
        public void ScopeCoversItsNameAndItsNamespace(string package, bool covered)
        {
            var scopes = new[] { "com.sidequest.creator-sdk", "com.sidequest.flexabody" };
            Assert.That(SdkUpdates.IsCovered(package, scopes), Is.EqualTo(covered));
        }

        [TestCase("4.0.44", "4.0.9", 1)]
        [TestCase("4.0.44", "4.0.44", 0)]
        [TestCase("4.1.0", "4.0.99", 1)]
        [TestCase("4.0.44", "4.1", -1)]
        // A pre-release sorts by its numbers, before the release with the same numbers: a project on one is never
        // offered an older release.
        [TestCase("4.1.0-preview.1", "4.0.44", 1)]
        [TestCase("4.1.0-preview.1", "4.1.0", -1)]
        [TestCase("not a version", "4.0.1", -1)]
        public void VersionsCompareByTheirNumbers(string a, string b, int expected)
        {
            Assert.That(System.Math.Sign(SdkUpdates.CompareVersions(a, b)), Is.EqualTo(expected));
        }

        [TestCase("6000.3.21f1", "6000.3", "21f1", true)]
        [TestCase("6000.3.10f1", "6000.3", "21f1", false)]
        [TestCase("6000.3.21b2", "6000.3", "21f1", false)]
        [TestCase("6000.3.21p1", "6000.3", "21f1", true)]
        [TestCase("6000.3.22f1", "6000.3", "21f1", true)]
        [TestCase("6000.4.0f1", "6000.3", "21f1", true)]
        [TestCase("6000.2.9f1", "6000.3", null, false)]
        [TestCase("6000.3.21f1", "2022.3", null, true)]
        [TestCase("6000.3.21f1", null, null, true)]
        public void EditorCanInstallFromItsVersion(string editor, string unity, string unityRelease, bool expected)
        {
            Assert.That(SdkUpdates.EditorCanInstall(editor, unity, unityRelease), Is.EqualTo(expected));
        }

        const string Packument = @"{
            ""name"": ""com.sidequest.creator-sdk"",
            ""versions"": {
                ""4.0.17"": { ""unity"": ""6000.3"", ""unityRelease"": ""10f1"" },
                ""4.0.18"": { ""unity"": ""6000.3"", ""unityRelease"": ""21f1"" },
                ""4.0.44"": { ""unity"": ""6000.3"", ""unityRelease"": ""21f1"" },
                ""4.1.0-preview.1"": { ""unity"": ""6000.3"", ""unityRelease"": ""10f1"" }
            }
        }";

        [Test]
        public void PicksTheNewestVersionAndTheNewestThisEditorCanInstall()
        {
            Assert.That(SdkUpdates.PickVersionsFromJson(Packument, "6000.3.21f1"), Is.EqualTo(("4.0.44", "4.0.44")));
            // The case the installation guide warns about: an older 6000.3 stops at 4.0.17.
            Assert.That(SdkUpdates.PickVersionsFromJson(Packument, "6000.3.15f1"), Is.EqualTo(("4.0.44", "4.0.17")));
            Assert.That(SdkUpdates.PickVersionsFromJson(Packument, "6000.2.9f1"), Is.EqualTo(("4.0.44", (string)null)));
        }

        const string Manifest =
            "{\r\n" +
            "  \"dependencies\": {\r\n" +
            "    \"com.sidequest.creator-sdk\": \"4.0.38\",\r\n" +
            "    \"com.unity.render-pipelines.universal\": \"17.4.0\"\r\n" +
            "  },\r\n" +
            "  \"scopedRegistries\": [\r\n" +
            "    {\r\n" +
            "      \"name\": \"OpenUPM\",\r\n" +
            "      \"url\": \"https://package.openupm.com\",\r\n" +
            "      \"scopes\": [\r\n" +
            "        \"com.example\"\r\n" +
            "      ]\r\n" +
            "    },\r\n" +
            "    {\r\n" +
            "      \"name\": \"Greenfield-registry.sdq.st\",\r\n" +
            "      \"url\": \"https://greenfield-registry.sdq.st/\",\r\n" +
            "      \"scopes\": [\r\n" +
            "        \"com.sidequest.creator-sdk\",\r\n" +
            "        \"com.sidequest.ora\"\r\n" +
            "      ]\r\n" +
            "    }\r\n" +
            "  ]\r\n" +
            "}\r\n";

        [Test]
        public void AddsMissingScopesToTheRegistryTheSdkComesFrom()
        {
            var text = SdkUpdates.WithScopes(Manifest,
                new[] { "com.sidequest.flexabody", "com.gator-dragon-games.jigglephysics", "com.sidequest.ora" }, out var added);

            Assert.That(added, Is.EqualTo(new[] { "com.sidequest.flexabody", "com.gator-dragon-games.jigglephysics" }));
            // Only the SDK's registry gains them, and everything else in the file stays as it was.
            Assert.That(text, Is.EqualTo(Manifest.Replace("        \"com.sidequest.ora\"\r\n",
                "        \"com.sidequest.ora\",\r\n        \"com.sidequest.flexabody\",\r\n        \"com.gator-dragon-games.jigglephysics\"\r\n")));
        }

        [Test]
        public void KeepsTheFilesLineEndings()
        {
            var expected = Manifest.Replace("        \"com.sidequest.ora\"\r\n",
                "        \"com.sidequest.ora\",\r\n        \"com.sidequest.flexabody\"\r\n");
            Assert.That(SdkUpdates.WithScopes(Manifest, new[] { "com.sidequest.flexabody" }, out _), Is.EqualTo(expected));

            var unix = Manifest.Replace("\r\n", "\n").TrimEnd('\n');
            Assert.That(SdkUpdates.WithScopes(unix, new[] { "com.sidequest.flexabody" }, out _),
                Is.EqualTo(expected.Replace("\r\n", "\n").TrimEnd('\n')));
        }

        [Test]
        public void ChangesNothingWhenThereIsNothingToAdd()
        {
            Assert.That(SdkUpdates.WithScopes(Manifest, new[] { "com.sidequest.ora" }, out var added), Is.Null);
            Assert.That(added, Is.Empty);
            Assert.That(SdkUpdates.WithScopes(Manifest, new List<string>(), out _), Is.Null);
            // No registry entry for the SDK (an embedded copy): nothing to add the scopes to.
            var noSdkRegistry = Manifest.Replace("\"com.sidequest.creator-sdk\",\r\n        ", "");
            Assert.That(SdkUpdates.WithScopes(noSdkRegistry, new[] { "com.sidequest.flexabody" }, out _), Is.Null);
        }

        [Test]
        public void LeavesAPackageAnotherRegistryCoversWhereItIs()
        {
            // OpenUPM's "com.example" covers it: the creator chose where it comes from.
            Assert.That(SdkUpdates.WithScopes(Manifest, new[] { "com.example.tools" }, out var added), Is.Null);
            Assert.That(added, Is.Empty);
        }

        [Test]
        public void AddsToTheRegistryWithTheMostSpecificScopeForTheSdk()
        {
            // Package Manager takes the SDK from the registry whose matching scope is the most specific, so that's the
            // entry its dependencies need to be in.
            var twoRegistries = Manifest.Replace("        \"com.example\"\r\n", "        \"com.sidequest\"\r\n");
            var text = SdkUpdates.WithScopes(twoRegistries, new[] { "com.gator-dragon-games.jigglephysics" }, out var added);

            Assert.That(added, Is.EqualTo(new[] { "com.gator-dragon-games.jigglephysics" }));
            Assert.That(text, Is.EqualTo(twoRegistries.Replace("        \"com.sidequest.ora\"\r\n",
                "        \"com.sidequest.ora\",\r\n        \"com.gator-dragon-games.jigglephysics\"\r\n")));
        }

        // The result lives in SessionState as JSON, and JsonUtility reads a null string back as "": an up-to-date
        // project would otherwise be told "Version  is out".
        [Test]
        public void AStoredResultReadsBackWithNothingWhereItHadNothing()
        {
            var upToDate = SdkUpdates.Result.FromJson(JsonUtility.ToJson(new SdkUpdates.Result { current = "4.0.44" }));
            Assert.That(upToDate.current, Is.EqualTo("4.0.44"));
            Assert.That(upToDate.target, Is.Null);
            Assert.That(upToDate.error, Is.Null);
            Assert.That(upToDate.newerNeedsUnity, Is.Null);
            Assert.That(upToDate.unityNeeded, Is.Null);
            Assert.That(upToDate.scopes, Is.Empty);

            var behind = new SdkUpdates.Result { current = "4.0.38", target = "4.0.44" };
            behind.scopes.Add("com.sidequest.flexabody");
            var read = SdkUpdates.Result.FromJson(JsonUtility.ToJson(behind));
            Assert.That(read.target, Is.EqualTo("4.0.44"));
            Assert.That(read.newerNeedsUnity, Is.Null);
            Assert.That(read.scopes, Is.EqualTo(new[] { "com.sidequest.flexabody" }));
        }
    }
}
