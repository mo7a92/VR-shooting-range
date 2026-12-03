using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using VRRange.Core;
using VRRange.Weapons;

namespace VRRange.Editor
{
    /// <summary>
    /// 0.5.0 armory wall (owner: "the weapons should be on the wall, not a table; you pick from the wall and each has its
    /// name"). A dark slat board on the left wall between the booths and the counter carries all five weapons on steel pegs,
    /// muzzles downrange, each above an engraved name plate. Every weapon's home socket moves onto its hook (a dropped
    /// weapon still returns home: to the wall) and only takes its own weapon. Works on a fresh scene and on the saved scene
    /// (no rebuild, no re-bake: everything added is dynamic and lit by the probes, plus one realtime spot).
    /// </summary>
    public static class WeaponWallBuilder
    {
        public const string RootName = "ArmoryWall";
        public const float WallFaceX = -EnvironmentBuilder.RoomWidth * 0.5f;   // inner face of the left wall
        public const float BoardThickness = 0.03f;
        public static float BoardFrontX => WallFaceX + BoardThickness;
        public const float BoardMinZ = -2.86f, BoardMaxZ = -0.64f, BoardMinY = 0.92f, BoardMaxY = 2.32f;

        /// <summary>Weapon, centre of its bounds on the wall (z, y), plate caption.</summary>
        public static readonly (string id, float z, float y, string caption)[] Slots =
        {
            ("sniper", -2.12f, 2.05f, "7.62x54R  |  BOLT ACTION  |  5 RDS  |  3.5x SCOPE"),
            ("akm",    -2.12f, 1.62f, "7.62x39 mm  |  30 RDS  |  SEMI / AUTO"),
            ("rifle",  -2.12f, 1.20f, "5.56x45 mm  |  30 RDS  |  SEMI / AUTO"),
            ("smg",    -1.02f, 1.68f, "9x19 mm  |  32 RDS  |  AUTO / SEMI"),
            ("pistol", -1.02f, 1.25f, "9x19 mm  |  12 RDS  |  SEMI"),
        };

        static Material s_Board, s_Steel, s_Plate, s_Led;

