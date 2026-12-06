using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using VRRange.Core;
using VRRange.Hands;

namespace VRRange.Editor
{
    /// <summary>Creates the tunable ScriptableObjects (weapon definitions, scoring rules, mode settings). Values are only written on creation or when forced.</summary>
    public static class SettingsAssetBuilder
    {
        public static ScoringRules Rules { get; private set; }
        public static GameModeSettings ModeSettings { get; private set; }
        public static WeaponDefinition Pistol { get; private set; }
        public static WeaponDefinition Rifle { get; private set; }
        public static WeaponDefinition Smg { get; private set; }
        public static WeaponDefinition Akm { get; private set; }
        public static WeaponDefinition Sniper { get; private set; }
        static readonly Dictionary<string, HandPose> s_Poses = new Dictionary<string, HandPose>();
        public static HandPose Pose(string name) => s_Poses.TryGetValue(name ?? "", out var p) ? p : (s_Poses.TryGetValue("Fist", out var f) ? f : null);

        public static void Build(bool force)
        {
            SetupLog.Section("Settings assets");
            RangePaths.EnsureFolder(RangePaths.Settings);
            Rules = Create<ScoringRules>($"{RangePaths.Settings}/ScoringRules.asset", force, r => { });
            ModeSettings = Create<GameModeSettings>($"{RangePaths.Settings}/GameModeSettings.asset", force, m => { });
            Pistol = Create<WeaponDefinition>($"{RangePaths.Settings}/Weapon_Pistol.asset", force, w =>
            {
                w.weaponId = "pistol"; w.displayName = "Pistol"; w.weaponClass = WeaponClass.Pistol; w.twoHanded = false;
                // 9x19 mm service pistol (P38-style): ~360 m/s; semi-automatic only
                w.supportedFireModes = FireMode.Semi; w.defaultFireMode = FireMode.Semi; w.roundsPerMinute = 360f;
                w.magazineSize = 12; w.reloadSeconds = 1.5f; w.muzzleVelocity = 360f; w.spreadDegrees = 0.35f; w.gravityMultiplier = 1f;
                w.kickBackMetres = 0.05f; w.kickUpDegrees = 11f; w.kickSideDegrees = 1.3f; w.recoverySpeed = 13f; w.slideTravel = 0.03f;
                w.hapticAmplitude = 0.9f; w.hapticDuration = 0.05f; w.muzzleFlashScale = 0.8f; w.tracerColor = new Color(1f, 0.85f, 0.5f);
                Audio(w, "pistol_fire");
            });
            Rifle = Create<WeaponDefinition>($"{RangePaths.Settings}/Weapon_Rifle.asset", force, w =>
            {
                w.weaponId = "rifle"; w.displayName = "Rifle"; w.weaponClass = WeaponClass.Rifle; w.twoHanded = true;
                // 5.56x45 mm M4A1 carbine (14.5" barrel, M855): ~885 m/s, 700-950 rpm cyclic
                w.supportedFireModes = FireMode.Semi | FireMode.Auto; w.defaultFireMode = FireMode.Semi; w.roundsPerMinute = 800f;
                w.magazineSize = 30; w.reloadSeconds = 2.2f; w.muzzleVelocity = 885f; w.spreadDegrees = 0.2f; w.gravityMultiplier = 1f;
                w.kickBackMetres = 0.04f; w.kickUpDegrees = 5.5f; w.kickSideDegrees = 1.1f; w.recoverySpeed = 15f; w.slideTravel = 0.04f;
                w.hapticAmplitude = 1f; w.hapticDuration = 0.06f; w.secondaryHandHapticScale = 0.5f; w.muzzleFlashScale = 1.2f; w.tracerColor = new Color(1f, 0.6f, 0.3f);
                Audio(w, "rifle_fire");
            });
            Smg = Create<WeaponDefinition>($"{RangePaths.Settings}/Weapon_SMG.asset", force, w =>
            {
                w.weaponId = "smg"; w.displayName = "SMG"; w.weaponClass = WeaponClass.SubmachineGun; w.twoHanded = true;
                // 9x19 mm Micro Uzi: ~350 m/s, ~1,200 rpm cyclic
                w.supportedFireModes = FireMode.Auto | FireMode.Semi; w.defaultFireMode = FireMode.Auto; w.roundsPerMinute = 1200f;
                w.magazineSize = 32; w.reloadSeconds = 1.9f; w.muzzleVelocity = 350f; w.spreadDegrees = 0.9f; w.gravityMultiplier = 1f;
                w.kickBackMetres = 0.025f; w.kickUpDegrees = 3.3f; w.kickSideDegrees = 2.0f; w.recoverySpeed = 19f; w.slideTravel = 0.025f;
                w.hapticAmplitude = 0.8f; w.hapticDuration = 0.035f; w.secondaryHandHapticScale = 0.6f; w.muzzleFlashScale = 0.9f; w.tracerColor = new Color(1f, 0.9f, 0.6f);
                Audio(w, "smg_fire");
            });
            Akm = Create<WeaponDefinition>($"{RangePaths.Settings}/Weapon_AKM.asset", force, w =>
            {
                w.weaponId = "akm"; w.displayName = "AKM"; w.weaponClass = WeaponClass.AssaultRifle; w.twoHanded = true;
                // 7.62x39 mm AKM (16.3" barrel, M43 ball): ~715 m/s, ~600 rpm cyclic; heavier recoil than the 5.56 mm carbine
                w.supportedFireModes = FireMode.Semi | FireMode.Auto; w.defaultFireMode = FireMode.Semi; w.roundsPerMinute = 600f;
                w.magazineSize = 30; w.reloadSeconds = 2.4f; w.muzzleVelocity = 715f; w.spreadDegrees = 0.3f; w.gravityMultiplier = 1f;
                w.kickBackMetres = 0.045f; w.kickUpDegrees = 7.2f; w.kickSideDegrees = 1.8f; w.recoverySpeed = 13f; w.slideTravel = 0.04f;
                w.hapticAmplitude = 1f; w.hapticDuration = 0.07f; w.secondaryHandHapticScale = 0.55f; w.muzzleFlashScale = 1.3f; w.tracerColor = new Color(1f, 0.55f, 0.25f);
                Audio(w, "rifle_fire");
            });
            Sniper = Create<WeaponDefinition>($"{RangePaths.Settings}/Weapon_Sniper.asset", force, w =>
            {
                w.weaponId = "sniper"; w.displayName = "Sniper"; w.weaponClass = WeaponClass.SniperRifle; w.twoHanded = true;
                // 7.62x54R bolt-action sniper rifle with a 3.5x PU-type scope (7N1 sniper load): ~830 m/s, 5 rounds,
                // manual bolt after every shot (B / Y); the rate cap only matters for the click of an un-cycled trigger
                w.supportedFireModes = FireMode.Semi; w.defaultFireMode = FireMode.Semi; w.roundsPerMinute = 60f;
                w.boltAction = true; w.boltCycleSeconds = 0.7f;
                w.magazineSize = 5; w.reloadSeconds = 2.8f; w.muzzleVelocity = 830f; w.spreadDegrees = 0.04f; w.gravityMultiplier = 1f;
                w.kickBackMetres = 0.07f; w.kickUpDegrees = 12f; w.kickSideDegrees = 1.4f; w.recoverySpeed = 9f; w.slideTravel = 0f;
                w.hapticAmplitude = 1f; w.hapticDuration = 0.1f; w.secondaryHandHapticScale = 0.6f; w.muzzleFlashScale = 1.5f; w.tracerColor = new Color(1f, 0.6f, 0.3f);
                Audio(w, "rifle_fire");
            });
            // Handling profiles are always (re)applied: they are tuned together with WeaponHandlingTransformer.
            // Headset round 1 (2026-11-04): every weapon has believable, distinct weight. The pistol is light but not weightless;
            // the SMG sits in between; the rifle is heavy and front-heavy, so one-handed it sags, lags, sways and loses control
            // under auto fire (still usable, owner's decision). Two hands make each of them steady.
            // 0.5.0 (owner, after the headset round): more recoil and sway everywhere, heavy weapons a real handful one-handed.
            ApplyHandling(Pistol, mass: 0.9f, balance: 0.04f, oneHandResp: 0.06f, twoHandResp: 0.04f, sag1: 1.5f, sag2: 0.5f, sway1: 0.45f, sway2: 0.18f, posLag: 0.015f, rotLag: 5f, recoilUnsup: 1.45f, recoilSup: 0.85f, recUnsup: 8.5f, recSup: 13f, instab: 0.22f, decay: 3f, supportInfluence: 0f, maxPitch: 28f, maxYaw: 11f);
            ApplyHandling(Rifle, mass: 3.4f, balance: 0.28f, oneHandResp: 0.3f, twoHandResp: 0.045f, sag1: 22f, sag2: 0.7f, sway1: 2.6f, sway2: 0.3f, posLag: 0.045f, rotLag: 16f, recoilUnsup: 3.6f, recoilSup: 0.8f, recUnsup: 4f, recSup: 11f, instab: 0.45f, decay: 1.8f, supportInfluence: 0.85f, maxPitch: 40f, maxYaw: 18f);
            ApplyHandling(Smg, mass: 2.4f, balance: 0.14f, oneHandResp: 0.16f, twoHandResp: 0.045f, sag1: 9f, sag2: 0.6f, sway1: 1.3f, sway2: 0.25f, posLag: 0.03f, rotLag: 10f, recoilUnsup: 2.3f, recoilSup: 0.8f, recUnsup: 6.5f, recSup: 13f, instab: 0.3f, decay: 2.3f, supportInfluence: 0f, maxPitch: 28f, maxYaw: 14f); // cup hold like the pistol: no two-point aim
            // AKM: a touch heavier than the M4 and kicks harder under auto fire. Sniper: long and muzzle-heavy, hard to hold up
            // with one hand, steady (not rock-still) with two.
            ApplyHandling(Akm, mass: 3.6f, balance: 0.26f, oneHandResp: 0.32f, twoHandResp: 0.045f, sag1: 22f, sag2: 0.7f, sway1: 2.8f, sway2: 0.32f, posLag: 0.045f, rotLag: 16f, recoilUnsup: 3.8f, recoilSup: 0.85f, recUnsup: 4f, recSup: 10f, instab: 0.5f, decay: 1.8f, supportInfluence: 0.85f, maxPitch: 42f, maxYaw: 19f);
            ApplyHandling(Sniper, mass: 4.5f, balance: 0.38f, oneHandResp: 0.4f, twoHandResp: 0.055f, sag1: 28f, sag2: 0.8f, sway1: 3.2f, sway2: 0.22f, posLag: 0.05f, rotLag: 18f, recoilUnsup: 3.8f, recoilSup: 0.9f, recUnsup: 3.5f, recSup: 9f, instab: 0.6f, decay: 1.4f, supportInfluence: 0.9f, maxPitch: 40f, maxYaw: 14f);
            // Heavy weapons fired one-handed for 2 s are wrenched out of the hand (owner, 0.5.0). The bolt action's string allows the
            // bolt time between shots. Pistol and SMG stay controllable one-handed.
            OneHand(Pistol, 0f, 0.45f); OneHand(Smg, 0f, 0.45f);
            // 0.5.2 (owner): sooner and unpredictable - anywhere from 0.3 to 1.3 s of one-handed fire, drawn anew each string
            OneHand(Rifle, 0.3f, 0.45f, 1.3f); OneHand(Akm, 0.3f, 0.45f, 1.3f); OneHand(Sniper, 0.3f, 1.1f, 1.3f);
            // manual reloads: box magazines everywhere except the bolt action, which takes a stripper clip
            // 0.5.2 (owner): every weapon, the bolt action included, drops its box magazine on A / X and takes a fresh one by hand
            foreach (var w in new[] { Pistol, Rifle, Smg, Akm, Sniper }) if (w != null) { w.reloadStyle = ReloadStyle.DetachableMagazine; EditorUtility.SetDirty(w); }
            BuildHandPoses(force);
            AssetDatabase.SaveAssets();
            SetupLog.Ok("ScoringRules, GameModeSettings, 5 WeaponDefinitions (with handling profiles) and hand poses ready in Assets/Settings");
        }

