using System.Collections.Generic;
using AirSketch.Sim.Core;
using AirSketch.Sim.Scoring;
using UnityEngine;

namespace AirSketch.View
{
    /// <summary>
    /// Shared mesh builder for drone paths: smooth rounded-cap ribbon + soft glow underneath,
    /// evenly spaced direction chevrons, and hollow-circle waypoint nodes.
    /// Reuses caller-provided lists to guarantee zero per-frame allocations.
    /// </summary>
    public static class PathMeshBuilder
    {
        public static readonly Color32 EfficientColor = CityMeshBuilder.GreenColor; // #2ED47A
        public static readonly Color32 CostlyColor    = CityMeshBuilder.AmberColor; // #FFB020
        public static readonly Color32 FailingColor   = CityMeshBuilder.RedColor;   // #FF4D4D

        public static Color32 BandToColor(LivePathBand band)
        {
            return band switch
            {
                LivePathBand.Failing => FailingColor,
                LivePathBand.Costly => CostlyColor,
                _ => EfficientColor
            };
        }

        public static void BuildRibbonAndGlow(
            Mesh mesh,
            IReadOnlyList<Vec2> stroke,
            IReadOnlyList<LivePathBand> bands,
            Color32? overrideColor,
            float halfWidth,
            float y,
            List<Vector3> verts,
            List<Color32> colors,
            List<int> indices)
        {
            mesh.Clear();
            if (stroke == null || stroke.Count < 2)
                return;

            verts.Clear();
            colors.Clear();
            indices.Clear();

            float glowHalfWidth = halfWidth * 2.3f;
            float glowY = y - 0.015f;
            int segCount = stroke.Count - 1;

            // 1. Soft glow underneath (wider, center alpha ~72 -> edge alpha 0)
            for (int i = 0; i < segCount; i++)
            {
                Vec2 a = stroke[i];
                Vec2 b = stroke[i + 1];
                Vec2 d = b - a;
                float len = d.Length;
                if (len < 1e-6f) continue;

                Color32 baseCol = GetSegmentColor(i, bands, overrideColor);
                var centerCol = new Color32(baseCol.r, baseCol.g, baseCol.b, 72);
                var edgeCol = new Color32(baseCol.r, baseCol.g, baseCol.b, 0);

                Vec2 n = new Vec2(-d.Y / len, d.X / len) * glowHalfWidth;
                AddGlowSegment(verts, colors, indices, a, b, n, glowY, centerCol, edgeCol);
            }

            if (stroke.Count >= 2)
            {
                Color32 startCol = GetSegmentColor(0, bands, overrideColor);
                AddGlowCap(verts, colors, indices, stroke[0], glowHalfWidth, glowY,
                    new Color32(startCol.r, startCol.g, startCol.b, 64),
                    new Color32(startCol.r, startCol.g, startCol.b, 0));

                Color32 endCol = GetSegmentColor(segCount - 1, bands, overrideColor);
                AddGlowCap(verts, colors, indices, stroke[stroke.Count - 1], glowHalfWidth, glowY,
                    new Color32(endCol.r, endCol.g, endCol.b, 64),
                    new Color32(endCol.r, endCol.g, endCol.b, 0));
            }

            // 2. Core smooth ribbon + rounded caps/joins
            for (int i = 0; i < segCount; i++)
            {
                Vec2 a = stroke[i];
                Vec2 b = stroke[i + 1];
                Vec2 d = b - a;
                float len = d.Length;
                if (len < 1e-6f) continue;

                Color32 col = GetSegmentColor(i, bands, overrideColor);
                Vec2 perp = new Vec2(-d.Y / len, d.X / len) * halfWidth;

                int v = verts.Count;
                verts.Add(new Vector3(a.X - perp.X, y, a.Y - perp.Y));
                verts.Add(new Vector3(a.X + perp.X, y, a.Y + perp.Y));
                verts.Add(new Vector3(b.X + perp.X, y, b.Y + perp.Y));
                verts.Add(new Vector3(b.X - perp.X, y, b.Y - perp.Y));

                colors.Add(col); colors.Add(col); colors.Add(col); colors.Add(col);
                indices.Add(v); indices.Add(v + 1); indices.Add(v + 2);
                indices.Add(v); indices.Add(v + 2); indices.Add(v + 3);

                // Rounded join/cap disc at vertex a (and at b for last segment)
                AddCapDisc(verts, colors, indices, a, halfWidth, y + 0.001f, 10, col);
                if (i == segCount - 1)
                    AddCapDisc(verts, colors, indices, b, halfWidth, y + 0.001f, 10, col);
            }

            mesh.SetVertices(verts);
            mesh.SetColors(colors);
            mesh.SetTriangles(indices, 0);
        }

