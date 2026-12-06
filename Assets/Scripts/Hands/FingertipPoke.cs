using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using VRRange.UI;

namespace VRRange.Hands
{
    /// <summary>
    /// 0.5.1 touch for the booth tablets: the controller's XRI poke interactor (UI interaction on) pokes from the visible index
    /// fingertip instead of the controller's nose, and a free hand near a tablet points (index straight, other fingers in) so
    /// the finger that touches the screen is the one the player sees. Added to each hand at runtime by PlayerRigSetup.
    /// </summary>
    [DefaultExecutionOrder(1000)] // after HandPresence has posed the fingers this frame
    public class FingertipPoke : MonoBehaviour
    {
        [SerializeField] HandPresence m_Hand;
        [SerializeField] XRPokeInteractor m_Poke;
        [Tooltip("A free hand whose fingertip is this close to a tablet screen points.")]
        [SerializeField, Range(0.05f, 0.6f)] float m_PointDistance = 0.3f;

        Transform m_Point;
        static HandPose s_PointPose;

        public Transform PokePoint => m_Point;
        public XRPokeInteractor Poke => m_Poke;
        public bool IsPointing { get; private set; }

        public void Configure(HandPresence hand, XRPokeInteractor poke) { m_Hand = hand; m_Poke = poke; Setup(); }

        void Awake() { Setup(); }

        void Setup()
        {
            if (m_Hand == null || m_Poke == null || m_Point != null) return;
            m_Point = new GameObject("FingertipPokePoint").transform;
            m_Point.SetParent(m_Poke.transform.parent != null ? m_Poke.transform.parent : m_Poke.transform, false);
            m_Poke.enableUIInteraction = true;
            m_Poke.attachTransform = m_Point;
            if (!m_Poke.gameObject.activeSelf) m_Poke.gameObject.SetActive(true);
            if (!m_Poke.enabled) m_Poke.enabled = true;
        }

        void OnEnable() { Application.onBeforeRender += Follow; }
        void OnDisable() { Application.onBeforeRender -= Follow; }

        void LateUpdate()
        {
            if (m_Hand == null || m_Point == null) return;
            // point at a tablet with a free hand
            bool free = m_Hand.HeldWeapon == null && !VRRange.Weapons.Magazine.Active.Exists(m => m != null && m.HoldingHand == m_Hand);
            IsPointing = false;
            if (free && m_Hand.TryGetTip(HandPresence.Finger.Index, out var tip))
                foreach (var t in RangeTablet.All)
                    if (t != null && Vector3.Distance(tip, t.transform.position) < m_PointDistance) { IsPointing = true; break; }
            if (IsPointing)
            {
                if (s_PointPose == null) s_PointPose = HandPose.Create("TabletPoint", 0.75f, 0f, 0.95f, 0.95f, 0.95f, 0.15f, false);
                m_Hand.OverridePose(s_PointPose, 0.12f);
            }
            Follow();
        }

        [BeforeRenderOrder(160)] // after the hand followed its weapon / controller
        void Follow()
        {
            if (m_Hand == null || m_Point == null) return;
            if (m_Hand.TryGetTip(HandPresence.Finger.Index, out var tip))
            {
                // the poke point sits at the pad, a little behind the very tip, oriented along the finger
                var hand = m_Hand.HandRoot != null ? m_Hand.HandRoot : m_Hand.transform;
                var dir = (tip - m_Hand.MiddleKnuckleWorldPosition); if (dir.sqrMagnitude < 1e-6f) dir = hand.forward;
                m_Point.SetPositionAndRotation(tip, Quaternion.LookRotation(dir.normalized, hand.up));
            }
        }
    }
}