        static void OneHand(WeaponDefinition w, float wrenchSeconds, float streakGap, float wrenchMaxSeconds = 0f)
        {
            if (w == null) return;
            w.oneHandWrenchSeconds = wrenchSeconds; w.oneHandWrenchMaxSeconds = wrenchMaxSeconds; w.oneHandStreakGapSeconds = streakGap; w.wrenchRegrabDelaySeconds = 0.9f;
            EditorUtility.SetDirty(w);
        }

        static void ApplyHandling(WeaponDefinition w, float mass, float balance, float oneHandResp, float twoHandResp, float sag1, float sag2, float sway1, float sway2, float posLag, float rotLag, float recoilUnsup, float recoilSup, float recUnsup, float recSup, float instab, float decay, float supportInfluence, float maxPitch, float maxYaw)
        {
            if (w == null) return;
            if (w.slideRackClip == null) w.slideRackClip = Clip("Weapons/slide_rack");
            w.allowsSupportHand = true;
            w.virtualMassKg = mass; w.balanceForwardMetres = balance; w.oneHandResponseSeconds = oneHandResp; w.twoHandResponseSeconds = twoHandResp;
            w.oneHandSagDegrees = sag1; w.twoHandSagDegrees = sag2; w.oneHandSwayDegrees = sway1; w.twoHandSwayDegrees = sway2; w.swayFrequencyHz = 0.7f;
            w.maxPositionLagMetres = posLag; w.maxRotationLagDegrees = rotLag; w.supportHandInfluence = supportInfluence; w.gripTransitionSeconds = 0.2f;
            w.recoilUnsupportedMultiplier = recoilUnsup; w.recoilSupportedMultiplier = recoilSup; w.recoveryUnsupported = recUnsup; w.recoverySupported = recSup;
            w.instabilityPerShot = instab; w.instabilityDecayPerSecond = decay; w.maxRecoilPitchDegrees = maxPitch; w.maxRecoilYawDegrees = maxYaw;
            EditorUtility.SetDirty(w);
        }

