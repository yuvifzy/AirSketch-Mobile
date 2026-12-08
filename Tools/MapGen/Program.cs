using System;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;

namespace AirSketch.Tools.MapGen
{
    internal static class Program
    {
        private const string Attribution = "Contains data (c) OpenStreetMap contributors, ODbL";
        private const int RecommendedMaximumBytes = 400 * 1024;

        public static async Task<int> Main(string[] args)
        {
            try
            {
                ParseArguments(args, out string areaSlug, out bool refresh);
                MapArea area = AreaCatalog.Get(areaSlug);
                string repoRoot = FindRepositoryRoot();

                using (var http = new HttpClient())
                {
                    http.Timeout = TimeSpan.FromSeconds(120);
                    http.DefaultRequestHeaders.UserAgent.ParseAdd(
                        "AirSketchMapGen/1.0 (+https://github.com/yuvifzy/AirSketch-Mobile)");
                    var nominatim = new NominatimClient(http);
                    var place = await nominatim.LookupAsync(area).ConfigureAwait(false);
                    Console.WriteLine("Nominatim: " + place.DisplayName);
                    Console.WriteLine(
                        "Centre offset from area table: "
                        + place.DistanceFromTableMeters.ToString("F0", CultureInfo.InvariantCulture)
                        + " m; using "
                        + (place.UsedTableCentre ? "table centre" : "Nominatim centre")
                        + " (" + place.Centre.Latitude.ToString("F7", CultureInfo.InvariantCulture)
                        + ", " + place.Centre.Longitude.ToString("F7", CultureInfo.InvariantCulture) + ").");

                    string cacheDirectory = Path.Combine(repoRoot, "Tools", "MapGen", "cache");
                    Directory.CreateDirectory(cacheDirectory);
                    string cachePath = Path.Combine(cacheDirectory, area.Slug + ".json");
                    string overpassJson;
                    if (!refresh && File.Exists(cachePath))
                    {
                        overpassJson = File.ReadAllText(cachePath, Encoding.UTF8);
                        Console.WriteLine("Using cached Overpass response: " + cachePath);
                    }
                    else
                    {
                        var overpass = new OverpassClient(http);
                        overpassJson = await overpass.FetchAsync(area, place.Centre).ConfigureAwait(false);
                        File.WriteAllText(cachePath, overpassJson, new UTF8Encoding(false));
                        Console.WriteLine("Cached Overpass response: " + cachePath);
                    }

                    RealMapDocument map = OsmMapConverter.Convert(overpassJson, area, place.Centre);
                    string levelsDirectory = Path.Combine(repoRoot, "Assets", "_Game", "Levels", "Real");
                    string previewDirectory = Path.Combine(repoRoot, "Tools", "MapGen", "preview");
                    Directory.CreateDirectory(levelsDirectory);
                    Directory.CreateDirectory(previewDirectory);

                    byte[] output = MapOutput.Serialize(map);
                    string outputPath = Path.Combine(levelsDirectory, area.Slug + ".json");
                    File.WriteAllBytes(outputPath, output);
                    SvgPreviewWriter.Write(
                        Path.Combine(previewDirectory, area.Slug + ".svg"),
                        map);
                    File.WriteAllText(
                        Path.Combine(levelsDirectory, "OSM_ATTRIBUTION.txt"),
                        Attribution + Environment.NewLine,
                        new UTF8Encoding(false));

                    int osmHeightCount = 0;
                    for (int i = 0; i < map.Buildings.Count; i++)
                    {
                        if (map.Buildings[i].HeightSource == "osm")
                            osmHeightCount++;
                    }

                    double osmHeightPercent = map.Buildings.Count == 0
                        ? 0d
                        : osmHeightCount * 100d / map.Buildings.Count;
                    Console.WriteLine(
                        area.Slug + ": " + map.Buildings.Count + " buildings, "
                        + map.Roads.Count + " roads, "
                        + osmHeightPercent.ToString("F1", CultureInfo.InvariantCulture)
                        + "% of buildings with OSM height, "
                        + output.Length.ToString(CultureInfo.InvariantCulture) + " bytes.");
                    if (output.Length > RecommendedMaximumBytes)
                    {
                        Console.Error.WriteLine(
                            "Warning: output exceeds the approximately 400 KB target; "
                            + "consider reducing source density or increasing simplification.");
                    }
                }

                return 0;
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine("MapGen failed: " + exception.Message);
                return 1;
            }
        }

        private static void ParseArguments(string[] args, out string area, out bool refresh)
        {
            area = null;
            refresh = false;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--area" && i + 1 < args.Length)
                {
                    if (area != null)
                        throw new ArgumentException("--area may only be specified once.");
                    area = args[++i];
                }
                else if (args[i] == "--refresh")
                {
                    refresh = true;
                }
                else
                {
                    throw new ArgumentException(
                        "Usage: dotnet run --project Tools/MapGen -- --area <slug> [--refresh]");
                }
            }

            if (string.IsNullOrWhiteSpace(area))
                throw new ArgumentException(
                    "Usage: dotnet run --project Tools/MapGen -- --area <slug> [--refresh]");
        }

        private static string FindRepositoryRoot()
        {
            var directory = new DirectoryInfo(Directory.GetCurrentDirectory());
            while (directory != null)
            {
                if (Directory.Exists(Path.Combine(directory.FullName, "Assets"))
                    && Directory.Exists(Path.Combine(directory.FullName, "Tools")))
                    return directory.FullName;
                directory = directory.Parent;
            }

            throw new DirectoryNotFoundException(
                "Could not locate the repository root from " + Directory.GetCurrentDirectory());
        }
    }
}
