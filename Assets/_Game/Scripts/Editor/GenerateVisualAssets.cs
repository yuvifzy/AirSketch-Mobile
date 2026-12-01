using System.IO;
using UnityEditor;
using UnityEngine;

namespace AirSketch.Editor
{
    /// <summary>
    /// Procedurally generates map, HUD, pad, zone, wind, and path sprites/textures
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
            WriteDroneBody($"{OutputDir}/DroneBody.png");
            WriteDroneRotor($"{OutputDir}/DroneRotor.png");
            WriteDroneShadow($"{OutputDir}/DroneShadow.png");
            WriteSparkle($"{OutputDir}/Sparkle.png");
            WriteBadgeDigit($"{OutputDir}/Badge1.png", 1);
            WriteBadgeDigit($"{OutputDir}/Badge2.png", 2);
            WriteBadgeDigit($"{OutputDir}/Badge3.png", 3);
            WriteSoftCircle($"{OutputDir}/SoftCircle.png");
            WriteBoltIcon($"{OutputDir}/BoltIcon.png");
            WriteStatusOkIcon($"{OutputDir}/StatusOkIcon.png");
            WriteStatusWarnIcon($"{OutputDir}/StatusWarnIcon.png");
            WriteGaugeArc($"{OutputDir}/GaugeArc.png");
            WriteGaugeHub($"{OutputDir}/GaugeHub.png");
            WriteGaugeNeedle($"{OutputDir}/GaugeNeedle.png");

            AssetDatabase.Refresh();

