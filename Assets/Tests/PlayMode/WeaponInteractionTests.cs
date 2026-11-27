using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using VRRange.Ballistics;
using VRRange.Core;
using VRRange.Scoring;
using VRRange.Weapons;

namespace VRRange.Tests
{
    /// <summary>
    /// Weapon state machine driven through XRI events with scripted interactors (mocked controllers, real weapon logic):
    /// pickup/release/reacquire, trigger semantics per fire mode, ammo, dry fire, reload transitions, fire-mode toggle,
    /// socket return and "no stuck state" after many cycles.
    /// </summary>
    public class WeaponInteractionTests
    {
        [UnitySetUp] public IEnumerator Setup() => XrTestRig.LoadScene();

        static readonly Vector3 HandPos = new Vector3(0f, 1.4f, -1f);

        [UnityTest]
        public IEnumerator PickupReleaseAndReacquireKeepsSingleCleanState()
        {
            var pistol = XrTestRig.Find(WeaponClass.Pistol);
            Assert.IsFalse(pistol.IsHeld, "weapon should start in its socket, not in a hand");
            Assert.IsTrue(pistol.Grab.isSelected, "weapon should be socketed at start");
            var hand = XrTestRig.MakeHand("R", HandPos, Quaternion.identity, InteractorHandedness.Right);
            int gripEvents = 0; pistol.GripChanged += _ => gripEvents++;
            yield return XrTestRig.Grab(hand, pistol);
            Assert.IsTrue(pistol.IsHeld); Assert.AreEqual(1, pistol.HandCount); Assert.AreSame(hand, pistol.PrimaryHandInteractor);
            Assert.AreEqual(1, pistol.Grab.interactorsSelecting.Count, "socket must release the weapon when a hand takes it");
            XrTestRig.Release(hand, pistol);
            yield return null;
            Assert.IsFalse(pistol.IsHeld); Assert.AreEqual(0, pistol.HandCount);
            yield return XrTestRig.Grab(hand, pistol);
            Assert.IsTrue(pistol.IsHeld, "reacquire after release");
            Assert.GreaterOrEqual(gripEvents, 3, "GripChanged on grab, release, grab");
            Assert.AreEqual(5, XrTestRig.AllWeapons().Length, "no weapon was duplicated");
        }

        [UnityTest]
        public IEnumerator SecondHandSupportsThePistolAndTakesOverWhenTheFirstLetsGo()
        {
            // Headset round 1 (owner's decision): the second hand never steals the pistol; it supports the shooting hand,
            // and when the shooting hand lets go the pistol passes to the support hand instead of dropping.
            var pistol = XrTestRig.Find(WeaponClass.Pistol);
            var right = XrTestRig.MakeHand("R", HandPos, Quaternion.identity, InteractorHandedness.Right);
            var left = XrTestRig.MakeHand("L", HandPos + Vector3.left * 0.05f, Quaternion.identity, InteractorHandedness.Left);
            yield return XrTestRig.Grab(right, pistol);
            yield return XrTestRig.Grab(left, pistol);
            Assert.AreEqual(2, pistol.HandCount, "support hand added");
            Assert.AreSame(right, pistol.PrimaryHandInteractor, "the first hand keeps the pistol");
            Assert.IsTrue(right.hasSelection && left.hasSelection);
            XrTestRig.Release(right, pistol);
            yield return null;
            Assert.IsTrue(pistol.IsHeld, "pistol handed over, not dropped");
            Assert.AreEqual(1, pistol.HandCount);
            Assert.AreSame(left, pistol.PrimaryHandInteractor, "the support hand is now the shooting hand");
        }

