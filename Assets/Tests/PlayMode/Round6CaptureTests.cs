using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using VRRange.Core;
using VRRange.Hands;
using VRRange.Modes;
using VRRange.Targets;
using VRRange.UI;
using VRRange.Weapons;

namespace VRRange.Tests
{
    /// <summary>0.5.0 review shots (Logs/shots/r6_*): armory wall, booth tablets, target faces, magazines, belt, heavy one-hand hold.</summary>
    public class Round6CaptureTests
    {
        static int EnvInt(string name, int fallback) => int.TryParse(System.Environment.GetEnvironmentVariable(name), out var v) && v > 0 ? v : fallback;

        [UnityTest]
        public IEnumerator CaptureRound6Shots()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) Assert.Ignore("No graphics device");
            var load = SceneManager.LoadSceneAsync("ShootingRange", LoadSceneMode.Single);
            while (!load.isDone) yield return null;
            yield return null; yield return null;
            var dir = Path.Combine(Application.dataPath, "..", "Logs", "shots"); Directory.CreateDirectory(dir);
            var camGo = new GameObject("ReviewCamera"); var cam = camGo.AddComponent<Camera>();
            cam.nearClipPlane = 0.02f; cam.farClipPlane = 100f; cam.fieldOfView = 70f;
            var rt = new RenderTexture(EnvInt("VRRANGE_SHOT_WIDTH", 1600), EnvInt("VRRANGE_SHOT_HEIGHT", 900), 24); cam.targetTexture = rt;
            var mainCam = Camera.main; if (mainCam != null) mainCam.enabled = false;

