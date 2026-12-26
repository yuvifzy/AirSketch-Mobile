using System.IO;
using System.Xml;
using AirSketch.App;
using NUnit.Framework;

namespace AirSketch.Tests.EditMode
{
    [TestFixture]
    public class AndroidPermissionsLibraryGeneratorTests
    {
        private string _tempDirectory;

        [SetUp]
        public void SetUp()
        {
            _tempDirectory = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_tempDirectory))
                Directory.Delete(_tempDirectory, recursive: true);
        }

        [Test]
        public void Generate_WritesVibratePermissionLibraryWithoutReplacingMainManifest()
        {
            string androidPluginsDirectory = Path.Combine(
                _tempDirectory, "Assets", "Plugins", "Android");

            string libraryDirectory = AndroidPermissionsLibraryGenerator.Generate(
                androidPluginsDirectory);

            string manifestPath = Path.Combine(
                libraryDirectory, "src", "main", "AndroidManifest.xml");
            string propertiesPath = Path.Combine(libraryDirectory, "project.properties");
            string buildGradlePath = Path.Combine(libraryDirectory, "build.gradle");
            string mainManifestPath = Path.Combine(androidPluginsDirectory, "AndroidManifest.xml");

            Assert.That(File.Exists(manifestPath), Is.True);
            var manifest = new XmlDocument { XmlResolver = null };
            manifest.Load(manifestPath);
            Assert.That(manifest.DocumentElement.LocalName, Is.EqualTo("manifest"));
            Assert.That(
                manifest.DocumentElement.GetAttribute("package"),
                Is.EqualTo(AndroidPermissionsLibraryGenerator.PackageName));

            int permissionElements = 0;
            foreach (XmlNode child in manifest.DocumentElement.ChildNodes)
            {
                if (!(child is XmlElement element))
                    continue;

                permissionElements++;
                Assert.That(element.LocalName, Is.EqualTo("uses-permission"));
                Assert.That(
                    element.GetAttribute(
                        "name", "http://schemas.android.com/apk/res/android"),
                    Is.EqualTo("android.permission.VIBRATE"));
            }

            Assert.That(permissionElements, Is.EqualTo(1));
            Assert.That(File.ReadAllText(propertiesPath),
                Is.EqualTo("android.library=true\n"));
            Assert.That(File.Exists(buildGradlePath), Is.True);
            string buildGradleContents = File.ReadAllText(buildGradlePath);
            Assert.That(buildGradleContents,
                Does.Contain("namespace \"com.airsketch.permissions\""));
            Assert.That(buildGradleContents,
                Does.Contain($"compileSdk {AndroidPermissionsLibraryGenerator.CompileSdk}"));
            Assert.That(File.Exists(mainManifestPath), Is.False);

            string projectAndroidPluginsDirectory = Path.Combine(
                FindProjectRoot(), "Assets", "Plugins", "Android");
            Assert.That(
                File.Exists(Path.Combine(projectAndroidPluginsDirectory, "AndroidManifest.xml")),
                Is.False);
        }

        private static string FindProjectRoot()
        {
            DirectoryInfo directory = new DirectoryInfo(Directory.GetCurrentDirectory());
            while (directory != null)
            {
                if (File.Exists(Path.Combine(directory.FullName, "PRD_v2.md")) &&
                    Directory.Exists(Path.Combine(directory.FullName, "Assets")))
                    return directory.FullName;

                directory = directory.Parent;
            }

            throw new DirectoryNotFoundException("Could not locate the AirSketch project root.");
        }
    }
}
