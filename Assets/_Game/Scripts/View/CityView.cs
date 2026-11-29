using AirSketch.Sim.City;
using UnityEngine;

namespace AirSketch.View
{
    /// <summary>
    /// Renders a <see cref="CityData"/> as a single combined vertex-coloured <see cref="Mesh"/>.
    /// Map cell coordinates <c>(x, y)</c> map to local world <c>(x, 0, y)</c>.
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class CityView : MonoBehaviour
    {
        private MeshFilter _meshFilter;
        private MeshRenderer _meshRenderer;
        private Material _material;

        public void Build(CityData city)
        {
            if (_meshFilter == null) _meshFilter = GetComponent<MeshFilter>();
            if (_meshRenderer == null) _meshRenderer = GetComponent<MeshRenderer>();

            if (_material == null)
                _material = CityMeshBuilder.CreateVertexColorMaterial();

            if (_meshFilter.sharedMesh != null)
                Destroy(_meshFilter.sharedMesh);

            _meshFilter.sharedMesh = CityMeshBuilder.Build(city);
            _meshRenderer.sharedMaterial = _material;
        }

        private void OnDestroy()
        {
            if (_meshFilter != null && _meshFilter.sharedMesh != null)
                Destroy(_meshFilter.sharedMesh);
            if (_material != null)
                Destroy(_material);
        }
    }
}
