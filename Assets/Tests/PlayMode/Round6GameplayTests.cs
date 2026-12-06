using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Casters;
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
            Assert.AreEqual(0.3f, rifle.Definition.oneHandWrenchSeconds, 1e-4f, "0.5.2: from 0.3 s"); Assert.AreEqual(1.3f, rifle.Definition.oneHandWrenchMaxSeconds, 1e-4f, "to 1.3 s");
            var hand = Hand("R", HandPos, InteractorHandedness.Right);
            yield return XrTestRig.Grab(hand, rifle);
            float at = -1f; int anyWrench = 0; System.Action<Weapon> any = _ => anyWrench++; Weapon.AnyWrenched += any;
            yield return FireFor(rifle, hand, 3.5f, t => at = t);
            Weapon.AnyWrenched -= any;
            Assert.Greater(at, 0f, "the rifle was torn from the hand");
            Assert.That(at, Is.InRange(0.25f, 1.45f), "within the 0.3 to 1.3 s window (plus a frame and a shot interval)");
            Assert.That(rifle.CurrentWrenchLimit, Is.InRange(0.3f, 1.3f), "the drawn limit");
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
            Assert.Greater(at, 0.25f, "a bolt-action string of shots one-handed"); Assert.Less(at, 3f);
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
            var controller = right.transform.parent; XrTestRig.FreezeTracking(controller);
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
        public IEnumerator EveryTrayHoldsARealMagazineForEveryWeaponAndRefillsIt()
        {
            // 0.5.1 (owner: "there are no magazines for the sniper or the AKM", "the magazine can't be gripped")
            var racks = Object.FindObjectsByType<MagazineRack>(FindObjectsSortMode.None);
            Assert.AreEqual(5, racks.Length, "a tray on every bench");
            var ids = new[] { "pistol", "rifle", "smg", "akm", "sniper" };
            foreach (var r in racks)
            {
                var held = r.Slots.Where(s => s.current != null).Select(s => s.current.WeaponId).ToArray();
                CollectionAssert.AreEquivalent(ids, held, $"{r.name}: one magazine per weapon");
                foreach (var s in r.Slots) { Assert.IsTrue(s.current.IsRacked); Assert.IsTrue(s.current.GetComponent<Rigidbody>().isKinematic, "lies still in its slot"); }
            }
            var rack = racks.OrderBy(r => Mathf.Abs(r.transform.position.x)).First();
            var rifle = ById("rifle");
            var right = Hand("R", HandPos, InteractorHandedness.Right);
            var left = Hand("L", HandPos + Vector3.left * 0.4f, InteractorHandedness.Left);
            yield return XrTestRig.Grab(right, rifle);
            var slot = rack.Slots.First(s => s.current.WeaponId == "rifle");
            var mag = slot.current;
            left.transform.position = mag.Grab.attachTransform.position;
            XrTestRig.Manager.SelectEnter((IXRSelectInteractor)left, (IXRSelectInteractable)mag.Grab);
            yield return null;
            Assert.IsTrue(mag.IsHeld); Assert.IsFalse(mag.IsRacked, "taken out of the tray");
            Assert.IsNull(slot.current, "the slot is empty for a moment");
            yield return XrTestRig.WaitSeconds(rack.RefillSeconds + 0.2f);
            Assert.IsNotNull(slot.current, "a fresh one appears in the slot"); Assert.AreNotSame(mag, slot.current);
            Assert.AreEqual(rifle.MagazineSize, mag.Rounds, "full");
            // reload with it
            rifle.EjectMagazine();
            var well = rifle.MagWell; var gripLocal = mag.transform.InverseTransformPoint(mag.Grab.attachTransform.position);
            left.transform.SetPositionAndRotation(well.position + well.rotation * gripLocal, well.rotation);
            yield return null; yield return null; yield return null;
            Assert.IsTrue(rifle.HasMagazine, "seated by pushing it into the magwell"); Assert.AreEqual(rifle.MagazineSize, rifle.Rounds);
            // a magazine taken from the tray and let go falls (XRI would restore the tray's kinematic state)
            var akmMag = rack.Slots.First(s => s.current != null && s.current.WeaponId == "akm").current;
            XrTestRig.Manager.SelectEnter((IXRSelectInteractor)left, (IXRSelectInteractable)akmMag.Grab); yield return null;
            XrTestRig.Manager.SelectExit((IXRSelectInteractor)left, (IXRSelectInteractable)akmMag.Grab); yield return null; yield return null;
            var body = akmMag.GetComponent<Rigidbody>();
            Assert.IsFalse(body.isKinematic, "a dropped magazine is a physics object"); Assert.IsTrue(body.useGravity);
            // the sniper's tray slot holds its box magazine (0.5.2)
            var sniperMag = rack.Slots.First(s => s.current != null && s.current.WeaponId == "sniper").current;
            Assert.IsFalse(sniperMag.IsStripperClip);
            XrTestRig.Release(right, rifle); rifle.GetComponent<WeaponHome>().ReturnHome();
        }

        [UnityTest]
        public IEnumerator RealRigHandsReachTheBeltPouchesAndTheTrayMagazines()
        {
            // the rig's own Near-Far interactors (not scripted test hands): their near caster only queries the layers PlayerRigSetup
            // allows, which is exactly what made the 0.5.0 pouches and trays ungrippable on the headset
            var nfs = Object.FindObjectsByType<NearFarInteractor>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            Assert.AreEqual(2, nfs.Length);
            foreach (var nf in nfs) for (var t = nf.transform; t != null; t = t.parent) if (!t.gameObject.activeSelf) t.gameObject.SetActive(true);
            yield return null;
            var nfR = nfs.First(n => n.handedness == InteractorHandedness.Right);
            var near = nfR.nearInteractionCaster as SphereInteractionCaster;
            Assert.IsNotNull(near);
            var controller = nfR.transform.parent; XrTestRig.FreezeTracking(controller);
            var targets = new List<IXRInteractable>();
            IEnumerator FindWith(Vector3 attachAt, IXRInteractable expected, string what)
            {
                for (int i = 0; i < 20; i++)
                {
                    controller.position += attachAt - nfR.attachTransform.position;
                    yield return null;
                    nfR.GetValidTargets(targets);
                    if (targets.Contains(expected)) break;
                }
                if (!targets.Contains(expected))
                {
                    var hits = Physics.OverlapSphere(near.effectiveCastOrigin.position, near.castRadius, near.physicsLayerMask, QueryTriggerInteraction.Ignore);
                    Debug.Log($"[VRRange][R7] caster origin {near.effectiveCastOrigin.position} radius {near.castRadius} attach {nfR.attachTransform.position} target {attachAt}; overlap: {string.Join(", ", hits.Select(h => h.name + "@" + LayerMask.LayerToName(h.gameObject.layer)))}; valid: {string.Join(", ", targets.Select(t => t.transform.name))}");
                }
                Assert.IsTrue(targets.Contains(expected), $"the real hand finds {what} (near layers {near.physicsLayerMask.value})");
            }
            var rack = Object.FindObjectsByType<MagazineRack>(FindObjectsSortMode.None).OrderBy(r => Mathf.Abs(r.transform.position.x)).First();
            foreach (var s in rack.Slots) yield return FindWith(s.current.Grab.attachTransform.position, s.current.Grab, $"the {s.label} magazine in the tray");
            var pouch = Object.FindObjectsByType<MagazineDispenser>(FindObjectsSortMode.None).First(d => d.GetComponentInParent<BeltFollower>() != null);
            yield return FindWith(pouch.transform.position, pouch.Interactable, "a belt pouch");
            // and a gripped pouch puts a magazine into that real hand
            var rifle = ById("rifle"); XrTestRig.Manager.SelectEnter((IXRSelectInteractor)Hand("L", HandPos, InteractorHandedness.Left), (IXRSelectInteractable)rifle.Grab); yield return null;
            Magazine got = null; System.Action<MagazineDispenser, Magazine> on = (d, m) => got = m; MagazineDispenser.Dispensed += on;
            XrTestRig.Manager.SelectEnter((IXRSelectInteractor)nfR, (IXRSelectInteractable)pouch.Interactable);
            yield return null; yield return null; yield return null;
            MagazineDispenser.Dispensed -= on;
            Assert.IsNotNull(got, "the pouch handed out a magazine"); Assert.AreEqual("rifle", got.WeaponId, "for the weapon in the other hand");
            Assert.IsTrue(got.Grab.interactorsSelecting.Contains(nfR), "into the gripping hand");
            XrTestRig.Manager.SelectExit((IXRSelectInteractor)nfR, (IXRSelectInteractable)got.Grab);
        }

        [UnityTest]
        public IEnumerator TheTriggerFingerRestsOnTheTriggerOfEveryWeaponAndFollowsThePull()
        {
            var hands = Object.FindObjectsByType<HandPresence>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var h in hands) for (var tr = h.transform; tr != null; tr = tr.parent) if (!tr.gameObject.activeSelf) tr.gameObject.SetActive(true);
            var right = hands.First(h => !h.IsLeft);
            yield return null;
            var controller = right.transform.parent; XrTestRig.FreezeTracking(controller);
            var interactor = controller.GetComponentInChildren<XRBaseInputInteractor>(true);
            var fails = new List<string>();
            foreach (var id in new[] { "pistol", "rifle", "smg", "akm", "sniper" })
            {
                var w = ById(id);
                controller.SetPositionAndRotation(new Vector3(0.2f, 1.3f, -1.0f), Quaternion.identity);
                right.SetInputOverride(1f, 0f);
                XrTestRig.Manager.SelectEnter((IXRSelectInteractor)interactor, (IXRSelectInteractable)w.Grab);
                yield return XrTestRig.WaitSeconds(1.2f);
                Assert.IsNotNull(w.GetComponent<WeaponAnimator>().TriggerPad, $"{w.DisplayName}: trigger pad built");
                Assert.IsTrue(right.TryGetTriggerTarget(out var rest, out var pulled), $"{w.DisplayName}: trigger target");
                if (right.TryGetJoints(HandPresence.Finger.Index, out var ij))
                {
                    var wt = w.transform; var pad = w.GetComponent<WeaponAnimator>().TriggerPad.position;
                    string L(Vector3 v) { var q = wt.InverseTransformPoint(v) * 1000f; return $"({q.x:0},{q.y:0},{q.z:0})"; }
                    Debug.Log($"[VRRange][R7] {w.DisplayName}: index joints meta {L(ij[0])} prox {L(ij[1])} inter {L(ij[2])} distal {L(ij[3])} tip {L(ij[4])}; pad {L(pad)} mm (weapon space)");
                }
                // the distal pad touches the trigger blade (gap -4..+6 mm with the finger's flesh radius), the tip reaching past it
                Assert.IsTrue(right.TryGetTriggerContact(out float gap, out bool crosses));
                Debug.Log($"[VRRange][R7] {w.DisplayName}: trigger contact gap {gap * 1000f:0.0} mm, tip across the blade {crosses} (solve {right.IndexTriggerError * 1000f:0.0}, pull solve {right.IndexPullError * 1000f:0.0})");
                if (gap > 0.006f || gap < -0.004f || !crosses) fails.Add($"{w.DisplayName}: resting finger gap {gap * 1000f:0.0} mm to the trigger, crosses {crosses}");
                right.SetInputOverride(1f, 1f); w.GetComponent<WeaponAnimator>().SetTriggerPulled(true);
                yield return XrTestRig.WaitSeconds(0.6f);
                right.TryGetTriggerContact(out gap, out crosses);
                Debug.Log($"[VRRange][R7] {w.DisplayName}: pulled contact gap {gap * 1000f:0.0} mm, across {crosses}");
                if (gap > 0.006f || gap < -0.005f || !crosses) fails.Add($"{w.DisplayName}: pulled finger gap {gap * 1000f:0.0} mm to the trigger, crosses {crosses}");
                w.GetComponent<WeaponAnimator>().SetTriggerPulled(false);
                right.SetInputOverride(null, null);
                XrTestRig.Manager.SelectExit((IXRSelectInteractor)interactor, (IXRSelectInteractable)w.Grab);
                w.GetComponent<WeaponHome>().ReturnHome();
                yield return null;
            }
            CollectionAssert.IsEmpty(fails);
        }

        [UnityTest]
        public IEnumerator AmmoCounterHidesWhileAimingAndOnTheWallAndShowsWhenLoweredOrReloading()
        {
            var rifle = ById("rifle");
            var display = rifle.GetComponentInChildren<WeaponAmmoDisplay>(true);
            var eye = Camera.main.transform; XrTestRig.FreezeTracking(eye);
            yield return XrTestRig.WaitSeconds(0.3f);
            Assert.IsFalse(display.WantsVisible, "no floating numbers on the wall"); Assert.AreEqual(0f, display.Alpha, 1e-3f);
            var right = Hand("R", HandPos, InteractorHandedness.Right);
            yield return XrTestRig.Grab(right, rifle);
            // aiming: the eye looks along the barrel from behind the weapon
            for (int i = 0; i < 30; i++) { eye.SetPositionAndRotation(rifle.Muzzle.position - rifle.Muzzle.forward * 0.6f + Vector3.up * 0.05f, Quaternion.LookRotation(rifle.Muzzle.forward)); yield return null; }
            Assert.IsTrue(display.IsAiming()); Assert.IsFalse(display.WantsVisible, "hidden while aiming"); Assert.Less(display.Alpha, 0.05f);
            // a magazine change flashes it even while aiming
            rifle.EjectMagazine(); yield return null;
            Assert.IsTrue(display.WantsVisible, "no magazine: shown");
            rifle.RefillInstant();
            for (int i = 0; i < 10; i++) { eye.SetPositionAndRotation(rifle.Muzzle.position - rifle.Muzzle.forward * 0.6f, Quaternion.LookRotation(rifle.Muzzle.forward)); yield return null; }
            yield return XrTestRig.WaitSeconds(3f);
            Assert.IsFalse(display.WantsVisible, "the flash wears off while aiming");
            // lowered: the barrel points down while the player looks ahead
            right.transform.rotation = Quaternion.Euler(60f, 0f, 0f);
            for (float t = 0f; t < 0.8f; t += Time.unscaledDeltaTime) { eye.SetPositionAndRotation(rifle.transform.position + new Vector3(0f, 0.5f, -0.4f), Quaternion.LookRotation(Vector3.forward + Vector3.down * 0.2f)); yield return null; }
            Assert.IsFalse(display.IsAiming()); Assert.IsTrue(display.WantsVisible, "shown when the gun is lowered / looked at"); Assert.Greater(display.Alpha, 0.9f);
        }

        [UnityTest]
        public IEnumerator TheIndexFingertipPokesTheTabletAndAFreeHandPointsAtIt()
        {
            var hands = Object.FindObjectsByType<HandPresence>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var h in hands) for (var tr = h.transform; tr != null; tr = tr.parent) if (!tr.gameObject.activeSelf) tr.gameObject.SetActive(true);
            yield return null; yield return null;
            var right = hands.First(h => !h.IsLeft);
            var fp = right.GetComponent<FingertipPoke>(); Assert.IsNotNull(fp, "PlayerRigSetup gave the hand a fingertip poke");
            Assert.IsTrue(fp.Poke.enableUIInteraction); Assert.AreSame(fp.PokePoint, fp.Poke.attachTransform, "the poke interactor pokes from the fingertip");
            var tab = VRRange.UI.RangeTablet.All.First(t => t.laneIndex == 2);
            tab.ShowPage(VRRange.UI.TabletPage.Home);
            var tile = tab.homeTiles[4]; // How to play
            var tileT = tile.transform; var fwd = tab.transform.forward; // the screen faces -forward (towards the shooter)
            var controller = right.transform.parent; XrTestRig.FreezeTracking(controller);
            controller.rotation = Quaternion.LookRotation(fwd, Vector3.up);
            // approach: fingertip 6 cm in front of the tile, then push 1.5 cm past the screen
            // the free hand eases after its controller (follow smoothing), so each step waits for it to settle
            IEnumerator MoveTipTo(Vector3 target, int steps)
            {
                for (int i = 0; i < steps; i++)
                {
                    right.TryGetTip(HandPresence.Finger.Index, out var tipNow);
                    controller.position += (target - tipNow);
                    yield return XrTestRig.WaitSeconds(0.12f);
                }
            }
            yield return MoveTipTo(tileT.position - fwd * 0.06f, 6);
            right.TryGetTip(HandPresence.Finger.Index, out var tipDbg);
            Debug.Log($"[VRRange][R7] poke: tip {tipDbg} tablet {tab.transform.position} dist {Vector3.Distance(tipDbg, tab.transform.position):0.000} held {right.HeldWeapon} enabled {fp.isActiveAndEnabled} poke point {fp.PokePoint.position} tablets {VRRange.UI.RangeTablet.All.Count}");
            Assert.IsTrue(fp.IsPointing, "a free hand near the tablet points");
            Assert.Less(Vector3.Distance(fp.PokePoint.position, tileT.position - fwd * 0.06f), 0.01f, "the poke point is at the fingertip");
            for (int i = 0; i <= 12; i++) yield return MoveTipTo(tileT.position - fwd * (0.06f - i * 0.0063f), 1);
            yield return XrTestRig.WaitSeconds(0.2f);
            yield return MoveTipTo(tileT.position - fwd * 0.08f, 3);
            yield return XrTestRig.WaitSeconds(0.2f);
            Assert.AreEqual(VRRange.UI.TabletPage.Help, tab.Page, "touching the How to play tile opened it");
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