        public static void BuildChevrons(
            Mesh mesh,
            IReadOnlyList<Vec2> stroke,
            float spacingCells,
            float size,
            float y,
            Color32 color,
            List<Vector3> verts,
            List<Vector2> uvs,
            List<Color32> colors,
            List<int> indices)
        {
            mesh.Clear();
            if (stroke == null || stroke.Count < 2)
                return;

            verts.Clear();
            uvs.Clear();
            colors.Clear();
            indices.Clear();

            float half = size * 0.5f;
            float distSinceLast = spacingCells * 0.45f;

            for (int i = 0; i < stroke.Count - 1; i++)
            {
                Vec2 a = stroke[i];
                Vec2 b = stroke[i + 1];
                Vec2 d = b - a;
                float len = d.Length;
                if (len < 1e-5f) continue;

                Vec2 dir = d / len;
                Vec2 perp = new Vec2(-dir.Y, dir.X);

                float cursor = spacingCells - distSinceLast;
                while (cursor <= len)
                {
                    Vec2 p = a + dir * cursor;
                    AddRotatedQuad(verts, uvs, colors, indices, p, dir, perp, half, y, color);
                    cursor += spacingCells;
                }
                distSinceLast = len - (cursor - spacingCells);
            }

            if (verts.Count == 0) return;

            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(colors);
            mesh.SetTriangles(indices, 0);
        }

        public static void BuildWaypoints(
            Mesh mesh,
            IReadOnlyList<Vec2> stroke,
            float radius,
            float y,
            Color32 color,
            List<Vector3> verts,
            List<Vector2> uvs,
            List<Color32> colors,
            List<int> indices)
        {
            mesh.Clear();
            if (stroke == null || stroke.Count < 2)
                return;

            verts.Clear();
            uvs.Clear();
            colors.Clear();
            indices.Clear();

            for (int i = 0; i < stroke.Count; i++)
            {
                Vec2 p = stroke[i];
                int v = verts.Count;
                verts.Add(new Vector3(p.X - radius, y, p.Y - radius));
                verts.Add(new Vector3(p.X - radius, y, p.Y + radius));
                verts.Add(new Vector3(p.X + radius, y, p.Y + radius));
                verts.Add(new Vector3(p.X + radius, y, p.Y - radius));

                uvs.Add(new Vector2(0f, 0f));
                uvs.Add(new Vector2(0f, 1f));
                uvs.Add(new Vector2(1f, 1f));
                uvs.Add(new Vector2(1f, 0f));

                colors.Add(color); colors.Add(color); colors.Add(color); colors.Add(color);
                indices.Add(v); indices.Add(v + 1); indices.Add(v + 2);
                indices.Add(v); indices.Add(v + 2); indices.Add(v + 3);
            }

            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(colors);
            mesh.SetTriangles(indices, 0);
        }

        public static void BuildDashedSegment(
            Mesh mesh,
            Vec2 a,
            Vec2 b,
            float halfWidth,
            float y,
            Color32 color,
            float repeatsPerCell,
            List<Vector3> verts,
            List<Vector2> uvs,
            List<Color32> colors,
            List<int> indices)
        {
            mesh.Clear();
            Vec2 d = b - a;
            float len = d.Length;
            if (len < 0.05f) return;

            verts.Clear();
            uvs.Clear();
            colors.Clear();
            indices.Clear();

            Vec2 perp = new Vec2(-d.Y / len, d.X / len) * halfWidth;
            float u1 = len * repeatsPerCell;

            verts.Add(new Vector3(a.X - perp.X, y, a.Y - perp.Y));
            verts.Add(new Vector3(a.X + perp.X, y, a.Y + perp.Y));
            verts.Add(new Vector3(b.X + perp.X, y, b.Y + perp.Y));
            verts.Add(new Vector3(b.X - perp.X, y, b.Y - perp.Y));

            uvs.Add(new Vector2(0f, 0f));
            uvs.Add(new Vector2(0f, 1f));
            uvs.Add(new Vector2(u1, 1f));
            uvs.Add(new Vector2(u1, 0f));

            colors.Add(color); colors.Add(color); colors.Add(color); colors.Add(color);
            indices.Add(0); indices.Add(1); indices.Add(2);
            indices.Add(0); indices.Add(2); indices.Add(3);

            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(colors);
            mesh.SetTriangles(indices, 0);
        }

