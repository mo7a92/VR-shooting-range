using UnityEngine;

namespace VRRange.Weapons
{
    /// <summary>
    /// Keeps the magazine belt at the player's hips (0.5.0): below the headset by a fixed drop, turned with the head's yaw only,
    /// and slow to follow head turns (a body does not spin with every glance), so the pouches stay where a hand expects them.
    /// </summary>
    public class BeltFollower : MonoBehaviour
    {
        [SerializeField] Transform m_Head;
        [Tooltip("Hips below the eyes (metres).")]
        [SerializeField] float m_Drop = 0.68f;
        [Tooltip("Never lower than this above the floor (seated / kneeling players).")]
        [SerializeField] float m_MinHeight = 0.45f;
        [SerializeField] float m_Back = 0.06f;
        [SerializeField, Range(1f, 20f)] float m_YawFollow = 4f;

        float m_Yaw; bool m_Init;

        public Transform Head { get => m_Head; set => m_Head = value; }

        void LateUpdate()
        {
            if (m_Head == null) { var cam = Camera.main; if (cam == null) return; m_Head = cam.transform; }
            var fwd = Vector3.ProjectOnPlane(m_Head.forward, Vector3.up);
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.ProjectOnPlane(m_Head.up, Vector3.up);
            float yaw = Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg;
            if (!m_Init) { m_Yaw = yaw; m_Init = true; }
            // follow big turns quickly, ignore small glances
            float delta = Mathf.DeltaAngle(m_Yaw, yaw);
            float rate = Mathf.Abs(delta) > 45f ? m_YawFollow * 3f : m_YawFollow;
            m_Yaw += delta * (1f - Mathf.Exp(-rate * Time.deltaTime));
            var rot = Quaternion.Euler(0f, m_Yaw, 0f);
            var floorY = transform.parent != null ? transform.parent.position.y : 0f;
            var pos = m_Head.position - rot * Vector3.forward * m_Back;
            pos.y = Mathf.Max(m_Head.position.y - m_Drop, floorY + m_MinHeight);
            transform.SetPositionAndRotation(pos, rot);
        }
    }
}
