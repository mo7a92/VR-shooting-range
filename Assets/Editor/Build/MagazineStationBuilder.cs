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
    /// Manual reloads need magazines within reach: a belt with a magazine pouch on each hip (follows the player, see
    /// <see cref="BeltFollower"/>; gripping a pouch puts a full magazine for the weapon in the other hand into the gripping
    /// hand, <see cref="MagazineDispenser"/>) and, 0.5.1, an ammo tray on every shooting bench holding a real magazine for
    /// every weapon that refills itself (<see cref="MagazineRack"/>). Idempotent.
    /// </summary>
    public static class MagazineStationBuilder
    {
        public const string BeltName = "MagazineBelt", TraysName = "MagazineTrays";

        public static void Build(Transform rangeRoot)
        {
            SetupLog.Section("Magazine belt and booth trays");
            if (rangeRoot == null) { var r = GameObject.Find("--- Range ---"); rangeRoot = r != null ? r.transform : null; }
            int contact = LayerMask.NameToLayer(ProjectSettingsSetup.HandContactLayer); if (contact < 0) contact = 2;
            int weapon = EditorRefs.Layer("Weapon"), env = EditorRefs.Layer("Environment");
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
                    // 0.5.1: the hands' near grab caster only sees the Default and Weapon layers (PlayerRigSetup): on HandContact the
                    // pouch was invisible to a real hand. On the Weapon layer, colliding with nothing (excludeLayers), it is
                    // grabbable without pushing anything around.
                    pouch.layer = weapon;
                    var col = pouch.AddComponent<BoxCollider>(); col.size = new Vector3(0.12f, 0.16f, 0.1f); col.center = new Vector3(0f, 0.01f, 0f);
                    col.excludeLayers = ~0;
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
            // 0.5.1: real magazines for every weapon (the old tray held three decor copies and handed out magazines on a grip
            // that a real hand could never register). Slot widths follow each magazine lying on its side.
            var names = new[] { ("AKM", "AKM"), ("Rifle", "RIFLE"), ("SMG", "SMG"), ("Pistol", "PISTOL"), ("Sniper", "SNIPER CLIP") };
            var prefabs = names.Select(n => (n.Item2, AssetDatabase.LoadAssetAtPath<GameObject>($"{RangePaths.Prefabs}/Magazine_{n.Item1}.prefab"))).Where(p => p.Item2 != null).ToArray();
            var lay = Quaternion.Euler(0f, 0f, 90f) * Quaternion.Euler(-90f, 0f, 0f); // on its side: feed end to the front, body running back
            const float gap = 0.022f, td = 0.27f, baseTop = 0.015f;
            var widths = prefabs.Select(p => { var bc = p.Item2.GetComponent<BoxCollider>(); return bc != null ? bc.size.z : 0.05f; }).ToArray();
            float tw = widths.Sum() + gap * (widths.Length + 1);
            for (int lane = 0; lane < EnvironmentBuilder.LaneCount; lane++)
            {
                float x = EnvironmentBuilder.LaneX(lane);
                var tray = EditorRefs.Child(trays, $"AmmoTray{lane + 1}", new Vector3(x - 0.72f + 0.04f + tw * 0.5f, 1.028f, 0.6f));
                tray.layer = env;
                EditorRefs.MeshObject(tray, "Base", EditorMeshUtil.Box("AmmoTrayBase3", new Vector3(tw, baseTop, td), 6f), new[] { trayMat }, new Vector3(0f, baseTop * 0.5f, 0f), default, env, true);
                foreach (var (n, size, pos) in new[] { ("LipF", new Vector3(tw, 0.035f, 0.01f), new Vector3(0f, 0.0175f, -td * 0.5f + 0.005f)), ("LipB", new Vector3(tw, 0.035f, 0.01f), new Vector3(0f, 0.0175f, td * 0.5f - 0.005f)), ("LipL", new Vector3(0.01f, 0.035f, td), new Vector3(-tw * 0.5f + 0.005f, 0.0175f, 0f)), ("LipR", new Vector3(0.01f, 0.035f, td), new Vector3(tw * 0.5f - 0.005f, 0.0175f, 0f)) })
                    EditorRefs.MeshObject(tray, n, EditorMeshUtil.Box($"AmmoTray3{n}{tw:0.000}", size, 6f), new[] { trayMat }, pos, default, env, true);
                EditorMeshUtil.Merge(tray, "AmmoTrayBody", tray.GetComponentsInChildren<MeshFilter>(), env); // base + lips: one renderer
                var slots = new System.Collections.Generic.List<MagazineRack.Slot>();
                float cursor = -tw * 0.5f + gap;
                for (int i = 0; i < prefabs.Length; i++)
                {
                    var (label, prefab) = prefabs[i];
                    var bc = prefab.GetComponent<BoxCollider>();
                    var c = bc != null ? bc.center : Vector3.zero; var sz = bc != null ? bc.size : new Vector3(0.03f, 0.15f, 0.05f);
                    var cr = lay * c; // collider centre relative to the magazine root, in tray space
                    float slotX = cursor + widths[i] * 0.5f; cursor += widths[i] + gap;
                    var pose = EditorRefs.Child(tray, $"Slot_{prefab.name}", new Vector3(slotX - cr.x, baseTop + sz.x * 0.5f - cr.y + 0.002f, -td * 0.5f + 0.02f + sz.y * 0.5f - cr.z));
                    pose.transform.localRotation = lay;
                    slots.Add(new MagazineRack.Slot { label = label, prefab = prefab.GetComponent<Magazine>(), pose = pose.transform });
                    var lbl = new GameObject($"Label_{label}", typeof(RectTransform)); lbl.transform.SetParent(tray.transform, false);
                    lbl.transform.localPosition = new Vector3(slotX, 0.0175f, -td * 0.5f - 0.0012f); lbl.transform.localRotation = Quaternion.identity; // on the front lip
                    var tmp = lbl.AddComponent<TextMeshPro>(); if (font != null) tmp.font = font;
                    tmp.text = label; tmp.fontSize = 0.11f; tmp.fontStyle = FontStyles.Bold; tmp.color = new Color(0.98f, 0.72f, 0.2f); tmp.alignment = TextAlignmentOptions.Center;
                    tmp.enableWordWrapping = false; tmp.enableAutoSizing = true; tmp.fontSizeMin = 0.05f; tmp.fontSizeMax = 0.11f;
                    lbl.GetComponent<RectTransform>().sizeDelta = new Vector2(Mathf.Max(widths[i] + gap * 0.8f, 0.04f), 0.03f);
                }
                tray.AddComponent<MagazineRack>().Configure(slots.ToArray());
            }
            SetupLog.Ok($"{EnvironmentBuilder.LaneCount} ammo trays on the shooting benches ({tw * 100f:0} cm wide: {string.Join(", ", prefabs.Select(p => p.Item1))})");
        }
    }
}