        [UnityTest]
        public IEnumerator SemiAutoFiresOncePerTriggerPullAndConsumesAmmo()
        {
            var pistol = XrTestRig.Find(WeaponClass.Pistol);
            var hand = XrTestRig.MakeHand("R", HandPos, Quaternion.identity, InteractorHandedness.Right);
            yield return XrTestRig.Grab(hand, pistol);
            int fired = 0; pistol.Fired += _ => fired++;
            int rounds = pistol.Rounds;
            XrTestRig.PullTrigger(hand, pistol);
            for (int i = 0; i < 20; i++) yield return null; // holding the trigger on a semi-auto must not fire again
            Assert.AreEqual(1, fired, "semi-auto: exactly one shot while the trigger stays held");
            Assert.AreEqual(rounds - 1, pistol.Rounds);
            XrTestRig.ReleaseTrigger(hand, pistol);
            yield return XrTestRig.WaitSeconds(pistol.Definition.SecondsBetweenShots + 0.05f);
            XrTestRig.PullTrigger(hand, pistol); yield return null;
            Assert.AreEqual(2, fired, "second pull fires again");
            Assert.AreEqual(rounds - 2, pistol.Rounds);
        }

        [UnityTest]
        public IEnumerator FireRateIsRespectedOnRapidPulls()
        {
            var pistol = XrTestRig.Find(WeaponClass.Pistol);
            var hand = XrTestRig.MakeHand("R", HandPos, Quaternion.identity, InteractorHandedness.Right);
            yield return XrTestRig.Grab(hand, pistol);
            int fired = 0; pistol.Fired += _ => fired++;
            for (int i = 0; i < 10; i++) { XrTestRig.PullTrigger(hand, pistol); XrTestRig.ReleaseTrigger(hand, pistol); }
            Assert.AreEqual(1, fired, "10 pulls in one frame must only fire once (rate limit)");
        }

        [UnityTest]
        public IEnumerator AutomaticFireContinuesWhileHeldAndStopsOnRelease()
        {
            var smg = XrTestRig.Find(WeaponClass.SubmachineGun);
            Assert.AreEqual(FireMode.Auto, smg.CurrentFireMode, "SMG defaults to automatic");
            var hand = XrTestRig.MakeHand("R", HandPos, Quaternion.identity, InteractorHandedness.Right);
            yield return XrTestRig.Grab(hand, smg);
            int fired = 0; smg.Fired += _ => fired++;
            XrTestRig.PullTrigger(hand, smg);
            yield return XrTestRig.WaitSeconds(0.5f);
            XrTestRig.ReleaseTrigger(hand, smg);
            int atRelease = fired;
            float expected = 0.5f / smg.Definition.SecondsBetweenShots;
            Assert.That(fired, Is.InRange(Mathf.FloorToInt(expected * 0.5f), Mathf.CeilToInt(expected * 1.5f) + 1), $"auto fire rate (~{expected:0} shots in 0.5 s)");
            Assert.Greater(fired, 2);
            yield return XrTestRig.WaitSeconds(0.3f);
            Assert.AreEqual(atRelease, fired, "no shots after the trigger is released");
        }

        [UnityTest]
        public IEnumerator DroppingTheWeaponStopsAutomaticFire()
        {
            var smg = XrTestRig.Find(WeaponClass.SubmachineGun);
            var hand = XrTestRig.MakeHand("R", HandPos, Quaternion.identity, InteractorHandedness.Right);
            yield return XrTestRig.Grab(hand, smg);
            int fired = 0; smg.Fired += _ => fired++;
            XrTestRig.PullTrigger(hand, smg);
            yield return XrTestRig.WaitSeconds(0.2f);
            XrTestRig.Release(hand, smg); // dropped while the trigger is still "held"
            int atDrop = fired; yield return XrTestRig.WaitSeconds(0.3f);
            Assert.AreEqual(atDrop, fired, "a dropped weapon must not keep firing (stuck trigger state)");
            yield return XrTestRig.Grab(hand, smg);
            yield return XrTestRig.WaitSeconds(0.2f);
            Assert.AreEqual(atDrop, fired, "re-grabbing must not resume firing without a new trigger pull");
        }

