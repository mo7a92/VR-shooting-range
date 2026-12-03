using UnityEngine;

namespace VRRange.Weapons
{
    /// <summary>
    /// Procedural weapon animation: recoil kick with spring recovery on the model root, slide/bolt cycling,
    /// trigger pull and magazine drop/insert. Everything is local to the weapon; the camera is never touched.
    /// </summary>
    public class WeaponAnimator : MonoBehaviour
    {
        [Header("Parts (optional, assigned by the prefab builder)")]
        [SerializeField] Transform m_ModelRoot;
        [SerializeField] Transform m_Slide;
        [SerializeField] Transform m_Trigger;
        /// <summary>The trigger part (the trigger finger's rest target), or null.</summary>
        public Transform TriggerTransform => m_Trigger;
        [Tooltip("Point on the trigger blade's front face where the trigger finger's pad rests (moves with the trigger).")]
        [SerializeField] Transform m_TriggerPad;
        public Transform TriggerPad => m_TriggerPad;
        public void SetTriggerPad(Transform pad) { m_TriggerPad = pad; }
        [SerializeField] Transform m_Magazine;
        [SerializeField] Transform m_MagazineHome;

        [Header("Bolt action (optional)")]
        [Tooltip("Slides back along the bore during a bolt cycle (bolt body + cocking piece).")]
        [SerializeField] Transform m_BoltCarrier;
        [Tooltip("Child of the carrier that turns about the bore to lift the bolt handle.")]
        [SerializeField] Transform m_BoltRotor;
        [SerializeField] float m_BoltTravel = 0.075f;
        [SerializeField] float m_BoltLiftDegrees = 75f;

        [Header("Tuning")]
        [SerializeField] float m_SlideReturnSpeed = 18f;
        [SerializeField] float m_TriggerPullDegrees = 12f;
        [SerializeField] float m_MagazineDropDistance = 0.12f;

        Vector3 m_RootHomePos; Quaternion m_RootHomeRot;
        Vector3 m_SlideHomePos; Vector3 m_MagHomePos; Quaternion m_TriggerHomeRot;
        Vector3 m_KickPos; Vector3 m_KickEuler;
        float m_RecoverySpeed = 14f;
        float m_SlideOffset, m_SlideTarget, m_SlideTravel;
        bool m_SlideLocked, m_TriggerPulled;
        float m_MagProgress = 1f; // 1 = seated, 0 = fully out
        float m_MagSpeed = 1f;
        Vector3 m_CarrierHomePos; Quaternion m_RotorHomeRot;
        float m_BoltT = -1f, m_BoltDuration = 0.65f; // -1 idle, else 0..1 through lift / back / forward / down

        /// <summary>Bolt cycle progress 0..1, or -1 when the bolt is closed and idle.</summary>
        public float BoltProgress => m_BoltT;
        public bool HasBolt => m_BoltCarrier != null;
        /// <summary>Current bolt position: handle lift (degrees) and travel back (metres).</summary>
        public float BoltLiftNow { get; private set; }
        public float BoltBackNow { get; private set; }

        public Transform ModelRoot => m_ModelRoot;

        void Awake()
        {
            if (m_ModelRoot == null) m_ModelRoot = transform;
            m_RootHomePos = m_ModelRoot.localPosition; m_RootHomeRot = m_ModelRoot.localRotation;
            if (m_Slide != null) m_SlideHomePos = m_Slide.localPosition;
            if (m_Magazine != null) m_MagHomePos = m_MagazineHome != null ? m_MagazineHome.localPosition : m_Magazine.localPosition;
            if (m_Trigger != null) m_TriggerHomeRot = m_Trigger.localRotation;
            if (m_BoltCarrier != null) m_CarrierHomePos = m_BoltCarrier.localPosition;
            if (m_BoltRotor != null) m_RotorHomeRot = m_BoltRotor.localRotation;
        }

        public void ConfigureBolt(Transform carrier, Transform rotor, float travel, float liftDegrees)
        {
            m_BoltCarrier = carrier; m_BoltRotor = rotor; m_BoltTravel = travel; m_BoltLiftDegrees = liftDegrees;
        }

        /// <summary>Runs one bolt cycle: handle up (first quarter), back (to 45 %), forward (to 75 %), down (last quarter).</summary>
        public void PlayBoltCycle(float duration) { m_BoltDuration = Mathf.Max(0.1f, duration); m_BoltT = 0f; }

        public void ResetBolt() { m_BoltT = -1f; ApplyBolt(0f, 0f); }

        void ApplyBolt(float lift, float back)
        {
            BoltLiftNow = lift; BoltBackNow = back;
            if (m_BoltCarrier != null) m_BoltCarrier.localPosition = m_CarrierHomePos + Vector3.back * back;
            if (m_BoltRotor != null) m_BoltRotor.localRotation = m_RotorHomeRot * Quaternion.Euler(0f, 0f, lift);
        }

        public void Configure(Transform modelRoot, Transform slide, Transform trigger, Transform magazine)
        {
            m_ModelRoot = modelRoot; m_Slide = slide; m_Trigger = trigger; m_Magazine = magazine;
        }

