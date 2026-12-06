using System;
using System.Collections;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using VRRange.Audio;
using VRRange.Ballistics;
using VRRange.Core;
using VRRange.Hands;
using VRRange.Scoring;

namespace VRRange.Weapons
{
    /// <summary>
    /// Grabbable weapon driven by XR Interaction Toolkit events. Trigger (XRI "Activate") fires, A/X drops the magazine,
    /// B/Y toggles fire mode where supported, or cycles the bolt on a bolt-action rifle. Recoil is purely visual on the weapon model plus controller haptics.
    /// 0.5.0: reloads are manual. A fresh magazine (from a pouch / tray, see <see cref="MagazineDispenser"/>) is pushed into the
    /// magwell by hand; the bolt action takes a stripper clip pushed into the action from above. Heavy weapons fired one-handed
    /// for too long are wrenched out of the hand (<see cref="WeaponDefinition.oneHandWrenchSeconds"/>).
    /// Missing references degrade gracefully (the weapon still fires, just without that effect).
    /// </summary>
    [RequireComponent(typeof(XRGrabInteractable))]
    public class Weapon : MonoBehaviour, IXRSelectFilter
    {
        [SerializeField] WeaponDefinition m_Definition;
        [SerializeField] Transform m_Muzzle;
        [SerializeField] WeaponAnimator m_Animator;
        [SerializeField] ParticleSystem m_MuzzleFlash;
        [SerializeField] AudioSource m_AudioSource;
        [SerializeField] Light m_MuzzleLight;
        [SerializeField] WeaponHandlingTransformer m_Handling;
        [SerializeField] WeaponGripAnchor m_PrimaryAnchor;
        [SerializeField] WeaponGripAnchor m_SupportAnchor;
        [SerializeField] Transform m_EjectionPort;
        [Tooltip("Where a magazine's feed end goes in (top of the magazine well / the open action for a stripper clip).")]
        [SerializeField] Transform m_MagWell;
        [SerializeField] Magazine m_MagazinePrefab;
        [Tooltip("How close (metres) a held magazine's feed end must come to the magwell to seat.")]
        [SerializeField, Range(0.02f, 0.15f)] float m_InsertRadius = 0.075f;
        [Tooltip("Minimum cosine between the held magazine's up and the magwell's up for it to seat (0.3 = within ~72 deg).")]
        [SerializeField, Range(0f, 0.95f)] float m_InsertAlignment = 0.3f;
        [Tooltip("Translucent material for the ghost magazine shown in the magwell while a fresh one is brought close.")]
        [SerializeField] Material m_GhostMaterial;

        XRGrabInteractable m_Grab;
        FireMode m_FireMode = FireMode.Semi;
        int m_Rounds;
        bool m_TriggerHeld, m_Warned;
        bool m_HasMagazine = true;
        bool m_BoltNeedsCycle, m_CyclingBolt; // bolt action: a fired case sits in the chamber until the bolt is worked
        float m_NextFireTime;
        XRBaseInputInteractor m_LastPrimary;
        // one-handed firing string (heavy weapons are wrenched out of the hand when it lasts too long)
        float m_StreakStart = -1f, m_StreakLast = -10f, m_NoRegrabUntil, m_StreakLimit = 1f;
        /// <summary>The wrench limit drawn for the current one-handed string (seconds).</summary>
        public float CurrentWrenchLimit => m_StreakLimit;
        bool m_WrenchPending;

        /// <summary>The weapon most recently picked up by a hand (the magazine pouches fall back to it).</summary>
        public static Weapon LastHeld { get; private set; }
        /// <summary>Raised when any weapon is wrenched out of a hand (HUD / tablet hint).</summary>
        public static event Action<Weapon> AnyWrenched;

        public event Action<Weapon> Fired;
        public event Action<Weapon> DryFired;
        public event Action<Weapon, int, int> AmmoChanged;      // weapon, rounds, magazineSize
        /// <summary>A magazine went in (true) or was dropped out (false).</summary>
        public event Action<Weapon, bool> MagazineChanged;
        /// <summary>The weapon was wrenched out of a one-handed grip by its recoil.</summary>
        public event Action<Weapon> Wrenched;
        public event Action<Weapon, FireMode> FireModeChanged;
        /// <summary>Bolt action: raised when a bolt cycle completes (case ejected, next round chambered).</summary>
        public event Action<Weapon> BoltCycled;
        /// <summary>Raised when the set of hands holding the weapon changes (one-handed <-> two-handed, hand swap).</summary>
        public event Action<Weapon> GripChanged;

