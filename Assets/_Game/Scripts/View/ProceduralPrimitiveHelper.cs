using UnityEngine;

namespace AirSketch.View
{
    /// <summary>
    /// Creates simple procedural mesh GameObjects without Physics colliders so builds
    /// with the Physics module stripped never fail on <c>GameObject.CreatePrimitive</c>.
    /// </summary>
    public static class ProceduralPrimitiveHelper
    {
        public const float DefaultSphereRadius = 0.5f;
        public const int DefaultLongitudeSegments = 12;
        public const int DefaultLatitudeSegments = 8;

        private static Mesh _cachedDefaultSphereMesh;

        /// <summary>
        /// Creates a sphere GameObject with <see cref="MeshFilter"/> and <see cref="MeshRenderer"/>
        /// and no <see cref="Collider"/>.
        /// </summary>
        public static GameObject CreateSphere(
            string name = "Sphere",
            float radius = DefaultSphereRadius,
            int longitudeSegments = DefaultLongitudeSegments,
            int latitudeSegments = DefaultLatitudeSegments,
            Material material = null)
        {
            var go = new GameObject(string.IsNullOrEmpty(name) ? "Sphere" : name);
            var filter = go.AddComponent<MeshFilter>();
            var renderer = go.AddComponent<MeshRenderer>();

            filter.sharedMesh = GetOrCreateSphereMesh(radius, longitudeSegments, latitudeSegments);
            if (material != null)
                renderer.sharedMaterial = material;

            return go;
        }

        private static Mesh GetOrCreateSphereMesh(
            float radius, int longitudeSegments, int latitudeSegments)
        {
            if (Mathf.Approximately(radius, DefaultSphereRadius) &&
                longitudeSegments == DefaultLongitudeSegments &&
                latitudeSegments == DefaultLatitudeSegments)
            {
                if (_cachedDefaultSphereMesh == null)
                    _cachedDefaultSphereMesh = BuildSphereMesh(
                        DefaultSphereRadius, DefaultLongitudeSegments, DefaultLatitudeSegments);
                return _cachedDefaultSphereMesh;
            }

            return BuildSphereMesh(radius, longitudeSegments, latitudeSegments);
        }

        private static Mesh BuildSphereMesh(
            float radius, int longitudeSegments, int latitudeSegments)
        {
            int lonSegs = Mathf.Max(3, longitudeSegments);
            int latSegs = Mathf.Max(2, latitudeSegments);
            float r = Mathf.Max(0.0001f, radius);

            int vertCount = (latSegs + 1) * (lonSegs + 1);
            var vertices = new Vector3[vertCount];
            var normals = new Vector3[vertCount];
            var uvs = new Vector2[vertCount];
            var triangles = new int[latSegs * lonSegs * 6];

            int v = 0;
            for (int lat = 0; lat <= latSegs; lat++)
            {
                float theta = lat * Mathf.PI / latSegs;
                float sinTheta = Mathf.Sin(theta);
                float cosTheta = Mathf.Cos(theta);

                for (int lon = 0; lon <= lonSegs; lon++)
                {
                    float phi = lon * 2f * Mathf.PI / lonSegs;
                    float x = Mathf.Cos(phi) * sinTheta;
                    float z = Mathf.Sin(phi) * sinTheta;
                    var normal = new Vector3(x, cosTheta, z);

                    normals[v] = normal;
                    vertices[v] = normal * r;
                    uvs[v] = new Vector2((float)lon / lonSegs, 1f - (float)lat / latSegs);
                    v++;
                }
            }

            int t = 0;
            int stride = lonSegs + 1;
            for (int lat = 0; lat < latSegs; lat++)
            {
                for (int lon = 0; lon < lonSegs; lon++)
                {
                    int a = lat * stride + lon;
                    int b = a + stride;
                    int c = a + 1;
                    int d = b + 1;

                    triangles[t++] = a;
                    triangles[t++] = c;
                    triangles[t++] = b;

                    triangles[t++] = c;
                    triangles[t++] = d;
                    triangles[t++] = b;
                }
            }

            var mesh = new Mesh { name = "ProceduralSphere" };
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
