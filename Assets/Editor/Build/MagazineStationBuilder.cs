using System.Linq;
using TMPro;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using VRRange.Weapons;

namespace VRRange.Editor
{
    /// <summary>
    /// 0.5.0 manual reloads need magazines within reach: a belt with a magazine pouch on each hip (follows the player, see
    /// <see cref="BeltFollower"/>) and an ammo tray on every shooting bench. Gripping either puts a full magazine for the
    /// weapon in the other hand into the gripping hand (<see cref="MagazineDispenser"/>). Idempotent.
    /// </summary>
    public static class MagazineStationBuilder
    {
        public const string BeltName = "MagazineBelt", TraysName = "MagazineTrays";

        public static void Build(Transform rangeRoot)
        {
            SetupLog.Section("Magazine belt and booth trays");
            if (rangeRoot == null) { var r = GameObject.Find("--- Range ---"); rangeRoot = r != null ? r.transform : null; }
            int contact = LayerMask.NameToLayer(ProjectSettingsSetup.HandContactLayer); if (contact < 0) contact = 2;
            var nylon = MaterialLibrary.Existing("AcousticFabric", () => MaterialLibrary.Pbr("pbr_acoustic_fabric", "AcousticFabric", 2f, 0.1f, new Color(0.75f, 0.74f, 0.7f)));
            var webbing = MaterialLibrary.Existing("Rubber", () => MaterialLibrary.Pbr("pbr_rubber", "Rubber", 1f));
            var trayMat = webbing;

            // ---- belt on the rig ----
            var origin = Object.FindFirstObjectByType<XROrigin>(FindObjectsInactive.Include);
            if (origin == null) SetupLog.Warn("No XR Origin: magazine belt not built");
            else
            {
                var old = origin.transform.Find(BeltName); if (old != null) Object.DestroyImmediate(old.gameObject);
                var belt = new GameObject(BeltName); belt.transform.SetParent(origin.transform, false);
                var follower = belt.AddComponent<BeltFollower>();
                var cam = origin.Camera != null ? origin.Camera.transform : null;
                follower.Head = cam;
                EditorRefs.MeshObject(belt, "Strap", EditorMeshUtil.Box("BeltStrap", new Vector3(0.36f, 0.045f, 0.012f), 6f), new[] { webbing }, new Vector3(0f, 0f, 0.1f), default, contact);
                foreach (var side in new[] { -1f, 1f })
                {
                    var pouch = EditorRefs.Child(belt, side < 0 ? "PouchLeft" : "PouchRight", new Vector3(side * 0.19f, -0.01f, 0.06f), new Vector3(0f, side * 35f, 0f));
                    EditorRefs.MeshObject(pouch, "Body", EditorMeshUtil.Box("PouchBody", new Vector3(0.085f, 0.12f, 0.05f), 8f), new[] { nylon }, Vector3.zero, default, contact);
                    EditorRefs.MeshObject(pouch, "Flap", EditorMeshUtil.Box("PouchFlap", new Vector3(0.088f, 0.035f, 0.055f), 8f), new[] { nylon }, new Vector3(0f, 0.065f, 0.002f), new Vector3(-12f, 0f, 0f), contact);
                    EditorRefs.MeshObject(pouch, "Mag", EditorMeshUtil.Box("PouchMagTop", new Vector3(0.026f, 0.03f, 0.032f), 8f), new[] { webbing }, new Vector3(0f, 0.07f, -0.006f), default, contact);
                    pouch.layer = contact;
                    var col = pouch.AddComponent<BoxCollider>(); col.size = new Vector3(0.12f, 0.16f, 0.1f); col.center = new Vector3(0f, 0.01f, 0f);
                    var si = pouch.AddComponent<XRSimpleInteractable>(); si.selectMode = InteractableSelectMode.Single;
                    pouch.AddComponent<MagazineDispenser>();
                }
                SetupLog.Ok("Magazine belt: two hip pouches on the XR Origin (follow the head's yaw, 68 cm below the eyes)");
            }

            // ---- ammo tray on each bench ----
            var oldTrays = rangeRoot != null ? rangeRoot.Find(TraysName) : GameObject.Find(TraysName)?.transform;
            if (oldTrays != null) Object.DestroyImmediate(oldTrays.gameObject);
            var trays = new GameObject(TraysName); trays.transform.SetParent(rangeRoot, false);
            var font = UiBuilder.GetFont();
            var decor = new[] { "Rifle", "Pistol", "SMG" }.Select(n => AssetDatabase.LoadAssetAtPath<GameObject>($"{RangePaths.Prefabs}/Magazine_{n}.prefab")).Where(p => p != null).ToArray();
            for (int lane = 0; lane < EnvironmentBuilder.LaneCount; lane++)
            {
                float x = EnvironmentBuilder.LaneX(lane);
                var tray = EditorRefs.Child(trays, $"AmmoTray{lane + 1}", new Vector3(x - 0.48f, 1.028f, 0.66f), new Vector3(0f, 12f, 0f));
                const float tw = 0.3f, td = 0.26f;
                EditorRefs.MeshObject(tray, "Base", EditorMeshUtil.Box("AmmoTrayBase2", new Vector3(tw, 0.015f, td), 6f), new[] { trayMat }, new Vector3(0f, 0.0075f, 0f), default, contact);
                foreach (var (n, size, pos) in new[] { ("LipF", new Vector3(tw, 0.035f, 0.01f), new Vector3(0f, 0.0175f, -td * 0.5f + 0.005f)), ("LipB", new Vector3(tw, 0.035f, 0.01f), new Vector3(0f, 0.0175f, td * 0.5f - 0.005f)), ("LipL", new Vector3(0.01f, 0.035f, td), new Vector3(-tw * 0.5f + 0.005f, 0.0175f, 0f)), ("LipR", new Vector3(0.01f, 0.035f, td), new Vector3(tw * 0.5f - 0.005f, 0.0175f, 0f)) })
                    EditorRefs.MeshObject(tray, n, EditorMeshUtil.Box("AmmoTray2" + n, size, 6f), new[] { trayMat }, pos, default, contact);
                // magazines lying on their sides, feed ends to the front, bodies running back (decor copies of the real ones)
                for (int i = 0; i < decor.Length; i++)
                {
                    var vis = decor[i].transform.Find("Visual"); if (vis == null) continue;
                    var copy = Object.Instantiate(vis.gameObject, tray.transform);
                    copy.name = $"Decor{decor[i].name}";
                    copy.transform.localRotation = Quaternion.Euler(0f, 0f, 90f) * Quaternion.Euler(-90f, 0f, 0f);
                    copy.transform.localPosition = new Vector3(-0.09f + i * 0.09f, 0.032f, -td * 0.5f + 0.03f);
                    foreach (var tr in copy.GetComponentsInChildren<Transform>(true)) tr.gameObject.layer = contact;
                }
                tray.layer = contact;
                var col = tray.AddComponent<BoxCollider>(); col.size = new Vector3(tw + 0.02f, 0.1f, td + 0.02f); col.center = new Vector3(0f, 0.045f, 0f);
                var si = tray.AddComponent<XRSimpleInteractable>(); si.selectMode = InteractableSelectMode.Single;
                tray.AddComponent<MagazineDispenser>();
                var label = new GameObject("Label", typeof(RectTransform)); label.transform.SetParent(tray.transform, false);
                label.transform.localPosition = new Vector3(0f, 0.0175f, -td * 0.5f - 0.0012f); label.transform.localRotation = Quaternion.identity; // on the front lip
                var tmp = label.AddComponent<TextMeshPro>(); if (font != null) tmp.font = font;
                tmp.text = "MAGAZINES - GRIP TO TAKE ONE"; tmp.fontSize = 0.14f; tmp.color = new Color(0.98f, 0.72f, 0.2f); tmp.alignment = TextAlignmentOptions.Center;
                tmp.enableWordWrapping = false; label.GetComponent<RectTransform>().sizeDelta = new Vector2(0.3f, 0.03f);
            }
            SetupLog.Ok($"{EnvironmentBuilder.LaneCount} ammo trays on the shooting benches");
        }
    }
}
