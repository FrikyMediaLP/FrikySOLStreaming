using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace FrikySOLStreaming
{
    // A terrain mesh with Mercator coordinates, shared by every imagery layer.
    internal class TileMesh
    {
        // To prevent z-fighting we add extra depth seperation to the tiles
        private const float DepthBias = 1f / 16384f;

        internal readonly Mesh Source;
        internal readonly MeshRenderer Renderer;
        internal readonly Vector3d Center;
        internal readonly PQS.EdgeState Edges;
        internal Vector2d Origin;
        internal Vector2 Min;
        internal Vector2 Max;
        internal int LastFrame;

        private readonly Mesh overlay;
        private Material[] materials = System.Array.Empty<Material>();

        internal TileMesh(PQ quad, Mesh overlay)
        {
            Source = quad.mesh;
            Center = quad.positionPlanetRelative;
            Edges = quad.edgeState;
            this.overlay = overlay;

            // A persistent renderer lets Unity track the ground's motion between frames for TAA.
            var surface = new GameObject("FrikySOLStreaming");
            surface.hideFlags = HideFlags.DontSave;
            surface.layer = quad.gameObject.layer;
            surface.transform.SetParent(quad.meshRenderer.transform, false);
            surface.transform.localScale = Vector3.one * (1f - DepthBias);
            surface.AddComponent<MeshFilter>().sharedMesh = overlay;

            Renderer = surface.AddComponent<MeshRenderer>();
            Renderer.enabled = false;
            Renderer.motionVectorGenerationMode = MotionVectorGenerationMode.Object;
            Renderer.shadowCastingMode = ShadowCastingMode.Off;
            Renderer.receiveShadows = true;
        }

        internal void SetLayers(List<Material> layers, List<MaterialPropertyBlock> properties, Vector3 cameraPosition)
        {
            // Scale towards the camera so the imagery stays on the same screen pixels.
            if (layers.Count > 0)
            {
                var surface = Renderer.transform;
                var localCamera = surface.parent.InverseTransformPoint(cameraPosition);
                surface.localPosition = Vector3.Lerp((Vector3)Center * 0.2f, localCamera, DepthBias);
            }

            // Each material draws the same terrain mesh with its own imagery and UV transform.
            bool changed = materials.Length != layers.Count;
            if (changed) materials = new Material[layers.Count];
            for (int i = 0; i < layers.Count; i++)
            {
                if (materials[i] == layers[i]) continue;
                materials[i] = layers[i];
                changed = true;
            }

            if (changed)
            {
                Renderer.sharedMaterials = materials;
                Renderer.enabled = materials.Length > 0;
            }

            for (int i = 0; i < layers.Count; i++) {
                Renderer.SetPropertyBlock(properties[i], i);
            }
        }

        internal void Clear()
        {
            if (Renderer != null)
            {
                Renderer.enabled = false;
                Object.Destroy(Renderer.gameObject);
            }

            Object.Destroy(overlay);
        }
    }
}
