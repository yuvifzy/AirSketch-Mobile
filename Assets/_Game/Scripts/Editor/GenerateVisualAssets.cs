using System.IO;
using UnityEditor;
using UnityEngine;

namespace AirSketch.Editor
{
    /// <summary>
    /// Procedurally generates all 2D map, pad, zone, wind, and path sprites/textures
    /// into Assets/_Game/Resources/Visuals/ via AirSketch/Generate Visual Assets.
    /// </summary>
    public static class GenerateVisualAssets
    {
        public const string OutputDir = "Assets/_Game/Resources/Visuals";

        [MenuItem("AirSketch/Generate Visual Assets")]
        public static void Generate()
        {
            EnsureDir("Assets/_Game/Resources");
            EnsureDir(OutputDir);

            WriteZoneHatch($"{OutputDir}/ZoneHatch.png");
            WriteDashedLine($"{OutputDir}/DashedLine.png");
            WritePadRing($"{OutputDir}/PadRing.png");
            WritePadMarkS($"{OutputDir}/PadMarkS.png");
            WritePadMarkG($"{OutputDir}/PadMarkG.png");
            WriteWindStreak($"{OutputDir}/WindStreak.png");
            WriteChevron($"{OutputDir}/Chevron.png");
            WriteWaypointRing($"{OutputDir}/WaypointRing.png");

            AssetDatabase.Refresh();

            ConfigureTexture($"{OutputDir}/ZoneHatch.png", TextureWrapMode.Repeat, FilterMode.Bilinear, false);
            ConfigureTexture($"{OutputDir}/DashedLine.png", TextureWrapMode.Repeat, FilterMode.Bilinear, false);
            ConfigureTexture($"{OutputDir}/PadRing.png", TextureWrapMode.Clamp, FilterMode.Bilinear, true);
            ConfigureTexture($"{OutputDir}/PadMarkS.png", TextureWrapMode.Clamp, FilterMode.Bilinear, true);
            ConfigureTexture($"{OutputDir}/PadMarkG.png", TextureWrapMode.Clamp, FilterMode.Bilinear, true);
            ConfigureTexture($"{OutputDir}/WindStreak.png", TextureWrapMode.Repeat, FilterMode.Bilinear, false);
            ConfigureTexture($"{OutputDir}/Chevron.png", TextureWrapMode.Clamp, FilterMode.Bilinear, true);
            ConfigureTexture($"{OutputDir}/WaypointRing.png", TextureWrapMode.Clamp, FilterMode.Bilinear, true);

            AssetDatabase.SaveAssets();
            Debug.Log($"Generated procedural visual assets in {OutputDir}/");
        }

        private static void WriteZoneHatch(string path)
        {
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var px = new Color[size * size];

            const float period = 16f;
            const float halfWidth = 2.0f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    // Seamless 45-degree diagonal distance: (x - y) mod period
                    float d = Mathf.Repeat((x - y) * 0.70710678f, period * 0.70710678f);
                    float periodProj = period * 0.70710678f;
                    float dist = Mathf.Min(d, periodProj - d);
                    float a = 1f - Mathf.SmoothStep(halfWidth - 0.8f, halfWidth + 0.8f, dist);
                    px[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }

            SavePng(tex, px, path);
        }

        private static void WriteDashedLine(string path)
        {
            const int w = 64;
            const int h = 16;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var px = new Color[w * h];

            for (int y = 0; y < h; y++)
            {
                float ny = Mathf.Abs((y + 0.5f) / h - 0.5f) * 2f;
                float edgeY = 1f - Mathf.SmoothStep(0.70f, 0.95f, ny);
                for (int x = 0; x < w; x++)
                {
                    // Dash occupies [4..36] out of 64 (rounded caps at ends)
                    float dx = Mathf.Abs(x + 0.5f - 20f);
                    float dashA = 1f - Mathf.SmoothStep(14.5f, 17.0f, dx);
                    px[y * w + x] = new Color(1f, 1f, 1f, dashA * edgeY);
                }
            }

            SavePng(tex, px, path);
        }

        private static void WritePadRing(string path)
        {
            const int size = 128;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var px = new Color[size * size];
            float half = size * 0.5f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float r = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(half, half)) / half;
                    float dist = Mathf.Abs(r - 0.82f);
                    float a = 1f - Mathf.SmoothStep(0.055f, 0.095f, dist);
                    px[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }

            SavePng(tex, px, path);
        }

        private static void WritePadMarkS(string path)
        {
            const int size = 128;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var px = new Color[size * size];

            // Geometric 'S' built from capsule segments in normalized [-1, 1] space
            Vector2[] pts =
            {
                new Vector2(0.38f, 0.44f),
                new Vector2(0.10f, 0.62f),
                new Vector2(-0.24f, 0.58f),
                new Vector2(-0.38f, 0.34f),
                new Vector2(-0.24f, 0.08f),
                new Vector2(0.24f, -0.08f),
                new Vector2(0.38f, -0.34f),
                new Vector2(0.24f, -0.58f),
                new Vector2(-0.10f, -0.62f),
                new Vector2(-0.38f, -0.44f)
            };

            const float strokeRadius = 0.135f;
            RenderPolylineSdf(px, size, pts, strokeRadius);
            SavePng(tex, px, path);
        }

