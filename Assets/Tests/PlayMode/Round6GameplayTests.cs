using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using VRRange.Ballistics;
using VRRange.Core;
using VRRange.Hands;
using VRRange.Modes;
using VRRange.Scoring;
using VRRange.Targets;
using VRRange.Weapons;

namespace VRRange.Tests
{
    /// <summary>
    /// 0.5.0 (owner's list): heavy weapons are torn out of a single hand after 2 s of fire, recoil and sway are stronger, the
    /// hand stays glued to the grip, magazines are reloaded by hand from the belt / trays, targets come in four types and four
    /// speeds, and the wall hooks only take their own weapon.
    /// </summary>
    /// <summary>Records the hand root's pose in the weapon's frame after every LateUpdate (very late execution order).</summary>
    [DefaultExecutionOrder(32000)]
    public class EndOfFrameRecorder : MonoBehaviour
    {
        public Transform weapon, hand;
        public float maxDrift, maxAngle; public int frames, worstFrame;
        Pose m_Rest; bool m_Has;
        public void Begin() { m_Has = false; maxDrift = 0f; maxAngle = 0f; frames = 0; }
        void LateUpdate()
        {
            if (weapon == null || hand == null) return;
            var inv = Quaternion.Inverse(weapon.rotation);
            var r = new Pose(inv * (hand.position - weapon.position), inv * hand.rotation);
            if (!m_Has) { m_Rest = r; m_Has = true; return; }
            frames++;
            float d = Vector3.Distance(r.position, m_Rest.position), a = Quaternion.Angle(r.rotation, m_Rest.rotation);
            if (d > maxDrift) { maxDrift = d; worstFrame = frames; }
            maxAngle = Mathf.Max(maxAngle, a);
        }
    }

    public class Round6GameplayTests
    {
        static readonly Vector3 HandPos = new Vector3(0f, 1.4f, -1f);
        readonly List<GameObject> m_Temp = new List<GameObject>();

        [UnitySetUp] public IEnumerator Setup() => XrTestRig.LoadScene();

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.timeScale = 1f;
            foreach (var go in m_Temp) if (go != null) Object.Destroy(go);
            m_Temp.Clear();
            yield return null;
        }

        XRDirectInteractor Hand(string name, Vector3 pos, InteractorHandedness h) { var hand = XrTestRig.MakeHand(name, pos, Quaternion.identity, h); m_Temp.Add(hand.gameObject); return hand; }
        static Weapon ById(string id) => XrTestRig.AllWeapons().First(w => w.Definition.weaponId == id);

        /// <summary>Holds the trigger (auto) or keeps pulling it (semi / bolt) for the given time; returns when the weapon left the hand or the time ran out.</summary>
        static IEnumerator FireFor(Weapon w, XRDirectInteractor hand, float seconds, System.Action<float> wrenchedAt)
        {
            float t0 = Time.time; bool wrenched = false;
            System.Action<Weapon> onW = _ => { wrenched = true; wrenchedAt?.Invoke(Time.time - t0); };
            w.Wrenched += onW;
            if (w.CurrentFireMode != FireMode.Auto && w.Definition.Supports(FireMode.Auto)) w.ToggleFireMode();
            if (w.CurrentFireMode == FireMode.Auto) XrTestRig.PullTrigger(hand, w);
            while (Time.time - t0 < seconds && !wrenched)
            {
                if (w.Rounds < 3) w.RefillInstant();
                if (w.CurrentFireMode != FireMode.Auto)
                {
                    if (w.NeedsBoltCycle) w.CycleBolt();
                    else { XrTestRig.PullTrigger(hand, w); XrTestRig.ReleaseTrigger(hand, w); }
                }
                yield return null;
            }
            if (w.IsHeld && w.CurrentFireMode == FireMode.Auto) XrTestRig.ReleaseTrigger(hand, w);
            w.Wrenched -= onW;
        }

