using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using VRRange.Core;
using VRRange.Weapons;

namespace VRRange.Editor
{
    /// <summary>
    /// 0.5.0 manual reloads: builds each weapon's loose magazine prefab (a copy of the weapon's own magazine part, or a
    /// stripper clip of cartridges for the bolt action) and the weapon's magwell point. The magazine prefab's root is its
    /// feed end and coincides with the magwell when the magazine sits in the gun, so a dropped magazine starts exactly where
    /// the gun's magazine was and a seated one replaces it without a jump.
    /// </summary>
    public static class MagazineBuilder
    {
        /// <summary>
        /// The AKM model is one mesh: its magazine pieces are split off into their own part (mesh pieces whose centre lies in
        /// the weapon-space box <paramref name="min"/>..<paramref name="max"/>). Returns the new magazine part, or null.
        /// </summary>
        public static Transform SplitMagazinePart(string id, GameObject weaponRoot, GameObject modelInstance, string partName, Vector3 min, Vector3 max)
        {
            MeshFilter mf = null;
            foreach (var f in modelInstance.GetComponentsInChildren<MeshFilter>(true))
                if (string.IsNullOrEmpty(partName) || f.name == partName) { mf = f; break; }
            if (mf == null || mf.sharedMesh == null) { SetupLog.Warn($"{id}: no mesh '{partName}' to split the magazine from"); return null; }
            var toRoot = weaponRoot.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix;
            var b = new Bounds((min + max) * 0.5f, max - min);
            int n = EditorMeshUtil.SplitByPieces(mf.sharedMesh, toRoot, c => b.Contains(c), $"{id}_body", $"{id}_magazine", out var rest, out var mag);
            if (n == 0 || mag.vertexCount == 0) { SetupLog.Warn($"{id}: no mesh pieces inside the magazine box"); return null; }
            mf.sharedMesh = rest;
            var go = new GameObject("Magazine");
            go.layer = mf.gameObject.layer;
            go.transform.SetParent(mf.transform.parent, false);
            go.transform.localPosition = mf.transform.localPosition; go.transform.localRotation = mf.transform.localRotation; go.transform.localScale = mf.transform.localScale;
            go.AddComponent<MeshFilter>().sharedMesh = mag;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterials = mf.GetComponent<MeshRenderer>().sharedMaterials;
            var mb = TransformBounds(mag.bounds, toRoot);
            SetupLog.Ok($"{id}: magazine split off the model ({n} pieces, {mag.vertexCount} vertices, {mb.size.x * 100f:0.0} x {mb.size.y * 100f:0.0} x {mb.size.z * 100f:0.0} cm)");
            return go.transform;
        }

