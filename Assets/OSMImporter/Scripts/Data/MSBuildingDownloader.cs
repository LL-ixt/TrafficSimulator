using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;

namespace OSMImporter.Data
{
    /// <summary>
    /// Tải Microsoft Global Building Footprints cho 1 bounding box.
    /// Data: GeoJSON line-delimited, compressed .csv.gz
    /// Source: https://github.com/microsoft/GlobalMLBuildingFootprints
    /// </summary>
    public static class MSBuildingDownloader
    {
        private const string DATASET_LINKS_URL = 
            "https://minedbuildings.z5.web.core.windows.net/global-buildings/dataset-links.csv";

        private static List<DatasetLink> _cachedLinks;

        public class DatasetLink
        {
            public string Region;
            public string QuadKey;
            public string Url;
            public long Size;
        }

        public static string LatLonToQuadKey(double lat, double lon, int zoom)
        {
            int x = (int)((lon + 180.0) / 360.0 * (1 << zoom));
            double latRad = lat * Math.PI / 180.0;
            int y = (int)((1.0 - Math.Log(Math.Tan(latRad) + 1.0 / Math.Cos(latRad)) / Math.PI) / 2.0 * (1 << zoom));

            x = Math.Max(0, Math.Min(x, (1 << zoom) - 1));
            y = Math.Max(0, Math.Min(y, (1 << zoom) - 1));

            var sb = new StringBuilder();
            for (int i = zoom; i > 0; i--)
            {
                char digit = '0';
                int mask = 1 << (i - 1);
                if ((x & mask) != 0) digit++;
                if ((y & mask) != 0) { digit++; digit++; }
                sb.Append(digit);
            }
            return sb.ToString();
        }

        public static HashSet<string> GetQuadKeysForBBox(double minLat, double minLon, double maxLat, double maxLon, int zoom = 9)
        {
            var keys = new HashSet<string>();
            double latStep = (maxLat - minLat) / 10.0;
            double lonStep = (maxLon - minLon) / 10.0;
            if (latStep < 0.001) latStep = 0.001;
            if (lonStep < 0.001) lonStep = 0.001;

            for (double lat = minLat; lat <= maxLat; lat += latStep)
                for (double lon = minLon; lon <= maxLon; lon += lonStep)
                    keys.Add(LatLonToQuadKey(lat, lon, zoom));

            keys.Add(LatLonToQuadKey(minLat, minLon, zoom));
            keys.Add(LatLonToQuadKey(minLat, maxLon, zoom));
            keys.Add(LatLonToQuadKey(maxLat, minLon, zoom));
            keys.Add(LatLonToQuadKey(maxLat, maxLon, zoom));

            return keys;
        }

        public static async Task<List<DatasetLink>> FindLinksForBBox(
            double minLat, double minLon, double maxLat, double maxLon,
            Action<string> onProgress)
        {
            if (_cachedLinks == null)
            {
                onProgress?.Invoke("Downloading Microsoft Building Footprints index...");
                _cachedLinks = await DownloadDatasetLinks(onProgress);
            }

            var results = new List<DatasetLink>();
            
            foreach (var link in _cachedLinks)
            {
                if (string.IsNullOrEmpty(link.QuadKey)) continue;
                
                if (!string.IsNullOrEmpty(link.Region) && 
                    !link.Region.Equals("Vietnam", StringComparison.OrdinalIgnoreCase) &&
                    !link.Region.Equals("VNM", StringComparison.OrdinalIgnoreCase))
                    continue;

                for (int zoom = 6; zoom <= 12; zoom++)
                {
                    var bboxKeys = GetQuadKeysForBBox(minLat, minLon, maxLat, maxLon, zoom);
                    foreach (var bk in bboxKeys)
                    {
                        if (link.QuadKey.StartsWith(bk) || bk.StartsWith(link.QuadKey))
                        {
                            if (!results.Contains(link))
                                results.Add(link);
                        }
                    }
                }
            }

            onProgress?.Invoke($"Found {results.Count} Microsoft Building tile(s) covering area");
            return results;
        }

