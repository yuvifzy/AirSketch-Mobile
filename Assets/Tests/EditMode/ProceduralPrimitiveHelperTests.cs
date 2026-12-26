using AirSketch.View;
using NUnit.Framework;
using UnityEngine;

namespace AirSketch.Tests.EditMode
{
    [TestFixture]
    public class ProceduralPrimitiveHelperTests
    {
        [Test]
        public void CreateSphere_HasMeshFilterAndMeshRenderer_AndNoCollider()
        {
            GameObject go = ProceduralPrimitiveHelper.CreateSphere("TestMarker");
            try
            {
                var filter = go.GetComponent<MeshFilter>();
                var renderer = go.GetComponent<MeshRenderer>();
                var collider = go.GetComponent<Collider>();

                Assert.That(filter, Is.Not.Null);
                Assert.That(filter.sharedMesh, Is.Not.Null);
                Assert.That(filter.sharedMesh.vertexCount, Is.GreaterThan(0));
                Assert.That(renderer, Is.Not.Null);
                Assert.That(collider, Is.Null);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
    }
}