        /// <summary>Moves every weapon onto the armory wall in the open scene and builds the wall. Idempotent.</summary>
        public static List<Weapon> Apply(Transform rangeRoot)
        {
            SetupLog.Section("Armory wall");
            if (rangeRoot == null) { var r = GameObject.Find("--- Range ---"); rangeRoot = r != null ? r.transform : null; }
            var old = rangeRoot != null ? rangeRoot.Find(RootName) : GameObject.Find(RootName)?.transform;
            // weapons and sockets may already live under an older wall: lift them out before it is rebuilt
            var weapons = Object.FindObjectsByType<Weapon>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(w => w.Definition != null).ToList();
            foreach (var w in weapons)
            {
                if (old != null && w.transform.IsChildOf(old)) w.transform.SetParent(rangeRoot, true);
                var home = w.GetComponent<WeaponHome>();
                if (home != null && home.HomeSocket != null && old != null && home.HomeSocket.transform.IsChildOf(old)) home.HomeSocket.transform.SetParent(rangeRoot, true);
            }
            if (old != null) Object.DestroyImmediate(old.gameObject);

            // matte powder-coated slat board (light enough that the dark guns stand out), brushed steel pegs, satin aluminium plates
            s_Board = MaterialLibrary.Existing("AcousticFabric", () => MaterialLibrary.Flat("ArmoryBoardMatte", new Color(0.3f, 0.31f, 0.33f), 0.22f, 0.2f)); // felt-covered display board (the range's acoustic fabric)
            s_Steel = MaterialLibrary.Existing("MetalBrushed", () => MaterialLibrary.Pbr("pbr_metal_brushed", "MetalBrushed", 2f));
            s_Plate = MaterialLibrary.Existing("PaintWhite", () => MaterialLibrary.Flat("PaintWhite", new Color(0.9f, 0.9f, 0.88f), 0.35f));
            s_Led = MaterialLibrary.Existing("BoothLightEmissive", () => MaterialLibrary.Flat("BoothLightEmissive", Color.white, 0.2f, 0f, new Color(1.8f, 1.8f, 1.7f)));
            var font = UiBuilder.GetFont();

            var wall = new GameObject(RootName); wall.transform.SetParent(rangeRoot, false);
            float zc = (BoardMinZ + BoardMaxZ) * 0.5f, yc = (BoardMinY + BoardMaxY) * 0.5f;
            var board = MeshChild(wall, "Board", EditorMeshUtil.Box("ArmoryBoard", new Vector3(BoardThickness, BoardMaxY - BoardMinY, BoardMaxZ - BoardMinZ), 2f), s_Board, new Vector3(WallFaceX + BoardThickness * 0.5f, yc, zc));
            board.AddComponent<BoxCollider>(); board.AddComponent<SurfaceMaterialTag>().surface = SurfaceType.Metal;
            board.layer = EditorRefs.Layer("Environment");
            // horizontal slats (shadow lines) and a steel frame
            for (float y = BoardMinY + 0.1f; y < BoardMaxY - 0.05f; y += 0.1f)
                MeshChild(wall, $"Slat{y:0.00}", EditorMeshUtil.Box("ArmorySlat", new Vector3(0.006f, 0.008f, BoardMaxZ - BoardMinZ - 0.04f), 4f), s_Steel, new Vector3(BoardFrontX + 0.003f, y, zc));
            foreach (var (n, size, pos) in new[]
            {
                ("FrameTop", new Vector3(0.04f, 0.04f, BoardMaxZ - BoardMinZ + 0.04f), new Vector3(WallFaceX + 0.02f, BoardMaxY + 0.02f, zc)),
                ("FrameBottom", new Vector3(0.04f, 0.04f, BoardMaxZ - BoardMinZ + 0.04f), new Vector3(WallFaceX + 0.02f, BoardMinY - 0.02f, zc)),
                ("FrameRear", new Vector3(0.04f, BoardMaxY - BoardMinY, 0.04f), new Vector3(WallFaceX + 0.02f, yc, BoardMinZ - 0.02f)),
                ("FrameFront", new Vector3(0.04f, BoardMaxY - BoardMinY, 0.04f), new Vector3(WallFaceX + 0.02f, yc, BoardMaxZ + 0.02f)),
                ("FrameDivider", new Vector3(0.03f, BoardMaxY - BoardMinY - 0.04f, 0.025f), new Vector3(WallFaceX + 0.03f, yc, -1.42f)),
            })
                MeshChild(wall, n, EditorMeshUtil.Box("Armory" + n, size, 2f), s_Steel, pos);
            MeshChild(wall, "LedStrip", EditorMeshUtil.Box("ArmoryLed", new Vector3(0.012f, 0.012f, BoardMaxZ - BoardMinZ - 0.1f), 4f), s_Led, new Vector3(BoardFrontX + 0.05f, BoardMaxY + 0.005f, zc));
            // header
            Text3D(wall, "Header", "ARMORY", font, 0.13f, new Color(0.98f, 0.72f, 0.2f), new Vector3(BoardFrontX + 0.012f, BoardMaxY + 0.17f, zc), 1.4f, FontStyles.Bold, 10f);
            Text3D(wall, "SubHeader", "Pick a weapon off the wall  -  dropped weapons come back here", font, 0.045f, new Color(0.85f, 0.87f, 0.9f), new Vector3(BoardFrontX + 0.012f, BoardMaxY + 0.075f, zc), 2.1f, FontStyles.Normal, 1f);
            // light the wall (realtime, no shadows; the baked room light stays as it is)
            var lightGo = EditorRefs.Child(wall, "ArmoryLight", new Vector3(-3.1f, 2.95f, zc));
            lightGo.transform.rotation = Quaternion.LookRotation(new Vector3(WallFaceX, 1.55f, zc) - lightGo.transform.position);
            var spot = lightGo.AddComponent<Light>(); spot.type = LightType.Spot; spot.spotAngle = 95f; spot.innerSpotAngle = 60f; spot.range = 4.5f; spot.intensity = 2.2f;
            spot.color = new Color(1f, 0.93f, 0.82f); spot.shadows = LightShadows.None; spot.lightmapBakeType = LightmapBakeType.Realtime; spot.renderMode = LightRenderMode.ForcePixel;

            var hooks = EditorRefs.Child(wall, "Hooks"); var weaponsRoot = EditorRefs.Child(wall, "Weapons"); var plates = EditorRefs.Child(wall, "NamePlates");
            var placed = new List<Weapon>();
            foreach (var (id, z, y, caption) in Slots)
            {
                var w = weapons.FirstOrDefault(x => x.Definition.weaponId == id);
                if (w == null) { SetupLog.Warn($"Armory: no {id} in the scene"); continue; }
                var grab = w.GetComponent<XRGrabInteractable>();
                // gun pose: level, muzzle downrange (+Z), its right side (ejection port) facing the room
                w.transform.SetParent(weaponsRoot.transform, true);
                w.transform.rotation = Quaternion.identity; w.transform.position = Vector3.zero;
                var b = WeaponBounds(w.gameObject);
                var pos = new Vector3(BoardFrontX + 0.03f - b.min.x, y - b.center.y, z - b.center.z);
                w.transform.position = pos;
                b = WeaponBounds(w.gameObject);
                var body = w.GetComponent<Rigidbody>(); if (body != null) body.isKinematic = false; // never kinematic in the scene: XRI restores this state when a hand lets go (a dropped gun must fall)

                // the home socket moves onto the hook
                var home = w.GetComponent<WeaponHome>();
                var socket = home != null ? home.HomeSocket : null;
                GameObject socketGo;
                if (socket == null)
                {
                    socketGo = new GameObject(); socket = socketGo.AddComponent<XRSocketInteractor>();
                    socket.showInteractableHoverMeshes = false; socket.recycleDelayTime = 0.5f;
                    if (home != null) home.HomeSocket = socket;
                }
                socketGo = socket.gameObject; socketGo.name = $"WallSocket_{id}";
                var oldParent = socketGo.transform.parent;
                socketGo.transform.SetParent(hooks.transform, false);
                socketGo.transform.SetPositionAndRotation(pos, Quaternion.identity);
                foreach (var c in socketGo.GetComponents<SphereCollider>()) Object.DestroyImmediate(c);
                var trigger = socketGo.AddComponent<SphereCollider>(); trigger.isTrigger = true; trigger.radius = 0.11f; trigger.center = socketGo.transform.InverseTransformPoint(b.center);
                var attach = socket.attachTransform != null && socket.attachTransform.IsChildOf(socketGo.transform) ? socket.attachTransform : new GameObject("Attach").transform;
                attach.SetParent(socketGo.transform, false);
                if (grab.attachTransform != null) { attach.localPosition = grab.attachTransform.localPosition; attach.localRotation = grab.attachTransform.localRotation; }
                else { attach.localPosition = Vector3.zero; attach.localRotation = Quaternion.identity; }
                socket.attachTransform = attach;
                socket.startingSelectedInteractable = grab;
                EditorRefs.Ensure<WeaponSocketFilter>(socketGo).WeaponId = id;
                EditorUtility.SetDirty(socket);
                if (oldParent != null && oldParent != hooks.transform && oldParent.childCount == 0 && oldParent.GetComponents<Component>().Length == 1 && oldParent.name != "--- Range ---") Object.DestroyImmediate(oldParent.gameObject);

                // two pegs under the gun, plate below it
                float len = b.size.z;
                var pegZ = len > 0.5f ? new[] { b.center.z - len * 0.24f, b.center.z + len * 0.2f } : new[] { b.center.z - len * 0.18f, b.center.z + len * 0.22f };
                for (int i = 0; i < pegZ.Length; i++) Peg(hooks, $"{id}_Peg{i}", w.gameObject, pegZ[i], b);
                float plateZ = len > 0.5f && id != "sniper" ? b.min.z + 0.2f : b.center.z;
                var plate = MeshChild(plates, $"Plate_{id}", EditorMeshUtil.Box("ArmoryPlate", new Vector3(0.008f, 0.058f, 0.3f), 6f), s_Plate, new Vector3(BoardFrontX + 0.004f, b.min.y - 0.045f, plateZ));
                Text3D(plate, "Name", w.DisplayName.ToUpperInvariant(), font, 0.03f, new Color(0.08f, 0.08f, 0.09f), new Vector3(0.0045f, 0.01f, 0f), 0.29f, FontStyles.Bold, 4f, true);
                Text3D(plate, "Caption", caption, font, 0.0115f, new Color(0.18f, 0.18f, 0.2f), new Vector3(0.0045f, -0.016f, 0f), 0.29f, FontStyles.Normal, 0.5f, true);
                placed.Add(w);
                SetupLog.Ok($"Armory: {w.DisplayName} on the wall, centre z {b.center.z:0.00} y {b.center.y:0.00}, {b.min.x - BoardFrontX:0.000} m off the board, plate at y {b.min.y - 0.045f:0.00}");
            }
            // all pegs as one renderer (Quest renderer budget)
            EditorMeshUtil.Merge(wall, "ArmoryPegs", hooks.GetComponentsInChildren<MeshFilter>().Where(m => m.name.Contains("_Peg")).ToList(), EditorRefs.Layer("Environment"));
            // the old counter stands and labels are gone (weapons live on the wall now)
            var counter = GameObject.Find("WeaponCounter");
            if (counter != null)
                foreach (var t in counter.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("Stand")).ToList())
                    if (t != null) Object.DestroyImmediate(t.gameObject);
            foreach (var n in new[] { "WeaponSockets", RackWeaponsBuilder.GroupName })
            {
                var g = GameObject.Find(n);
                if (g != null && g.transform.childCount == 0) Object.DestroyImmediate(g);
            }
            SetupLog.Ok($"Armory wall: {placed.Count} weapons hung with name plates");
            return placed;
        }

