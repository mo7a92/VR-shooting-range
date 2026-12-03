using TMPro;
using UnityEngine;
using VRRange.Core;

namespace VRRange.Weapons
{
    /// <summary>
    /// Small world-space ammo counter on the weapon itself (rear of the receiver / slide): "12 / 12  SEMI". Turns red when
    /// the magazine is empty and reads "NO MAG" (dimmed) while the magwell is empty.
    /// 0.5.1 (owner: "the ammo count on top of the weapon is annoying while playing / aiming"): it is a glance display now.
    /// It fades out while you aim (the barrel within 25 deg of where you look) and while the weapon hangs on the wall, and
    /// fades in when you lower or tilt the gun to look at it, for a moment after a magazine / fire-mode / bolt change, while
    /// the gun is empty or has no magazine, and briefly when the magazine runs low. The tablet status strip always has it.
    /// </summary>
    public class WeaponAmmoDisplay : MonoBehaviour
    {
        [SerializeField] Weapon m_Weapon;
        [SerializeField] TMP_Text m_Text;
        [SerializeField] Color m_NormalColor = new Color(1f, 0.72f, 0.2f, 1f);
        [SerializeField] Color m_LowColor = new Color(1f, 0.45f, 0.15f, 1f);
        [SerializeField] Color m_EmptyColor = new Color(1f, 0.2f, 0.15f, 1f);
        [SerializeField] Color m_ReloadingColor = new Color(0.6f, 0.6f, 0.6f, 1f);
        [Tooltip("Aiming = the barrel within this angle of the view direction: the counter hides.")]
        [SerializeField, Range(5f, 60f)] float m_AimHideDegrees = 25f;
        [SerializeField, Range(0.2f, 6f)] float m_FlashSeconds = 2.5f;
        [SerializeField, Range(1f, 30f)] float m_FadeSpeed = 10f;

        Color m_Color = Color.white;
        float m_Alpha, m_FlashUntil;
        bool m_WasLow;
        Transform m_Eye;

        /// <summary>Current opacity 0..1 (tests).</summary>
        public float Alpha => m_Alpha;
        /// <summary>True when the counter wants to be seen right now.</summary>
        public bool WantsVisible { get; private set; }

        public void Configure(Weapon weapon, TMP_Text text) { m_Weapon = weapon; m_Text = text; }

        void OnEnable()
        {
            if (m_Weapon == null) m_Weapon = GetComponentInParent<Weapon>();
            if (m_Text == null) m_Text = GetComponentInChildren<TMP_Text>(true);
            if (m_Weapon == null) return;
            m_Weapon.AmmoChanged += OnAmmo; m_Weapon.FireModeChanged += OnMode; m_Weapon.MagazineChanged += OnMag; m_Weapon.BoltCycled += OnBolt;
            m_Alpha = 0f;
            Refresh();
            Apply();
        }

        void Start() => Refresh();

        void OnDisable()
        {
            if (m_Weapon == null) return;
            m_Weapon.AmmoChanged -= OnAmmo; m_Weapon.FireModeChanged -= OnMode; m_Weapon.MagazineChanged -= OnMag; m_Weapon.BoltCycled -= OnBolt;
        }

        void OnAmmo(Weapon w, int rounds, int mag)
        {
            bool low = rounds > 0 && rounds <= Mathf.Max(2, mag / 5);
            if (low && !m_WasLow) Flash(1.2f); // crossing into "low" once, not on every following shot
            m_WasLow = low;
            Refresh();
        }
        void OnMode(Weapon w, FireMode mode) { Flash(m_FlashSeconds); Refresh(); }
        void OnMag(Weapon w, bool inserted) { Flash(m_FlashSeconds); Refresh(); }
        void OnBolt(Weapon w) { Refresh(); }

        /// <summary>Show the counter for a moment.</summary>
        public void Flash(float seconds) { m_FlashUntil = Mathf.Max(m_FlashUntil, Time.time + seconds); }

        public void Refresh()
        {
            if (m_Text == null || m_Weapon == null) return;
            int rounds = m_Weapon.Rounds, mag = m_Weapon.MagazineSize;
            string mode = m_Weapon.IsBoltAction ? (m_Weapon.NeedsBoltCycle || m_Weapon.IsCyclingBolt ? "BOLT" : "READY") : m_Weapon.CurrentFireMode == FireMode.Auto ? "AUTO" : "SEMI";
            bool noMag = !m_Weapon.HasMagazine;
            m_Text.text = noMag ? $"NO MAG  {mode}" : $"{rounds} / {mag}  {mode}";
            m_Color = noMag ? m_ReloadingColor : rounds <= 0 ? m_EmptyColor : rounds <= Mathf.Max(2, mag / 5) ? m_LowColor : m_NormalColor;
            Apply();
        }

        void LateUpdate()
        {
            if (m_Weapon == null || m_Text == null) return;
            WantsVisible = ComputeVisible();
            float target = WantsVisible ? 1f : 0f;
            if (!Mathf.Approximately(m_Alpha, target)) { m_Alpha = Mathf.MoveTowards(m_Alpha, target, m_FadeSpeed * Time.deltaTime); Apply(); }
        }

        bool ComputeVisible()
        {
            if (!m_Weapon.IsHeld) return false; // on the wall / lying around: no floating numbers
            if (Time.time < m_FlashUntil) return true;
            if (!m_Weapon.HasMagazine || m_Weapon.Rounds <= 0) return true; // nothing to shoot: show why
            return !IsAiming();
        }

        /// <summary>The player is looking along the barrel (aiming): the barrel points within the hide angle of the view direction.</summary>
        public bool IsAiming()
        {
            if (m_Eye == null) { var cam = Camera.main; if (cam == null) return false; m_Eye = cam.transform; }
            var muzzle = m_Weapon.Muzzle;
            var toMuzzle = muzzle.position - m_Eye.position;
            return Vector3.Angle(muzzle.forward, m_Eye.forward) < m_AimHideDegrees && Vector3.Dot(toMuzzle, m_Eye.forward) > 0f;
        }

        void Apply()
        {
            if (m_Text == null) return;
            var c = m_Color; c.a *= m_Alpha; m_Text.color = c;
            if (m_Text.enabled != (m_Alpha > 0.001f)) m_Text.enabled = m_Alpha > 0.001f;
        }
    }
}