        public static async Task<List<BuildingFootprint>> DownloadBuildingsForBBox(
            double minLat, double minLon, double maxLat, double maxLon,
            Action<string> onProgress, Action<string> onError)
        {
            var allBuildings = new List<BuildingFootprint>();

            try
            {
                var links = await FindLinksForBBox(minLat, minLon, maxLat, maxLon, onProgress);
                
                if (links.Count == 0)
                {
                    onProgress?.Invoke("No indexed tiles found, trying direct quadkey lookup...");
                    links = GenerateDirectLinks(minLat, minLon, maxLat, maxLon);
                }

                int tileIdx = 0;
                foreach (var link in links)
                {
                    tileIdx++;
                    onProgress?.Invoke($"Downloading MS Buildings tile {tileIdx}/{links.Count}...");

                    try
                    {
                        string geojsonData = await DownloadAndDecompress(link.Url, onProgress);
                        if (string.IsNullOrEmpty(geojsonData)) continue;

                        var buildings = ParseGeoJsonLines(geojsonData, minLat, minLon, maxLat, maxLon);
                        allBuildings.AddRange(buildings);
                        onProgress?.Invoke($"Tile {tileIdx}: {buildings.Count} buildings in area (total: {allBuildings.Count})");
                    }
                    catch (Exception ex)
                    {
                        onProgress?.Invoke($"Tile {tileIdx} failed: {ex.Message}");
                    }
                }
            }
            catch (Exception ex)
            {
                onError?.Invoke($"Microsoft Buildings download failed: {ex.Message}");
            }

            return allBuildings;
        }

        private static async Task<List<DatasetLink>> DownloadDatasetLinks(Action<string> onProgress)
        {
            var links = new List<DatasetLink>();
            
            try
            {
                using (var request = UnityWebRequest.Get(DATASET_LINKS_URL))
                {
                    request.timeout = 60;
                    request.SetRequestHeader("User-Agent", "UnityOSMImporter/1.0");
                    request.certificateHandler = new BypassCertHandler();

                    var op = request.SendWebRequest();
                    while (!op.isDone)
                    {
                        onProgress?.Invoke($"Downloading index... {request.downloadedBytes / 1024f:F0} KB");
                        await Task.Delay(300);
                    }

                    if (request.result != UnityWebRequest.Result.Success)
                    {
                        Debug.LogWarning($"[MSBuildings] Failed to load dataset-links.csv: {request.error}");
                        return links;
                    }

                    string csv = request.downloadHandler.text;
                    using (var reader = new StringReader(csv))
                    {
                        string header = reader.ReadLine();
                        string line;
                        int count = 0;
                        while ((line = reader.ReadLine()) != null)
                        {
                            var parts = ParseCsvLine(line);
                            if (parts.Length >= 3)
                            {
                                links.Add(new DatasetLink
                                {
                                    Region = parts[0].Trim(),
                                    QuadKey = parts.Length > 1 ? parts[1].Trim() : "",
                                    Url = parts[2].Trim(),
                                    Size = parts.Length > 3 && long.TryParse(parts[3].Trim(), out long s) ? s : 0
                                });
                            }
                            count++;
                            if (count % 5000 == 0)
                                onProgress?.Invoke($"Reading index: {count} entries...");
                        }
                        onProgress?.Invoke($"Index loaded: {links.Count} tiles worldwide");
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[MSBuildings] Failed to load dataset-links.csv: {ex.Message}");
            }

            return links;
        }

        private static string[] ParseCsvLine(string line)
        {
            var result = new List<string>();
            bool inQuote = false;
            var sb = new StringBuilder();
            
            foreach (char c in line)
            {
                if (c == '"') { inQuote = !inQuote; continue; }
                if (c == ',' && !inQuote) { result.Add(sb.ToString()); sb.Clear(); continue; }
                sb.Append(c);
            }
            result.Add(sb.ToString());
            return result.ToArray();
        }

        private static List<DatasetLink> GenerateDirectLinks(double minLat, double minLon, double maxLat, double maxLon)
        {
            var links = new List<DatasetLink>();
            var quadkeys = GetQuadKeysForBBox(minLat, minLon, maxLat, maxLon, 9);
            
            foreach (var qk in quadkeys)
            {
                links.Add(new DatasetLink
                {
                    Region = "Vietnam",
                    QuadKey = qk,
                    Url = $"https://minedbuildings.z5.web.core.windows.net/global-buildings/v3/buildings_{qk}.csv.gz"
                });
            }
            return links;
        }

        private static async Task<string> DownloadAndDecompress(string url, Action<string> onProgress)
        {
            using (var request = UnityWebRequest.Get(url))
            {
                request.timeout = 120;
                request.SetRequestHeader("User-Agent", "UnityOSMImporter/1.0");
                request.certificateHandler = new BypassCertHandler();

                var op = request.SendWebRequest();
                while (!op.isDone)
                {
                    onProgress?.Invoke($"Downloaded {request.downloadedBytes / 1024f:F0} KB...");
                    await Task.Delay(200);
                }

                if (request.result != UnityWebRequest.Result.Success)
                    throw new Exception(request.error);

                byte[] rawData = request.downloadHandler.data;
                if (rawData == null || rawData.Length == 0) return null;

                if (url.EndsWith(".gz", StringComparison.OrdinalIgnoreCase))
                {
                    using (var msIn = new MemoryStream(rawData))
                    using (var gzip = new GZipStream(msIn, CompressionMode.Decompress))
                    using (var msOut = new MemoryStream())
                    {
                        await gzip.CopyToAsync(msOut);
                        return Encoding.UTF8.GetString(msOut.ToArray());
                    }
                }
                return Encoding.UTF8.GetString(rawData);
            }
        }

        private static List<BuildingFootprint> ParseGeoJsonLines(string geojsonLines, double minLat, double minLon, double maxLat, double maxLon)
        {
            var buildings = new List<BuildingFootprint>();
            using (var reader = new StringReader(geojsonLines))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    if (string.IsNullOrWhiteSpace(line)) continue;
                    var bf = ParseSingleBuilding(line, minLat, minLon, maxLat, maxLon);
                    if (bf != null) buildings.Add(bf);
                }
            }
            return buildings;
        }