        public WeaponDefinition Definition => m_Definition;
        public XRGrabInteractable Grab => m_Grab;
        public Transform Muzzle => m_Muzzle != null ? m_Muzzle : transform;
        public int Rounds => m_Rounds;
        public int MagazineSize => m_Definition != null ? m_Definition.magazineSize : 0;
        /// <summary>Kept for the HUD and older callers: manual reloads have no timed state, so this is always false.</summary>
        public bool IsReloading => false;
        /// <summary>A box magazine is in the weapon (always true for a stripper-clip weapon: its magazine is fixed).</summary>
        public bool HasMagazine => !UsesDetachableMagazine || m_HasMagazine;
        public bool UsesDetachableMagazine => m_Definition != null && m_Definition.reloadStyle == ReloadStyle.DetachableMagazine;
        public bool UsesStripperClip => m_Definition != null && m_Definition.reloadStyle == ReloadStyle.StripperClip;
        public Transform MagWell => m_MagWell;
        public Magazine MagazinePrefab => m_MagazinePrefab;
        /// <summary>Seconds of the current one-handed firing string (0 when none / two-handed).</summary>
        public float OneHandedFiringSeconds => m_StreakStart < 0f || Time.time - m_StreakLast > StreakGap ? 0f : m_StreakLast - m_StreakStart;
        float StreakGap => m_Definition == null ? 0.45f : m_Definition.oneHandStreakGapSeconds + (IsBoltAction ? m_Definition.boltCycleSeconds : 0f);
        /// <summary>True while a wrenched-away weapon refuses to be grabbed again by a hand.</summary>
        public bool IsRegrabBlocked => Time.time < m_NoRegrabUntil;
        public bool IsHeld => m_Grab != null && m_Grab.isSelected && PrimaryHandInteractor != null;
        public FireMode CurrentFireMode => m_FireMode;
        public bool IsBoltAction => m_Definition != null && m_Definition.boltAction;
        /// <summary>Bolt action: the last shot's case is still in the chamber; the trigger only clicks until the bolt is cycled.</summary>
        public bool NeedsBoltCycle => IsBoltAction && m_BoltNeedsCycle;
        public bool IsCyclingBolt => m_CyclingBolt;
        /// <summary>Fire mode for the HUD: "Semi" / "Auto", or "Bolt" / "Cycle bolt" on a bolt action.</summary>
        public string FireModeLabel => IsBoltAction ? (m_BoltNeedsCycle || m_CyclingBolt ? "Cycle bolt" : "Bolt") : m_FireMode.ToString();
        public string DisplayName => m_Definition != null ? m_Definition.displayName : name;
        public WeaponHandlingTransformer Handling => m_Handling;
        public bool IsTwoHanded => m_Handling != null && m_Handling.IsTwoHanded;
        /// <summary>Number of controller hands currently holding the weapon (sockets excluded).</summary>
        public int HandCount { get { int n = 0; if (m_Grab != null) foreach (var i in m_Grab.interactorsSelecting) if (i is XRBaseInputInteractor) n++; return n; } }

        /// <summary>The first controller interactor holding the weapon (sockets are ignored).</summary>
        public XRBaseInputInteractor PrimaryHandInteractor
        {
            get
            {
                if (m_Grab == null) return null;
                var list = m_Grab.interactorsSelecting;
                for (int i = 0; i < list.Count; i++) if (list[i] is XRBaseInputInteractor input) return input;
                return null;
            }
        }

        public void Initialize(WeaponDefinition definition, Transform muzzle, WeaponAnimator animator, ParticleSystem muzzleFlash, AudioSource audioSource, Light muzzleLight)
        {
            m_Definition = definition; m_Muzzle = muzzle; m_Animator = animator; m_MuzzleFlash = muzzleFlash; m_AudioSource = audioSource; m_MuzzleLight = muzzleLight;
        }

