using System;
using System.Numerics;
using System.Collections.Generic;
using DotRecast.Core.Numerics;
using DotRecast.Detour;
using DotRecast.Recast;
using DotRecast.Recast.Toolset.Builder;
using DotRecast.Recast.Toolset.Geom;


namespace NetLab
{
    /// <summary>Paths for creatures on a mesh built by Recast, the library most engines' path finding comes from.</summary>
    public sealed class Nav : INetLabNav
    {
        readonly DtNavMeshQuery _q;
        readonly IDtQueryFilter _f = new DtQueryDefaultFilter();
        List<long> _path = new();
        readonly DtStraightPath[] _corners = new DtStraightPath[32];

        public Nav(NetLabBox[] boxes)
        {
            var v = new List<float>(); var t = new List<int>();
            foreach (var b in boxes)
            {
                int at = v.Count / 3;
                var q = Solid.Turned(b.Pitch, b.Yaw);
                for (int i = 0; i < 8; i++)
                {
                    var p = (Vector3)b.Centre + Vector3.Transform(new Vector3((i & 1) != 0 ? b.Half.X : -b.Half.X, (i & 2) != 0 ? b.Half.Y : -b.Half.Y, (i & 4) != 0 ? b.Half.Z : -b.Half.Z), q);
                    v.Add(p.X); v.Add(p.Y); v.Add(p.Z);
                }
                foreach (int k in new[] { 0, 1, 3, 0, 3, 2, 4, 7, 5, 4, 6, 7, 0, 5, 1, 0, 4, 5, 2, 3, 7, 2, 7, 6, 0, 2, 6, 0, 6, 4, 1, 7, 3, 1, 5, 7 }) t.Add(at + k);
                // both windings: the box is solid whichever way a face points
                for (int k = t.Count - 36, e = t.Count; k < e; k += 3) { t.Add(t[k]); t.Add(t[k + 2]); t.Add(t[k + 1]); }
            }
            var geom = new DemoInputGeomProvider(v, t);
            var r = new SoloNavMeshBuilder().Build(geom, RcPartition.WATERSHED, 0.3f, 0.2f, 45f, 1.4f, 0.5f, 0.45f, 8, 20, 12f, 1.3f, 6, 6f, 1f, true, true, true, false);
            if (!r.Success) throw new Exception("no navigation mesh");
            _mesh = r.NavMesh; _q = new DtNavMeshQuery(_mesh);
        }

        readonly DtNavMesh _mesh;
        /// <summary>The same mesh for another thread; a query keeps notes while it searches.</summary>
        public Nav(Nav other) { _mesh = other._mesh; _q = new DtNavMeshQuery(_mesh); }

        static RcVec3f V(Vector3 v) => new(v.X, v.Y, v.Z);

        /// <summary>Corners from a to b; 0 when there is no way.</summary>
        public int Path(Vector3 a, Vector3 b, Vector3[] corners)
        {
            var ext = new RcVec3f(3f, 4f, 3f);
            _q.FindNearestPoly(V(a), ext, _f, out long ra, out var pa, out _);
            _q.FindNearestPoly(V(b), ext, _f, out long rb, out var pb, out _);
            if (ra == 0 || rb == 0) return 0;
            _q.FindPath(ra, rb, pa, pb, _f, ref _path, DtFindPathOption.NoOption);
            if (_path.Count == 0) return 0;
            _q.FindStraightPath(pa, pb, _path, _path.Count, _corners, out int n, corners.Length, 0);
            for (int i = 0; i < n; i++) { var c = _corners[i].pos; corners[i] = new Vector3(c.X, c.Y, c.Z); }
            return n;
        }
    }
}
