using UnityEngine;

namespace FrikySOLStreaming
{
    // A terrain mesh with Mercator coordinates, shared by every imagery layer.
    internal class TileMesh
    {
        internal Mesh Source;
        internal Mesh Overlay;
        internal Vector3d Center;
        internal PQS.EdgeState Edges;
        internal Vector2d Origin;
        internal Vector2 Min;
        internal Vector2 Max;
        internal int LastFrame;
    }
}