        static Bounds WeaponBounds(GameObject w)
        {
            var rs = w.GetComponentsInChildren<MeshRenderer>(false).Where(r => r.gameObject.layer == w.layer && !(r.GetComponent<TMP_Text>() != null)).ToList();
            var b = rs.Count > 0 ? rs[0].bounds : new Bounds(w.transform.position, Vector3.one * 0.1f);
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        /// <summary>A steel peg from the board out under the gun, touching its underside at that point, with an upturned tip.</summary>
        static void Peg(GameObject parent, string name, GameObject weapon, float z, Bounds wb)
        {
            float under = UndersideY(weapon, wb, ref z);
            const float r = 0.0065f;
            float x0 = BoardFrontX, x1 = wb.center.x + 0.022f;
            var peg = MeshChild(parent, name, EditorMeshUtil.Cylinder("ArmoryPegX", r, 1f, 12, true), s_Steel, new Vector3((x0 + x1) * 0.5f, under - r, z));
            peg.transform.rotation = Quaternion.Euler(0f, 90f, 0f); peg.transform.localScale = new Vector3(1f, 1f, x1 - x0);
            var tip = MeshChild(parent, name + "Tip", EditorMeshUtil.Cylinder("ArmoryPegX", r, 1f, 12, true), s_Steel, new Vector3(x1, under + 0.006f, z));
            tip.transform.rotation = Quaternion.Euler(-90f, 0f, 0f); tip.transform.localScale = new Vector3(1f, 1f, 0.026f);
            MeshChild(parent, name + "Base", EditorMeshUtil.Box("ArmoryPegBase", new Vector3(0.01f, 0.04f, 0.03f), 8f), s_Steel, new Vector3(BoardFrontX + 0.005f, under - r, z));
        }

        /// <summary>
        /// Lowest surface of the gun at depth z, on its mid-plane: rays cast straight up against temporary mesh colliders of
        /// the gun (vertex sampling missed the underside of sparse meshes). Moves z by up to 4 cm to find a surface.
        /// </summary>
        static float UndersideY(GameObject weapon, Bounds wb, ref float z)
        {
            const int scratch = 31;
            var temps = new List<GameObject>();
            foreach (var mf in weapon.GetComponentsInChildren<MeshFilter>(false))
            {
                if (mf.sharedMesh == null || mf.gameObject.layer != weapon.layer || mf.GetComponent<TMP_Text>() != null) continue;
                var go = new GameObject("UndersideProbe"); go.hideFlags = HideFlags.HideAndDontSave;
                go.transform.SetPositionAndRotation(mf.transform.position, mf.transform.rotation); go.transform.localScale = mf.transform.lossyScale; go.layer = scratch;
                go.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
                temps.Add(go);
            }
            Physics.SyncTransforms();
            float best = float.MaxValue, bestZ = z;
            try
            {
                foreach (var dz in new[] { 0f, 0.02f, -0.02f, 0.04f, -0.04f })
                {
                    foreach (var dx in new[] { 0f, -0.008f, 0.008f })
                    {
                        var o = new Vector3(wb.center.x + dx, wb.min.y - 0.05f, z + dz);
                        foreach (var h in Physics.RaycastAll(o, Vector3.up, wb.size.y + 0.1f, 1 << scratch, QueryTriggerInteraction.Collide))
                            if (h.point.y < best - 0.0005f || (Mathf.Abs(h.point.y - best) < 0.0005f && dz == 0f)) { best = h.point.y; bestZ = z + dz; }
                    }
                    if (best < float.MaxValue && dz == 0f) break; // a surface right at z: keep it
                }
            }
            finally { foreach (var t in temps) Object.DestroyImmediate(t); }
            z = bestZ;
            return best < float.MaxValue ? best : wb.min.y;
        }

        static GameObject MeshChild(GameObject parent, string name, Mesh mesh, Material mat, Vector3 worldPos)
        {
            var go = new GameObject(name); go.transform.SetParent(parent.transform, false);
            go.transform.position = worldPos;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            go.layer = EditorRefs.Layer("Environment");
            return go;
        }

        /// <summary>3D text facing the room (+X), readable by a player looking at the left wall.</summary>
        static TextMeshPro Text3D(GameObject parent, string name, string text, TMP_FontAsset font, float height, Color color, Vector3 pos, float width, FontStyles style, float spacing, bool local = false)
        {
            var go = new GameObject(name, typeof(RectTransform)); go.transform.SetParent(parent.transform, false);
            if (local) go.transform.localPosition = pos; else go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(0f, -90f, 0f);
            var tmp = go.AddComponent<TextMeshPro>();
            if (font != null) tmp.font = font;
            tmp.text = text; tmp.fontSize = height * 10f; tmp.color = color; tmp.fontStyle = style; tmp.characterSpacing = spacing;
            tmp.alignment = TextAlignmentOptions.Center; tmp.enableWordWrapping = false; tmp.overflowMode = TextOverflowModes.Overflow;
            go.GetComponent<RectTransform>().sizeDelta = new Vector2(width, height * 1.6f);
            tmp.enableAutoSizing = true; tmp.fontSizeMin = height * 4f; tmp.fontSizeMax = height * 10f;
            go.layer = EditorRefs.Layer("Environment");
            return tmp;
        }
    }
}
