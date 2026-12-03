using System.Linq;
using NUnit.Framework;
using TMPro;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using VRRange.Editor;
using VRRange.Modes;
using VRRange.Targets;
using VRRange.UI;
using VRRange.Weapons;

namespace VRRange.Tests
{
    /// <summary>
    /// 0.5.0 saved-scene checks: every weapon hangs on the armory wall (not a table) on its own hook, in front of the board,
    /// within reach, clear of the other weapons, above a plate with its name; the booth tablets replaced the floating menus;
    /// the magazine belt and trays exist; the lane targets carry all four faces.
    /// </summary>
    public class ArmoryWallTests
    {
        static Bounds RendererBounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<MeshRenderer>(false).Where(r => r.gameObject.layer == go.layer && r.GetComponent<TMP_Text>() == null).ToArray();
            var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); return b;
        }

        [Test]
        public void EveryWeaponHangsOnTheArmoryWallWithItsNamePlate()
        {
            EditorSceneManager.OpenScene(RangePaths.MainScene, OpenSceneMode.Single);
            var wall = GameObject.Find(WeaponWallBuilder.RootName); Assert.IsNotNull(wall, "armory wall in the scene");
            var weapons = Object.FindObjectsByType<Weapon>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            Assert.AreEqual(5, weapons.Length);
            var gm = Object.FindFirstObjectByType<GameModeManager>();
            Assert.AreEqual(5, gm.Weapons.Count);
            var plates = wall.transform.Find("NamePlates"); Assert.IsNotNull(plates);
            var bounds = weapons.ToDictionary(w => w, w => RendererBounds(w.gameObject));
            foreach (var w in weapons)
            {
                Assert.IsTrue(w.transform.IsChildOf(wall.transform), $"{w.DisplayName}: on the wall");
                Assert.IsTrue(gm.Weapons.Contains(w), $"{w.DisplayName}: tracked");
                var b = bounds[w];
                Assert.Greater(b.min.x, WeaponWallBuilder.BoardFrontX + 0.005f, $"{w.DisplayName}: in front of the board, not through it");
                Assert.Less(b.min.x, WeaponWallBuilder.BoardFrontX + 0.06f, $"{w.DisplayName}: hangs close to the board");
                Assert.GreaterOrEqual(b.min.y, WeaponWallBuilder.BoardMinY, $"{w.DisplayName}: on the board (bottom)");
                Assert.LessOrEqual(b.max.y, WeaponWallBuilder.BoardMaxY, $"{w.DisplayName}: on the board (top)");
                Assert.GreaterOrEqual(b.min.z, WeaponWallBuilder.BoardMinZ, $"{w.DisplayName}: on the board (rear)");
                Assert.LessOrEqual(b.max.z, WeaponWallBuilder.BoardMaxZ, $"{w.DisplayName}: on the board (front)");
                Assert.Less(b.center.y, 2.15f, $"{w.DisplayName}: within reach"); Assert.Greater(b.center.y, 1.0f);
                foreach (var o in weapons) if (o != w) Assert.IsFalse(b.Intersects(bounds[o]), $"{w.DisplayName} overlaps {o.DisplayName}");
                var home = w.GetComponent<WeaponHome>().HomeSocket;
                Assert.IsNotNull(home, $"{w.DisplayName}: home socket");
                StringAssert.StartsWith("WallSocket_", home.name);
                Assert.IsTrue(home.transform.IsChildOf(wall.transform));
                Assert.AreSame(w.GetComponent<XRGrabInteractable>(), home.startingSelectedInteractable, $"{w.DisplayName}: starts on its hook");
                var filter = home.GetComponent<WeaponSocketFilter>(); Assert.IsNotNull(filter, $"{w.DisplayName}: hook takes only its own weapon");
                Assert.AreEqual(w.Definition.weaponId, filter.WeaponId);
                var plate = plates.Find($"Plate_{w.Definition.weaponId}"); Assert.IsNotNull(plate, $"{w.DisplayName}: name plate");
                var name = plate.GetComponentsInChildren<TMP_Text>(true).First(t => t.name == "Name");
                Assert.AreEqual(w.DisplayName.ToUpperInvariant(), name.text);
                Assert.Less(plate.position.y, b.min.y, $"{w.DisplayName}: the plate is below the gun");
                Assert.Less(Mathf.Abs(plate.position.z - b.center.z), b.size.z * 0.5f + 0.01f, $"{w.DisplayName}: the plate is under the gun");
            }
            var counter = GameObject.Find("WeaponCounter");
            Assert.IsFalse(counter.GetComponentsInChildren<Transform>(true).Any(t => t.name.StartsWith("Stand")), "the counter stands are gone");
        }

        [Test]
        public void TabletsBeltTraysAndTargetFacesAreInTheScene()
        {
            EditorSceneManager.OpenScene(RangePaths.MainScene, OpenSceneMode.Single);
            var tablets = Object.FindObjectsByType<RangeTablet>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            Assert.AreEqual(5, tablets.Length, "a tablet in every booth");
            CollectionAssert.AreEquivalent(new[] { 0, 1, 2, 3, 4 }, tablets.Select(t => t.laneIndex));
            foreach (var t in tablets)
            {
                Assert.AreEqual(6, t.pages.Length); Assert.IsTrue(t.pages.All(p => p != null), "every page built");
                Assert.AreEqual(4, t.targetTypeButtons.Length); Assert.AreEqual(4, t.speedButtons.Length); Assert.AreEqual(5, t.motionButtons.Length); Assert.AreEqual(4, t.distanceButtons.Length);
                Assert.IsNotNull(t.GetComponentInChildren<UnityEngine.XR.Interaction.Toolkit.UI.TrackedDeviceGraphicRaycaster>(true), "the tablet answers the XR ray");
                float laneX = (t.laneIndex - 2) * 1.6f;
                Assert.Less(Mathf.Abs(t.transform.position.x - laneX), 0.8f, "inside its booth");
            }
            var ui = Object.FindFirstObjectByType<RangeUI>(FindObjectsInactive.Include);
            Assert.IsNull(ui.mainMenuPanel); Assert.IsNull(ui.laneControlsPanel); Assert.IsNull(ui.resultsPanel);
            Assert.IsNotNull(ui.hudPanel, "the downrange HUD stays");
            var pouches = Object.FindObjectsByType<MagazineDispenser>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            Assert.AreEqual(2, pouches.Length, "two belt pouches");
            int weaponLayer = LayerMask.NameToLayer("Weapon");
            foreach (var p in pouches)
            {
                var col = p.GetComponent<BoxCollider>();
                Assert.AreEqual(weaponLayer, p.gameObject.layer, "on a layer the hands' grab caster sees (0.5.1)");
                Assert.IsFalse(col.isTrigger); Assert.AreEqual(~0, col.excludeLayers.value, "and colliding with nothing");
            }
            var racks = Object.FindObjectsByType<MagazineRack>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            Assert.AreEqual(5, racks.Length, "an ammo tray on every bench");
            foreach (var r in racks)
            {
                CollectionAssert.AreEquivalent(new[] { "pistol", "rifle", "smg", "akm", "sniper" }, r.Slots.Select(s => s.prefab.WeaponId), $"{r.name}: a magazine for every weapon");
                foreach (var s in r.Slots) Assert.AreEqual(weaponLayer, s.prefab.gameObject.layer, "magazines are grabbable (Weapon layer)");
            }
            Assert.IsNotNull(Object.FindFirstObjectByType<BeltFollower>(FindObjectsInactive.Include));
            foreach (var target in Object.FindObjectsByType<BullseyeTarget>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                Assert.AreEqual(4, target.Variants.Count, $"{target.name}: four faces");
                Assert.IsNotNull(target.SteelSwing);
            }
        }
    }
}