        public void PlayFire(float kickBack, float kickUpDeg, float kickSideDeg, float recoverySpeed, float slideTravel)
        {
            m_RecoverySpeed = Mathf.Max(1f, recoverySpeed);
            m_KickPos += new Vector3(0f, kickBack * 0.15f, -kickBack);
            m_KickEuler += new Vector3(-kickUpDeg, Random.Range(-kickSideDeg, kickSideDeg), Random.Range(-kickSideDeg, kickSideDeg) * 0.5f);
            m_SlideTravel = slideTravel; m_SlideOffset = slideTravel; // snap back instantly, then return
        }

        public void SetSlideLocked(bool locked) { m_SlideLocked = locked; }
        public void SetTriggerPulled(bool pulled) { m_TriggerPulled = pulled; }

        /// <summary>0.5.0: the magazine part is shown only while a magazine is in the weapon (a dropped one becomes a loose object).</summary>
        public void SetMagazinePresent(bool present)
        {
            if (m_Magazine == null) return;
            StopAllCoroutines();
            m_MagProgress = 1f;
            m_Magazine.gameObject.SetActive(present);
        }

        /// <summary>A magazine was pushed in: the part slides the last few centimetres home.</summary>
        public void PlayMagazineSeat()
        {
            if (m_Magazine == null || !isActiveAndEnabled) return;
            StopAllCoroutines();
            StartCoroutine(SeatRoutine());
        }

        System.Collections.IEnumerator SeatRoutine()
        {
            float t = 0f; const float dur = 0.09f;
            while (t < dur) { t += Time.deltaTime; m_MagProgress = Mathf.Lerp(0.6f, 1f, Mathf.Clamp01(t / dur)); yield return null; }
            m_MagProgress = 1f;
        }

        public bool MagazinePresent => m_Magazine == null || m_Magazine.gameObject.activeSelf;
        public Transform MagazinePart => m_Magazine;

        public void PlayReload(float duration)
        {
            if (m_Magazine == null) return;
            m_MagSpeed = 2f / Mathf.Max(0.2f, duration); // half the time out, half the time in
            StopAllCoroutines();
            StartCoroutine(ReloadRoutine(duration));
        }

        System.Collections.IEnumerator ReloadRoutine(float duration)
        {
            float half = duration * 0.5f;
            float t = 0f;
            while (t < half) { t += Time.deltaTime; m_MagProgress = 1f - Mathf.Clamp01(t / half); yield return null; }
            m_MagProgress = 0f;
            t = 0f;
            while (t < half) { t += Time.deltaTime; m_MagProgress = Mathf.Clamp01(t / half); yield return null; }
            m_MagProgress = 1f;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            // Recoil spring recovery on the model root
            m_KickPos = Vector3.Lerp(m_KickPos, Vector3.zero, 1f - Mathf.Exp(-m_RecoverySpeed * dt));
            m_KickEuler = Vector3.Lerp(m_KickEuler, Vector3.zero, 1f - Mathf.Exp(-m_RecoverySpeed * dt));
            if (m_ModelRoot != null)
            {
                m_ModelRoot.localPosition = m_RootHomePos + m_RootHomeRot * m_KickPos;
                m_ModelRoot.localRotation = m_RootHomeRot * Quaternion.Euler(m_KickEuler);
            }
            if (m_Slide != null)
            {
                m_SlideTarget = m_SlideLocked ? m_SlideTravel : 0f;
                m_SlideOffset = Mathf.Lerp(m_SlideOffset, m_SlideTarget, 1f - Mathf.Exp(-m_SlideReturnSpeed * dt));
                m_Slide.localPosition = m_SlideHomePos + Vector3.back * m_SlideOffset;
            }
            if (m_Trigger != null)
            {
                var target = m_TriggerHomeRot * Quaternion.Euler(m_TriggerPulled ? m_TriggerPullDegrees : 0f, 0f, 0f);
                m_Trigger.localRotation = Quaternion.Slerp(m_Trigger.localRotation, target, 1f - Mathf.Exp(-25f * dt));
            }
            if (m_BoltT >= 0f && m_BoltCarrier != null)
            {
                m_BoltT += dt / m_BoltDuration;
                float t = Mathf.Clamp01(m_BoltT);
                float lift = t < 0.25f ? Smooth(t / 0.25f) : t < 0.75f ? 1f : 1f - Smooth((t - 0.75f) / 0.25f);
                float back = t < 0.25f ? 0f : t < 0.45f ? Smooth((t - 0.25f) / 0.2f) : t < 0.5f ? 1f : t < 0.75f ? 1f - Smooth((t - 0.5f) / 0.25f) : 0f;
                ApplyBolt(lift * m_BoltLiftDegrees, back * m_BoltTravel);
                if (m_BoltT >= 1f) { m_BoltT = -1f; ApplyBolt(0f, 0f); }
            }
            if (m_Magazine != null)
                m_Magazine.localPosition = m_MagHomePos + Vector3.down * (m_MagazineDropDistance * (1f - m_MagProgress));
        }
    
        static float Smooth(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }
    }
}