        private static BuildingFootprint ParseSingleBuilding(string json, double minLat, double minLon, double maxLat, double maxLon)
        {
            try
            {
                float height = -1f;
                int hIdx = json.IndexOf("\"height\":");
                if (hIdx != -1)
                {
                    int start = hIdx + 9;
                    int end = json.IndexOfAny(new[] { ',', '}', ' ' }, start);
                    if (end != -1 && float.TryParse(json.Substring(start, end - start),
                        System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out float h))
                    {
                        height = h;
                    }
                }

                int coordStart = json.IndexOf("\"coordinates\":[[[");
                if (coordStart == -1) return null;
                coordStart += 17;

                var coords = new List<double[]>();
                int i = coordStart;
                while (i < json.Length)
                {
                    if (json[i] == '[')
                    {
                        int closeBracket = json.IndexOf(']', i);
                        if (closeBracket == -1) break;

                        string pair = json.Substring(i + 1, closeBracket - i - 1);
                        string[] parts = pair.Split(',');
                        if (parts.Length == 2)
                        {
                            string lonStr = parts[0].Trim();
                            string latStr = parts[1].Trim();
                            if (double.TryParse(lonStr, System.Globalization.NumberStyles.Float,
                                    System.Globalization.CultureInfo.InvariantCulture, out double lon) &&
                                double.TryParse(latStr, System.Globalization.NumberStyles.Float,
                                    System.Globalization.CultureInfo.InvariantCulture, out double lat))
                            {
                                coords.Add(new[] { lat, lon });
                            }
                            i = closeBracket + 1;
                        }
                        else break;
                    }
                    else if (json[i] == ']')
                    {
                        break;
                    }
                    else i++;
                }

                if (coords.Count < 3) return null;

                bool inBBox = false;
                foreach (var c in coords)
                {
                    if (c[0] >= minLat && c[0] <= maxLat && c[1] >= minLon && c[1] <= maxLon)
                    {
                        inBBox = true;
                        break;
                    }
                }
                if (!inBBox) return null;

                return new BuildingFootprint
                {
                    Coordinates = coords,
                    Height = height
                };
            }
            catch
            {
                return null;
            }
        }

        private class BypassCertHandler : CertificateHandler
        {
            protected override bool ValidateCertificate(byte[] certificateData) => true;
        }
    }

    public class BuildingFootprint
    {
        public List<double[]> Coordinates;
        public float Height;
    }
}