        static Bounds TransformBounds(Bounds b, Matrix4x4 m)
        {
            var r = new Bounds(m.MultiplyPoint3x4(b.center), Vector3.zero);
            for (int i = 0; i < 8; i++) r.Encapsulate(m.MultiplyPoint3x4(b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1))));
            return r;
        }

        /// <summary>Weapon-space bounds of a part (all its renderers).</summary>
        static Bounds PartBounds(GameObject weaponRoot, Transform part)
        {
            bool any = false; var res = new Bounds();
            foreach (var mf in part.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                var bb = TransformBounds(mf.sharedMesh.bounds, weaponRoot.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix);
                if (!any) { res = bb; any = true; } else res.Encapsulate(bb);
            }
            return res;
        }

        /// <summary>Creates the magwell point on the weapon and the weapon's loose magazine prefab, and wires both into the weapon.</summary>
        public static void Build(string id, string display, WeaponDefinition def, GameObject root, Weapon weapon, Transform magazinePart, Vector3? wellOverride, Vector3? clipPosition)
        {
            if (def == null) return;
            Vector3 well;
            Magazine prefab;
            if (def.reloadStyle == ReloadStyle.StripperClip)
            {
                well = wellOverride ?? clipPosition ?? new Vector3(0f, 0.05f, 0f);
                prefab = BuildStripperClip(id, display, def);
            }
            else
            {
                if (magazinePart == null) { SetupLog.Warn($"{id}: no magazine part; manual reload unavailable"); return; }
                var b = PartBounds(root, magazinePart);
                well = wellOverride ?? new Vector3(b.center.x, b.max.y, b.center.z);
                prefab = BuildBoxMagazine(id, display, def, root, magazinePart, well, b);
            }
            var wellGo = EditorRefs.Child(root, "MagWell", well);
            weapon.SetMagazine(wellGo.transform, prefab, GhostMaterial());
        }

        /// <summary>0.5.2: translucent amber for the ghost magazine shown in an empty magwell while a fresh one is brought close.</summary>
        static Material GhostMaterial()
        {
            var m = MaterialLibrary.UnlitTexture("MagazineGhost", null, true, false);
            m.SetColor("_BaseColor", new Color(1f, 0.72f, 0.2f, 0.32f));
            EditorUtility.SetDirty(m);
            return m;
        }

        static GameObject NewMagazineRoot(string display, float mass)
        {
            var go = new GameObject($"Magazine_{display}");
            go.layer = EditorRefs.Layer("Weapon");
            var rb = go.AddComponent<Rigidbody>(); rb.mass = mass; rb.interpolation = RigidbodyInterpolation.Interpolate; rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            go.AddComponent<SurfaceMaterialTag>().surface = SurfaceType.Metal;
            return go;
        }

        static void AddGrab(GameObject go, Vector3 gripLocal)
        {
            var grip = EditorRefs.Child(go, "Grip", gripLocal);
            var grab = go.AddComponent<MagazineGrabInteractable>(); // 0.5.2: held in the fist of whichever hand grabs it
            grab.movementType = XRBaseInteractable.MovementType.Instantaneous;
            grab.useDynamicAttach = false; grab.attachTransform = grip.transform;
            grab.throwOnDetach = true; grab.retainTransformParent = false; grab.attachEaseInTime = 0f; grab.trackScale = false;
            grab.selectMode = InteractableSelectMode.Single;
        }

        static Magazine Save(GameObject go, string display)
        {
            RangePaths.EnsureFolder(RangePaths.Prefabs);
            var path = $"{RangePaths.Prefabs}/Magazine_{display}.prefab";
            var saved = PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
            return saved != null ? saved.GetComponent<Magazine>() : null;
        }

        /// <summary>A copy of the weapon's magazine part as a grabbable object; its root (the feed end) sits at the magwell.</summary>
        static Magazine BuildBoxMagazine(string id, string display, WeaponDefinition def, GameObject weaponRoot, Transform part, Vector3 well, Bounds partBounds)
        {
            var go = NewMagazineRoot(display, def.weaponClass == WeaponClass.Pistol ? 0.25f : 0.45f);
            var visualRoot = EditorRefs.Child(go, "Visual");
            foreach (var mf in part.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                var mr = mf.GetComponent<MeshRenderer>();
                var v = new GameObject(mf.name); v.layer = go.layer;
                v.transform.SetParent(visualRoot.transform, false);
                var m = weaponRoot.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                v.transform.localPosition = (Vector3)m.GetColumn(3) - well;
                v.transform.localRotation = m.rotation;
                v.transform.localScale = m.lossyScale;
                v.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
                var r = v.AddComponent<MeshRenderer>(); r.sharedMaterials = mr != null ? mr.sharedMaterials : new Material[0];
            }
            var col = go.AddComponent<BoxCollider>();
            col.center = partBounds.center - well; col.size = Vector3.Max(partBounds.size, new Vector3(0.015f, 0.03f, 0.02f));
            // held around the body, a third of the way up from the base (palm on the magazine, fingers wrapped)
            AddGrab(go, new Vector3(partBounds.center.x - well.x, partBounds.min.y - well.y + partBounds.size.y * 0.38f, partBounds.center.z - well.z));
            var mag = go.AddComponent<Magazine>();
            mag.Configure(id, def.magazineSize, false, null);
            return Save(go, display);
        }

        /// <summary>Bolt action: a five-round stripper clip (steel clip, brass cases, copper-jacketed bullets) lying along +Z.</summary>
        static Magazine BuildStripperClip(string id, string display, WeaponDefinition def)
        {
            var go = NewMagazineRoot(display, 0.12f);
            // the clips lie in every booth tray: they reuse the range's materials (Quest material budget) - brass-yellow paint for
            // the cartridges, the target trolleys' gunmetal for the clip
            var brass = MaterialLibrary.Existing("SafetyYellow", () => MaterialLibrary.Flat("SafetyYellow", new Color(0.95f, 0.78f, 0.1f), 0.3f));
            var copper = brass;
            var steel = MaterialLibrary.Existing("TrolleyMetal", () => MaterialLibrary.Pbr("gunmetal", "TrolleyMetal", 4f));
            var caseMesh = EditorMeshUtil.Cylinder("Cartridge762Case", 0.0061f, 0.053f, 12, true);
            var neckMesh = EditorMeshUtil.Cylinder("Cartridge762Neck", 0.0045f, 0.010f, 12, true);
            var bulletMesh = EditorMeshUtil.Cylinder("Cartridge762Bullet", 0.0039f, 0.022f, 10, true);
            var rounds = new List<GameObject>();
            const float pitch = 0.0118f; int n = Mathf.Max(1, def.magazineSize);
            for (int i = 0; i < n; i++)
            {
                float y = 0.007f + i * pitch;
                var round = EditorRefs.Child(go, $"Round{i + 1}", new Vector3(0f, y, 0f));
                EditorRefs.MeshObject(round, "Case", caseMesh, new[] { brass }, new Vector3(0f, 0f, -0.0115f), default, go.layer);
                EditorRefs.MeshObject(round, "Neck", neckMesh, new[] { brass }, new Vector3(0f, 0f, 0.0205f), default, go.layer);
                EditorRefs.MeshObject(round, "Bullet", bulletMesh, new[] { copper }, new Vector3(0f, 0f, 0.0355f), default, go.layer);
                EditorMeshUtil.Merge(round, "Cartridge762Round", round.GetComponentsInChildren<MeshFilter>(), go.layer); // one renderer per round (Quest budget)
                rounds.Add(round);
            }
            float h = 0.007f + (n - 1) * pitch + 0.008f;
            EditorRefs.MeshObject(go, "Clip", EditorMeshUtil.Box("StripperClip", new Vector3(0.016f, h, 0.006f), 4f), new[] { steel }, new Vector3(0f, h * 0.5f, -0.04f), default, go.layer);
            var col = go.AddComponent<BoxCollider>(); col.center = new Vector3(0f, h * 0.5f, -0.002f); col.size = new Vector3(0.017f, h, 0.08f);
            AddGrab(go, new Vector3(0f, h * 0.5f, -0.03f));
            var mag = go.AddComponent<Magazine>();
            mag.Configure(id, def.magazineSize, true, rounds.ToArray());
            return Save(go, display);
        }
    }
}
