using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FrikySOLStreaming
{
    internal class TileRenderer
    {
        private const int MeshBudgetMs = 2;
        private readonly Dictionary<PQ, TileMesh> meshes = new Dictionary<PQ, TileMesh>();
        private readonly List<PQ> unused = new List<PQ>();
        private readonly List<(PQ Quad, float Opacity, TileMesh Fallback)> deferred = new List<(PQ, float, TileMesh)>();
        private readonly Plane[] view = new Plane[6];
        private readonly List<Vector3> vertices = new List<Vector3>();
        private readonly List<Vector2> uv = new List<Vector2>();
        private readonly Stopwatch buildTime = new Stopwatch();
        private readonly List<Material> materials = new List<Material>();
        private readonly List<MaterialPropertyBlock> properties = new List<MaterialPropertyBlock>();
        private bool hasCamera;
        private Vector3 cameraPosition;
        private Vector3d center;
        private Vector3d sunDirection;
        private double radius;

        internal void Draw(Vessel vessel, WebMercator provider, List<TileLayer> layers, double horizon)
        {
            var body = vessel.mainBody;
            var terrain = body.pqsController;
            var sun = Planetarium.fetch?.Sun;
            if (terrain == null || !terrain.isActive || terrain.quads == null || sun == null)
            {
                Clear();
                return;
            }

            var camera = FlightCamera.fetch != null ? FlightCamera.fetch.mainCamera : null;
            hasCamera = camera != null;
            if (hasCamera) GeometryUtility.CalculateFrustumPlanes(camera, view);
            cameraPosition = hasCamera ? camera.transform.position : vessel.transform.position;
            center = body.GetRelSurfaceNVector(vessel.latitude, vessel.longitude);
            sunDirection = body.GetRelSurfacePosition(sun.position).normalized;
            radius = horizon;
            buildTime.Reset();

            foreach (var quad in terrain.quads) {
                DrawQuad(quad, body, provider, layers);
            }

            // Spend the remaining budget on edge changes and patches outside the camera view.
            foreach (var patch in deferred)
            {
                if (buildTime.ElapsedMilliseconds < MeshBudgetMs) {
                    DrawLayers(RebuildMesh(patch.Quad, body, provider), layers, patch.Opacity);
                }
                else if (patch.Fallback != null) {
                    DrawLayers(patch.Fallback, layers, patch.Opacity);
                }
            }

            deferred.Clear();

            foreach (var entry in meshes)
            {
                if (entry.Value.LastFrame != Time.frameCount) {
                    unused.Add(entry.Key);
                }
            }

            foreach (var quad in unused)
            {
                meshes[quad].Clear();
                meshes.Remove(quad);
            }

            unused.Clear();
        }

        private void DrawQuad(PQ quad, CelestialBody body, WebMercator provider, List<TileLayer> layers)
        {
            if (quad == null) return;

            // Both radii are on the unit sphere. Skip whole branches of the terrain tree.
            double distance = radius + Math.Sqrt(2d) * quad.scalePlaneRelative;
            if ((quad.positionPlanetRelative - center).sqrMagnitude > distance * distance) return;

            if (quad.isSubdivided)
            {
                if (quad.subNodes == null) return;

                foreach (var child in quad.subNodes) {
                    DrawQuad(child, body, provider, layers);
                }

                return;
            }

            if (!quad.isVisible || !quad.isBuilt || quad.mesh == null || !quad.mesh.isReadable || quad.mesh.vertexCount == 0) return;
            if (quad.meshRenderer == null || !quad.meshRenderer.enabled) return;

            // The ground can be dark while the vessel is still in sunlight.
            // Fade from SOL to streamed imagery as the Sun rises from 0 to about 6 degrees.
            double sunHeight = Vector3d.Dot(quad.positionPlanetRelative, sunDirection);
            if (sunHeight <= 0d) return;
            float opacity = Mathf.SmoothStep(0f, 1f, (float)sunHeight / 0.1f);

            // An edge stitch can wait, but KSP also reuses quads for completely different locations.
            if (meshes.TryGetValue(quad, out var cached) && cached.Renderer != null &&
                cached.Source == quad.mesh && cached.Center == quad.positionPlanetRelative)
            {
                if (cached.Edges == quad.edgeState) {
                    DrawLayers(cached, layers, opacity);
                } else {
                    deferred.Add((quad, opacity, cached));
                }

                return;
            }

            if (buildTime.ElapsedMilliseconds >= MeshBudgetMs) return;
            if (hasCamera && !GeometryUtility.TestPlanesAABB(view, quad.meshRenderer.bounds))
            {
                deferred.Add((quad, opacity, null));
                return;
            }

            DrawLayers(RebuildMesh(quad, body, provider), layers, opacity);
        }

        private void DrawLayers(TileMesh cached, List<TileLayer> layers, float opacity)
        {
            cached.LastFrame = Time.frameCount;

            materials.Clear();
            foreach (var layer in layers)
            {
                if (layer.Count == 0) continue;

                double x = cached.Origin.x * layer.World - layer.Left;
                x -= Math.Round((x - layer.Size * 0.5d) / layer.World) * layer.World;
                var offset = new Vector2((float)x, (float)(cached.Origin.y * layer.World - layer.Bottom));
                var min = offset + cached.Min * layer.World;
                var max = offset + cached.Max * layer.World;
                if (max.x <= 0f || min.x >= layer.Size || max.y <= 0f || min.y >= layer.Size) continue;

                // Finer layers draw last. A missing tile leaves the coarser imagery visible.
                if (materials.Count == properties.Count) properties.Add(new MaterialPropertyBlock());
                var block = properties[materials.Count];
                block.Clear();
                block.SetVector("_MainTex_ST", layer.TextureTransform(offset));
                materials.Add(layer.GetMaterial(opacity, block));

                if (layer.Covers(min, max)) break;
            }

            cached.SetLayers(materials, properties, cameraPosition);
        }

        private TileMesh RebuildMesh(PQ quad, CelestialBody body, WebMercator provider)
        {
            buildTime.Start();
            quad.mesh.GetVertices(vertices);
            uv.Clear();

            var min = Vector2.positiveInfinity;
            var max = Vector2.negativeInfinity;
            var matrix = quad.meshRenderer.localToWorldMatrix;
            var origin = new Vector2d();

            foreach (var vertex in vertices)
            {
                var location = body.GetLatitudeAndLongitude(matrix.MultiplyPoint3x4(vertex), false);
                var point = provider.Project(location.x, location.y, 0);

                // Keep UVs relative to a nearby origin to preserve precision at high zoom.
                if (uv.Count == 0) {
                    origin = new Vector2d(point.X, 1d - point.Y);
                }

                double u = point.X - origin.x;
                var coord = new Vector2((float)(u - Math.Round(u)), (float)(1d - point.Y - origin.y));
                uv.Add(coord);

                min = Vector2.Min(min, coord);
                max = Vector2.Max(max, coord);
            }

            var mesh = Object.Instantiate(quad.mesh);
            if (mesh.subMeshCount > 1) mesh.subMeshCount = 1;
            mesh.SetUVs(0, uv);
            mesh.UploadMeshData(true);

            var replacement = new TileMesh(quad, mesh)
            {
                Origin = origin,
                Min = min,
                Max = max
            };

            if (meshes.TryGetValue(quad, out var previous)) previous.Clear();
            meshes[quad] = replacement;
            buildTime.Stop();
            return replacement;
        }

        internal void Clear()
        {
            foreach (var mesh in meshes.Values) {
                mesh.Clear();
            }

            meshes.Clear();
            deferred.Clear();
            materials.Clear();
            properties.Clear();
        }
    }
}
