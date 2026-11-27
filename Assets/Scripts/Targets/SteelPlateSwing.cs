using UnityEngine;

namespace VRRange.Targets
{
    /// <summary>A hanging steel plate swings back on its chains when hit and settles (damped pendulum about the hinge's X axis).</summary>
    public class SteelPlateSwing : MonoBehaviour
    {
        [SerializeField, Range(0.5f, 6f)] float m_Frequency = 1.6f;
        [SerializeField, Range(0.5f, 10f)] float m_Damping = 2.2f;
        [SerializeField, Range(5f, 60f)] float m_KickDegrees = 22f;
        [SerializeField, Range(10f, 80f)] float m_MaxDegrees = 55f;

        float m_Angle, m_Velocity;
        Quaternion m_Rest = Quaternion.identity; bool m_HasRest;

        public float Angle => m_Angle;

        void Awake() { m_Rest = transform.localRotation; m_HasRest = true; }

        /// <summary>A hit: the plate swings away from the shooter (positive angle = bottom moves downrange).</summary>
        public void Kick(float strength = 1f) { m_Velocity += m_KickDegrees * 2f * Mathf.PI * m_Frequency * Mathf.Clamp(strength, 0.2f, 2f); }

        public void ResetSwing() { m_Angle = 0f; m_Velocity = 0f; if (m_HasRest) transform.localRotation = m_Rest; }

        void Update()
        {
            if (m_Angle == 0f && m_Velocity == 0f) return;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            float w = 2f * Mathf.PI * m_Frequency;
            m_Velocity += (-w * w * m_Angle - m_Damping * m_Velocity) * dt;
            m_Angle = Mathf.Clamp(m_Angle + m_Velocity * dt, -m_MaxDegrees, m_MaxDegrees);
            if (Mathf.Abs(m_Angle) < 0.05f && Mathf.Abs(m_Velocity) < 0.2f) { m_Angle = 0f; m_Velocity = 0f; }
            transform.localRotation = m_Rest * Quaternion.Euler(-m_Angle, 0f, 0f);
        }
    }
}