        private static void WritePadMarkG(string path)
        {
            const int size = 128;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var px = new Color[size * size];

            // Geometric 'G' built from an open C-arc + crossbar
            Vector2[] arc =
            {
                new Vector2(0.38f, 0.38f),
                new Vector2(0.12f, 0.62f),
                new Vector2(-0.24f, 0.58f),
                new Vector2(-0.46f, 0.28f),
                new Vector2(-0.46f, -0.28f),
                new Vector2(-0.24f, -0.58f),
                new Vector2(0.14f, -0.62f),
                new Vector2(0.42f, -0.38f),
                new Vector2(0.42f, -0.04f),
                new Vector2(0.06f, -0.04f)
            };

            const float strokeRadius = 0.135f;
            RenderPolylineSdf(px, size, arc, strokeRadius);
            SavePng(tex, px, path);
        }

        private static void WriteWindStreak(string path)
        {
            const int w = 256;
            const int h = 128;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var px = new Color[w * h];

            // 4 staggered horizontal wind streaks in tileable space
            Vector4[] streaks =
            {
                new Vector4(36f, 20f, 34f, 2.2f),
                new Vector4(160f, 52f, 44f, 2.4f),
                new Vector4(84f, 84f, 30f, 2.0f),
                new Vector4(204f, 110f, 38f, 2.2f),
            };

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float maxA = 0f;
                    for (int i = 0; i < streaks.Length; i++)
                    {
                        float cx = streaks[i].x;
                        float cy = streaks[i].y;
                        float halfLen = streaks[i].z;
                        float halfThick = streaks[i].w;

                        float dx = Mathf.Abs(x + 0.5f - cx);
                        if (dx > w * 0.5f) dx = w - dx;
                        float dy = Mathf.Abs(y + 0.5f - cy);
                        if (dy > h * 0.5f) dy = h - dy;

                        if (dx <= halfLen + 4f && dy <= halfThick + 2f)
                        {
                            float ax = 1f - Mathf.SmoothStep(halfLen * 0.25f, halfLen, dx);
                            float ay = 1f - Mathf.SmoothStep(halfThick * 0.3f, halfThick, dy);
                            float a = ax * ay;
                            if (a > maxA) maxA = a;
                        }
                    }
                    px[y * w + x] = new Color(1f, 1f, 1f, maxA);
                }
            }

            SavePng(tex, px, path);
        }

        private static void WriteChevron(string path)
        {
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var px = new Color[size * size];

            // Chevron pointing right (+X): (-0.28, 0.52) -> (0.34, 0) -> (-0.28, -0.52)
            Vector2[] pts =
            {
                new Vector2(-0.28f, 0.52f),
                new Vector2(0.34f, 0f),
                new Vector2(-0.28f, -0.52f)
            };

            RenderPolylineSdf(px, size, pts, 0.16f);
            SavePng(tex, px, path);
        }

        private static void WriteWaypointRing(string path)
        {
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var px = new Color[size * size];
            float half = size * 0.5f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float r = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(half, half)) / half;
                    float dist = Mathf.Abs(r - 0.64f);
                    float a = 1f - Mathf.SmoothStep(0.14f, 0.22f, dist);
                    px[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }

            SavePng(tex, px, path);
        }

        private static void RenderPolylineSdf(Color[] px, int size, Vector2[] pts, float radius)
        {
            float invHalf = 2f / size;
            float aa = 2.5f * invHalf;

            for (int y = 0; y < size; y++)
            {
                float ny = (y + 0.5f) * invHalf - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x + 0.5f) * invHalf - 1f;
                    var p = new Vector2(nx, ny);
                    float minD = float.MaxValue;
                    for (int i = 0; i < pts.Length - 1; i++)
                    {
                        float d = DistToSegment(p, pts[i], pts[i + 1]);
                        if (d < minD) minD = d;
                    }
                    float a = 1f - Mathf.SmoothStep(radius - aa, radius + aa, minD);
                    px[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }
        }

        private static float DistToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float lenSq = ab.sqrMagnitude;
            if (lenSq < 1e-6f) return Vector2.Distance(p, a);
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / lenSq);
            return Vector2.Distance(p, a + ab * t);
        }

        private static void SavePng(Texture2D tex, Color[] px, string path)
        {
            tex.SetPixels(px);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }

        private static void ConfigureTexture(
            string path,
            TextureWrapMode wrapMode,
            FilterMode filterMode,
            bool asSprite)
        {
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) return;
            importer.textureType = asSprite ? TextureImporterType.Sprite : TextureImporterType.Default;
            if (asSprite) importer.spriteImportMode = SpriteImportMode.Single;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.wrapMode = wrapMode;
            importer.filterMode = filterMode;
            importer.SaveAndReimport();
        }

        private static void EnsureDir(string dir)
        {
            if (!AssetDatabase.IsValidFolder(dir))
            {
                string parent = Path.GetDirectoryName(dir)?.Replace("\\", "/");
                string leaf = Path.GetFileName(dir);
                if (!string.IsNullOrEmpty(parent) && !string.IsNullOrEmpty(leaf))
                    AssetDatabase.CreateFolder(parent, leaf);
            }
        }
    }
}