        public void SetHandling(WeaponHandlingTransformer handling, WeaponGripAnchor primary, WeaponGripAnchor support)
        {
            m_Handling = handling; m_PrimaryAnchor = primary; m_SupportAnchor = support;
        }

        public void SetEjectionPort(Transform port) { m_EjectionPort = port; }
        public void SetMagazine(Transform magWell, Magazine prefab, Material ghost = null) { m_MagWell = magWell; m_MagazinePrefab = prefab; if (ghost != null) m_GhostMaterial = ghost; }
        /// <summary>The ghost magazine in the magwell is showing (a matching magazine is near an empty magwell).</summary>
        public bool IsGhostShowing => m_Ghost != null && m_Ghost.activeSelf;
        GameObject m_Ghost; float m_NextSeatLog;

        /// <summary>True when the given interactor is one of the hands holding this weapon.</summary>
        public bool IsHeldBy(IXRInteractor interactor)
        {
            if (m_Grab == null || interactor == null) return false;
            foreach (var i in m_Grab.interactorsSelecting) if (ReferenceEquals(i, interactor)) return true;
            return false;
        }

        /// <summary>Grip anchor for a hand interactor: the first hand gets the primary grip, the second the support grip.</summary>
        public WeaponGripAnchor GetGripAnchorFor(IXRInteractor interactor)
        {
            if (m_Grab == null || interactor == null) return m_PrimaryAnchor;
            int hands = 0;
            foreach (var i in m_Grab.interactorsSelecting)
            {
                if (!(i is XRBaseInputInteractor)) continue;
                if (ReferenceEquals(i, interactor)) return hands == 0 ? m_PrimaryAnchor : (m_SupportAnchor != null ? m_SupportAnchor : m_PrimaryAnchor);
                hands++;
            }
            return m_PrimaryAnchor;
        }

        void Awake()
        {
            m_Grab = GetComponent<XRGrabInteractable>();
            if (m_Definition == null)
            {
                Debug.LogError($"[VRRange] Weapon '{name}' has no WeaponDefinition. It will not fire.", this);
                return;
            }
            m_FireMode = m_Definition.Supports(m_Definition.defaultFireMode) ? m_Definition.defaultFireMode : (m_Definition.Supports(FireMode.Semi) ? FireMode.Semi : FireMode.Auto);
            m_Rounds = m_Definition.magazineSize;
        }

        void OnEnable()
        {
            if (m_Grab == null) m_Grab = GetComponent<XRGrabInteractable>();
            m_Grab.activated.AddListener(OnActivated);
            m_Grab.deactivated.AddListener(OnDeactivated);
            m_Grab.selectExited.AddListener(OnSelectExited);
            m_Grab.selectEntered.AddListener(OnSelectEntered);
            m_Grab.selectFilters.Add(this);
        }

        void OnDisable()
        {
            if (m_Grab == null) return;
            m_Grab.selectFilters.Remove(this);
            m_Grab.activated.RemoveListener(OnActivated);
            m_Grab.deactivated.RemoveListener(OnDeactivated);
            m_Grab.selectExited.RemoveListener(OnSelectExited);
            m_Grab.selectEntered.RemoveListener(OnSelectEntered);
            m_TriggerHeld = false;
            m_CyclingBolt = false; // coroutines stop with the component; a half-done cycle is simply repeated
            m_WrenchPending = false;
        }

        // ---- IXRSelectFilter: a weapon that was just wrenched out of a hand cannot be caught again at once ----
        public bool canProcess => isActiveAndEnabled;
        public bool Process(IXRSelectInteractor interactor, IXRSelectInteractable interactable) => !(interactor is XRBaseInputInteractor) || Time.time >= m_NoRegrabUntil;

        void OnSelectEntered(SelectEnterEventArgs args)
        {
            m_LastPrimary = PrimaryHandInteractor;
            if (args.interactorObject is XRBaseInputInteractor)
            {
                LastHeld = this;
                AmmoChanged?.Invoke(this, m_Rounds, MagazineSize);
                GripChanged?.Invoke(this);
                SendHaptics(0.25f, 0.04f);
            }
        }

