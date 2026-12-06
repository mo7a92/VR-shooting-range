using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using VRRange.Core;
using VRRange.Hands;
using VRRange.Weapons;

namespace VRRange.Tests
{
    /// <summary>
    /// 0.5.2 (owner, headset: "the AKM magazine can't be loaded", "the sniper magazine won't drop", "the hand holds the new
    /// magazine the wrong way"): every reload is done with the REAL rig hands - the right hand's Near-Far interactor holds the
    /// weapon, the left one holds a magazine taken from the booth tray, and only the left controller moves to push the
    /// magazine up into the magwell. Review shots of the hold go to Logs/shots/r8_*.
    /// </summary>
    public class Round8ReloadTests
    {
        [UnitySetUp] public IEnumerator Setup() => XrTestRig.LoadScene();

        static Weapon ById(string id) => XrTestRig.AllWeapons().First(w => w.Definition.weaponId == id);

        sealed class Rig
        {
            public HandPresence right, left;
            public Transform rightCtl, leftCtl;
            public NearFarInteractor rightNf, leftNf;
        }

        static IEnumerator MakeRig(Rig rig)
        {
            var hands = Object.FindObjectsByType<HandPresence>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var h in hands) for (var t = h.transform; t != null; t = t.parent) if (!t.gameObject.activeSelf) t.gameObject.SetActive(true);
            yield return null;
            rig.right = hands.First(h => !h.IsLeft); rig.left = hands.First(h => h.IsLeft);
            rig.rightCtl = rig.right.transform.parent; rig.leftCtl = rig.left.transform.parent;
            XrTestRig.FreezeTracking(rig.rightCtl); XrTestRig.FreezeTracking(rig.leftCtl); XrTestRig.FreezeTracking(Camera.main != null ? Camera.main.transform : null);
            rig.rightNf = rig.rightCtl.GetComponentInChildren<NearFarInteractor>(true);
            rig.leftNf = rig.leftCtl.GetComponentInChildren<NearFarInteractor>(true);
            rig.rightCtl.SetPositionAndRotation(new Vector3(0.15f, 1.3f, -1.0f), Quaternion.identity);
            rig.leftCtl.SetPositionAndRotation(new Vector3(-0.25f, 1.15f, -1.05f), Quaternion.identity);
            rig.right.SetInputOverride(1f, 0f); rig.left.SetInputOverride(1f, 0f);
            yield return null;
        }

        /// <summary>Moves the left controller so that the held magazine's feed end goes to <paramref name="target"/> (several settling steps).</summary>
        static IEnumerator MoveFeedEndTo(Transform ctl, Magazine mag, Vector3 target, int steps = 4)
        {
            for (int i = 0; i < steps && mag != null && !mag.IsConsumed; i++)
            {
                ctl.position += target - mag.InsertPoint.position;
                yield return null; yield return null;
            }
        }

