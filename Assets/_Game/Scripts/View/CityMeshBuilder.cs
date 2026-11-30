using System.Collections.Generic;
using AirSketch.Sim.City;
using AirSketch.Sim.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace AirSketch.View
{
    /// <summary>
    /// Pure C# mesh builder converting <see cref="CityData"/> into layered
    /// vertex-coloured meshes using the exact ThemeConfig palette.
    /// Map cell coordinates <c>Vec2(x, y)</c> map directly to local world <c>(x, 0, y)</c>.
    /// </summary>
    public static class CityMeshBuilder
    {
        // Exact ThemeConfig colour tokens
        public static readonly Color32 CreamColor = new Color32(0xFF, 0xF6, 0xE5, 255); // #FFF6E5
        public static readonly Color32 InkColor   = new Color32(0x11, 0x11, 0x11, 255); // #111111
        public static readonly Color32 BlueColor  = new Color32(0x3B, 0x6C, 0xFF, 255); // #3B6CFF
        public static readonly Color32 GreenColor = new Color32(0x2E, 0xD4, 0x7A, 255); // #2ED47A
        public static readonly Color32 AmberColor = new Color32(0xFF, 0xB0, 0x20, 255); // #FFB020
        public static readonly Color32 RedColor   = new Color32(0xFF, 0x4D, 0x4D, 255); // #FF4D4D

        // Ink-tinted building shades (derived from Ink #111111 + Cream #FFF6E5)
        private static readonly Color32 BuildingTopColor  = new Color32(54, 62, 74, 255);
        private static readonly Color32 BuildingSideColor = new Color32(28, 32, 40, 255);

        private static readonly Color32 GridMinorColor  = new Color32(0x11, 0x11, 0x11, 20);  // ~8% ink
        private static readonly Color32 GridMajorColor  = new Color32(0x11, 0x11, 0x11, 46);  // ~18% ink
        private static readonly Color32 GridBorderColor = new Color32(0x11, 0x11, 0x11, 185);

        public static readonly Color32[] DroneColors =
        {
            BlueColor,  // Drone 0: blue
            GreenColor, // Drone 1: green
            AmberColor, // Drone 2: amber
        };

        public static Mesh Build(CityData city) => BuildBaseMesh(city);

        public static Mesh BuildBaseMesh(CityData city)
        {
            var verts = new List<Vector3>(4096);
            var colors = new List<Color32>(4096);
            var indices = new List<int>(8192);

            float w = city.MapSize.X;
            float h = city.MapSize.Y;

            // 1. Cream ground plane
            AddQuadXZ(verts, colors, indices, 0f, 0f, w, h, -0.02f, CreamColor);

            // 2. Subtle blueprint grid + border + corner ticks
            AddBlueprintGrid(verts, colors, indices, city.MapSize.X, city.MapSize.Y, -0.015f);

            // 3. 2D fake-height rounded buildings (extruded offset side + 1px ink outline + lighter top)
            if (city.Buildings != null)
            {
                for (int i = 0; i < city.Buildings.Count; i++)
                {
                    RectF b = city.Buildings[i];
                    int tier = (i * 7 + (int)(b.Min.X * 3f)) & 3;
                    float offset = 0.16f + tier * 0.11f;
                    AddBuilding2D(verts, colors, indices, b.Min.X, b.Min.Y, b.Max.X, b.Max.Y, offset);
                }
            }

            // 4. Start & Goal pads (concentric rings)
            if (city.Drones != null)
            {
                for (int i = 0; i < city.Drones.Count; i++)
                {
                    DroneSpec d = city.Drones[i];
                    Color32 c = DroneColors[i % DroneColors.Length];
                    AddConcentricPad(verts, colors, indices, d.Start.Center.X, d.Start.Center.Y, d.Start.Radius, 0.04f, c, isGoal: false);
                    AddConcentricPad(verts, colors, indices, d.Goal.Center.X, d.Goal.Center.Y, d.Goal.Radius, 0.04f, c, isGoal: true);
                }
            }

            return FinalizeMesh("CityBaseMesh", verts, null, colors, indices);
        }

        public static Mesh BuildZoneHatchMesh(CityData city)
        {
            var verts = new List<Vector3>(512);
            var uvs = new List<Vector2>(512);
            var colors = new List<Color32>(512);
            var indices = new List<int>(1024);

            var hatchCol = new Color32(RedColor.r, RedColor.g, RedColor.b, 72);
            const float uvScale = 0.5f;

            if (city.Zones != null)
            {
                for (int i = 0; i < city.Zones.Count; i++)
                {
                    NoFlyZone z = city.Zones[i];
                    if (z.IsCircle)
                        AddDiscXZUv(verts, uvs, colors, indices, z.Center.X, z.Center.Y, z.Radius, 0.03f, 28, hatchCol, uvScale);
                    else
                        AddQuadXZUv(verts, uvs, colors, indices, z.Rect.Min.X, z.Rect.Min.Y, z.Rect.Max.X, z.Rect.Max.Y, 0.03f, hatchCol, uvScale);
                }
            }

            return FinalizeMesh("ZoneHatchMesh", verts, uvs, colors, indices);
        }

        public static Mesh BuildZoneDashMesh(CityData city)
        {
            var verts = new List<Vector3>(512);
            var uvs = new List<Vector2>(512);
            var colors = new List<Color32>(512);
            var indices = new List<int>(1024);

            var dashCol = new Color32(RedColor.r, RedColor.g, RedColor.b, 225);
            const float halfWidth = 0.06f;
            const float dashRepeatPerCell = 0.9f;

            if (city.Zones != null)
            {
                for (int i = 0; i < city.Zones.Count; i++)
                {
                    NoFlyZone z = city.Zones[i];
                    if (z.IsCircle)
                        AddCircleRingUv(verts, uvs, colors, indices, z.Center.X, z.Center.Y, z.Radius, halfWidth, 0.033f, 36, dashCol, dashRepeatPerCell);
                    else
                        AddRectOutlineUv(verts, uvs, colors, indices, z.Rect.Min.X, z.Rect.Min.Y, z.Rect.Max.X, z.Rect.Max.Y, halfWidth, 0.033f, dashCol, dashRepeatPerCell);
                }
            }

            return FinalizeMesh("ZoneDashMesh", verts, uvs, colors, indices);
        }

        public static Mesh BuildZoneGlowMesh(CityData city)
        {
            var verts = new List<Vector3>(512);
            var colors = new List<Color32>(512);
            var indices = new List<int>(1024);

            var innerCol = new Color32(RedColor.r, RedColor.g, RedColor.b, 255);
            var outerCol = new Color32(RedColor.r, RedColor.g, RedColor.b, 0);
            const float glowWidth = 0.42f;

            if (city.Zones != null)
            {
                for (int i = 0; i < city.Zones.Count; i++)
                {
                    NoFlyZone z = city.Zones[i];
                    if (z.IsCircle)
                        AddCircleGlow(verts, colors, indices, z.Center.X, z.Center.Y, z.Radius, z.Radius + glowWidth, 0.028f, 32, innerCol, outerCol);
                    else
                        AddRectGlow(verts, colors, indices, z.Rect.Min.X, z.Rect.Min.Y, z.Rect.Max.X, z.Rect.Max.Y, glowWidth, 0.028f, innerCol, outerCol);
                }
            }

            return FinalizeMesh("ZoneGlowMesh", verts, null, colors, indices);
        }

        public static Mesh BuildPadMarksMesh(CityData city, bool isStart)
        {
            var verts = new List<Vector3>(32);
            var uvs = new List<Vector2>(32);
            var colors = new List<Color32>(32);
            var indices = new List<int>(48);

            if (city.Drones != null)
            {
                for (int i = 0; i < city.Drones.Count; i++)
                {
                    DroneSpec d = city.Drones[i];
                    Pad pad = isStart ? d.Start : d.Goal;
                    float r = pad.Radius * 0.44f;
                    int v = verts.Count;
                    verts.Add(new Vector3(pad.Center.X - r, 0.055f, pad.Center.Y - r));
                    verts.Add(new Vector3(pad.Center.X - r, 0.055f, pad.Center.Y + r));
                    verts.Add(new Vector3(pad.Center.X + r, 0.055f, pad.Center.Y + r));
                    verts.Add(new Vector3(pad.Center.X + r, 0.055f, pad.Center.Y - r));

                    uvs.Add(new Vector2(0f, 0f));
                    uvs.Add(new Vector2(0f, 1f));
                    uvs.Add(new Vector2(1f, 1f));
                    uvs.Add(new Vector2(1f, 0f));

                    colors.Add(CreamColor);
                    colors.Add(CreamColor);
                    colors.Add(CreamColor);
                    colors.Add(CreamColor);

                    indices.Add(v); indices.Add(v + 1); indices.Add(v + 2);
                    indices.Add(v); indices.Add(v + 2); indices.Add(v + 3);
                }
            }

            return FinalizeMesh(isStart ? "PadMarksStart" : "PadMarksGoal", verts, uvs, colors, indices);
        }

        public static Mesh BuildWindOverlayMesh(CityData city)
        {
            var verts = new List<Vector3>(4);
            var uvs = new List<Vector2>(4);
            var colors = new List<Color32>(4);
            var indices = new List<int>(6);

            float w = city.MapSize.X;
            float h = city.MapSize.Y;

            Vector2 dir = new Vector2(city.WindDirection.X, city.WindDirection.Y);
            if (dir.sqrMagnitude < 1e-5f) dir = Vector2.right;
            dir.Normalize();
            Vector2 perp = new Vector2(-dir.y, dir.x);

            // World-space UV projection aligned with wind direction
            const float tileScaleU = 0.09f;
            const float tileScaleV = 0.14f;

            Vector2[] corners =
            {
                new Vector2(0f, 0f),
                new Vector2(0f, h),
                new Vector2(w, h),
                new Vector2(w, 0f)
            };

            for (int i = 0; i < 4; i++)
            {
                Vector2 p = corners[i];
                verts.Add(new Vector3(p.x, 0.08f, p.y));
                uvs.Add(new Vector2(Vector2.Dot(p, dir) * tileScaleU, Vector2.Dot(p, perp) * tileScaleV));
                colors.Add(new Color32(255, 255, 255, 255));
            }

            indices.Add(0); indices.Add(1); indices.Add(2);
            indices.Add(0); indices.Add(2); indices.Add(3);

            return FinalizeMesh("WindOverlayMesh", verts, uvs, colors, indices);
        }

        public static Material CreateVertexColorMaterial()
        {
            return CreateSpriteMaterial(null, Color.white);
        }

        public static Material CreateSpriteMaterial(Texture texture, Color tint)
        {
            Shader shader = Shader.Find("Sprites/Default")
                ?? Shader.Find("Universal Render Pipeline/Particles/Unlit")
                ?? Shader.Find("Universal Render Pipeline/Unlit");

            var mat = new Material(shader) { name = "CitySpriteMat" };
            if (texture != null) mat.mainTexture = texture;
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", tint);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", tint);
            return mat;
        }

        // ── Blueprint Grid ────────────────────────────────────────────────────

        private static void AddBlueprintGrid(
            List<Vector3> verts, List<Color32> colors, List<int> indices,
            int mapW, int mapH, float y)
        {
            const float minorHalf = 0.016f;
            const float majorHalf = 0.028f;
            const float borderHalf = 0.045f;

            for (int x = 1; x < mapW; x++)
            {
                bool major = (x % 5) == 0;
                float hw = major ? majorHalf : minorHalf;
                Color32 col = major ? GridMajorColor : GridMinorColor;
                AddQuadXZ(verts, colors, indices, x - hw, 0f, x + hw, mapH, y, col);
            }

            for (int z = 1; z < mapH; z++)
            {
                bool major = (z % 5) == 0;
                float hw = major ? majorHalf : minorHalf;
                Color32 col = major ? GridMajorColor : GridMinorColor;
                AddQuadXZ(verts, colors, indices, 0f, z - hw, mapW, z + hw, y, col);
            }

            // Outer border
            AddQuadXZ(verts, colors, indices, -borderHalf, -borderHalf, mapW + borderHalf, borderHalf, y + 0.001f, GridBorderColor);
            AddQuadXZ(verts, colors, indices, -borderHalf, mapH - borderHalf, mapW + borderHalf, mapH + borderHalf, y + 0.001f, GridBorderColor);
            AddQuadXZ(verts, colors, indices, -borderHalf, 0f, borderHalf, mapH, y + 0.001f, GridBorderColor);
            AddQuadXZ(verts, colors, indices, mapW - borderHalf, 0f, mapW + borderHalf, mapH, y + 0.001f, GridBorderColor);

            // Corner tick marks
            const float tickLen = 0.45f;
            const float tickHalf = 0.045f;
            AddCornerTick(verts, colors, indices, 0f, 0f, -1f, -1f, tickLen, tickHalf, y + 0.002f, InkColor);
            AddCornerTick(verts, colors, indices, mapW, 0f, 1f, -1f, tickLen, tickHalf, y + 0.002f, InkColor);
            AddCornerTick(verts, colors, indices, mapW, mapH, 1f, 1f, tickLen, tickHalf, y + 0.002f, InkColor);
            AddCornerTick(verts, colors, indices, 0f, mapH, -1f, 1f, tickLen, tickHalf, y + 0.002f, InkColor);
        }

        private static void AddCornerTick(
            List<Vector3> verts, List<Color32> colors, List<int> indices,
            float cx, float cz, float sx, float sz, float len, float halfW, float y, Color32 col)
        {
            float x0 = sx < 0f ? cx - len : cx;
            float x1 = sx < 0f ? cx : cx + len;
            AddQuadXZ(verts, colors, indices, x0, cz - halfW, x1, cz + halfW, y, col);

            float z0 = sz < 0f ? cz - len : cz;
            float z1 = sz < 0f ? cz : cz + len;
            AddQuadXZ(verts, colors, indices, cx - halfW, z0, cx + halfW, z1, y, col);
        }

        // ── 2D Fake-Height Rounded Buildings ──────────────────────────────────

        private static void AddBuilding2D(
            List<Vector3> verts, List<Color32> colors, List<int> indices,
            float x0, float z0, float x1, float z1, float offset)
        {
            float w = x1 - x0;
            float h = z1 - z0;
            float r = Mathf.Min(0.20f, Mathf.Min(w, h) * 0.24f);
            const float outline = 0.055f;

            // Darker extruded side (offset down-right in screen space: +X, -Z)
            AddRoundedRectXZ(verts, colors, indices, x0 + offset, z0 - offset, x1 + offset, z1 - offset, r + outline, 0.005f, 3, InkColor);
            AddRoundedRectXZ(verts, colors, indices, x0 + offset, z0 - offset, x1 + offset, z1 - offset, r, 0.007f, 3, BuildingSideColor);

            // 1px ink outline + lighter top face
            AddRoundedRectXZ(verts, colors, indices, x0 - outline, z0 - outline, x1 + outline, z1 + outline, r + outline, 0.012f, 3, InkColor);
            AddRoundedRectXZ(verts, colors, indices, x0, z0, x1, z1, r, 0.015f, 3, BuildingTopColor);
        }

        // ── Concentric Pads ───────────────────────────────────────────────────

        private static void AddConcentricPad(
            List<Vector3> verts, List<Color32> colors, List<int> indices,
            float cx, float cz, float radius, float y, Color32 droneColor, bool isGoal)
        {
            AddDiscXZ(verts, colors, indices, cx, cz, radius + 0.04f, y, 28, InkColor);
            AddDiscXZ(verts, colors, indices, cx, cz, radius, y + 0.002f, 28, droneColor);
            AddDiscXZ(verts, colors, indices, cx, cz, radius * 0.78f, y + 0.004f, 24, CreamColor);
            AddDiscXZ(verts, colors, indices, cx, cz, radius * (isGoal ? 0.64f : 0.68f), y + 0.006f, 24, droneColor);
        }

        // ── Geometry Primitives ───────────────────────────────────────────────

        private static void AddRoundedRectXZ(
            List<Vector3> verts, List<Color32> colors, List<int> indices,
            float x0, float z0, float x1, float z1, float r, float y, int cornerSegs, Color32 color)
        {
            if (r <= 0.01f)
            {
                AddQuadXZ(verts, colors, indices, x0, z0, x1, z1, y, color);
                return;
            }

            float ix0 = x0 + r;
            float ix1 = x1 - r;
            float iz0 = z0 + r;
            float iz1 = z1 - r;

            int centerIdx = verts.Count;
            verts.Add(new Vector3((x0 + x1) * 0.5f, y, (z0 + z1) * 0.5f));
            colors.Add(color);

            int firstRingIdx = verts.Count;
            AddCornerArc(verts, colors, ix1, iz1, r, 0f, Mathf.PI * 0.5f, y, cornerSegs, color);
            AddCornerArc(verts, colors, ix0, iz1, r, Mathf.PI * 0.5f, Mathf.PI, y, cornerSegs, color);
            AddCornerArc(verts, colors, ix0, iz0, r, Mathf.PI, Mathf.PI * 1.5f, y, cornerSegs, color);
            AddCornerArc(verts, colors, ix1, iz0, r, Mathf.PI * 1.5f, Mathf.PI * 2f, y, cornerSegs, color);

            int ringCount = verts.Count - firstRingIdx;
            for (int i = 0; i < ringCount; i++)
            {
                int next = (i + 1) % ringCount;
                indices.Add(centerIdx);
                indices.Add(firstRingIdx + next);
                indices.Add(firstRingIdx + i);
            }
        }

        private static void AddCornerArc(
            List<Vector3> verts, List<Color32> colors,
            float cx, float cz, float r, float startAngle, float endAngle, float y, int segs, Color32 color)
        {
            for (int i = 0; i <= segs; i++)
            {
                float a = Mathf.Lerp(startAngle, endAngle, (float)i / segs);
                verts.Add(new Vector3(cx + Mathf.Cos(a) * r, y, cz + Mathf.Sin(a) * r));
                colors.Add(color);
            }
        }

        private static void AddQuadXZ(
            List<Vector3> verts, List<Color32> colors, List<int> indices,
            float x0, float z0, float x1, float z1, float y, Color32 color)
        {
            int v = verts.Count;
            verts.Add(new Vector3(x0, y, z0));
            verts.Add(new Vector3(x0, y, z1));
            verts.Add(new Vector3(x1, y, z1));
            verts.Add(new Vector3(x1, y, z0));

            colors.Add(color); colors.Add(color); colors.Add(color); colors.Add(color);

            indices.Add(v); indices.Add(v + 1); indices.Add(v + 2);
            indices.Add(v); indices.Add(v + 2); indices.Add(v + 3);
        }

        private static void AddQuadXZUv(
            List<Vector3> verts, List<Vector2> uvs, List<Color32> colors, List<int> indices,
            float x0, float z0, float x1, float z1, float y, Color32 color, float uvScale)
        {
            int v = verts.Count;
            verts.Add(new Vector3(x0, y, z0));
            verts.Add(new Vector3(x0, y, z1));
            verts.Add(new Vector3(x1, y, z1));
            verts.Add(new Vector3(x1, y, z0));

            uvs.Add(new Vector2(x0 * uvScale, z0 * uvScale));
            uvs.Add(new Vector2(x0 * uvScale, z1 * uvScale));
            uvs.Add(new Vector2(x1 * uvScale, z1 * uvScale));
            uvs.Add(new Vector2(x1 * uvScale, z0 * uvScale));

            colors.Add(color); colors.Add(color); colors.Add(color); colors.Add(color);

            indices.Add(v); indices.Add(v + 1); indices.Add(v + 2);
            indices.Add(v); indices.Add(v + 2); indices.Add(v + 3);
        }

        private static void AddDiscXZ(
            List<Vector3> verts, List<Color32> colors, List<int> indices,
            float cx, float cz, float radius, float y, int segments, Color32 color)
        {
            int centerIdx = verts.Count;
            verts.Add(new Vector3(cx, y, cz));
            colors.Add(color);

            float step = Mathf.PI * 2f / segments;
            for (int i = 0; i <= segments; i++)
            {
                float a = i * step;
                verts.Add(new Vector3(cx + Mathf.Cos(a) * radius, y, cz + Mathf.Sin(a) * radius));
                colors.Add(color);
            }

            for (int i = 0; i < segments; i++)
            {
                indices.Add(centerIdx);
                indices.Add(centerIdx + i + 2);
                indices.Add(centerIdx + i + 1);
            }
        }

        private static void AddDiscXZUv(
            List<Vector3> verts, List<Vector2> uvs, List<Color32> colors, List<int> indices,
            float cx, float cz, float radius, float y, int segments, Color32 color, float uvScale)
        {
            int centerIdx = verts.Count;
            verts.Add(new Vector3(cx, y, cz));
            uvs.Add(new Vector2(cx * uvScale, cz * uvScale));
            colors.Add(color);

            float step = Mathf.PI * 2f / segments;
            for (int i = 0; i <= segments; i++)
            {
                float a = i * step;
                float px = cx + Mathf.Cos(a) * radius;
                float pz = cz + Mathf.Sin(a) * radius;
                verts.Add(new Vector3(px, y, pz));
                uvs.Add(new Vector2(px * uvScale, pz * uvScale));
                colors.Add(color);
            }

            for (int i = 0; i < segments; i++)
            {
                indices.Add(centerIdx);
                indices.Add(centerIdx + i + 2);
                indices.Add(centerIdx + i + 1);
            }
        }

        private static void AddCircleRingUv(
            List<Vector3> verts, List<Vector2> uvs, List<Color32> colors, List<int> indices,
            float cx, float cz, float radius, float halfW, float y, int segments, Color32 color, float uvPerUnit)
        {
            float rIn = Mathf.Max(0.02f, radius - halfW);
            float rOut = radius + halfW;
            float circum = 2f * Mathf.PI * radius;
            float step = Mathf.PI * 2f / segments;

            int startV = verts.Count;
            for (int i = 0; i <= segments; i++)
            {
                float t = (float)i / segments;
                float a = i * step;
                float ca = Mathf.Cos(a);
                float sa = Mathf.Sin(a);
                float u = t * circum * uvPerUnit;

                verts.Add(new Vector3(cx + ca * rIn, y, cz + sa * rIn));
                verts.Add(new Vector3(cx + ca * rOut, y, cz + sa * rOut));
                uvs.Add(new Vector2(u, 0f));
                uvs.Add(new Vector2(u, 1f));
                colors.Add(color);
                colors.Add(color);
            }

            for (int i = 0; i < segments; i++)
            {
                int b = startV + i * 2;
                indices.Add(b); indices.Add(b + 1); indices.Add(b + 3);
                indices.Add(b); indices.Add(b + 3); indices.Add(b + 2);
            }
        }

        private static void AddRectOutlineUv(
            List<Vector3> verts, List<Vector2> uvs, List<Color32> colors, List<int> indices,
            float x0, float z0, float x1, float z1, float halfW, float y, Color32 color, float uvPerUnit)
        {
            AddSegmentUv(verts, uvs, colors, indices, x0, z0, x1, z0, halfW, y, color, uvPerUnit);
            AddSegmentUv(verts, uvs, colors, indices, x1, z0, x1, z1, halfW, y, color, uvPerUnit);
            AddSegmentUv(verts, uvs, colors, indices, x1, z1, x0, z1, halfW, y, color, uvPerUnit);
            AddSegmentUv(verts, uvs, colors, indices, x0, z1, x0, z0, halfW, y, color, uvPerUnit);
        }

        private static void AddSegmentUv(
            List<Vector3> verts, List<Vector2> uvs, List<Color32> colors, List<int> indices,
            float x0, float z0, float x1, float z1, float halfW, float y, Color32 color, float uvPerUnit)
        {
            float dx = x1 - x0;
            float dz = z1 - z0;
            float len = Mathf.Sqrt(dx * dx + dz * dz);
            if (len < 1e-5f) return;
            float px = -dz / len * halfW;
            float pz = dx / len * halfW;
            float u1 = len * uvPerUnit;

            int v = verts.Count;
            verts.Add(new Vector3(x0 - px, y, z0 - pz));
            verts.Add(new Vector3(x0 + px, y, z0 + pz));
            verts.Add(new Vector3(x1 + px, y, z1 + pz));
            verts.Add(new Vector3(x1 - px, y, z1 - pz));

            uvs.Add(new Vector2(0f, 0f));
            uvs.Add(new Vector2(0f, 1f));
            uvs.Add(new Vector2(u1, 1f));
            uvs.Add(new Vector2(u1, 0f));

            colors.Add(color); colors.Add(color); colors.Add(color); colors.Add(color);

            indices.Add(v); indices.Add(v + 1); indices.Add(v + 2);
            indices.Add(v); indices.Add(v + 2); indices.Add(v + 3);
        }

        private static void AddCircleGlow(
            List<Vector3> verts, List<Color32> colors, List<int> indices,
            float cx, float cz, float rIn, float rOut, float y, int segments, Color32 innerCol, Color32 outerCol)
        {
            float step = Mathf.PI * 2f / segments;
            int startV = verts.Count;
            for (int i = 0; i <= segments; i++)
            {
                float a = i * step;
                float ca = Mathf.Cos(a);
                float sa = Mathf.Sin(a);
                verts.Add(new Vector3(cx + ca * rIn, y, cz + sa * rIn));
                verts.Add(new Vector3(cx + ca * rOut, y, cz + sa * rOut));
                colors.Add(innerCol);
                colors.Add(outerCol);
            }

            for (int i = 0; i < segments; i++)
            {
                int b = startV + i * 2;
                indices.Add(b); indices.Add(b + 1); indices.Add(b + 3);
                indices.Add(b); indices.Add(b + 3); indices.Add(b + 2);
            }
        }

        private static void AddRectGlow(
            List<Vector3> verts, List<Color32> colors, List<int> indices,
            float x0, float z0, float x1, float z1, float w, float y, Color32 innerCol, Color32 outerCol)
        {
            int v = verts.Count;
            // 4 inner corners (0..3), 4 outer corners (4..7)
            verts.Add(new Vector3(x0, y, z0));
            verts.Add(new Vector3(x0, y, z1));
            verts.Add(new Vector3(x1, y, z1));
            verts.Add(new Vector3(x1, y, z0));

            verts.Add(new Vector3(x0 - w, y, z0 - w));
            verts.Add(new Vector3(x0 - w, y, z1 + w));
            verts.Add(new Vector3(x1 + w, y, z1 + w));
            verts.Add(new Vector3(x1 + w, y, z0 - w));

            for (int i = 0; i < 4; i++) colors.Add(innerCol);
            for (int i = 0; i < 4; i++) colors.Add(outerCol);

            for (int i = 0; i < 4; i++)
            {
                int next = (i + 1) & 3;
                indices.Add(v + i); indices.Add(v + 4 + i); indices.Add(v + 4 + next);
                indices.Add(v + i); indices.Add(v + 4 + next); indices.Add(v + next);
            }
        }

        private static Mesh FinalizeMesh(
            string name, List<Vector3> verts, List<Vector2> uvs, List<Color32> colors, List<int> indices)
        {
            var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(verts);
            if (uvs != null) mesh.SetUVs(0, uvs);
            mesh.SetColors(colors);
            mesh.SetTriangles(indices, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