        void OnSelectExited(SelectExitEventArgs args)
        {
            // the shooting hand released (weapon dropped or handed over to the support hand): its trigger state is gone
            if (PrimaryHandInteractor == null || ReferenceEquals(args.interactorObject, m_LastPrimary)) { m_TriggerHeld = false; m_Animator?.SetTriggerPulled(false); }
            m_LastPrimary = PrimaryHandInteractor;
            if (args.interactorObject is XRBaseInputInteractor) GripChanged?.Invoke(this);
            if (HandCount != 1) m_StreakStart = -1f; // the one-handed string ends when the grip changes
        }

        void OnActivated(ActivateEventArgs args)
        {
            if (!(args.interactorObject is XRBaseInputInteractor)) return;
            // Only the shooting hand (first hand on the weapon) fires; a support hand's trigger does nothing.
            if (!ReferenceEquals(args.interactorObject, PrimaryHandInteractor)) return;
            m_TriggerHeld = true;
            m_Animator?.SetTriggerPulled(true);
            TryFire(); // semi-auto: one shot per trigger pull
        }

        void OnDeactivated(DeactivateEventArgs args)
        {
            if (PrimaryHandInteractor != null && !ReferenceEquals(args.interactorObject, PrimaryHandInteractor)) return;
            m_TriggerHeld = false;
            m_Animator?.SetTriggerPulled(false);
        }

        void Update()
        {
            if (m_Definition == null) return;
            if (CanAcceptMagazine) TrySeatHeldMagazine(); else if (m_Ghost != null && m_Ghost.activeSelf) m_Ghost.SetActive(false);
            var hand = PrimaryHandInteractor;
            if (hand == null) { m_TriggerHeld = false; return; }

            if (m_TriggerHeld && m_FireMode == FireMode.Auto) TryFire();
            if (m_WrenchPending) { m_WrenchPending = false; WrenchFromHand(); return; }

            var handedness = hand.handedness;
            if (WeaponInput.ReloadPressedThisFrame(handedness)) StartReload();
            if (WeaponInput.FireModePressedThisFrame(handedness)) { if (IsBoltAction) CycleBolt(); else ToggleFireMode(); }
        }

        public bool TryFire()
        {
            if (m_Definition == null) return false;
            if (Time.time < m_NextFireTime) return false;
            if (IsBoltAction && (m_BoltNeedsCycle || m_CyclingBolt))
            {
                // the hammer falls on the fired case (or the bolt is open): a click, no shot
                m_NextFireTime = Time.time + 0.2f;
                if (!m_CyclingBolt) DryFire();
                return false;
            }
            if (m_Rounds <= 0)
            {
                m_NextFireTime = Time.time + 0.2f;
                DryFire();
                return false;
            }
            m_NextFireTime = Time.time + m_Definition.SecondsBetweenShots;
            Fire();
            return true;
        }

