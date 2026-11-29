using System.Collections.Generic;
using AirSketch.Sim.City;
using AirSketch.Sim.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace AirSketch.View
{
    /// <summary>
    /// Pure C# mesh builder converting <see cref="CityData"/> into a single combined
    /// vertex-coloured <see cref="Mesh"/>.
    ///
    /// Coordinate convention:
    /// Map cell coordinates <c>Vec2(x, y)</c> map directly to local world <c>(x, 0, y)</c>
    /// (1 cell = 1 Unity unit). Ground plane is <c>Y = 0</c>.
    /// </summary>
    public static class CityMeshBuilder
    {
        private static readonly Color32 GroundColor = new Color32(246, 236, 216, 255);
        private static readonly Color32 BuildingTopColor = new Color32(62, 74, 92, 255);
        private static readonly Color32 BuildingSideXColor = new Color32(45, 55, 70, 255);
        private static readonly Color32 BuildingSideZColor = new Color32(34, 42, 54, 255);
        private static readonly Color32 ZoneColor = new Color32(255, 77, 77, 255);

        private static readonly Color32[] DroneColors =
        {
            new Color32(59, 108, 255, 255), // Drone 0: blue
            new Color32(46, 212, 122, 255), // Drone 1: green
            new Color32(255, 176, 32, 255), // Drone 2: amber
        };

        private static readonly Color32 GoalCenterColor = new Color32(255, 246, 229, 255);

        public static Mesh Build(CityData city)
        {
            var verts = new List<Vector3>(2048);
            var colors = new List<Color32>(2048);
            var indices = new List<int>(4096);

            // 1. Ground plane [0, MapSize.X] x [0, MapSize.Y] at Y = -0.02
            AddQuadXZ(verts, colors, indices,
                0f, 0f, city.MapSize.X, city.MapSize.Y, -0.02f, GroundColor);

            // 2. Extruded buildings
            if (city.Buildings != null)
            {
                for (int i = 0; i < city.Buildings.Count; i++)
                {
                    RectF b = city.Buildings[i];
                    float height = 1.6f + ((i * 7 + (int)(b.Min.X * 3f)) & 3) * 0.65f;
                    AddExtrudedBox(verts, colors, indices, b.Min.X, b.Min.Y, b.Max.X, b.Max.Y, height);
                }
            }

            // 3. No-fly zones (flat discs or rect quads at Y = 0.03)
            if (city.Zones != null)
            {
                for (int i = 0; i < city.Zones.Count; i++)
                {
                    NoFlyZone z = city.Zones[i];
                    if (z.IsCircle)
                    {
                        AddDiscXZ(verts, colors, indices, z.Center.X, z.Center.Y, z.Radius, 0.03f, 24, ZoneColor);
                    }
                    else
                    {
                        AddQuadXZ(verts, colors, indices,
                            z.Rect.Min.X, z.Rect.Min.Y, z.Rect.Max.X, z.Rect.Max.Y, 0.03f, ZoneColor);
                    }
                }
            }

            // 4. Start and Goal pads per drone (at Y = 0.05)
            if (city.Drones != null)
            {
                for (int i = 0; i < city.Drones.Count; i++)
                {
                    DroneSpec d = city.Drones[i];
                    Color32 c = DroneColors[i % DroneColors.Length];
                    AddDiscXZ(verts, colors, indices, d.Start.Center.X, d.Start.Center.Y, d.Start.Radius, 0.05f, 24, c);
                    AddDiscXZ(verts, colors, indices, d.Goal.Center.X, d.Goal.Center.Y, d.Goal.Radius, 0.05f, 24, c);
                    AddDiscXZ(verts, colors, indices, d.Goal.Center.X, d.Goal.Center.Y, d.Goal.Radius * 0.45f, 0.06f, 16, GoalCenterColor);
                }
            }

            var mesh = new Mesh
            {
                name = "CityMesh",
                indexFormat = IndexFormat.UInt32
            };
            mesh.SetVertices(verts);
            mesh.SetColors(colors);
            mesh.SetTriangles(indices, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        public static Material CreateVertexColorMaterial()
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                ?? Shader.Find("Sprites/Default")
                ?? Shader.Find("Universal Render Pipeline/Unlit")
                ?? Shader.Find("Unlit/Color");

            var mat = new Material(shader) { name = "CityVertexColorMat" };
            if (mat.HasProperty("_BaseColor"))
                mat.SetColor("_BaseColor", Color.white);
            if (mat.HasProperty("_Color"))
                mat.SetColor("_Color", Color.white);
            return mat;
        }

        private static void AddQuadXZ(
            List<Vector3> verts,
            List<Color32> colors,
            List<int> indices,
            float x0, float z0, float x1, float z1, float y, Color32 color)
        {
            int v = verts.Count;
            verts.Add(new Vector3(x0, y, z0));
            verts.Add(new Vector3(x0, y, z1));
            verts.Add(new Vector3(x1, y, z1));
            verts.Add(new Vector3(x1, y, z0));

            colors.Add(color);
            colors.Add(color);
            colors.Add(color);
            colors.Add(color);

            indices.Add(v); indices.Add(v + 1); indices.Add(v + 2);
            indices.Add(v); indices.Add(v + 2); indices.Add(v + 3);
        }

        private static void AddExtrudedBox(
            List<Vector3> verts,
            List<Color32> colors,
            List<int> indices,
            float x0, float z0, float x1, float z1, float h)
        {
            // Top face
            AddQuadXZ(verts, colors, indices, x0, z0, x1, z1, h, BuildingTopColor);

            // -Z face
            AddFace(verts, colors, indices,
                new Vector3(x0, 0f, z0), new Vector3(x0, h, z0),
                new Vector3(x1, h, z0), new Vector3(x1, 0f, z0), BuildingSideZColor);
            // +Z face
            AddFace(verts, colors, indices,
                new Vector3(x1, 0f, z1), new Vector3(x1, h, z1),
                new Vector3(x0, h, z1), new Vector3(x0, 0f, z1), BuildingSideZColor);
            // -X face
            AddFace(verts, colors, indices,
                new Vector3(x0, 0f, z1), new Vector3(x0, h, z1),
                new Vector3(x0, h, z0), new Vector3(x0, 0f, z0), BuildingSideXColor);
            // +X face
            AddFace(verts, colors, indices,
                new Vector3(x1, 0f, z0), new Vector3(x1, h, z0),
                new Vector3(x1, h, z1), new Vector3(x1, 0f, z1), BuildingSideXColor);
        }

        private static void AddFace(
            List<Vector3> verts,
            List<Color32> colors,
            List<int> indices,
            Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Color32 color)
        {
            int v = verts.Count;
            verts.Add(p0);
            verts.Add(p1);
            verts.Add(p2);
            verts.Add(p3);

            colors.Add(color);
            colors.Add(color);
            colors.Add(color);
            colors.Add(color);

            indices.Add(v); indices.Add(v + 1); indices.Add(v + 2);
            indices.Add(v); indices.Add(v + 2); indices.Add(v + 3);
        }

        private static void AddDiscXZ(
            List<Vector3> verts,
            List<Color32> colors,
            List<int> indices,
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
    }
}