        static void BuildHandPoses(bool force)
        {
            s_Poses.Clear();
            RangePaths.EnsureFolder(RangePaths.Settings + "/HandPoses");
            void P(string name, float thumb, float index, float middle, float ring, float little, float spread, bool trig)
            {
                var path = $"{RangePaths.Settings}/HandPoses/{name}.asset";
                var pose = AssetDatabase.LoadAssetAtPath<HandPose>(path);
                if (pose == null) { pose = HandPose.Create(name, thumb, index, middle, ring, little, spread, trig); AssetDatabase.CreateAsset(pose, path); }
                else if (force) { pose.thumb = thumb; pose.index = index; pose.middle = middle; pose.ring = ring; pose.little = little; pose.thumbSpread = spread; pose.indexFollowsTrigger = trig; EditorUtility.SetDirty(pose); }
                s_Poses[name] = pose;
            }
            P("Open", 0.05f, 0.0f, 0.0f, 0.0f, 0.0f, 0.6f, false);
            P("Idle", 0.3f, 0.15f, 0.2f, 0.25f, 0.3f, 0.45f, false);
            P("Fist", 0.9f, 0.95f, 0.95f, 0.95f, 0.95f, 0.1f, false);
            P("Pinch", 0.6f, 0.65f, 0.8f, 0.85f, 0.9f, 0.2f, false);
            P("Point", 0.8f, 0.0f, 0.95f, 0.95f, 0.95f, 0.2f, false);
            // Weapon poses are the *minimum* curl: HandPresence closes each finger further until it touches the grip collider
            // (contact solve), so these only pre-shape the hand. The index finger is not solved: it rests outside the trigger
            // guard and follows the trigger value.
            // Shooting-hand poses: thumb forward along the frame on the palm side (low curl, low spread), fingers pre-shaped
            // to half; the contact solve closes them onto the grip box.
            P("PistolGrip", 0.15f, 0.3f, 0.5f, 0.5f, 0.5f, 0.12f, true);
            P("PistolSupport", 0.1f, 0.45f, 0.45f, 0.5f, 0.6f, 0.3f, false); // thumb nearly straight: it lies forward along the frame (thumbs-forward grip)
            P("RiflePrimary", 0.15f, 0.3f, 0.5f, 0.5f, 0.5f, 0.12f, true);
            P("RifleSupport", 0.35f, 0.45f, 0.45f, 0.45f, 0.45f, 0.3f, false);
            P("SmgGrip", 0.15f, 0.3f, 0.5f, 0.5f, 0.5f, 0.12f, true);
            P("SmgSupport", 0.35f, 0.55f, 0.55f, 0.55f, 0.55f, 0.3f, false);
        }