        void Fire()
        {
            m_Rounds--;
            var muzzle = Muzzle;
            var dir = BallisticsMath.ApplySpread(muzzle.forward, m_Definition.spreadDegrees, UnityEngine.Random.value, UnityEngine.Random.value);
            if (ProjectilePool.Instance != null)
            {
                var p = new ProjectileParams
                {
                    speed = m_Definition.muzzleVelocity, gravityMultiplier = m_Definition.gravityMultiplier,
                    lifetime = m_Definition.projectileLifetime, tracerColor = m_Definition.tracerColor
                };
                ProjectilePool.Instance.Fire(muzzle.position, dir, p, this);
            }
            else if (!m_Warned) { m_Warned = true; Debug.LogWarning("[VRRange] No ProjectilePool in scene; shots are counted but nothing flies.", this); }

            ScoreManager.NotifyShot();
            TrackOneHandedFire();

            if (m_Handling != null)
            {
                // Pose-level recoil (grip- and weight-dependent) on the whole weapon; the model keeps a small residual kick for the slide/bolt feel.
                m_Handling.AddRecoilImpulse(m_Definition.kickBackMetres, m_Definition.kickUpDegrees, m_Definition.kickSideDegrees);
                m_Animator?.PlayFire(m_Definition.kickBackMetres * 0.3f, m_Definition.kickUpDegrees * 0.25f, m_Definition.kickSideDegrees * 0.3f, m_Definition.recoverySpeed, m_Definition.slideTravel);
            }
            else m_Animator?.PlayFire(m_Definition.kickBackMetres, m_Definition.kickUpDegrees, m_Definition.kickSideDegrees, m_Definition.recoverySpeed, m_Definition.slideTravel);
            if (m_MuzzleFlash != null) { m_MuzzleFlash.transform.localScale = Vector3.one * m_Definition.muzzleFlashScale; m_MuzzleFlash.Play(true); }
            if (m_MuzzleLight != null && isActiveAndEnabled) StartCoroutine(FlashLight());
            PlayClip(m_Definition.fireClip, m_Definition.fireVolume, 0.06f);
            float gripScale = m_Handling != null ? Mathf.Lerp(1.15f, 0.85f, m_Handling.TwoHandBlend) : 1f; // unsupported shots kick the hand harder
            // a heavy weapon fired one-handed shakes the hand harder the longer the string lasts: the warning before it is wrenched away
            if (m_Definition.oneHandWrenchSeconds > 0f && HandCount == 1) gripScale *= 1f + Mathf.Clamp01(OneHandedFiringSeconds / Mathf.Max(0.1f, m_StreakLimit)) * 0.6f;
            SendHaptics(m_Definition.hapticAmplitude * gripScale, m_Definition.hapticDuration);
            if (IsBoltAction) m_BoltNeedsCycle = true; // the case stays in the chamber until the bolt is worked
            else
            {
                if (m_Rounds <= 0) m_Animator?.SetSlideLocked(true);
                EjectCase(1f);
            }

            Fired?.Invoke(this);
            AmmoChanged?.Invoke(this, m_Rounds, MagazineSize);
        }

        void EjectCase(float strength)
        {
            if (m_EjectionPort == null) return;
            var port = m_EjectionPort;
            var vel = (port.right * UnityEngine.Random.Range(1.6f, 2.6f) + port.up * UnityEngine.Random.Range(0.8f, 1.6f) + port.forward * UnityEngine.Random.Range(-0.3f, 0.3f)) * strength;
            ShellCasingPool.Eject(port.position, vel, UnityEngine.Random.insideUnitSphere * 30f, m_Definition.weaponClass == WeaponClass.Pistol ? 0.8f : 1f);
        }

        /// <summary>
        /// Bolt action: lift, pull back (the fired case flies out), push forward (the next round is chambered) and lock.
        /// Returns false when there is nothing to do right now (not a bolt action, reloading, already cycling).
        /// </summary>
        public bool CycleBolt()
        {
            if (!IsBoltAction || m_CyclingBolt || !isActiveAndEnabled) return false;
            StartCoroutine(BoltRoutine());
            return true;
        }

        IEnumerator BoltRoutine()
        {
            m_CyclingBolt = true;
            float seconds = m_Definition.boltCycleSeconds;
            m_Animator?.PlayBoltCycle(seconds);
            PlayClip(m_Definition.slideRackClip, 0.75f, 0.05f);
            SendHaptics(0.25f, 0.03f);
            AmmoChanged?.Invoke(this, m_Rounds, MagazineSize);
            yield return new WaitForSeconds(seconds * 0.45f); // bolt fully back
            if (m_BoltNeedsCycle) EjectCase(0.7f);
            m_BoltNeedsCycle = false;
            yield return new WaitForSeconds(seconds * 0.55f);
            SendHaptics(0.35f, 0.04f); // bolt locked
            m_CyclingBolt = false;
            BoltCycled?.Invoke(this);
            AmmoChanged?.Invoke(this, m_Rounds, MagazineSize);
        }

        void DryFire()
        {
            PlayClip(m_Definition.dryFireClip, 0.7f, 0.05f);
            SendHaptics(0.15f, 0.03f);
            DryFired?.Invoke(this);
        }

        IEnumerator FlashLight()
        {
            m_MuzzleLight.enabled = true;
            yield return null; yield return null;
            m_MuzzleLight.enabled = false;
        }