        private static Color32 GetSegmentColor(int segIndex, IReadOnlyList<LivePathBand> bands, Color32? overrideColor)
        {
            if (overrideColor.HasValue) return overrideColor.Value;
            if (bands != null && segIndex < bands.Count) return BandToColor(bands[segIndex]);
            return EfficientColor;
        }

        private static void AddGlowSegment(
            List<Vector3> verts, List<Color32> colors, List<int> indices,
            Vec2 a, Vec2 b, Vec2 n, float y, Color32 centerCol, Color32 edgeCol)
        {
            int v = verts.Count;
            // Left strip: a-n .. a .. b .. b-n
            verts.Add(new Vector3(a.X - n.X, y, a.Y - n.Y));
            verts.Add(new Vector3(a.X, y, a.Y));
            verts.Add(new Vector3(b.X, y, b.Y));
            verts.Add(new Vector3(b.X - n.X, y, b.Y - n.Y));
            // Right strip: a .. a+n .. b+n .. b
            verts.Add(new Vector3(a.X + n.X, y, a.Y + n.Y));
            verts.Add(new Vector3(b.X + n.X, y, b.Y + n.Y));

            colors.Add(edgeCol);
            colors.Add(centerCol);
            colors.Add(centerCol);
            colors.Add(edgeCol);
            colors.Add(edgeCol);
            colors.Add(edgeCol);

            indices.Add(v); indices.Add(v + 1); indices.Add(v + 2);
            indices.Add(v); indices.Add(v + 2); indices.Add(v + 3);

            indices.Add(v + 1); indices.Add(v + 4); indices.Add(v + 5);
            indices.Add(v + 1); indices.Add(v + 5); indices.Add(v + 2);
        }

        private static void AddGlowCap(
            List<Vector3> verts, List<Color32> colors, List<int> indices,
            Vec2 c, float radius, float y, Color32 centerCol, Color32 edgeCol)
        {
            const int segs = 12;
            int centerIdx = verts.Count;
            verts.Add(new Vector3(c.X, y, c.Y));
            colors.Add(centerCol);

            float step = Mathf.PI * 2f / segs;
            for (int i = 0; i <= segs; i++)
            {
                float a = i * step;
                verts.Add(new Vector3(c.X + Mathf.Cos(a) * radius, y, c.Y + Mathf.Sin(a) * radius));
                colors.Add(edgeCol);
            }

            for (int i = 0; i < segs; i++)
            {
                indices.Add(centerIdx);
                indices.Add(centerIdx + i + 2);
                indices.Add(centerIdx + i + 1);
            }
        }

        private static void AddCapDisc(
            List<Vector3> verts, List<Color32> colors, List<int> indices,
            Vec2 c, float radius, float y, int segs, Color32 col)
        {
            int centerIdx = verts.Count;
            verts.Add(new Vector3(c.X, y, c.Y));
            colors.Add(col);

            float step = Mathf.PI * 2f / segs;
            for (int i = 0; i <= segs; i++)
            {
                float a = i * step;
                verts.Add(new Vector3(c.X + Mathf.Cos(a) * radius, y, c.Y + Mathf.Sin(a) * radius));
                colors.Add(col);
            }

            for (int i = 0; i < segs; i++)
            {
                indices.Add(centerIdx);
                indices.Add(centerIdx + i + 2);
                indices.Add(centerIdx + i + 1);
            }
        }

        private static void AddRotatedQuad(
            List<Vector3> verts, List<Vector2> uvs, List<Color32> colors, List<int> indices,
            Vec2 c, Vec2 dir, Vec2 perp, float half, float y, Color32 col)
        {
            int v = verts.Count;
            Vec2 dx = dir * half;
            Vec2 dy = perp * half;

            verts.Add(new Vector3(c.X - dx.X - dy.X, y, c.Y - dx.Y - dy.Y));
            verts.Add(new Vector3(c.X - dx.X + dy.X, y, c.Y - dx.Y + dy.Y));
            verts.Add(new Vector3(c.X + dx.X + dy.X, y, c.Y + dx.Y + dy.Y));
            verts.Add(new Vector3(c.X + dx.X - dy.X, y, c.Y + dx.Y - dy.Y));

            uvs.Add(new Vector2(0f, 0f));
            uvs.Add(new Vector2(0f, 1f));
            uvs.Add(new Vector2(1f, 1f));
            uvs.Add(new Vector2(1f, 0f));

            colors.Add(col); colors.Add(col); colors.Add(col); colors.Add(col);
            indices.Add(v); indices.Add(v + 1); indices.Add(v + 2);
            indices.Add(v); indices.Add(v + 2); indices.Add(v + 3);
        }
    }
}
