using System;
using System.IO;
using System.Text;

namespace AirSketch.App
{
    public static class AndroidPermissionsLibraryGenerator
    {
        public const string LibraryDirectoryName = "AirSketchPermissions.androidlib";
        public const string PackageName = "com.airsketch.permissions";
        public const int CompileSdk = 36;

        private const string ManifestRelativePath = "src/main/AndroidManifest.xml";
        private const string ManifestContents =
            "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" +
            "<manifest xmlns:android=\"http://schemas.android.com/apk/res/android\"\n" +
            "          package=\"" + PackageName + "\">\n" +
            "    <uses-permission android:name=\"android.permission.VIBRATE\" />\n" +
            "</manifest>\n";
        private const string ProjectPropertiesContents = "android.library=true\n";
        private static readonly string BuildGradleContents =
            "apply plugin: 'com.android.library'\n" +
            "android {\n" +
            "    namespace \"" + PackageName + "\"\n" +
            "    compileSdk " + CompileSdk + "\n" +
            "}\n";

        public static string Generate(string androidPluginsDirectory)
        {
            if (string.IsNullOrEmpty(androidPluginsDirectory))
                throw new ArgumentException("Android plugins directory cannot be null or empty.",
                    nameof(androidPluginsDirectory));

            string libraryDirectory = Path.Combine(androidPluginsDirectory, LibraryDirectoryName);
            string manifestPath = Path.Combine(libraryDirectory, ManifestRelativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(manifestPath));
            File.WriteAllText(
                manifestPath,
                ManifestContents,
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.WriteAllText(
                Path.Combine(libraryDirectory, "project.properties"),
                ProjectPropertiesContents,
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.WriteAllText(
                Path.Combine(libraryDirectory, "build.gradle"),
                BuildGradleContents,
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            return libraryDirectory;
        }
    }
}