            ConfigureTexture($"{OutputDir}/ZoneHatch.png", TextureWrapMode.Repeat, FilterMode.Bilinear, false);
            ConfigureTexture($"{OutputDir}/DashedLine.png", TextureWrapMode.Repeat, FilterMode.Bilinear, false);
            ConfigureTexture($"{OutputDir}/PadRing.png", TextureWrapMode.Clamp, FilterMode.Bilinear, true);
            ConfigureTexture($"{OutputDir}/PadMarkS.png", TextureWrapMode.Clamp, FilterMode.Bilinear, true);
            ConfigureTexture($"{OutputDir}/PadMarkG.png", TextureWrapMode.Clamp, FilterMode.Bilinear, true);
            ConfigureTexture($"{OutputDir}/WindStreak.png", TextureWrapMode.Repeat, FilterMode.Bilinear, false);
            ConfigureTexture($"{OutputDir}/Chevron.png", TextureWrapMode.Clamp, FilterMode.Bilinear, true);
            ConfigureTexture($"{OutputDir}/WaypointRing.png", TextureWrapMode.Clamp, FilterMode.Bilinear, true);
            ConfigureTexture($"{OutputDir}/DroneBody.png", TextureWrapMode.Clamp, FilterMode.Bilinear, false);
            ConfigureTexture($"{OutputDir}/DroneRotor.png", TextureWrapMode.Clamp, FilterMode.Bilinear, false);
            ConfigureTexture($"{OutputDir}/DroneShadow.png", TextureWrapMode.Clamp, FilterMode.Bilinear, false);
            ConfigureTexture($"{OutputDir}/Sparkle.png", TextureWrapMode.Clamp, FilterMode.Bilinear, true);
            ConfigureTexture($"{OutputDir}/Badge1.png", TextureWrapMode.Clamp, FilterMode.Bilinear, false);
            ConfigureTexture($"{OutputDir}/Badge2.png", TextureWrapMode.Clamp, FilterMode.Bilinear, false);
            ConfigureTexture($"{OutputDir}/Badge3.png", TextureWrapMode.Clamp, FilterMode.Bilinear, false);
            ConfigureTexture($"{OutputDir}/SoftCircle.png", TextureWrapMode.Clamp, FilterMode.Bilinear, true);
            ConfigureTexture($"{OutputDir}/BoltIcon.png", TextureWrapMode.Clamp, FilterMode.Bilinear, true);
            ConfigureTexture($"{OutputDir}/StatusOkIcon.png", TextureWrapMode.Clamp, FilterMode.Bilinear, true);
            ConfigureTexture($"{OutputDir}/StatusWarnIcon.png", TextureWrapMode.Clamp, FilterMode.Bilinear, true);
            ConfigureTexture($"{OutputDir}/GaugeArc.png", TextureWrapMode.Clamp, FilterMode.Bilinear, true);
            ConfigureTexture($"{OutputDir}/GaugeHub.png", TextureWrapMode.Clamp, FilterMode.Bilinear, true);
            ConfigureTexture($"{OutputDir}/GaugeNeedle.png", TextureWrapMode.Clamp, FilterMode.Bilinear, true);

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
                    float dist = Mathf.Abs(r - 0.74f);
                    float ringA = 1f - Mathf.SmoothStep(0.04f, 0.16f, dist);
                    float edgeFade = 1f - Mathf.SmoothStep(0.84f, 0.94f, r);
                    px[y * size + x] = new Color(1f, 1f, 1f, ringA * edgeFade);
                }
            }

            SavePng(tex, px, path);
        }

        private static void WriteSoftCircle(string path)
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
                    float a = 1f - Mathf.SmoothStep(0.35f, 0.90f, r);
                    px[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }

            SavePng(tex, px, path);
        }

        private static void WriteGaugeArc(string path)
        {
            const int size = 256;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var px = new Color[size * size];
            float center = size * 0.5f;
            float outerRadius = size * 0.48f;
            float innerRadius = size * 0.32f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x + 0.5f - center;
                    float dy = y + 0.5f - center;
                    float radius = Mathf.Sqrt(dx * dx + dy * dy);
                    float outerAlpha = 1f - SmoothStepEdges(outerRadius - 1f, outerRadius + 1f, radius);
                    float innerAlpha = SmoothStepEdges(innerRadius - 1f, innerRadius + 1f, radius);
                    px[y * size + x] = new Color(1f, 1f, 1f, outerAlpha * innerAlpha);
                }
            }

            SavePng(tex, px, path);
        }

        private static void WriteGaugeHub(string path)
        {
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var px = new Color[size * size];
            float center = size * 0.5f;
            float radius = size * 0.46f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x + 0.5f - center;
                    float dy = y + 0.5f - center;
                    px[y * size + x] = (dx * dx + dy * dy <= radius * radius) ? Color.white : Color.clear;
                }
            }

            SavePng(tex, px, path);
        }

        private static void WriteGaugeNeedle(string path)
        {
            const int width = 32;
            const int height = 128;
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
            var px = new Color[width * height];
            float center = width * 0.5f;

            for (int y = 0; y < height; y++)
            {
                float t = (float)y / (height - 1);
                float halfWidth = Mathf.Lerp(8f, 1.5f, t);
                for (int x = 0; x < width; x++)
                {
                    float distance = Mathf.Abs(x + 0.5f - center);
                    float alpha = 1f - SmoothStepEdges(halfWidth - 1f, halfWidth + 1f, distance);
                    px[y * width + x] = new Color(1f, 1f, 1f, alpha);
                }
            }

            SavePng(tex, px, path);
        }

        private static float SmoothStepEdges(float edge0, float edge1, float value)
        {
            float t = Mathf.InverseLerp(edge0, edge1, value);
            return t * t * (3f - 2f * t);
        }

        private static void WriteBoltIcon(string path)
        {
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var px = new Color[size * size];

            Vector2[] pts =
            {
                new Vector2(0.18f, 0.78f),
                new Vector2(-0.28f, 0.04f),
                new Vector2(0.06f, 0.04f),
                new Vector2(-0.18f, -0.78f),
                new Vector2(0.32f, -0.02f),
                new Vector2(-0.04f, -0.02f)
            };

            float invHalf = 2f / size;
            float aa = 2.5f * invHalf;
            for (int y = 0; y < size; y++)
            {
                float ny = (y + 0.5f) * invHalf - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x + 0.5f) * invHalf - 1f;
                    var p = new Vector2(nx, ny);
                    float d = Mathf.Min(
                        DistToSegment(p, pts[0], pts[1]),
                        Mathf.Min(DistToSegment(p, pts[1], pts[2]),
                        Mathf.Min(DistToSegment(p, pts[2], pts[3]),
                        Mathf.Min(DistToSegment(p, pts[3], pts[4]), DistToSegment(p, pts[4], pts[5])))));
                    float a = 1f - Mathf.SmoothStep(0.11f - aa, 0.11f + aa, d);
                    px[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }

            SavePng(tex, px, path);
        }

        private static void WriteStatusOkIcon(string path)
        {
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var px = new Color[size * size];
            Vector2[] pts =
            {
                new Vector2(-0.48f, -0.04f),
                new Vector2(-0.14f, -0.40f),
                new Vector2(0.52f, 0.40f)
            };
            RenderPolylineSdf(px, size, pts, 0.15f);
            SavePng(tex, px, path);
        }

        private static void WriteStatusWarnIcon(string path)
        {
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var px = new Color[size * size];
            float invHalf = 2f / size;
            float aa = 2.5f * invHalf;

            Vector2 barA = new Vector2(0f, 0.55f);
            Vector2 barB = new Vector2(0f, -0.08f);
            Vector2 dot = new Vector2(0f, -0.48f);

            for (int y = 0; y < size; y++)
            {
                float ny = (y + 0.5f) * invHalf - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x + 0.5f) * invHalf - 1f;
                    var p = new Vector2(nx, ny);
                    float d = Mathf.Min(DistToSegment(p, barA, barB) - 0.14f, Vector2.Distance(p, dot) - 0.15f);
                    float a = 1f - Mathf.SmoothStep(0f, aa, d);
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

        private static void WriteDroneBody(string path)
        {
            const int size = 128;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var px = new Color[size * size];
            float invHalf = 2f / size;
            float aa = 2.5f * invHalf;

            Color ink = new Color32(0x11, 0x11, 0x11, 0xFF);
            Color cream = new Color32(0xFF, 0xF6, 0xE5, 0xFF);

            Vector2[] armA = { new Vector2(-0.62f, -0.62f), new Vector2(0.62f, 0.62f) };
            Vector2[] armB = { new Vector2(-0.62f, 0.62f), new Vector2(0.62f, -0.62f) };
            Vector2[] nose = { new Vector2(0.0f, 0.36f), new Vector2(0.0f, 0.68f) };

            for (int y = 0; y < size; y++)
            {
                float ny = (y + 0.5f) * invHalf - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x + 0.5f) * invHalf - 1f;
                    var p = new Vector2(nx, ny);

                    float dArms = Mathf.Min(
                        DistToSegment(p, armA[0], armA[1]) - 0.085f,
                        DistToSegment(p, armB[0], armB[1]) - 0.085f);

                    // Rounded square body
                    Vector2 q = new Vector2(Mathf.Abs(nx) - 0.22f, Mathf.Abs(ny) - 0.26f);
                    float dBody = Vector2.Distance(Vector2.Max(q, Vector2.zero), Vector2.zero)
                                  + Mathf.Min(Mathf.Max(q.x, q.y), 0f) - 0.14f;

                    float dShape = Mathf.Min(dArms, dBody);
                    float dNose = DistToSegment(p, nose[0], nose[1]) - 0.065f;

                    if (dShape > aa && dNose > aa)
                    {
                        px[y * size + x] = Color.clear;
                    }
                    else if (dNose <= 0f)
                    {
                        px[y * size + x] = cream;
                    }
                    else if (dShape > -0.055f)
                    {
                        float a = 1f - Mathf.SmoothStep(0f, aa, dShape);
                        px[y * size + x] = new Color(ink.r, ink.g, ink.b, a);
                    }
                    else
                    {
                        px[y * size + x] = Color.white;
                    }
                }
            }

            SavePng(tex, px, path);
        }

        private static void WriteDroneRotor(string path)
        {
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var px = new Color[size * size];
            float invHalf = 2f / size;
            float aa = 2.5f * invHalf;

            Color ink = new Color32(0x11, 0x11, 0x11, 0xFF);
            Vector2 bladeA = new Vector2(-0.78f, 0f);
            Vector2 bladeB = new Vector2(0.78f, 0f);

            for (int y = 0; y < size; y++)
            {
                float ny = (y + 0.5f) * invHalf - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x + 0.5f) * invHalf - 1f;
                    var p = new Vector2(nx, ny);
                    float r = p.magnitude;

                    float dRing = Mathf.Abs(r - 0.82f) - 0.045f;
                    float dBlade = DistToSegment(p, bladeA, bladeB) - 0.11f;
                    float dHub = r - 0.18f;

                    if (dHub <= aa)
                    {
                        float a = 1f - Mathf.SmoothStep(0f, aa, dHub);
                        px[y * size + x] = new Color(ink.r, ink.g, ink.b, a);
                    }
                    else if (dBlade <= aa)
                    {
                        float a = 1f - Mathf.SmoothStep(0f, aa, dBlade);
                        px[y * size + x] = new Color(1f, 1f, 1f, a * 0.85f);
                    }
                    else if (dRing <= aa)
                    {
                        float a = 1f - Mathf.SmoothStep(0f, aa, dRing);
                        px[y * size + x] = new Color(ink.r, ink.g, ink.b, a * 0.45f);
                    }
                    else
                    {
                        px[y * size + x] = Color.clear;
                    }
                }
            }

            SavePng(tex, px, path);
        }

        private static void WriteDroneShadow(string path)
        {
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var px = new Color[size * size];
            float invHalf = 2f / size;

            for (int y = 0; y < size; y++)
            {
                float ny = (y + 0.5f) * invHalf - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x + 0.5f) * invHalf - 1f;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    float a = (1f - Mathf.SmoothStep(0.25f, 0.92f, r)) * 0.42f;
                    px[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }

            SavePng(tex, px, path);
        }

        private static void WriteSparkle(string path)
        {
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var px = new Color[size * size];
            float invHalf = 2f / size;

            for (int y = 0; y < size; y++)
            {
                float ny = Mathf.Abs((y + 0.5f) * invHalf - 1f);
                for (int x = 0; x < size; x++)
                {
                    float nx = Mathf.Abs((x + 0.5f) * invHalf - 1f);
                    float star = Mathf.Pow(Mathf.Max(0f, 1f - nx), 2.5f) * Mathf.Pow(Mathf.Max(0f, 1f - ny * 4.5f), 1.5f)
                               + Mathf.Pow(Mathf.Max(0f, 1f - ny), 2.5f) * Mathf.Pow(Mathf.Max(0f, 1f - nx * 4.5f), 1.5f);
                    float a = Mathf.Clamp01(star * 1.4f);
                    px[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }

            SavePng(tex, px, path);
        }

        private static void WriteBadgeDigit(string path, int digit)
        {
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var px = new Color[size * size];
            float invHalf = 2f / size;
            float aa = 2.5f * invHalf;

            Color ink = new Color32(0x11, 0x11, 0x11, 0xFF);
            Color cream = new Color32(0xFF, 0xF6, 0xE5, 0xFF);

            Vector2[] segs = digit switch
            {
                1 => new[] { new Vector2(-0.14f, 0.30f), new Vector2(0.04f, 0.45f), new Vector2(0.04f, -0.45f) },
                2 => new[] { new Vector2(-0.26f, 0.32f), new Vector2(0.02f, 0.46f), new Vector2(0.26f, 0.28f), new Vector2(-0.26f, -0.42f), new Vector2(0.28f, -0.42f) },
                _ => new[] { new Vector2(-0.26f, 0.36f), new Vector2(0.24f, 0.36f), new Vector2(-0.02f, 0.02f), new Vector2(0.26f, -0.18f), new Vector2(0.14f, -0.44f), new Vector2(-0.26f, -0.38f) }
            };

            for (int y = 0; y < size; y++)
            {
                float ny = (y + 0.5f) * invHalf - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x + 0.5f) * invHalf - 1f;
                    var p = new Vector2(nx, ny);
                    float r = p.magnitude;

                    if (r > 0.92f)
                    {
                        px[y * size + x] = Color.clear;
                        continue;
                    }
                    if (r > 0.78f)
                    {
                        float a = 1f - Mathf.SmoothStep(0.86f, 0.92f, r);
                        px[y * size + x] = new Color(ink.r, ink.g, ink.b, a);
                        continue;
                    }

                    float minD = float.MaxValue;
                    for (int i = 0; i < segs.Length - 1; i++)
                    {
                        float d = DistToSegment(p, segs[i], segs[i + 1]);
                        if (d < minD) minD = d;
                    }
                    float digitA = 1f - Mathf.SmoothStep(0.11f - aa, 0.11f + aa, minD);
                    px[y * size + x] = Color.Lerp(ink, cream, digitA);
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