        [UnityTest]
        public IEnumerator EmptyMagazineDryFiresAndManualReloadRestoresAmmo()
        {
            // 0.5.0: A / X drops the magazine; a fresh one pushed into the magwell by the other hand reloads the gun
            var pistol = XrTestRig.Find(WeaponClass.Pistol);
            var hand = XrTestRig.MakeHand("R", HandPos, Quaternion.identity, InteractorHandedness.Right);
            yield return XrTestRig.Grab(hand, pistol);
            int dry = 0, fired = 0; pistol.DryFired += _ => dry++; pistol.Fired += _ => fired++;
            var magEvents = new System.Collections.Generic.List<bool>(); pistol.MagazineChanged += (_, inserted) => magEvents.Add(inserted);
            int mag = pistol.MagazineSize;
            for (int i = 0; i < mag; i++) { Assert.IsTrue(pistol.TryFire(), $"shot {i} should fire"); yield return XrTestRig.WaitSeconds(pistol.Definition.SecondsBetweenShots + 0.02f); }
            Assert.AreEqual(0, pistol.Rounds); Assert.AreEqual(mag, fired);
            int projectilesBefore = ScoreManager.Instance.Stats.shotsFired;
            Assert.IsFalse(pistol.TryFire(), "empty magazine must not fire");
            Assert.AreEqual(1, dry, "dry-fire event");
            Assert.AreEqual(projectilesBefore, ScoreManager.Instance.Stats.shotsFired, "dry fire is not a shot");
            var empty = pistol.EjectMagazine();
            Assert.IsNotNull(empty, "the empty magazine drops out"); Assert.AreEqual(0, empty.Rounds);
            Assert.IsFalse(pistol.HasMagazine); Assert.IsFalse(pistol.IsReloading, "no timed reload any more");
            yield return XrTestRig.WaitSeconds(pistol.Definition.SecondsBetweenShots + 0.05f);
            Assert.IsFalse(pistol.TryFire(), "no magazine: no shot");
            var fresh = pistol.SpawnMagazine(pistol.MagWell.position + Vector3.down * 0.3f, pistol.MagWell.rotation, mag);
            var other = XrTestRig.MakeHand("L", HandPos + Vector3.left * 0.3f, Quaternion.identity, InteractorHandedness.Left);
            yield return XrTestRig.InsertByHand(other, pistol, fresh);
            Assert.IsTrue(pistol.HasMagazine, "the magazine seated"); Assert.AreEqual(mag, pistol.Rounds, "magazine refilled");
            Assert.IsTrue(fresh == null || fresh.IsConsumed, "the loose magazine is gone (the gun shows its own)");
            CollectionAssert.AreEqual(new[] { false, true }, magEvents, "out once, in once");
            yield return XrTestRig.WaitSeconds(0.25f);
            Assert.IsTrue(pistol.TryFire(), "fires again after the reload");
            Object.Destroy(other.gameObject);
        }

        [UnityTest]
        public IEnumerator DroppedMagazineKeepsItsRoundsAndOnlyItsOwnWeaponTakesIt()
        {
            var rifle = XrTestRig.Find(WeaponClass.Rifle);
            var pistol = XrTestRig.Find(WeaponClass.Pistol);
            var hand = XrTestRig.MakeHand("R", HandPos, Quaternion.identity, InteractorHandedness.Right);
            yield return XrTestRig.Grab(hand, rifle);
            rifle.TryFire(); yield return null;
            var dropped = rifle.EjectMagazine();
            Assert.IsNotNull(dropped); Assert.AreEqual(rifle.MagazineSize - 1, dropped.Rounds, "the dropped magazine keeps its rounds");
            Assert.IsNull(rifle.EjectMagazine(), "nothing more to drop"); rifle.StartReload(); rifle.StartReload();
            Assert.AreEqual(0, rifle.Rounds);
            Assert.IsFalse(pistol.InsertMagazine(dropped), "a rifle magazine does not fit the pistol");
            var other = XrTestRig.MakeHand("L", HandPos + Vector3.left * 0.3f, Quaternion.identity, InteractorHandedness.Left);
            yield return XrTestRig.InsertByHand(other, rifle, dropped);
            Assert.IsTrue(rifle.HasMagazine); Assert.AreEqual(rifle.MagazineSize - 1, rifle.Rounds, "the same rounds go back in");
            Object.Destroy(other.gameObject);
        }

