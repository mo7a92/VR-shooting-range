using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace VRRange.Editor
{
    /// <summary>Builds simple, properly UV-mapped meshes (box / cylinder / quad) and stores them as assets so scenes reference persistent data.</summary>
    public static class EditorMeshUtil
    {
        static readonly Dictionary<string, Mesh> s_Cache = new Dictionary<string, Mesh>();
        public static void ResetCache() => s_Cache.Clear();

        /// <summary>
        /// Box with world-size based UV tiling (texelsPerMetre) so textures do not stretch. Large faces are subdivided
        /// (about one vertex per metre) so per-vertex additional lights (the Quest preset) light walls and floors
        /// visibly, and a lightmap UV set is generated for baking.
        /// </summary>
        public static Mesh Box(string name, Vector3 size, float uvPerMetre = 1f, float maxQuadSize = 1f)
        {
            string path = $"{RangePaths.Meshes}/{name}.asset";
            if (s_Cache.TryGetValue(path, out var cached) && cached != null) return cached;
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            bool create = mesh == null;
            if (create) mesh = new Mesh();
            mesh.name = name;
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            Vector3 h = size * 0.5f;
            void Face(Vector3 normal, Vector3 up, Vector3 right, float w, float hgt)
            {
                int sx = Mathf.Clamp(Mathf.CeilToInt(w / Mathf.Max(0.05f, maxQuadSize)), 1, 48), sy = Mathf.Clamp(Mathf.CeilToInt(hgt / Mathf.Max(0.05f, maxQuadSize)), 1, 48);
                int b = v.Count;
                Vector3 c = Vector3.Scale(normal, h);
                Vector3 origin = c - right * w * 0.5f - up * hgt * 0.5f;
                for (int j = 0; j <= sy; j++)
                    for (int i = 0; i <= sx; i++)
                    {
                        float fx = (float)i / sx, fy = (float)j / sy;
                        v.Add(origin + right * (w * fx) + up * (hgt * fy)); n.Add(normal);
                        uv.Add(new Vector2(w * uvPerMetre * fx, hgt * uvPerMetre * fy));
                    }
                for (int j = 0; j < sy; j++)
                    for (int i = 0; i < sx; i++)
                    {
                        int a = b + j * (sx + 1) + i, bb = a + 1, cc = a + sx + 1, d = cc + 1;
                        t.AddRange(new[] { a, cc, bb, bb, cc, d });
                    }
            }
            Face(Vector3.forward, Vector3.up, Vector3.left, size.x, size.y);
            Face(Vector3.back, Vector3.up, Vector3.right, size.x, size.y);
            Face(Vector3.right, Vector3.up, Vector3.forward, size.z, size.y);
            Face(Vector3.left, Vector3.up, Vector3.back, size.z, size.y);
            Face(Vector3.up, Vector3.forward, Vector3.right, size.x, size.z);
            Face(Vector3.down, Vector3.back, Vector3.right, size.x, size.z);
            mesh.Clear();
            if (v.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv); mesh.SetTriangles(t, 0);
            mesh.RecalculateTangents(); mesh.RecalculateBounds();
            LightmapUVs(mesh);
            Save(mesh, path, create); s_Cache[path] = mesh;
            return mesh;
        }

        /// <summary>Non-overlapping UV2 for lightmaps (the tiled UV0 of boxes/cylinders overlaps between faces).</summary>
        static void LightmapUVs(Mesh mesh)
        {
            try { Unwrapping.GenerateSecondaryUVSet(mesh, new UnwrapParam { angleError = 8f, areaError = 15f, hardAngle = 88f, packMargin = 1f / 256f }); }
            catch (System.Exception e) { Debug.LogWarning($"[VRRange] lightmap UVs for {mesh.name} failed: {e.Message}"); }
        }

        /// <summary>Single-sided quad in the XY plane facing +Z... actually facing -Z (towards a viewer looking at +Z): normal = -Z.</summary>
        public static Mesh Quad(string name, float width, float height, bool normalPositiveZ = false)
        {
            string path = $"{RangePaths.Meshes}/{name}.asset";
            if (s_Cache.TryGetValue(path, out var cached) && cached != null) return cached;
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            bool create = mesh == null;
            if (create) mesh = new Mesh();
            mesh.name = name;
            float w = width * 0.5f, h = height * 0.5f;
            mesh.Clear();
            mesh.SetVertices(new List<Vector3> { new Vector3(-w, -h, 0), new Vector3(w, -h, 0), new Vector3(w, h, 0), new Vector3(-w, h, 0) });
            var nrm = normalPositiveZ ? Vector3.forward : Vector3.back;
            mesh.SetNormals(new List<Vector3> { nrm, nrm, nrm, nrm });
            mesh.SetUVs(0, new List<Vector2> { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) });
            mesh.SetTriangles(normalPositiveZ ? new[] { 0, 1, 2, 0, 2, 3 } : new[] { 0, 2, 1, 0, 3, 2 }, 0);
            mesh.SetUVs(1, new List<Vector2> { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) });
            mesh.RecalculateTangents(); mesh.RecalculateBounds();
            Save(mesh, path, create); s_Cache[path] = mesh;
            return mesh;
        }

        public static Mesh Cylinder(string name, float radius, float length, int segments = 16, bool alongZ = true)
        {
            string path = $"{RangePaths.Meshes}/{name}.asset";
            if (s_Cache.TryGetValue(path, out var cached) && cached != null) return cached;
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            bool create = mesh == null;
            if (create) mesh = new Mesh();
            mesh.name = name;
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            for (int i = 0; i <= segments; i++)
            {
                float a = Mathf.PI * 2f * i / segments; var rad = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                Vector3 p0 = rad * radius + Vector3.back * length * 0.5f, p1 = rad * radius + Vector3.forward * length * 0.5f;
                if (!alongZ) { p0 = new Vector3(p0.x, p0.z, p0.y); p1 = new Vector3(p1.x, p1.z, p1.y); rad = new Vector3(rad.x, rad.z, rad.y); }
                v.Add(p0); v.Add(p1); n.Add(rad); n.Add(rad);
                uv.Add(new Vector2((float)i / segments, 0)); uv.Add(new Vector2((float)i / segments, 1));
                if (i < segments) { int b = i * 2; t.AddRange(new[] { b, b + 1, b + 2, b + 1, b + 3, b + 2 }); }
            }
            // caps
            for (int side = 0; side < 2; side++)
            {
                Vector3 nrm = (side == 0 ? Vector3.back : Vector3.forward); Vector3 c = nrm * length * 0.5f;
                if (!alongZ) { nrm = new Vector3(nrm.x, nrm.z, nrm.y); c = new Vector3(c.x, c.z, c.y); }
                int center = v.Count; v.Add(c); n.Add(nrm); uv.Add(new Vector2(0.5f, 0.5f));
                for (int i = 0; i <= segments; i++)
                {
                    float a = Mathf.PI * 2f * i / segments; var rad = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                    Vector3 p = rad * radius + (alongZ ? c : Vector3.zero); if (!alongZ) p = new Vector3(rad.x * radius, c.y, rad.y * radius);
                    v.Add(p); n.Add(nrm); uv.Add(new Vector2(0.5f + rad.x * 0.5f, 0.5f + rad.y * 0.5f));
                    if (i < segments) { int k = center + 1 + i; if (side == 0) t.AddRange(new[] { center, k + 1, k }); else t.AddRange(new[] { center, k, k + 1 }); }
                }
            }
            mesh.Clear(); mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv); mesh.SetTriangles(t, 0);
            mesh.RecalculateTangents(); mesh.RecalculateBounds();
            LightmapUVs(mesh);
            Save(mesh, path, create); s_Cache[path] = mesh;
            return mesh;
        }

        /// <summary>Flat disc in the XY plane facing -Z (towards a viewer behind it), uv 0..1 across the diameter, +u to the viewer's right.</summary>
        public static Mesh Disc(string name, float radius, int segments = 48)
        {
            string path = $"{RangePaths.Meshes}/{name}.asset";
            if (s_Cache.TryGetValue(path, out var cached) && cached != null) return cached;
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            bool create = mesh == null;
            if (create) mesh = new Mesh();
            mesh.name = name;
            var v = new List<Vector3> { Vector3.zero }; var n = new List<Vector3> { Vector3.back }; var uv = new List<Vector2> { new Vector2(0.5f, 0.5f) }; var t = new List<int>();
            for (int i = 0; i <= segments; i++)
            {
                float a = Mathf.PI * 2f * i / segments; var rad = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                v.Add(rad * radius); n.Add(Vector3.back); uv.Add(new Vector2(0.5f + rad.x * 0.5f, 0.5f + rad.y * 0.5f));
                if (i < segments) { int k = 1 + i; t.AddRange(new[] { 0, k + 1, k }); }
            }
            mesh.Clear(); mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv); mesh.SetTriangles(t, 0);
            mesh.RecalculateTangents(); mesh.RecalculateBounds();
            Save(mesh, path, create); s_Cache[path] = mesh;
            return mesh;
        }

        /// <summary>
        /// Splits a mesh into two by connected pieces (vertices welded by position): every piece whose bounds centre, mapped by
        /// <paramref name="toRegion"/>, satisfies <paramref name="pick"/> goes to the second mesh. Submeshes are kept (same
        /// count in both), vertices are compacted. Both meshes are saved as assets. Returns the picked piece count.
        /// </summary>
        public static int SplitByPieces(Mesh source, Matrix4x4 toRegion, System.Func<Vector3, bool> pick, string restName, string pickedName, out Mesh rest, out Mesh picked)
        {
            var verts = source.vertices; int vc = verts.Length;
            // union-find over vertices; weld coincident positions (UV seams split vertices but not the surface)
            var parent = new int[vc]; for (int i = 0; i < vc; i++) parent[i] = i;
            int Find(int x) { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; }
            void Union(int a, int b) { a = Find(a); b = Find(b); if (a != b) parent[a] = b; }
            var weld = new Dictionary<Vector3Int, int>();
            for (int i = 0; i < vc; i++)
            {
                var key = Vector3Int.RoundToInt(verts[i] * 100000f);
                if (weld.TryGetValue(key, out int j)) Union(i, j); else weld[key] = i;
            }
            int subCount = source.subMeshCount;
            var tris = new int[subCount][];
            for (int s = 0; s < subCount; s++) { tris[s] = source.GetTriangles(s); for (int t = 0; t < tris[s].Length; t += 3) { Union(tris[s][t], tris[s][t + 1]); Union(tris[s][t], tris[s][t + 2]); } }
            var min = new Dictionary<int, Vector3>(); var max = new Dictionary<int, Vector3>();
            for (int i = 0; i < vc; i++)
            {
                int r = Find(i); var p = toRegion.MultiplyPoint3x4(verts[i]);
                if (!min.ContainsKey(r)) { min[r] = p; max[r] = p; } else { min[r] = Vector3.Min(min[r], p); max[r] = Vector3.Max(max[r], p); }
            }
            var pickedRoots = new HashSet<int>();
            foreach (var r in min.Keys) if (pick((min[r] + max[r]) * 0.5f)) pickedRoots.Add(r);
            rest = Build(restName, false); picked = Build(pickedName, true);
            return pickedRoots.Count;

            Mesh Build(string name, bool wantPicked)
            {
                var map = new Dictionary<int, int>(); var subs = new List<int>[subCount];
                for (int s = 0; s < subCount; s++)
                {
                    subs[s] = new List<int>();
                    var t = tris[s];
                    for (int k = 0; k < t.Length; k += 3)
                    {
                        if (pickedRoots.Contains(Find(t[k])) != wantPicked) continue;
                        for (int q = 0; q < 3; q++) { if (!map.TryGetValue(t[k + q], out int nv)) { nv = map.Count; map[t[k + q]] = nv; } subs[s].Add(nv); }
                    }
                }
                var order = new int[map.Count]; foreach (var kv in map) order[kv.Value] = kv.Key;
                var m = new Mesh { name = name };
                if (map.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                T[] Pick<T>(T[] a) { if (a == null || a.Length != vc) return null; var o = new T[order.Length]; for (int i = 0; i < o.Length; i++) o[i] = a[order[i]]; return o; }
                m.vertices = Pick(verts);
                var n = Pick(source.normals); if (n != null) m.normals = n;
                var tg = Pick(source.tangents); if (tg != null) m.tangents = tg;
                var c = Pick(source.colors); if (c != null) m.colors = c;
                for (int ch = 0; ch < 4; ch++) { var uvs = new List<Vector2>(); source.GetUVs(ch, uvs); if (uvs.Count == vc) { var a = Pick(uvs.ToArray()); m.SetUVs(ch, a); } }
                m.subMeshCount = subCount;
                for (int s = 0; s < subCount; s++) m.SetTriangles(subs[s], s);
                m.RecalculateBounds();
                string path = $"{RangePaths.Meshes}/{name}.asset";
                var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (existing != null) { existing.Clear(); EditorUtility.CopySerialized(m, existing); Object.DestroyImmediate(m); EditorUtility.SetDirty(existing); return existing; }
                RangePaths.EnsureFolder(RangePaths.Meshes); AssetDatabase.CreateAsset(m, path);
                return m;
            }
        }

        /// <summary>
        /// 0.5.1 renderer budget: merges the given mesh objects into one renderer on <paramref name="host"/> (one submesh per
        /// distinct material, in the host's local space), saves the mesh as an asset and destroys the originals.
        /// </summary>
        public static GameObject Merge(GameObject host, string meshName, IList<MeshFilter> parts, int layer)
        {
            var mats = new List<Material>(); var perMat = new List<List<CombineInstance>>();
            var toHost = host.transform.worldToLocalMatrix;
            foreach (var mf in parts)
            {
                if (mf == null || mf.sharedMesh == null) continue;
                var mr = mf.GetComponent<MeshRenderer>(); var m = mr != null ? mr.sharedMaterial : null;
                int i = mats.IndexOf(m); if (i < 0) { mats.Add(m); perMat.Add(new List<CombineInstance>()); i = mats.Count - 1; }
                perMat[i].Add(new CombineInstance { mesh = mf.sharedMesh, transform = toHost * mf.transform.localToWorldMatrix });
            }
            var subs = new List<CombineInstance>();
            foreach (var list in perMat) { var sub = new Mesh(); sub.CombineMeshes(list.ToArray(), true, true); subs.Add(new CombineInstance { mesh = sub, transform = Matrix4x4.identity }); }
            var merged = new Mesh { name = meshName };
            merged.CombineMeshes(subs.ToArray(), false, false);
            merged.RecalculateBounds();
            foreach (var s in subs) Object.DestroyImmediate(s.mesh);
            string path = $"{RangePaths.Meshes}/{meshName}.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null) { existing.Clear(); EditorUtility.CopySerialized(merged, existing); Object.DestroyImmediate(merged); merged = existing; EditorUtility.SetDirty(existing); }
            else { RangePaths.EnsureFolder(RangePaths.Meshes); AssetDatabase.CreateAsset(merged, path); }
            var go = new GameObject(meshName); go.layer = layer; go.transform.SetParent(host.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = merged;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterials = mats.ToArray();
            foreach (var mf in parts)
            {
                if (mf == null) continue;
                // keep the parts' box colliders (collider-only children at the parts' poses)
                var bc = mf.GetComponent<BoxCollider>();
                if (bc != null)
                {
                    var c = new GameObject("Col_" + mf.name); c.layer = mf.gameObject.layer; c.transform.SetParent(go.transform, false);
                    c.transform.SetPositionAndRotation(mf.transform.position, mf.transform.rotation); c.transform.localScale = mf.transform.lossyScale;
                    var nc = c.AddComponent<BoxCollider>(); nc.center = bc.center; nc.size = bc.size; nc.isTrigger = bc.isTrigger;
                    var tag = mf.GetComponent<VRRange.Core.SurfaceMaterialTag>(); if (tag != null) c.AddComponent<VRRange.Core.SurfaceMaterialTag>().surface = tag.surface;
                }
                Object.DestroyImmediate(mf.gameObject);
            }
            return go;
        }

        static void Save(Mesh mesh, string path, bool create)
        {
            if (create) { RangePaths.EnsureFolder(RangePaths.Meshes); AssetDatabase.CreateAsset(mesh, path); }
            else EditorUtility.SetDirty(mesh);
        }
    }
}