        [UnityTest]
        public IEnumerator HeavyRifleFiredOneHandedForTwoSecondsIsTornFromTheHand()
        {
            var rifle = ById("rifle");
            Assert.AreEqual(2f, rifle.Definition.oneHandWrenchSeconds, "heavy weapons: 2 s one-handed");
            var hand = Hand("R", HandPos, InteractorHandedness.Right);
            yield return XrTestRig.Grab(hand, rifle);
            float at = -1f; int anyWrench = 0; System.Action<Weapon> any = _ => anyWrench++; Weapon.AnyWrenched += any;
            yield return FireFor(rifle, hand, 3.5f, t => at = t);
            Weapon.AnyWrenched -= any;
            Assert.Greater(at, 0f, "the rifle was torn from the hand");
            Assert.That(at, Is.InRange(1.9f, 2.4f), "after about two seconds of one-handed fire");
            Assert.AreEqual(1, anyWrench);
            Assert.IsFalse(rifle.IsHeld, "the hand let go"); Assert.IsFalse(hand.hasSelection);
            Assert.IsTrue(rifle.IsRegrabBlocked, "it cannot be caught at once");
            Assert.IsFalse(rifle.Process(hand, rifle.Grab), "the select filter refuses a hand");
            yield return null; yield return new WaitForFixedUpdate(); yield return new WaitForFixedUpdate();
            var body = rifle.GetComponent<Rigidbody>();
            Assert.IsFalse(body.isKinematic, "it flies free");
            Assert.Greater(body.linearVelocity.y, 0.8f, "kicked up out of the hand");
            Assert.Greater(body.angularVelocity.magnitude, 3f, "and tumbling");
            yield return XrTestRig.WaitSeconds(rifle.Definition.wrenchRegrabDelaySeconds + 0.1f);
            Assert.IsTrue(rifle.Process(hand, rifle.Grab), "it can be picked up again once it has landed");
            rifle.GetComponent<WeaponHome>().ReturnHome();
        }

        [UnityTest]
        public IEnumerator TwoHandsOrALightWeaponNeverLoseTheGun()
        {
            var rifle = ById("akm");
            var right = Hand("R", HandPos, InteractorHandedness.Right);
            var left = Hand("L", HandPos + new Vector3(-0.05f, 0.05f, 0.3f), InteractorHandedness.Left);
            yield return XrTestRig.Grab(right, rifle); yield return XrTestRig.Grab(left, rifle);
            Assert.AreEqual(2, rifle.HandCount);
            float at = -1f;
            yield return FireFor(rifle, right, 3.0f, t => at = t);
            Assert.Less(at, 0f, "two hands control the AKM through 3 s of fire"); Assert.IsTrue(rifle.IsHeld);
            XrTestRig.Release(left, rifle); XrTestRig.Release(right, rifle); rifle.GetComponent<WeaponHome>().ReturnHome(); yield return null;
            foreach (var id in new[] { "pistol", "smg" })
            {
                var w = ById(id);
                yield return XrTestRig.Grab(right, w);
                at = -1f;
                yield return FireFor(w, right, 3.0f, t => at = t);
                Assert.Less(at, 0f, $"the {w.DisplayName} stays in one hand"); Assert.IsTrue(w.IsHeld);
                XrTestRig.Release(right, w); w.GetComponent<WeaponHome>().ReturnHome(); yield return null;
            }
        }

        [UnityTest]
        public IEnumerator OneHandedSniperStringCountsTheBoltTimeAndIsTornAway()
        {
            var sniper = ById("sniper");
            var hand = Hand("R", HandPos, InteractorHandedness.Right);
            yield return XrTestRig.Grab(hand, sniper);
            float at = -1f;
            yield return FireFor(sniper, hand, 5f, t => at = t);
            Assert.Greater(at, 1.9f, "a bolt-action string of shots one-handed for 2 s"); Assert.Less(at, 4f);
            Assert.IsFalse(sniper.IsHeld);
            sniper.GetComponent<WeaponHome>().ReturnHome();
        }