        [UnityTest]
        public IEnumerator DroppedWeaponWithoutMagazineTakesOneLaterAndRefillRestoresIt()
        {
            // 0.5.0: a magazine can go into a weapon that is not held (lying on the bench / hanging on the wall), and a mode
            // restart (RefillInstant) puts a full magazine back into a gun whose magwell is empty
            var smg = XrTestRig.Find(WeaponClass.SubmachineGun);
            var hand = XrTestRig.MakeHand("R", HandPos, Quaternion.identity, InteractorHandedness.Right);
            yield return XrTestRig.Grab(hand, smg);
            smg.TryFire(); yield return null;
            Assert.IsNotNull(smg.EjectMagazine());
            XrTestRig.Release(hand, smg); yield return null;
            var rb = smg.GetComponent<Rigidbody>(); rb.isKinematic = true;
            Assert.IsFalse(smg.HasMagazine);
            var other = XrTestRig.MakeHand("L", HandPos + Vector3.left * 0.3f, Quaternion.identity, InteractorHandedness.Left);
            yield return XrTestRig.InsertByHand(other, smg, smg.SpawnMagazine(smg.MagWell.position + Vector3.down * 0.3f, smg.MagWell.rotation, smg.MagazineSize));
            Assert.IsTrue(smg.HasMagazine, "seated into the dropped weapon"); Assert.AreEqual(smg.MagazineSize, smg.Rounds);
            Assert.IsNotNull(smg.EjectMagazine()); Assert.IsFalse(smg.HasMagazine);
            smg.RefillInstant();
            Assert.IsTrue(smg.HasMagazine, "mode restart: full magazine back in"); Assert.AreEqual(smg.MagazineSize, smg.Rounds);
            var anim = smg.GetComponent<WeaponAnimator>(); Assert.IsTrue(anim.MagazinePresent, "the gun shows its magazine again");
            Object.Destroy(other.gameObject);
        }

        [UnityTest]
        public IEnumerator FireModeToggleRespectsSupportedModes()
        {
            var pistol = XrTestRig.Find(WeaponClass.Pistol); var rifle = XrTestRig.Find(WeaponClass.Rifle); var smg = XrTestRig.Find(WeaponClass.SubmachineGun);
            int pistolEvents = 0; pistol.FireModeChanged += (_, __) => pistolEvents++;
            pistol.ToggleFireMode();
            Assert.AreEqual(FireMode.Semi, pistol.CurrentFireMode, "pistol is semi-auto only"); Assert.AreEqual(0, pistolEvents);
            FireMode last = FireMode.None; rifle.FireModeChanged += (_, m) => last = m;
            rifle.ToggleFireMode(); Assert.AreEqual(FireMode.Auto, rifle.CurrentFireMode); Assert.AreEqual(FireMode.Auto, last);
            rifle.ToggleFireMode(); Assert.AreEqual(FireMode.Semi, rifle.CurrentFireMode);
            smg.ToggleFireMode(); Assert.AreEqual(FireMode.Semi, smg.CurrentFireMode); smg.ToggleFireMode(); Assert.AreEqual(FireMode.Auto, smg.CurrentFireMode);
            yield return null;
        }

        [UnityTest]
        public IEnumerator AmmoCounterEventsTrackEveryChange()
        {
            var rifle = XrTestRig.Find(WeaponClass.Rifle);
            var hand = XrTestRig.MakeHand("R", HandPos, Quaternion.identity, InteractorHandedness.Right);
            int lastRounds = -1, lastSize = -1, events = 0;
            rifle.AmmoChanged += (_, r, s) => { lastRounds = r; lastSize = s; events++; };
            yield return XrTestRig.Grab(hand, rifle);
            Assert.AreEqual(rifle.MagazineSize, lastRounds, "pickup announces the current ammo");
            rifle.TryFire(); yield return null;
            Assert.AreEqual(rifle.MagazineSize - 1, lastRounds); Assert.AreEqual(rifle.MagazineSize, lastSize);
            rifle.RefillInstant();
            Assert.AreEqual(rifle.MagazineSize, lastRounds);
            Assert.GreaterOrEqual(events, 3);
        }