        /// <summary>
        /// A / X. 0.5.0 manual reload: a box-magazine weapon drops its magazine (with whatever rounds are left in it); the next
        /// one is pushed in by hand. A stripper-clip weapon has a fixed magazine: nothing drops, a clip is pushed in from above.
        /// </summary>
        public void StartReload() => EjectMagazine();

        /// <summary>Drops the magazine out of the weapon. Returns the loose magazine (null when there was none to drop).</summary>
        public Magazine EjectMagazine()
        {
            if (m_Definition == null || !UsesDetachableMagazine || !m_HasMagazine) return null;
            int left = m_Rounds;
            m_HasMagazine = false; m_Rounds = 0;
            m_Animator?.SetMagazinePresent(false);
            Magazine loose = null;
            if (m_MagazinePrefab != null)
            {
                var well = m_MagWell != null ? m_MagWell : transform;
                loose = SpawnMagazine(well.position, well.rotation, left);
                // it starts inside the gun's own collider: never let physics shove it out sideways
                foreach (var mc in loose.GetComponentsInChildren<Collider>()) foreach (var wc in GetComponentsInChildren<Collider>()) Physics.IgnoreCollision(mc, wc, true);
                var body = loose.GetComponent<Rigidbody>();
                if (body != null) { body.isKinematic = false; body.linearVelocity = -well.up * 0.6f; }
            }
            PlayClip(m_Definition.reloadStartClip, 0.8f, 0.03f);
            SendHaptics(0.3f, 0.05f);
            MagazineChanged?.Invoke(this, false);
            AmmoChanged?.Invoke(this, m_Rounds, MagazineSize);
            return loose;
        }

        /// <summary>A loose magazine / clip for this weapon at the given pose (feed end at the position).</summary>
        public Magazine SpawnMagazine(Vector3 position, Quaternion rotation, int rounds)
        {
            if (m_MagazinePrefab == null) return null;
            var m = Instantiate(m_MagazinePrefab, position, rotation);
            m.name = m_MagazinePrefab.name;
            m.SetRounds(rounds);
            return m;
        }

        /// <summary>Box magazine: the magwell is empty. Stripper clip: the fixed magazine has room.</summary>
        public bool CanAcceptMagazine => m_Definition != null && (UsesDetachableMagazine ? !m_HasMagazine : UsesStripperClip && m_Rounds < MagazineSize);

        /// <summary>A hand-held magazine for this weapon whose feed end is at the magwell (and pointing the right way) seats itself.</summary>
        void TrySeatHeldMagazine()
        {
            bool near = false;
            if (m_MagWell != null && Magazine.Active.Count > 0)
            {
                var list = Magazine.Active;
                for (int i = 0; i < list.Count; i++)
                {
                    var m = list[i];
                    if (m == null || m.IsConsumed || !m.IsHeld || m.WeaponId != m_Definition.weaponId) continue;
                    float d = Vector3.Distance(m.InsertPoint.position, m_MagWell.position);
                    float align = Vector3.Dot(m.InsertPoint.up, m_MagWell.up);
                    if (d < 0.3f) near = true; // a fresh magazine is coming: show where it goes
                    if (d <= m_InsertRadius && align >= m_InsertAlignment) { InsertMagazine(m); near = false; break; }
                    // headset diagnostics: why a magazine held at the magwell does not seat
                    if (d < 0.15f && Time.unscaledTime >= m_NextSeatLog)
                    {
                        m_NextSeatLog = Time.unscaledTime + 1f;
                        Debug.Log($"[VRRange] {DisplayName}: magazine {d * 1000f:0} mm from the magwell, alignment {align:0.00} (seats within {m_InsertRadius * 1000f:0} mm and {m_InsertAlignment:0.00})");
                    }
                }
            }
            ShowGhost(near);
        }

