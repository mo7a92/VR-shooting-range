using System;
using System.Collections.Generic;
using UnityEngine;
using VRRange.Audio;
using VRRange.Ballistics;
using VRRange.Core;
using VRRange.Scoring;

namespace VRRange.Targets
{
    /// <summary>
    /// A lane's target. 0.5.0: one of four faces is shown (<see cref="TargetType"/>: paper bullseye, cardboard silhouette,
    /// swinging steel plate, small precision bullseye); a hit is scored for the active face by <see cref="TargetScoring"/>,
    /// marked (paper / cardboard only: steel rings and swings instead) and forwarded to the <see cref="ScoreManager"/>.
    /// </summary>
    public class BullseyeTarget : MonoBehaviour, IHitReceiver
    {
        [Serializable]
        public struct FaceVariant { public TargetType type; public GameObject root; public Transform face; }

        [SerializeField] ScoringRules m_Rules;
        [SerializeField] Transform m_Face;            // local XY plane, +Z faces the shooter
        [SerializeField] GameObject m_MarkerPrefab;   // small quad placed at hit point
        [SerializeField, Range(0, 200)] int m_MaxMarkers = 60;
        [SerializeField] bool m_Scoring = true;
        [SerializeField] FaceVariant[] m_Variants;
        [SerializeField] TargetType m_Type = TargetType.Bullseye;
        [SerializeField] SteelPlateSwing m_SteelSwing;

        readonly List<GameObject> m_Markers = new List<GameObject>();
        int m_HitsSinceReset;

        public event Action<BullseyeTarget, HitResult> Hit;

        public ScoringRules Rules => m_Rules;
        public Transform Face => m_Face != null ? m_Face : transform;
        public int HitsSinceReset => m_HitsSinceReset;
        public bool ScoringEnabled { get => m_Scoring; set => m_Scoring = value; }
        public float DistanceFromShooter { get; set; }
        public TargetType Type => m_Type;
        public SteelPlateSwing SteelSwing => m_SteelSwing;
        public IReadOnlyList<FaceVariant> Variants => m_Variants;

        public void Initialize(ScoringRules rules, Transform face, GameObject markerPrefab) { m_Rules = rules; m_Face = face; m_MarkerPrefab = markerPrefab; }
        public void SetVariants(FaceVariant[] variants, SteelPlateSwing steel) { m_Variants = variants; m_SteelSwing = steel; }

        void Awake() { ApplyType(); }

        /// <summary>Shows the face of the given type (the others are switched off, colliders included) and clears the marks.</summary>
        public void SetType(TargetType type)
        {
            if (m_Type == type && m_Variants != null) { ApplyType(); return; }
            m_Type = type;
            ApplyType();
            ResetTarget();
        }

        void ApplyType()
        {
            if (m_Variants == null || m_Variants.Length == 0) return;
            bool found = false;
            foreach (var v in m_Variants) if (v.type == m_Type && v.root != null) found = true;
            if (!found) m_Type = TargetType.Bullseye;
            foreach (var v in m_Variants)
            {
                if (v.root == null) continue;
                bool on = v.type == m_Type;
                v.root.SetActive(on);
                if (on && v.face != null) m_Face = v.face;
            }
        }

        public void OnProjectileHit(in HitInfo hit)
        {
            var face = Face;
            Vector3 local = face.InverseTransformPoint(hit.point);
            var result = TargetScoring.Score(m_Type, new Vector2(local.x, local.y), m_Rules);
            result.distance = hit.travelDistance; result.worldPoint = hit.point;
            m_HitsSinceReset++;
            if (m_Type == TargetType.Steel) { if (result.points > 0 && m_SteelSwing != null) m_SteelSwing.Kick(); }
            else if (m_Type != TargetType.Silhouette || result.points > 0) PlaceMarker(hit.point, hit.normal); // no holes in the air around a silhouette
            if (result.points > 0) AudioManager.PlayTargetDing(hit.point);
            if (m_Scoring) ScoreManager.NotifyHit(result);
            Hit?.Invoke(this, result);
        }

        void PlaceMarker(Vector3 point, Vector3 normal)
        {
            if (m_MarkerPrefab == null) return;
            GameObject marker;
            if (m_Markers.Count >= m_MaxMarkers)
            {
                marker = m_Markers[0]; m_Markers.RemoveAt(0); m_Markers.Add(marker);
            }
            else
            {
                marker = Instantiate(m_MarkerPrefab, Face);
                m_Markers.Add(marker);
            }
            if (marker.transform.parent != Face) marker.transform.SetParent(Face, true); // the face changes with the target type
            marker.transform.SetPositionAndRotation(point + normal * 0.003f, Quaternion.LookRotation(-normal));
            marker.SetActive(true);
        }

        public void ResetTarget()
        {
            m_HitsSinceReset = 0;
            foreach (var m in m_Markers) if (m != null) m.SetActive(false);
            if (m_SteelSwing != null) m_SteelSwing.ResetSwing();
            ImpactEffects.Instance?.ClearDecalsUnder(transform);
        }
    }
}