        [UnityTest]
        public IEnumerator WeaponReturnsToSocketAndWhenFallingThroughTheFloor()
        {
            var pistol = XrTestRig.Find(WeaponClass.Pistol);
            var home = pistol.GetComponent<WeaponHome>();
            Assert.IsNotNull(home); Assert.IsNotNull(home.HomeSocket, "weapon knows its socket");
            var socketPos = home.HomeSocket.attachTransform.position;
            var hand = XrTestRig.MakeHand("R", HandPos + new Vector3(1.5f, 0f, 0f), Quaternion.identity, InteractorHandedness.Right);
            yield return XrTestRig.Grab(hand, pistol);
            Assert.Greater(Vector3.Distance(pistol.transform.position, socketPos), 0.5f, "weapon left the socket");
            XrTestRig.Release(hand, pistol); yield return null;
            home.ReturnHome(); yield return null; yield return null;
            Assert.Less(Vector3.Distance(pistol.transform.position, socketPos), 0.05f, "ReturnHome puts the weapon back");
            Assert.IsTrue(home.HomeSocket.hasSelection, "socket holds the weapon again");
            // falling out of the world: the Update() guard returns it without waiting for the timer
            yield return XrTestRig.Grab(hand, pistol);
            XrTestRig.Release(hand, pistol); yield return null;
            pistol.transform.position = new Vector3(0f, -5f, 0f);
            yield return null; yield return null; yield return null;
            Assert.Less(Vector3.Distance(pistol.transform.position, socketPos), 0.05f, "weapon below the floor is recovered");
        }

        [UnityTest]
        public IEnumerator ManyGrabReleaseCyclesLeaveNoStuckOrDuplicateState()
        {
            var weapons = XrTestRig.AllWeapons();
            var hand = XrTestRig.MakeHand("R", HandPos, Quaternion.identity, InteractorHandedness.Right);
            for (int cycle = 0; cycle < 12; cycle++)
            {
                var w = weapons[cycle % weapons.Length];
                yield return XrTestRig.Grab(hand, w, 1);
                XrTestRig.PullTrigger(hand, w); yield return null; XrTestRig.ReleaseTrigger(hand, w);
                XrTestRig.Release(hand, w); yield return null;
                Assert.IsFalse(w.IsHeld); Assert.AreEqual(0, w.HandCount);
            }
            Assert.AreEqual(5, XrTestRig.AllWeapons().Length, "weapon count unchanged");
            Assert.IsFalse(hand.hasSelection, "hand ends empty");
            foreach (var w in weapons) { Assert.IsFalse(w.IsReloading); Assert.Greater(w.Rounds, 0); }
            yield return XrTestRig.WaitSeconds(0.5f);
            Assert.AreEqual(5, XrTestRig.AllWeapons().Length);
        }

        [UnityTest]
        public IEnumerator FiringSendsShotsToScoreManagerAndSpawnsPooledProjectiles()
        {
            var rifle = XrTestRig.Find(WeaponClass.Rifle);
            var hand = XrTestRig.MakeHand("R", HandPos, Quaternion.identity, InteractorHandedness.Right);
            yield return XrTestRig.Grab(hand, rifle);
            int shots = ScoreManager.Instance.Stats.shotsFired;
            Assert.IsTrue(rifle.TryFire());
            // at 885 m/s the round crosses the whole room within one frame, so check the pooled projectile before yielding
            Assert.GreaterOrEqual(XrTestRig.ActiveProjectiles(), 1, "a projectile is in flight");
            yield return null;
            Assert.AreEqual(shots + 1, ScoreManager.Instance.Stats.shotsFired);
            Assert.IsNotNull(ProjectilePool.Instance);
        }
    }
}