        [UnityTest]
        public IEnumerator RecoilAndSwayAreStrongerThanIn041()
        {
            // 0.4.1 values: kick up, one-hand sway, two-hand sway, unsupported and supported recoil multipliers
            var old = new Dictionary<string, float[]>
            {
                ["pistol"] = new[] { 9f, 0.3f, 0.12f, 1.3f, 0.75f },
                ["rifle"] = new[] { 4f, 1.6f, 0.15f, 2.8f, 0.6f },
                ["smg"] = new[] { 2.6f, 0.9f, 0.15f, 2.0f, 0.65f },
                ["akm"] = new[] { 5.5f, 1.7f, 0.15f, 3.0f, 0.65f },
                ["sniper"] = new[] { 9f, 2.0f, 0.12f, 3.2f, 0.7f },
            };
            foreach (var kv in old)
            {
                var d = ById(kv.Key).Definition;
                Assert.Greater(d.kickUpDegrees, kv.Value[0], $"{d.displayName}: muzzle kick");
                Assert.Greater(d.oneHandSwayDegrees, kv.Value[1], $"{d.displayName}: one-handed sway");
                Assert.Greater(d.twoHandSwayDegrees, kv.Value[2], $"{d.displayName}: two-handed sway");
                Assert.Greater(d.recoilUnsupportedMultiplier, kv.Value[3], $"{d.displayName}: one-handed recoil");
                Assert.Greater(d.recoilSupportedMultiplier, kv.Value[4], $"{d.displayName}: two-handed recoil");
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator TheHandStaysOnTheGripWhileTheGunMovesSwaysAndRecoils()
        {
            // the real rig hand (HandPresence on the controller) holding the heavy rifle one-handed
            var hands = Object.FindObjectsByType<HandPresence>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var h in hands) for (var tr = h.transform; tr != null; tr = tr.parent) if (!tr.gameObject.activeSelf) tr.gameObject.SetActive(true);
            var right = hands.First(h => !h.IsLeft);
            yield return null;
            var controller = right.transform.parent;
            controller.SetPositionAndRotation(new Vector3(0.2f, 1.3f, -1.0f), Quaternion.identity);
            var interactor = controller.GetComponentInChildren<XRBaseInputInteractor>(true);
            var rifle = ById("rifle");
            XrTestRig.Manager.SelectEnter((IXRSelectInteractor)interactor, (IXRSelectInteractable)rifle.Grab);
            yield return XrTestRig.WaitUntil(() => right.IsRigidlyAttached, 1f, "the hand snaps onto the grip");
            yield return XrTestRig.WaitSeconds(0.8f); // contact solve settles
            // measured at the end of each frame (after every LateUpdate), where the rendered hand and weapon poses are final
            var rec = new GameObject("PoseRecorder").AddComponent<EndOfFrameRecorder>(); m_Temp.Add(rec.gameObject);
            rec.weapon = rifle.transform; rec.hand = right.HandRoot; rec.Begin();
            float maxD = 0f, maxA = 0f;
            void Check() { maxD = rec.maxDrift; maxA = rec.maxAngle; }
            // swing the controller around (the heavy rifle lags, sags and sways behind it), turn it right round, and fire
            for (int i = 0; i < 90; i++)
            {
                float t = i / 90f;
                controller.SetPositionAndRotation(new Vector3(0.2f + Mathf.Sin(t * 12f) * 0.25f, 1.3f + Mathf.Sin(t * 9f) * 0.15f, -1f), Quaternion.Euler(Mathf.Sin(t * 7f) * 30f, t * 200f, Mathf.Sin(t * 5f) * 20f));
                if (i < 30 && i % 10 == 0) rifle.TryFire(); // a few shots: recoil, but no 2 s one-handed string (that would tear the rifle away)
                yield return null;
                Check();
            }
            Debug.Log($"[VRRange][R6] hand vs grip while moving: max drift {maxD * 1000f:0.00} mm, {maxA:0.00} deg over {rec.frames} frames (worst at frame {rec.worstFrame}; sag {rifle.Handling.CurrentSagDegrees:0.0} deg, held {right.HeldWeapon?.name})");
            Assert.Greater(rec.frames, 60, "frames recorded");
            Assert.Less(maxD, 0.004f, "the hand rides with the gun (no lag behind it)");
            Assert.Less(maxA, 2f, "and turns with it (the heavy gun's droop turns the wrist)");
            Assert.Greater(rifle.Handling.CurrentSagDegrees, 5f, "the weight effect is still there one-handed");
            XrTestRig.Manager.SelectExit((IXRSelectInteractor)interactor, (IXRSelectInteractable)rifle.Grab);
        }

        [UnityTest]
        public IEnumerator EveryTargetTypeShowsItsFaceAndScoresItsZones()
        {
            var gm = GameModeManager.Instance;
            var lane = gm.Lanes[1];
            int hits = 0; HitResult last = default; System.Action<HitResult> on = r => { hits++; last = r; }; ScoreManager.Instance.HitRegistered += on;
            void Hit(Vector2 local) { var f = lane.Target.Face; lane.Target.OnProjectileHit(new HitInfo { point = f.TransformPoint(local), normal = -f.forward, travelDistance = 10f }); }
            gm.SetTargetType(TargetType.Bullseye); yield return null;
            Hit(Vector2.zero); Assert.AreEqual(10, last.points, "bullseye centre");
            gm.SetTargetType(TargetType.Silhouette); yield return null;
            Assert.IsTrue(lane.Target.Variants.Single(v => v.type == TargetType.Silhouette).root.activeInHierarchy);
            Assert.IsFalse(lane.Target.Variants.Single(v => v.type == TargetType.Bullseye).root.activeInHierarchy, "one face at a time");
            Hit(new Vector2(0f, 0f)); Assert.AreEqual(10, last.points); Assert.AreEqual("A zone", last.ringName);
            Hit(new Vector2(0.12f, -0.2f)); Assert.AreEqual(7, last.points, "C zone");
            Hit(new Vector2(0.2f, 0f)); Assert.AreEqual(4, last.points, "D zone");
            Hit(new Vector2(0f, 0.27f)); Assert.AreEqual(10, last.points, "head A");
            Hit(new Vector2(0.225f, 0.165f)); Assert.AreEqual(0, last.points, "the cut-away shoulder corner is a miss");
            gm.SetTargetType(TargetType.Steel); yield return null;
            var swing = lane.Target.SteelSwing;
            Hit(new Vector2(0.05f, -0.03f)); Assert.AreEqual(10, last.points, "steel hit"); Assert.AreEqual("Steel", last.ringName);
            yield return XrTestRig.WaitSeconds(0.15f);
            Assert.Greater(Mathf.Abs(swing.Angle), 3f, "the plate swings when hit");
            yield return XrTestRig.WaitSeconds(3f);
            Assert.Less(Mathf.Abs(swing.Angle), 1f, "and settles");
            gm.SetTargetType(TargetType.Precision); yield return null;
            Hit(Vector2.zero); Assert.AreEqual(15, last.points, "precision bullseye: half as much again");
            Hit(new Vector2(0.09f, 0f)); Assert.Less(last.points, 15, "the small rings are tight");
            ScoreManager.Instance.HitRegistered -= on;
            gm.SetTargetType(TargetType.Bullseye);
            Assert.AreEqual(TargetType.Bullseye, lane.Target.Type);
        }

        [UnityTest]
        public IEnumerator SpeedPresetsChangeHowFastTheTargetsMove()
        {
            var gm = GameModeManager.Instance;
            gm.SetPracticeMotion(TargetMotion.Random);
            float Travel(int speed)
            {
                gm.SetPracticeSpeedIndex(speed);
                return gm.Lanes[2].Motion.EffectiveSpeed;
            }
            float slow = Travel(0), normal = Travel(1), fast = Travel(2), extreme = Travel(3);
            Assert.Less(slow, normal); Assert.Less(normal, fast); Assert.Less(fast, extreme);
            Assert.AreEqual(gm.Settings.Profile(gm.CurrentDifficulty).moveSpeed * gm.Settings.speedPresets[3], extreme, 1e-4f);
            // measured on the moving carrier
            var carrier = gm.Lanes[2].Motion.Carrier;
            gm.SetPracticeSpeedIndex(0); yield return null;
            var p0 = carrier.position; yield return XrTestRig.WaitSeconds(0.5f); float dSlow = Vector3.Distance(p0, carrier.position);
            gm.SetPracticeSpeedIndex(3); yield return null;
            p0 = carrier.position; yield return XrTestRig.WaitSeconds(0.5f); float dFast = Vector3.Distance(p0, carrier.position);
            Assert.Greater(dFast, dSlow * 2.5f, $"extreme targets move much faster ({dFast:0.00} m vs {dSlow:0.00} m in 0.5 s)");
            gm.SetPracticeSpeedIndex(1); gm.SetPracticeMotion(TargetMotion.Static);
        }

        [UnityTest]
        public IEnumerator TheTrayPutsAMagazineForTheOtherHandsWeaponIntoTheFreeHand()
        {
            var rifle = ById("rifle");
            var right = Hand("R", HandPos, InteractorHandedness.Right);
            var left = Hand("L", HandPos + Vector3.left * 0.4f, InteractorHandedness.Left);
            yield return XrTestRig.Grab(right, rifle);
            var tray = Object.FindObjectsByType<MagazineDispenser>(FindObjectsSortMode.None).First(d => d.GetComponentInParent<BeltFollower>() == null);
            Magazine got = null; System.Action<MagazineDispenser, Magazine> on = (d, m) => got = m; MagazineDispenser.Dispensed += on;
            XrTestRig.Manager.SelectEnter((IXRSelectInteractor)left, (IXRSelectInteractable)tray.Interactable);
            yield return null; yield return null; yield return null;
            MagazineDispenser.Dispensed -= on;
            Assert.IsNotNull(got, "a magazine was handed out");
            Assert.AreEqual("rifle", got.WeaponId, "for the weapon in the other hand"); Assert.AreEqual(rifle.MagazineSize, got.Rounds, "full");
            Assert.IsTrue(got.IsHeld); Assert.AreSame(left, got.HandHolding, "straight into the gripping hand");
            Assert.IsFalse(tray.Interactable.isSelected, "the tray itself is not carried away");
            // empty the gun, drop its magazine, push the new one in by hand
            rifle.EjectMagazine();
            Assert.IsFalse(rifle.HasMagazine);
            var well = rifle.MagWell; var gripLocal = got.transform.InverseTransformPoint(got.Grab.attachTransform.position);
            left.transform.SetPositionAndRotation(well.position + well.rotation * gripLocal, well.rotation);
            yield return null; yield return null; yield return null;
            Assert.IsTrue(rifle.HasMagazine, "seated by pushing it into the magwell"); Assert.AreEqual(rifle.MagazineSize, rifle.Rounds);
            Assert.IsFalse(left.hasSelection, "the hand is empty again");
            // no weapon in the other hand: the last weapon held
            XrTestRig.Release(right, rifle); rifle.GetComponent<WeaponHome>().ReturnHome(); yield return null;
            Assert.AreSame(rifle, Weapon.LastHeld);
            var belt = Object.FindObjectsByType<MagazineDispenser>(FindObjectsSortMode.None).First(d => d.GetComponentInParent<BeltFollower>() != null);
            Assert.AreSame(rifle, belt.WeaponFor(left), "the belt pouch falls back to the last weapon held");
        }

        [UnityTest]
        public IEnumerator WallHooksOnlyTakeTheirOwnWeaponAndAMagazineNeverSnapsOn()
        {
            var weapons = XrTestRig.AllWeapons();
            foreach (var w in weapons)
            {
                var socket = w.GetComponent<WeaponHome>().HomeSocket;
                var filter = socket.GetComponent<WeaponSocketFilter>();
                Assert.IsTrue(w.Grab.isSelected && w.Grab.interactorsSelecting[0] == (IXRSelectInteractor)socket, $"{w.DisplayName} hangs on its hook");
                Assert.IsTrue(filter.Process((IXRSelectInteractor)socket, (IXRSelectInteractable)w.Grab), "its own weapon");
                foreach (var o in weapons) if (o != w) Assert.IsFalse(filter.Process((IXRSelectInteractor)socket, (IXRSelectInteractable)o.Grab), $"{w.DisplayName} hook refuses the {o.DisplayName}");
                if (w.MagazinePrefab != null)
                {
                    var mag = w.SpawnMagazine(socket.transform.position, Quaternion.identity, 1);
                    Assert.IsFalse(filter.Process((IXRSelectInteractor)socket, (IXRSelectInteractable)mag.Grab), "a magazine never snaps onto a hook");
                    Object.Destroy(mag.gameObject);
                }
            }
            yield return null;
        }
    }
}
