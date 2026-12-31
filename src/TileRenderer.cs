using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace FrikySOLStreaming
{
    internal class TileRenderer
    {
        private readonly Dictionary<PQ, (Mesh Source, Vector3d Center, PQS.EdgeState Edges, Mesh Overlay)> meshes = new Dictionary<PQ, (Mesh, Vector3d, PQS.EdgeState, Mesh)>();
        private readonly List<Vector3> vertices = new List<Vector3>();
        private readonly List<Vector2> uv = new List<Vector2>();

        private Material material;
        private RenderTexture image;
        private Texture2D currentTexture;
        private Vector3d center;
        private double radius;

        internal void Draw(CelestialBody body, WebMercator provider, (int Zoom, int X, int Y) tile, Texture2D texture)
        {
            var terrain = body.pqsController;
            if (terrain == null || !terrain.isActive || terrain.quads == null) return;

            if (texture != currentTexture || image == null || !image.IsCreated())
            {
                ClearMeshes();
                SetTexture(texture);

                var location = provider.GetTileCenter(tile);
                center = body.GetRelSurfaceNVector(location.Latitude, location.Longitude);
                radius = Math.Sqrt(2d) * Math.PI / (1 << tile.Zoom);
            }

            foreach (var quad in terrain.quads) {
                DrawQuad(quad, body, provider, tile);
            }
        }

        private void DrawQuad(PQ quad, CelestialBody body, WebMercator provider, (int Zoom, int X, int Y) tile)
        {
            if (quad == null) return;

            // Both radii are on the unit sphere. Skip whole branches of the terrain tree.
            double distance = radius + Math.Sqrt(2d) * quad.scalePlaneRelative;
            if ((quad.positionPlanetRelative - center).sqrMagnitude > distance * distance) return;

            if (quad.isSubdivided)
            {
                if (quad.subNodes == null) return;

                foreach (var child in quad.subNodes) {
                    DrawQuad(child, body, provider, tile);
                }

                return;
            }

            if (!quad.isVisible || !quad.isBuilt || quad.mesh == null || !quad.mesh.isReadable || quad.mesh.vertexCount == 0) return;
            if (quad.meshRenderer == null || !quad.meshRenderer.enabled) return;

            // KSP reuses quads and stitches their edges when neighbouring detail levels change.
            if (!meshes.TryGetValue(quad, out var cached) || cached.Source != quad.mesh ||
                cached.Center != quad.positionPlanetRelative || cached.Edges != quad.edgeState)
            {
                if (cached.Overlay != null) Object.Destroy(cached.Overlay);

                var overlay = ProjectMesh(quad, body, provider, tile);
                cached = (quad.mesh, quad.positionPlanetRelative, quad.edgeState, overlay);

                meshes[quad] = cached;
            }

            if (cached.Overlay == null) return;

            // Draw just above the ground, using the terrain's current floating-origin transform.
            var matrix = quad.meshRenderer.localToWorldMatrix * Matrix4x4.Translate((Vector3)quad.positionPlanetRelative * 0.2f);
            Graphics.DrawMesh(cached.Overlay, matrix, material, quad.gameObject.layer, null, 0, null, ShadowCastingMode.Off);
        }

        private Mesh ProjectMesh(PQ quad, CelestialBody body, WebMercator provider, (int Zoom, int X, int Y) tile)
        {
            quad.mesh.GetVertices(vertices);
            uv.Clear();

            var min = Vector2.positiveInfinity;
            var max = Vector2.negativeInfinity;
            var matrix = quad.meshRenderer.localToWorldMatrix;
            int tilesPerSide = 1 << tile.Zoom;

            foreach (var vertex in vertices)
            {
                var location = body.GetLatitudeAndLongitude(matrix.MultiplyPoint3x4(vertex), false);
                var point = provider.Project(location.x, location.y, tile.Zoom);

                // Use the nearest copy across the date line. Unity's V axis points north.
                double u = point.X - tile.X;
                u -= Math.Round((u - 0.5d) / tilesPerSide) * tilesPerSide;

                var coord = new Vector2((float)u, (float)(1d - (point.Y - tile.Y)));
                uv.Add(coord);

                min = Vector2.Min(min, coord);
                max = Vector2.Max(max, coord);
            }

            if (max.x <= 0f || min.x >= 1f || max.y <= 0f || min.y >= 1f) return null;

            var mesh = Object.Instantiate(quad.mesh);
            mesh.SetUVs(0, uv);
            mesh.UploadMeshData(true);

            return mesh;
        }

        private void SetTexture(Texture2D texture)
        {
            if (material == null) {
                material = new Material(Shader.Find("Legacy Shaders/Transparent/Cutout/Diffuse"));
            }

            // A transparent one-pixel border clips the overlay to the tile on partial quads.
            int size = texture.width;
            if (image == null || image.width != size + 2)
            {
                if (image != null) Object.Destroy(image);
                image = new RenderTexture(size + 2, size + 2, 0, RenderTextureFormat.ARGB32);
                image.wrapMode = TextureWrapMode.Clamp;
                material.mainTexture = image;
                material.mainTextureScale = Vector2.one * size / image.width;
                material.mainTextureOffset = Vector2.one / image.width;
            }

            var previous = RenderTexture.active;
            var temp = RenderTexture.GetTemporary(size, size, 0, RenderTextureFormat.ARGB32);
            try
            {
                Graphics.Blit(texture, temp);
                RenderTexture.active = image;
                GL.Clear(false, true, Color.clear);
                Graphics.CopyTexture(temp, 0, 0, 0, 0, size, size, image, 0, 0, 1, 1);
                currentTexture = texture;
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(temp);
            }
        }

        private void ClearMeshes()
        {
            foreach (var mesh in meshes.Values) {
                Object.Destroy(mesh.Overlay);
            }

            meshes.Clear();
        }

        internal void Clear()
        {
            ClearMeshes();
            if (material != null) Object.Destroy(material);
            if (image != null) Object.Destroy(image);

            currentTexture = null;
        }
    }
}
