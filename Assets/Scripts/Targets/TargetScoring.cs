using UnityEngine;
using VRRange.Core;
using VRRange.Scoring;

namespace VRRange.Targets
{
    /// <summary>
    /// Pure scoring of a hit on each target type (0.5.0), from the hit point in the face's local plane (metres, +Y up,
    /// origin at the face centre). Kept static so EditMode tests can check every zone.
    /// </summary>
    public static class TargetScoring
    {
        /// <summary>Paper bullseye face edge length (the rings in ScoringRules are authored for it).</summary>
        public const float BullseyeSize = 0.6f;
        /// <summary>Precision face edge length: the same rings at a third of the size, worth half as much again.</summary>
        public const float PrecisionSize = 0.2f;
        public const float PrecisionBonus = 1.5f;
        /// <summary>Steel plate radius: any hit on the plate scores.</summary>
        public const float SteelRadius = 0.15f;
        public const int SteelPoints = 10;

        // IPSC-style silhouette (face local, metres): torso box, head circle, scoring zones
        public static readonly Rect SilTorso = Rect.MinMaxRect(-0.23f, -0.38f, 0.23f, 0.17f);
        public static readonly Rect SilNeck = Rect.MinMaxRect(-0.045f, 0.16f, 0.045f, 0.2f);
        public static readonly Vector2 SilHeadCentre = new Vector2(0f, 0.27f);
        public const float SilHeadRadius = 0.09f, SilHeadARadius = 0.045f;
        public static readonly Rect SilA = Rect.MinMaxRect(-0.075f, -0.16f, 0.075f, 0.12f);
        public static readonly Rect SilC = Rect.MinMaxRect(-0.15f, -0.28f, 0.15f, 0.15f);
        public const int SilAPoints = 10, SilCPoints = 7, SilDPoints = 4, SilHeadPoints = 6;
        /// <summary>Corner radius of the torso (shoulders and hips are rounded).</summary>
        public const float SilCorner = 0.07f;

        public static HitResult Score(TargetType type, Vector2 local, ScoringRules rules)
        {
            switch (type)
            {
                case TargetType.Precision:
                {
                    float r = local.magnitude * (BullseyeSize / PrecisionSize);
                    int ring = rules != null ? rules.RingIndexFor(r) : ScoringRules.MissIndex;
                    int pts = rules != null ? Mathf.RoundToInt(rules.PointsFor(ring) * PrecisionBonus) : 0;
                    return new HitResult { ringIndex = ring, ringName = ring >= 0 && rules != null ? $"Precision {rules.NameFor(ring)}" : "Miss", points = pts };
                }
                case TargetType.Steel:
                    return local.magnitude <= SteelRadius
                        ? new HitResult { ringIndex = 1, ringName = "Steel", points = SteelPoints }
                        : new HitResult { ringIndex = ScoringRules.MissIndex, ringName = "Miss", points = 0 };
                case TargetType.Silhouette:
                {
                    if ((local - SilHeadCentre).magnitude <= SilHeadRadius)
                    {
                        bool a = (local - SilHeadCentre).magnitude <= SilHeadARadius;
                        return new HitResult { ringIndex = a ? 0 : 3, ringName = a ? "Head A" : "Head", points = a ? SilAPoints : SilHeadPoints };
                    }
                    if (SilA.Contains(local)) return new HitResult { ringIndex = 0, ringName = "A zone", points = SilAPoints };
                    if (SilC.Contains(local)) return new HitResult { ringIndex = 2, ringName = "C zone", points = SilCPoints };
                    if (InTorso(local) || SilNeck.Contains(local)) return new HitResult { ringIndex = 5, ringName = "D zone", points = SilDPoints };
                    return new HitResult { ringIndex = ScoringRules.MissIndex, ringName = "Miss", points = 0 };
                }
                default:
                {
                    float r = local.magnitude;
                    int ring = rules != null ? rules.RingIndexFor(r) : ScoringRules.MissIndex;
                    return new HitResult { ringIndex = ring, ringName = rules != null ? rules.NameFor(ring) : "Hit", points = rules != null ? rules.PointsFor(ring) : 0 };
                }
            }
        }

        /// <summary>Inside the torso box with rounded top and bottom corners.</summary>
        public static bool InTorso(Vector2 p)
        {
            if (!SilTorso.Contains(p)) return false;
            float cx = Mathf.Clamp(p.x, SilTorso.xMin + SilCorner, SilTorso.xMax - SilCorner);
            float cy = Mathf.Clamp(p.y, SilTorso.yMin + SilCorner, SilTorso.yMax - SilCorner);
            return (new Vector2(cx, cy) - p).sqrMagnitude <= SilCorner * SilCorner;
        }

        /// <summary>Best possible points for one shot on the type (challenge maxima, UI).</summary>
        public static int MaxPoints(TargetType type, ScoringRules rules) => type switch
        {
            TargetType.Steel => SteelPoints,
            TargetType.Silhouette => SilAPoints,
            TargetType.Precision => rules != null ? Mathf.RoundToInt(rules.MaxPoints * PrecisionBonus) : 15,
            _ => rules != null ? rules.MaxPoints : 10,
        };

        public static string DisplayName(TargetType t) => t switch
        {
            TargetType.Silhouette => "Silhouette",
            TargetType.Steel => "Steel plate",
            TargetType.Precision => "Precision",
            _ => "Bullseye",
        };
    }
}