            IEnumerator Shot(string name, Vector3 pos, Vector3 lookAt, float fov = 70f)
            {
                cam.fieldOfView = fov; cam.transform.position = pos; cam.transform.LookAt(lookAt);
                yield return null;
                cam.Render();
                var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); tex.Apply(); RenderTexture.active = null;
                File.WriteAllBytes(Path.Combine(dir, "r6_" + name + ".png"), tex.EncodeToPNG());
                Object.Destroy(tex);
            }

            // armory wall
            yield return Shot("01_armory_wall", new Vector3(-2.2f, 1.65f, -1.75f), new Vector3(-4.6f, 1.6f, -1.75f), 75f);
            yield return Shot("02_armory_rifles_close", new Vector3(-3.5f, 1.7f, -2.1f), new Vector3(-4.55f, 1.6f, -2.1f), 70f);
            yield return Shot("03_armory_plates", new Vector3(-3.9f, 1.35f, -1.3f), new Vector3(-4.58f, 1.3f, -1.4f), 60f);
            // tablets
            var tablets = Object.FindObjectsByType<RangeTablet>(FindObjectsSortMode.None).OrderBy(t => t.laneIndex).ToArray();
            Assert.AreEqual(5, tablets.Length, "five booth tablets");
            var t3 = tablets[2];
            var eye = new Vector3(EnvironmentBuilder3X(2) + 0.05f, 1.62f, -0.4f);
            yield return Shot("04_booth_with_tablet", new Vector3(EnvironmentBuilder3X(2) - 0.1f, 1.65f, -0.75f), new Vector3(EnvironmentBuilder3X(2) + 0.3f, 1.25f, 0.6f), 80f);
            yield return Shot("05_tablet_home", eye, t3.transform.position, 40f);
            t3.ShowPage(TabletPage.Practice); yield return null;
            yield return Shot("06_tablet_practice", eye, t3.transform.position, 40f);
            t3.ShowPage(TabletPage.Challenges); yield return null;
            yield return Shot("07_tablet_challenges", eye, t3.transform.position, 40f);
            t3.ShowPage(TabletPage.Radio); yield return null;
            yield return Shot("08_tablet_radio", eye, t3.transform.position, 40f);
            t3.ShowPage(TabletPage.Help); yield return null;
            yield return Shot("09_tablet_help", eye, t3.transform.position, 40f);
            t3.ShowPage(TabletPage.Home);
            yield return Shot("10_all_tablets", new Vector3(0f, 2.3f, -2.6f), new Vector3(0f, 1.2f, 0.4f), 85f);
            // target types at 5 m on the centre lane
            var gm = GameModeManager.Instance;
            gm.SetPracticeDistance(5f);
            foreach (TargetType type in System.Enum.GetValues(typeof(TargetType)))
            {
                gm.SetTargetType(type); yield return null; yield return null;
                var lane = gm.Lanes[2];
                var face = lane.Target.Face.position;
                yield return Shot($"11_target_{type}", new Vector3(face.x, 1.55f, face.z - 2.2f), face + Vector3.down * 0.05f, 45f);
                if (type == TargetType.Steel)
                {
                    yield return Shot("11b_steel_close", new Vector3(face.x + 0.45f, 1.7f, face.z - 0.9f), face + Vector3.up * 0.1f, 50f);
                    lane.Target.SteelSwing.Kick(); yield return new WaitForSeconds(0.12f);
                    yield return Shot("11c_steel_swinging", new Vector3(face.x + 1.0f, 1.6f, face.z - 0.5f), face + Vector3.up * 0.1f, 50f);
                }
            }
            gm.SetTargetType(TargetType.Bullseye);
            // magazines: AKM with and without its magazine, a dropped magazine, belt + tray
            var akm = XrTestRig.AllWeapons().First(w => w.Definition.weaponId == "akm");
            var mgr0 = Object.FindFirstObjectByType<XRInteractionManager>();
            var akmHook = akm.GetComponent<WeaponHome>().HomeSocket; akmHook.socketActive = false; // off its wall hook (and the hook must not grab it back)
            if (akm.Grab.isSelected) mgr0.CancelInteractableSelection((IXRSelectInteractable)akm.Grab);
            yield return null;
            var akmBody = akm.GetComponent<Rigidbody>(); akmBody.isKinematic = true;
            var old = akm.transform.position; var oldRot = akm.transform.rotation;
            akm.transform.SetPositionAndRotation(new Vector3(0f, 1.4f, -1.4f), Quaternion.Euler(0f, 90f, 0f));
            yield return null;
            yield return Shot("12_akm_with_magazine", new Vector3(0f, 1.45f, -0.75f), new Vector3(0f, 1.38f, -1.4f), 50f);
            var dropped = akm.EjectMagazine(); yield return null;
            if (dropped != null) { dropped.GetComponent<Rigidbody>().isKinematic = true; dropped.transform.position += new Vector3(0f, -0.12f, 0.12f); }
            yield return Shot("13_akm_magazine_out", new Vector3(0f, 1.45f, -0.75f), new Vector3(0f, 1.3f, -1.4f), 50f);
            akm.RefillInstant(); akmHook.socketActive = true; akm.GetComponent<WeaponHome>().ReturnHome();
            var trays = GameObject.Find("MagazineTrays");
            if (trays != null) { var tr = trays.transform.GetChild(2); yield return Shot("14_booth_tray", tr.position + new Vector3(0.25f, 0.35f, -0.35f), tr.position, 55f); }
            var belt = GameObject.Find("MagazineBelt");
            if (belt != null) { yield return null; yield return Shot("15_belt", belt.transform.position + belt.transform.forward * 0.6f + Vector3.up * 0.25f, belt.transform.position, 60f); }
            // heavy rifle held one-handed (the hand rides with the drooping gun) and two-handed
            var hands = Object.FindObjectsByType<HandPresence>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var h in hands) for (var t = h.transform; t != null; t = t.parent) if (!t.gameObject.activeSelf) t.gameObject.SetActive(true);
            var right = hands.First(h => !h.IsLeft); var left = hands.First(h => h.IsLeft);
            yield return null;
            var controller = right.transform.parent; controller.SetPositionAndRotation(new Vector3(0.2f, 1.3f, -1.0f), Quaternion.identity);
            left.transform.parent.SetPositionAndRotation(new Vector3(-0.3f, 1.2f, -1.1f), Quaternion.identity);
            var interactor = controller.GetComponentInChildren<XRBaseInputInteractor>(true);
            var manager = Object.FindFirstObjectByType<XRInteractionManager>();
            var rifle = XrTestRig.AllWeapons().First(w => w.Definition.weaponId == "rifle");
            manager.SelectEnter((IXRSelectInteractor)interactor, (IXRSelectInteractable)rifle.Grab);
            yield return new WaitForSeconds(1.0f);
            yield return Shot("16_rifle_one_hand_droop_side", controller.position + new Vector3(0.65f, 0.05f, 0.25f), controller.position + new Vector3(0f, -0.05f, 0.25f), 55f);
            var palmToGrip = Vector3.Distance(right.PalmSkinWorldPosition, rifle.Handling.PrimaryGripWorld);
            Debug.Log($"[VRRange][R6] one-handed rifle: sag {rifle.Handling.CurrentSagDegrees:0.0} deg, palm skin to grip anchor {palmToGrip * 1000f:0.0} mm, rigid {right.IsRigidlyAttached}");
            manager.SelectExit((IXRSelectInteractor)interactor, (IXRSelectInteractable)rifle.Grab);
            rifle.GetComponent<WeaponHome>().ReturnHome(); yield return null;
            // 0.5.1: the trigger finger on every weapon (right side = palm side of a right hand), resting and pulled
            foreach (var id in new[] { "pistol", "rifle", "smg", "akm", "sniper" })
            {
                var w = XrTestRig.AllWeapons().First(x => x.Definition.weaponId == id);
                controller.SetPositionAndRotation(new Vector3(0.2f, 1.3f, -1.0f), Quaternion.identity);
                right.SetInputOverride(1f, 0f);
                manager.SelectEnter((IXRSelectInteractor)interactor, (IXRSelectInteractable)w.Grab);
                yield return new WaitForSeconds(1.2f);
                var pad = w.GetComponent<WeaponAnimator>().TriggerPad;
                var at = pad != null ? pad.position : w.transform.position;
                yield return Shot($"17_trigger_{id}_rest", at + w.transform.right * 0.22f + w.transform.up * 0.02f, at, 40f);
                yield return Shot($"17_trigger_{id}_rest_left", at - w.transform.right * 0.22f + w.transform.up * 0.02f, at, 40f);
                right.SetInputOverride(1f, 1f); yield return new WaitForSeconds(0.5f);
                yield return Shot($"17_trigger_{id}_pulled", at + w.transform.right * 0.22f + w.transform.up * 0.02f, at, 40f);
                right.SetInputOverride(null, null);
                manager.SelectExit((IXRSelectInteractor)interactor, (IXRSelectInteractable)w.Grab);
                w.GetComponent<WeaponHome>().ReturnHome(); yield return null;
            }
            cam.targetTexture = null; rt.Release();
        }

        static float EnvironmentBuilder3X(int lane) => (lane - 2) * 1.6f;
    }
}