        static void Audio(WeaponDefinition w, string fireClip)
        {
            w.fireClip = Clip($"Weapons/{fireClip}");
            w.dryFireClip = Clip("Weapons/dry_fire");
            w.reloadStartClip = Clip("Weapons/mag_out");
            w.reloadEndClip = Clip("Weapons/mag_in");
            w.fireModeClip = Clip("Weapons/fire_mode_switch");
            w.slideRackClip = Clip("Weapons/slide_rack");
        }

        public static AudioClip Clip(string relative)
        {
            var c = AssetDatabase.LoadAssetAtPath<AudioClip>($"{RangePaths.Audio}/{relative}.wav");
            if (c == null) SetupLog.Warn($"Audio clip missing: {relative}.wav (run Tools/AssetGen/gen_audio.py)");
            return c;
        }

        static T Create<T>(string path, bool force, System.Action<T> init) where T : ScriptableObject
        {
            var existing = AssetDatabase.LoadAssetAtPath<T>(path);
            if (existing != null && !force) return existing;
            if (existing == null)
            {
                existing = ScriptableObject.CreateInstance<T>();
                init(existing);
                AssetDatabase.CreateAsset(existing, path);
            }
            else { init(existing); EditorUtility.SetDirty(existing); }
            return existing;
        }
    }
}
