using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace VRRange.Weapons
{
    /// <summary>
    /// A loose magazine (or stripper clip) that is reloaded by hand (0.5.0). Its root is the feed end (<see cref="InsertPoint"/>):
    /// pushing that end into a matching weapon's magwell while holding the magazine inserts it (<see cref="Weapon"/> checks every
    /// frame). Magazines come from the magazine pouches / ammo trays (<see cref="MagazineDispenser"/>) or drop out of a weapon
    /// when it is unloaded (A / X). Loose magazines left lying around tidy themselves away.
    /// </summary>
    [RequireComponent(typeof(XRGrabInteractable))]
    public class Magazine : MonoBehaviour
    {
        /// <summary>Every magazine in the scene (weapons scan this for a magazine at their magwell).</summary>
        public static readonly List<Magazine> Active = new List<Magazine>();
        const int kMaxLoose = 24;

        [SerializeField] string m_WeaponId;
        [SerializeField, Range(1, 100)] int m_Capacity = 30;
        [SerializeField] int m_Rounds = 30;
        [SerializeField] bool m_StripperClip;
        [Tooltip("Cartridge visuals shown while rounds remain (stripper clip: one per round; box magazine: the top round).")]
        [SerializeField] GameObject[] m_RoundVisuals;
        [SerializeField, Range(3f, 120f)] float m_DespawnAfterSeconds = 25f;

        XRGrabInteractable m_Grab;
        float m_LooseSince;
        bool m_Consumed, m_Racked;

        public string WeaponId => m_WeaponId;
        public int Capacity => m_Capacity;
        public int Rounds => m_Rounds;
        public bool IsStripperClip => m_StripperClip;
        public bool IsConsumed => m_Consumed;
        /// <summary>Lying in a tray slot (<see cref="MagazineRack"/>): held still, never tidied away.</summary>
        public bool IsRacked => m_Racked;

        /// <summary>Racked magazines are kinematic and permanent; taking one makes it an ordinary loose magazine.</summary>
        public void SetRacked(bool racked)
        {
            m_Racked = racked;
            var body = GetComponent<Rigidbody>();
            if (body != null && racked) { body.isKinematic = true; body.useGravity = false; }
            m_LooseSince = Time.time;
        }
        /// <summary>The feed end: the point that goes into the magwell (the magazine's root).</summary>
        public Transform InsertPoint => transform;
        public XRGrabInteractable Grab => m_Grab != null ? m_Grab : (m_Grab = GetComponent<XRGrabInteractable>());
        /// <summary>Held by a controller hand (not a socket).</summary>
        public bool IsHeld => HandHolding != null;
        public XRBaseInputInteractor HandHolding
        {
            get
            {
                var g = Grab; if (g == null) return null;
                foreach (var i in g.interactorsSelecting) if (i is XRBaseInputInteractor input) return input;
                return null;
            }
        }

        public void Configure(string weaponId, int capacity, bool stripperClip, GameObject[] roundVisuals)
        {
            m_WeaponId = weaponId; m_Capacity = Mathf.Max(1, capacity); m_Rounds = m_Capacity; m_StripperClip = stripperClip; m_RoundVisuals = roundVisuals;
        }

        public void SetRounds(int rounds)
        {
            m_Rounds = Mathf.Clamp(rounds, 0, m_Capacity);
            RefreshVisuals();
        }

        void Awake() { m_Grab = GetComponent<XRGrabInteractable>(); m_LooseSince = Time.time; RefreshVisuals(); }

        void OnEnable()
        {
            Active.Add(this);
            Grab.selectExited.AddListener(OnReleased);
            Grab.selectEntered.AddListener(OnGrabbed);
            m_LooseSince = Time.time;
            // never let dropped magazines pile up: the oldest loose one goes
            if (Active.Count > kMaxLoose)
                for (int i = 0; i < Active.Count; i++) if (Active[i] != this && !Active[i].IsHeld && !Active[i].IsRacked) { Destroy(Active[i].gameObject); break; }
        }

        void OnDisable()
        {
            Active.Remove(this);
            if (m_Grab != null) { m_Grab.selectExited.RemoveListener(OnReleased); m_Grab.selectEntered.RemoveListener(OnGrabbed); }
        }

        void OnGrabbed(SelectEnterEventArgs args)
        {
            // the visible hand closes round the magazine (not into a fist through it)
            m_Hand = null;
            if (args.interactorObject is XRBaseInputInteractor input)
            {
                var scope = input.transform.parent != null ? input.transform.parent : input.transform;
                m_Hand = scope.GetComponentInChildren<VRRange.Hands.HandPresence>(true);
            }
        }

        VRRange.Hands.HandPresence m_Hand;
        static VRRange.Hands.HandPose s_HoldPose;
        /// <summary>The visible hand holding this magazine, or null.</summary>
        public VRRange.Hands.HandPresence HoldingHand => IsHeld ? m_Hand : null;
        void OnReleased(SelectExitEventArgs args)
        {
            m_LooseSince = Time.time;
            // XRI restores the body's pre-grab state on release; a magazine taken from a tray (kinematic there) must fall
            if (!m_Consumed && !m_Racked && !Grab.isSelected)
            {
                var body = GetComponent<Rigidbody>();
                if (body != null) { body.isKinematic = false; body.useGravity = true; }
            }
        }

        void Update()
        {
            if (m_Hand != null && IsHeld)
            {
                if (s_HoldPose == null) s_HoldPose = VRRange.Hands.HandPose.Create("MagazineHold", 0.45f, 0.58f, 0.66f, 0.7f, 0.72f, 0.25f, false);
                m_Hand.OverridePose(s_HoldPose, 0.15f);
            }
            if (m_Consumed || m_Racked || Grab.isSelected) return;
            if (transform.position.y < -1f || Time.time - m_LooseSince > m_DespawnAfterSeconds) Destroy(gameObject);
        }

        void RefreshVisuals()
        {
            if (m_RoundVisuals == null) return;
            for (int i = 0; i < m_RoundVisuals.Length; i++)
                if (m_RoundVisuals[i] != null) m_RoundVisuals[i].SetActive(m_StripperClip ? i < m_Rounds : m_Rounds > 0);
        }

        /// <summary>The magazine went into a weapon: the hand lets go and the loose object disappears (the weapon shows its own magazine).</summary>
        public void Consume()
        {
            if (m_Consumed) return;
            m_Consumed = true;
            var g = Grab;
            if (g != null && g.isSelected && g.interactionManager != null) g.interactionManager.CancelInteractableSelection((IXRSelectInteractable)g);
            gameObject.SetActive(false);
            Destroy(gameObject);
        }
    }
}
