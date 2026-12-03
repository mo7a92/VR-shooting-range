using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using VRRange.Weapons;

namespace VRRange.Editor
{
    /// <summary>
    /// Diagnostic: writes the weapon-space triangles of each weapon prefab near the grip (|x| &lt; 2 cm) to
    /// Logs/trigger_geometry/&lt;weapon&gt;.txt (one triangle per line: x y z x y z x y z), plus the trigger part bounds and the
    /// grip anchor, so the trigger blade and guard can be located from the real meshes.
    /// Unity.exe -batchmode -executeMethod VRRange.Editor.TriggerGeometryDump.Run -quit
    /// </summary>
    public static class TriggerGeometryDump
    {
        public static void Run()
        {
            var dir = Path.Combine(Application.dataPath, "..", "Logs", "trigger_geometry"); Directory.CreateDirectory(dir);
            foreach (var name in new[] { "Pistol", "Rifle", "SMG", "AKM", "Sniper" })
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{RangePaths.Prefabs}/Weapon_{name}.prefab");
                if (prefab == null) continue;
                var go = Object.Instantiate(prefab); go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                var sb = new StringBuilder();
                var inv = go.transform.worldToLocalMatrix;
                var anim = go.GetComponent<WeaponAnimator>();
                if (anim != null && anim.TriggerTransform != null)
                {
                    var t = anim.TriggerTransform; var rs = t.GetComponentsInChildren<MeshRenderer>();
                    if (rs.Length > 0) { var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); sb.AppendLine($"#trigger {F(b.min)} {F(b.max)} pivot {F(t.position)}"); }
                }
                var grip = go.transform.Find("PrimaryGrip"); if (grip != null) sb.AppendLine($"#grip {F(grip.position)}");
                foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
                {
                    if (mf.sharedMesh == null || mf.gameObject.layer != go.layer || mf.GetComponentInParent<UnityEngine.Canvas>() != null) continue;
                    if (mf.GetComponent<TMPro.TMP_Text>() != null) continue;
                    var m = inv * mf.transform.localToWorldMatrix;
                    var v = mf.sharedMesh.vertices; var tr = mf.sharedMesh.triangles;
                    for (int i = 0; i < tr.Length; i += 3)
                    {
                        var a = m.MultiplyPoint3x4(v[tr[i]]); var b = m.MultiplyPoint3x4(v[tr[i + 1]]); var c = m.MultiplyPoint3x4(v[tr[i + 2]]);
                        var mn = Vector3.Min(a, Vector3.Min(b, c)); var mx = Vector3.Max(a, Vector3.Max(b, c));
                        if (mx.x < -0.02f || mn.x > 0.02f || mx.z < -0.45f || mn.z > 0.2f || mn.y > 0.15f || mx.y < -0.12f) continue;
                        sb.Append(F(a)).Append(' ').Append(F(b)).Append(' ').Append(F(c)).Append('\n');
                    }
                }
                File.WriteAllText(Path.Combine(dir, name + ".txt"), sb.ToString());
                Object.DestroyImmediate(go);
                Debug.Log($"[VRRange] trigger geometry dumped: {name}");
            }
        }

        static string F(Vector3 v) => string.Format(CultureInfo.InvariantCulture, "{0:0.0000} {1:0.0000} {2:0.0000}", v.x, v.y, v.z);
    }
}
