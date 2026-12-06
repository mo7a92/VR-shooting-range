using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using VRRange.Hands;

namespace VRRange.Weapons
{
    /// <summary>
    /// 0.5.2 (owner: "the hand holding the new magazine is awkward, like holding it the opposite way"): a magazine is held the
    /// way a shooter holds one for a reload. Its body runs through the fist (feed end up along the fist, by the thumb and
    /// index), its nose points along the fingers, the palm rests on its side about 40 % up from the base, and the top stays
    /// clear above the hand to go into the magwell. Fitted to the grabbing hand's own palm pose when the grab starts, so a
    /// left and a right hand each hold it correctly (mirrored). Hands without a <see cref="HandPresence"/> (test interactors)
    /// keep the authored grip point.
    /// </summary>
    public class MagazineGrabInteractable : XRGrabInteractable
    {
        [Tooltip("Height of the palm on the magazine body, as a fraction from its base.")]
        [SerializeField, Range(0.1f, 0.9f)] float m_PalmHeight = 0.4f;
        [Tooltip("The feed end stays at least this far above the palm centre, clear of the index finger, so short magazines (pistol, sniper) are held low / pinched at the top of the fist instead of vanishing inside it.")]
        [SerializeField, Range(0.03f, 0.12f)] float m_TopClearance = 0.075f;

        Pose m_AuthoredGrip; bool m_HasAuthored;

        protected override void Awake()
        {
            base.Awake();
            if (attachTransform != null) { m_AuthoredGrip = new Pose(attachTransform.localPosition, attachTransform.localRotation); m_HasAuthored = true; }
        }

        protected override void OnSelectEntering(SelectEnterEventArgs args)
        {
            FitGripTo(args.interactorObject);
            base.OnSelectEntering(args);
        }

        /// <summary>Places the grip (attach) transform so this magazine sits in the given hand's fist. Returns false for a non-hand interactor.</summary>
        public bool FitGripTo(IXRSelectInteractor interactor)
        {
            if (attachTransform == null) return false;
            if (m_HasAuthored) { attachTransform.localPosition = m_AuthoredGrip.position; attachTransform.localRotation = m_AuthoredGrip.rotation; }
            if (!(interactor is XRBaseInputInteractor input)) return false;
            var scope = input.transform.parent != null ? input.transform.parent : input.transform;
            var hand = scope.GetComponentInChildren<HandPresence>(true);
            var col = GetComponent<BoxCollider>();
            if (hand == null || col == null) return false;
            var attach = input.GetAttachTransform(this);
            if (attach == null) return false;
            bool left = hand.IsLeft;
            // palm frame in the interactor's attach space (the free hand's pose: that is how the hand holds things)
            var palmW = hand.FreePalmPose();
            var palmPos = attach.InverseTransformPoint(palmW.position);
            var palmRot = Quaternion.Inverse(attach.rotation) * palmW.rotation;
            var f = palmRot * Vector3.forward;  // wrist to knuckles
            var u = palmRot * Vector3.up;       // back of the hand
            var n = -u;                         // into the fist
            var tunnel = Vector3.Cross(f, u) * (left ? -1f : 1f); // through the fist, little finger to thumb (up when holding a controller)
            var up = tunnel.normalized;
            var fwd = Vector3.ProjectOnPlane(f, up).normalized;
            var rot = Quaternion.LookRotation(fwd, up);
            // the point of the magazine under the palm: on its side, a little below the middle
            var c = col.center; var s = col.size;
            var right = rot * Vector3.right;
            float half = Mathf.Abs(Vector3.Dot(n, right)) * s.x * 0.5f + Mathf.Abs(Vector3.Dot(n, fwd)) * s.z * 0.5f;
            float palmY = Mathf.Min(s.y * m_PalmHeight, s.y - m_TopClearance); // from the base; below zero = under a short magazine
            var palmOnBody = new Vector3(c.x, c.y - s.y * 0.5f + palmY, c.z);
            var skin = palmPos + n * hand.PalmSkinOffset;
            var pos = skin + n * half - rot * palmOnBody; // magazine root in attach space
            // the grip is the attach pose expressed in the magazine's frame: inverse of the magazine's pose in attach space
            var inv = Quaternion.Inverse(rot);
            attachTransform.localRotation = inv;
            attachTransform.localPosition = inv * -pos;
            return true;
        }
    }
}