        static IEnumerator Shot(string name, Vector3 pos, Vector3 look)
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) yield break;
            var dir = Path.Combine(Application.dataPath, "..", "Logs", "shots"); Directory.CreateDirectory(dir);
            var go = new GameObject("ShotCam"); var cam = go.AddComponent<Camera>(); cam.nearClipPlane = 0.01f; cam.fieldOfView = 45f;
            var rt = new RenderTexture(960, 640, 24); cam.targetTexture = rt;
            go.transform.position = pos; go.transform.LookAt(look);
            yield return null;
            cam.Render();
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); tex.Apply(); RenderTexture.active = null;
            File.WriteAllBytes(Path.Combine(dir, $"r8_{name}.png"), tex.EncodeToPNG());
            Object.Destroy(tex); cam.targetTexture = null; rt.Release(); Object.Destroy(go);
        }

        [UnityTest]
        public IEnumerator RealHandsReloadEveryWeaponFromTheTray()
        {
            var failures = new List<string>();
            yield return ReloadAll(new[] { "pistol", "rifle", "smg", "akm", "sniper" }, false, Quaternion.identity, Quaternion.identity, "", failures);
            CollectionAssert.IsEmpty(failures);
        }

        /// <summary>Left-handed shooter: the weapon in the left hand, the magazine in the right, both wrists at a natural roll.</summary>
        [UnityTest]
        public IEnumerator MirroredHandsWithRolledWristsReloadToo()
        {
            var failures = new List<string>();
            yield return ReloadAll(new[] { "pistol", "akm", "sniper" }, true, Quaternion.Euler(0f, 0f, 20f), Quaternion.Euler(10f, -15f, -25f), "m_", failures);
            CollectionAssert.IsEmpty(failures);
        }

        IEnumerator ReloadAll(string[] ids, bool mirrored, Quaternion gunRot, Quaternion magRot, string shotPrefix, List<string> failures)
        {
            var rig = new Rig(); yield return MakeRig(rig);
            var rack = Object.FindObjectsByType<MagazineRack>(FindObjectsSortMode.None).OrderBy(r => Mathf.Abs(r.transform.position.x)).First();
            var gunCtl = mirrored ? rig.leftCtl : rig.rightCtl; var gunNf = mirrored ? rig.leftNf : rig.rightNf;
            var magCtl = mirrored ? rig.rightCtl : rig.leftCtl; var magNf = mirrored ? rig.rightNf : rig.leftNf; var magHand = mirrored ? rig.right : rig.left;
            var gunPos = new Vector3(mirrored ? -0.15f : 0.15f, 1.3f, -1.0f); var magPos = new Vector3(mirrored ? 0.25f : -0.25f, 1.15f, -1.05f);
            string magSide = mirrored ? "right" : "left";
            foreach (var id in ids)
            {
                var w = ById(id);
                gunCtl.SetPositionAndRotation(gunPos, gunRot);
                XrTestRig.Manager.SelectEnter((IXRSelectInteractor)gunNf, (IXRSelectInteractable)w.Grab);
                yield return XrTestRig.WaitSeconds(0.6f);
                Assert.IsTrue(w.UsesDetachableMagazine, $"{w.DisplayName}: has a detachable magazine (0.5.2: the sniper too)");
                var dropped = w.EjectMagazine();
                if (dropped == null) { failures.Add($"{w.DisplayName}: A/X did not drop the magazine"); }
                Assert.IsFalse(w.HasMagazine, $"{w.DisplayName}: magwell empty after A/X");
                // the left hand takes this weapon's magazine from the tray
                var slot = rack.Slots.First(s => s.current != null && s.current.WeaponId == id);
                var mag = slot.current;
                magCtl.SetPositionAndRotation(magPos, magRot);
                XrTestRig.Manager.SelectEnter((IXRSelectInteractor)magNf, (IXRSelectInteractable)mag.Grab);
                yield return XrTestRig.WaitSeconds(0.4f);
                Assert.IsTrue(mag.IsHeld, $"{w.DisplayName}: the {magSide} hand holds the magazine");
                // the hold: the magazine runs through the fist (feed end up along the fist, nose forward), not across or reversed
                var palm = magHand.PalmWorldPosition;
                var wristToKnuckle = (magHand.MiddleKnuckleWorldPosition - magHand.WristWorldPosition).normalized;
                float upVsWorld = Vector3.Dot(mag.InsertPoint.up, Vector3.up);
                float noseVsFingers = Vector3.Dot(mag.InsertPoint.forward, wristToKnuckle);
                float bodyToPalm = Vector3.Distance(mag.GetComponent<BoxCollider>().bounds.ClosestPoint(palm), palm);
                Debug.Log($"[VRRange][R8] {w.DisplayName} magazine in the {magSide} hand: feed end up {upVsWorld:0.00} (world), nose along the fingers {noseVsFingers:0.00}, body {bodyToPalm * 1000f:0} mm from the palm centre");
                if (upVsWorld < (mirrored ? 0.35f : 0.5f)) failures.Add($"{w.DisplayName}: the held magazine is not upright (feed end up {upVsWorld:0.00})");
                if (noseVsFingers < 0.2f) failures.Add($"{w.DisplayName}: the held magazine faces backwards (nose along the fingers {noseVsFingers:0.00})");
                if (bodyToPalm > 0.04f) failures.Add($"{w.DisplayName}: the magazine is not in the hand ({bodyToPalm * 1000f:0} mm from the palm)");
                // the feed end stands clear of the fist (short magazines too), so it can go into the magwell and the player sees it
                float topAbovePalm = Vector3.Dot(mag.InsertPoint.position - palm, mag.InsertPoint.up);
                Debug.Log($"[VRRange][R8] {w.DisplayName}: feed end {topAbovePalm * 1000f:0} mm above the palm centre");
                if (topAbovePalm < 0.06f) failures.Add($"{w.DisplayName}: the feed end is buried in the fist ({topAbovePalm * 1000f:0} mm above the palm)");
                var hold = magCtl.position;
                yield return Shot($"{shotPrefix}{id}_hold_side", hold + new Vector3(-0.35f, 0.05f, 0.05f), mag.transform.position);
                yield return Shot($"{shotPrefix}{id}_hold_front", hold + new Vector3(0.05f, 0.05f, 0.4f), mag.transform.position);
                yield return Shot($"{shotPrefix}{id}_hold_eye", hold + new Vector3(0.1f, 0.4f, -0.3f), mag.transform.position);
                // push it up into the magwell: from 12 cm below along the magwell's axis, the left controller only (it keeps its natural
                // orientation; the weapon is held level by the right hand)
                var well = w.MagWell;
                yield return MoveFeedEndTo(magCtl, mag, well.position - well.up * 0.12f);
                if (mag != null && !mag.IsConsumed)
                    Debug.Log($"[VRRange][R8] {w.DisplayName}: below the magwell, magazine up vs magwell up {Vector3.Dot(mag.InsertPoint.up, well.up):0.00}, nose vs muzzle {Vector3.Dot(mag.InsertPoint.forward, well.forward):0.00}");
                for (int k = 1; k <= 8 && !w.HasMagazine; k++) yield return MoveFeedEndTo(magCtl, mag, well.position - well.up * (0.12f - k * 0.015f), 2);
                yield return null;
                if (!w.HasMagazine) failures.Add($"{w.DisplayName}: the magazine pushed into the magwell by the real hand did not seat ({(mag != null ? Vector3.Distance(mag.InsertPoint.position, well.position) * 1000f : -1f):0} mm off, up dot {(mag != null ? Vector3.Dot(mag.InsertPoint.up, well.up) : 0f):0.00})");
                else if (w.Rounds != w.MagazineSize) failures.Add($"{w.DisplayName}: seated with {w.Rounds} rounds");
                if (w.HasMagazine && w.IsBoltAction)
                {
                    Assert.IsTrue(w.NeedsBoltCycle, "an emptied bolt action needs the bolt worked to chamber from the new magazine");
                    yield return XrTestRig.WaitSeconds(w.Definition.SecondsBetweenShots + 0.05f);
                    Assert.IsFalse(w.TryFire(), "no round chambered yet"); Assert.IsTrue(w.CycleBolt());
                    yield return XrTestRig.WaitSeconds(w.Definition.boltCycleSeconds + 0.1f);
                }
                yield return XrTestRig.WaitSeconds(w.Definition.SecondsBetweenShots + 0.25f);
                if (w.HasMagazine && !w.TryFire()) failures.Add($"{w.DisplayName}: does not fire after the reload");
                if (mag != null && mag.Grab.isSelected) XrTestRig.Manager.CancelInteractableSelection((IXRSelectInteractable)mag.Grab);
                XrTestRig.Manager.SelectExit((IXRSelectInteractor)gunNf, (IXRSelectInteractable)w.Grab);
                w.RefillInstant(); w.GetComponent<WeaponHome>().ReturnHome();
                yield return XrTestRig.WaitSeconds(0.2f);
            }
        }
    }
}
