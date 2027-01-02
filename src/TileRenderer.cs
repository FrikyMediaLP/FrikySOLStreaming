using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace FrikySOLStreaming
{
    internal class TileRenderer
    {
        private const int MeshBudgetMs = 2;
        private readonly Dictionary<PQ, TileMesh> meshes = new Dictionary<PQ, TileMesh>();
        private readonly List<PQ> unused = new List<PQ>();
        private readonly List<Vector3> vertices = new List<Vector3>();
        private readonly List<Vector2> uv = new List<Vector2>();
        private readonly Stopwatch buildTime = new Stopwatch();
        private MaterialPropertyBlock properties;
        private Vector3d center;
        private Vector3d sunDirection;
        private double radius;

        internal void Draw(Vessel vessel, WebMercator provider, List<TileLayer> layers, double horizon)
        {
            var body = vessel.mainBody;
            var terrain = body.pqsController;
            var sun = Planetarium.fetch?.Sun;
            if (terrain == null || !terrain.isActive || terrain.quads == null || sun == null) return;

            if (properties == null) properties = new MaterialPropertyBlock();

            center = body.GetRelSurfaceNVector(vessel.latitude, vessel.longitude);
            sunDirection = body.GetRelSurfacePosition(sun.position).normalized;
            radius = horizon;
            buildTime.Reset();

            foreach (var quad in terrain.quads) {
                DrawQuad(quad, body, provider, layers);
            }

            foreach (var entry in meshes)
            {
                if (entry.Value.LastFrame != Time.frameCount) {
                    unused.Add(entry.Key);
                }
            }

            foreach (var quad in unused)
            {
                Object.Destroy(meshes[quad].Overlay);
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

            // KSP reuses quads and stitches their edges when neighbouring detail levels change.
            if (!meshes.TryGetValue(quad, out var cached) || cached.Source != quad.mesh ||
                cached.Center != quad.positionPlanetRelative || cached.Edges != quad.edgeState)
            {
                if (buildTime.ElapsedMilliseconds >= MeshBudgetMs) return;

                buildTime.Start();
                if (cached != null) {
                    Object.Destroy(cached.Overlay);
                }

                cached = ProjectMesh(quad, body, provider);
                meshes[quad] = cached;
                buildTime.Stop();
            }

            cached.LastFrame = Time.frameCount;

            // Draw just above the ground, using the terrain's current floating-origin transform.
            var matrix = quad.meshRenderer.localToWorldMatrix * Matrix4x4.Translate((Vector3)quad.positionPlanetRelative * 0.2f);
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
                properties.Clear();
                properties.SetVector("_MainTex_ST", layer.TextureTransform(offset));
                var material = layer.GetMaterial(opacity, properties);
                Graphics.DrawMesh(cached.Overlay, matrix, material, quad.gameObject.layer, null, 0, properties, ShadowCastingMode.Off, receiveShadows: true);

                if (layer.Covers(min, max)) break;
            }
        }

        private TileMesh ProjectMesh(PQ quad, CelestialBody body, WebMercator provider)
        {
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
            mesh.SetUVs(0, uv);
            mesh.UploadMeshData(true);

            return new TileMesh
            {
                Source = quad.mesh,
                Overlay = mesh,
                Center = quad.positionPlanetRelative,
                Edges = quad.edgeState,
                Origin = origin,
                Min = min,
                Max = max
            };
        }

        internal void Clear()
        {
            foreach (var mesh in meshes.Values) {
                Object.Destroy(mesh.Overlay);
            }

            meshes.Clear();
        }
    }
}
