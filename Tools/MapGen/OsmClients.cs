using System;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace AirSketch.Tools.MapGen
{
    public readonly struct PlaceMatch
    {
        public string DisplayName { get; }
        public GeoCoordinate Centre { get; }
        public double DistanceFromTableMeters { get; }
        public bool UsedTableCentre { get; }

        public PlaceMatch(
            string displayName,
            GeoCoordinate centre,
            double distanceFromTableMeters,
            bool usedTableCentre)
        {
            DisplayName = displayName;
            Centre = centre;
            DistanceFromTableMeters = distanceFromTableMeters;
            UsedTableCentre = usedTableCentre;
        }
    }

    public sealed class NominatimClient
    {
        private readonly HttpClient _http;

        public NominatimClient(HttpClient http)
        {
            _http = http ?? throw new ArgumentNullException(nameof(http));
        }

        public async Task<PlaceMatch> LookupAsync(MapArea area)
        {
            string query = Uri.EscapeDataString(area.Name + ", Bengaluru, India");
            string url = "https://nominatim.openstreetmap.org/search?format=jsonv2&limit=1&q=" + query;
            using (HttpResponseMessage response = await _http.GetAsync(url).ConfigureAwait(false))
            {
                response.EnsureSuccessStatusCode();
                string json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                using (JsonDocument document = JsonDocument.Parse(json))
                {
                    JsonElement results = document.RootElement;
                    if (results.ValueKind != JsonValueKind.Array || results.GetArrayLength() == 0)
                        throw new InvalidOperationException("Nominatim found no result for " + area.Name + ".");

                    JsonElement first = results[0];
                    var found = new GeoCoordinate(
                        double.Parse(first.GetProperty("lat").GetString(), CultureInfo.InvariantCulture),
                        double.Parse(first.GetProperty("lon").GetString(), CultureInfo.InvariantCulture));
                    string displayName = first.GetProperty("display_name").GetString();
                    double distance = DistanceMeters(area.TableCentre, found);
                    bool useTable = distance > 800d;
                    return new PlaceMatch(
                        displayName,
                        useTable ? area.TableCentre : found,
                        distance,
                        useTable);
                }
            }
        }

        private static double DistanceMeters(GeoCoordinate first, GeoCoordinate second)
        {
            double firstLat = first.Latitude * Math.PI / 180d;
            double secondLat = second.Latitude * Math.PI / 180d;
            double deltaLat = secondLat - firstLat;
            double deltaLon = (second.Longitude - first.Longitude) * Math.PI / 180d;
            double sinLat = Math.Sin(deltaLat * 0.5d);
            double sinLon = Math.Sin(deltaLon * 0.5d);
            double haversine = sinLat * sinLat
                + Math.Cos(firstLat) * Math.Cos(secondLat) * sinLon * sinLon;
            return 2d * MapProjection.EarthRadiusMeters
                * Math.Asin(Math.Min(1d, Math.Sqrt(haversine)));
        }
    }

    public sealed class OverpassClient
    {
        private readonly HttpClient _http;

        public OverpassClient(HttpClient http)
        {
            _http = http ?? throw new ArgumentNullException(nameof(http));
        }

        public async Task<string> FetchAsync(MapArea area, GeoCoordinate centre)
        {
            string query = BuildQuery(area, centre);
            const int MaxRetries = 3;
            for (int attempt = 0; ; attempt++)
            {
                using (var content = new FormUrlEncodedContent(new[]
                {
                    new System.Collections.Generic.KeyValuePair<string, string>("data", query),
                }))
                using (HttpResponseMessage response = await _http.PostAsync(
                    "https://overpass-api.de/api/interpreter", content).ConfigureAwait(false))
                {
                    if (response.IsSuccessStatusCode)
                        return await response.Content.ReadAsStringAsync().ConfigureAwait(false);

                    bool retryable = response.StatusCode == HttpStatusCode.TooManyRequests
                        || response.StatusCode == HttpStatusCode.BadGateway
                        || response.StatusCode == HttpStatusCode.GatewayTimeout;
                    if (!retryable || attempt >= MaxRetries)
                    {
                        string body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                        throw new HttpRequestException(
                            "Overpass request failed with " + (int)response.StatusCode
                            + " " + response.ReasonPhrase + ": " + body);
                    }
                }

                await Task.Delay(TimeSpan.FromSeconds(Math.Pow(2d, attempt))).ConfigureAwait(false);
            }
        }

        public static string BuildQuery(MapArea area, GeoCoordinate centre)
        {
            double latitudeDelta = area.HeightMeters / (2d * MapProjection.EarthRadiusMeters) * 180d / Math.PI;
            double longitudeDelta = area.WidthMeters
                / (2d * MapProjection.EarthRadiusMeters * Math.Cos(centre.Latitude * Math.PI / 180d))
                * 180d / Math.PI;
            string south = Format(centre.Latitude - latitudeDelta);
            string west = Format(centre.Longitude - longitudeDelta);
            string north = Format(centre.Latitude + latitudeDelta);
            string east = Format(centre.Longitude + longitudeDelta);
            string bbox = "(" + south + "," + west + "," + north + "," + east + ")";

            var query = new StringBuilder();
            query.AppendLine("[out:json][timeout:60];");
            query.AppendLine("(");
            query.AppendLine("  way[\"building\"]" + bbox + ";");
            query.AppendLine("  relation[\"building\"]" + bbox + ";");
            query.AppendLine("  way[\"highway\"]" + bbox + ";");
            query.AppendLine("  way[\"leisure\"=\"park\"]" + bbox + ";");
            query.AppendLine("  relation[\"leisure\"=\"park\"]" + bbox + ";");
            query.AppendLine("  way[\"landuse\"=\"grass\"]" + bbox + ";");
            query.AppendLine("  relation[\"landuse\"=\"grass\"]" + bbox + ";");
            query.AppendLine("  way[\"natural\"=\"water\"]" + bbox + ";");
            query.AppendLine("  relation[\"natural\"=\"water\"]" + bbox + ";");
            query.AppendLine("  way[\"waterway\"]" + bbox + ";");
            query.AppendLine("  relation[\"waterway\"]" + bbox + ";");
            query.AppendLine(");");
            query.AppendLine("out body geom;");
            return query.ToString();
        }

        private static string Format(double value)
        {
            return value.ToString("0.########", CultureInfo.InvariantCulture);
        }
    }
}