        /// <summary>The ghost: a translucent copy of the magazine, seated in the magwell, while a matching one is brought close.</summary>
        void ShowGhost(bool on)
        {
            if (!on) { if (m_Ghost != null && m_Ghost.activeSelf) m_Ghost.SetActive(false); return; }
            if (m_Ghost == null)
            {
                if (m_MagazinePrefab == null || m_GhostMaterial == null || m_MagWell == null) return;
                var vis = m_MagazinePrefab.transform.Find("Visual");
                if (vis == null) return;
                m_Ghost = Instantiate(vis.gameObject, m_MagWell, false);
                m_Ghost.name = "GhostMagazine";
                m_Ghost.transform.localPosition = vis.localPosition; m_Ghost.transform.localRotation = vis.localRotation; m_Ghost.transform.localScale = vis.localScale;
                foreach (var r in m_Ghost.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var mats = new Material[r.sharedMaterials.Length]; for (int k = 0; k < mats.Length; k++) mats[k] = m_GhostMaterial;
                    r.sharedMaterials = mats; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
                foreach (var c in m_Ghost.GetComponentsInChildren<Collider>(true)) Destroy(c);
            }
            if (!m_Ghost.activeSelf) m_Ghost.SetActive(true);
        }

        /// <summary>
        /// Seats a magazine: a box magazine replaces the (empty) magwell, a stripper clip tops the fixed magazine up. A slide /
        /// bolt locked back on an empty gun runs forward and chambers. Returns false when the magazine does not fit this weapon.
        /// </summary>
        public bool InsertMagazine(Magazine m)
        {
            if (m == null || m_Definition == null || m.IsConsumed || m.WeaponId != m_Definition.weaponId || !CanAcceptMagazine) return false;
            var free = m.HandHolding;
            if (UsesDetachableMagazine)
            {
                // a bolt action that has run dry has nothing in the chamber: the bolt must be worked to load from the new magazine
                if (IsBoltAction && m_Rounds <= 0 && m.Rounds > 0) m_BoltNeedsCycle = true;
                m_HasMagazine = true; m_Rounds = m.Rounds;
                m.Consume();
                m_Animator?.SetMagazinePresent(true);
                m_Animator?.PlayMagazineSeat();
            }
            else
            {
                int room = MagazineSize - m_Rounds, take = Mathf.Min(room, m.Rounds);
                m_Rounds += take;
                if (m.Rounds - take <= 0) m.Consume(); else m.SetRounds(m.Rounds - take);
            }
            PlayClip(m_Definition.reloadEndClip, 0.85f, 0.03f);
            SendHaptics(0.45f, 0.05f);
            if (free != null) free.SendHapticImpulse(0.45f, 0.05f);
            if (m_Rounds > 0 && !IsBoltAction && isActiveAndEnabled) StartCoroutine(ReleaseSlide());
            MagazineChanged?.Invoke(this, true);
            AmmoChanged?.Invoke(this, m_Rounds, MagazineSize);
            return true;
        }

        IEnumerator ReleaseSlide()
        {
            yield return new WaitForSeconds(0.12f);
            m_Animator?.SetSlideLocked(false);
            PlayClip(m_Definition.slideRackClip, 0.6f, 0.04f);
        }

        // ---- one-handed control: heavy weapons are wrenched out of a hand that fires them alone for too long ----
        void TrackOneHandedFire()
        {
            float limit = m_StreakLimit;
            if (m_Definition.oneHandWrenchSeconds <= 0f) return;
            if (HandCount != 1) { m_StreakStart = -1f; return; }
            if (m_StreakStart < 0f || Time.time - m_StreakLast > StreakGap)
            {
                m_StreakStart = Time.time;
                // each string gets its own limit: the shooter cannot learn a safe count of one-handed shots
                float lo = m_Definition.oneHandWrenchSeconds, hi = Mathf.Max(lo, m_Definition.oneHandWrenchMaxSeconds);
                m_StreakLimit = UnityEngine.Random.Range(lo, hi);
                limit = m_StreakLimit;
            }
            m_StreakLast = Time.time;
            if (Time.time - m_StreakStart >= limit) m_WrenchPending = true; // released after this shot's events, in Update
        }

        /// <summary>The recoil tears the weapon out of its single hand: it lets go, flips muzzle-up and drops beside the shooter.</summary>
        public void WrenchFromHand()
        {
            var hand = PrimaryHandInteractor;
            if (hand == null || m_Grab == null) return;
            m_StreakStart = -1f; m_TriggerHeld = false; m_Animator?.SetTriggerPulled(false);
            m_NoRegrabUntil = Time.time + (m_Definition != null ? m_Definition.wrenchRegrabDelaySeconds : 0.9f);
            bool leftHand = hand.handedness == InteractorHandedness.Left;
            hand.SendHapticImpulse(1f, 0.3f);
            var mgr = m_Grab.interactionManager;
            // XRI would set the hand's own (near zero) velocity on detach after our fling: the fling owns this release
            bool throwWas = m_Grab.throwOnDetach; m_Grab.throwOnDetach = false;
            if (mgr != null) mgr.SelectExit((IXRSelectInteractor)hand, (IXRSelectInteractable)m_Grab);
            m_RestoreThrow = throwWas;
            PlayClip(m_Definition != null ? m_Definition.dryFireClip : null, 1f, 0.1f);
            Debug.Log($"[VRRange] {DisplayName} wrenched out of the {(leftHand ? "left" : "right")} hand after a one-handed string");
            if (isActiveAndEnabled) StartCoroutine(Fling(leftHand));
            Wrenched?.Invoke(this);
            AnyWrenched?.Invoke(this);
        }

        bool m_RestoreThrow = true;

        IEnumerator Fling(bool leftHand)
        {
            var body = GetComponent<Rigidbody>();
            // XRI restores the body at select-exit and runs its Detach (throw) in its late-update phase: let that pass first
            yield return null;
            for (int i = 0; i < 10 && body != null && body.isKinematic; i++) yield return new WaitForFixedUpdate();
            if (m_Grab != null) m_Grab.throwOnDetach = m_RestoreThrow;
            if (body == null || body.isKinematic || (m_Grab != null && m_Grab.isSelected)) yield break;
            var outward = leftHand ? -transform.right : transform.right;
            outward = Vector3.ProjectOnPlane(outward, Vector3.up).normalized;
            body.linearVelocity = body.linearVelocity * 0.25f + Vector3.up * 2.3f + outward * 1.1f + Muzzle.forward * 0.3f;
            body.angularVelocity = transform.TransformDirection(new Vector3(-10f, UnityEngine.Random.Range(-3f, 3f), (leftHand ? 1f : -1f) * UnityEngine.Random.Range(2f, 5f)));
        }

        public void ToggleFireMode()
        {
            if (m_Definition == null || IsBoltAction) return;
            var next = m_FireMode == FireMode.Semi ? FireMode.Auto : FireMode.Semi;
            if (!m_Definition.Supports(next)) return;
            m_FireMode = next;
            PlayClip(m_Definition.fireModeClip, 0.6f, 0f);
            SendHaptics(0.2f, 0.04f);
            FireModeChanged?.Invoke(this, m_FireMode);
        }

        /// <summary>Refill without animation (used by mode restarts): a full magazine back in the gun.</summary>
        public void RefillInstant()
        {
            m_HasMagazine = true;
            m_Animator?.SetMagazinePresent(true);
            m_Rounds = MagazineSize;
            m_BoltNeedsCycle = false;
            if (m_CyclingBolt) { StopAllCoroutines(); m_CyclingBolt = false; }
            m_Animator?.SetSlideLocked(false);
            m_Animator?.ResetBolt();
            AmmoChanged?.Invoke(this, m_Rounds, MagazineSize);
        }

        void PlayClip(AudioClip clip, float volume, float pitchJitter)
        {
            if (clip == null) return;
            if (m_AudioSource != null)
            {
                m_AudioSource.pitch = 1f + UnityEngine.Random.Range(-pitchJitter, pitchJitter);
                m_AudioSource.PlayOneShot(clip, volume);
            }
            else AudioManager.PlayAt(clip, Muzzle.position, volume, pitchJitter);
        }

        void SendHaptics(float amplitude, float duration)
        {
            if (m_Grab == null || m_Definition == null) return;
            var list = m_Grab.interactorsSelecting;
            bool first = true;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] is XRBaseInputInteractor input)
                {
                    float scale = first ? 1f : m_Definition.secondaryHandHapticScale;
                    input.SendHapticImpulse(Mathf.Clamp01(amplitude * scale), duration);
                    first = false;
                }
            }
        }
    }
}
