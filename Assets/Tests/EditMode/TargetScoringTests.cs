using NUnit.Framework;
using UnityEngine;
using VRRange.Core;
using VRRange.Targets;

namespace VRRange.Tests
{
    /// <summary>0.5.0 target types: zone scoring of the silhouette, steel and precision faces (pure maths).</summary>
    public class TargetScoringTests
    {
        static ScoringRules Rules() => ScriptableObject.CreateInstance<ScoringRules>();

        [Test]
        public void BullseyeKeepsTheOriginalRings()
        {
            var r = Rules();
            Assert.AreEqual(r.PointsFor(r.RingIndexFor(0f)), TargetScoring.Score(TargetType.Bullseye, Vector2.zero, r).points);
            Assert.AreEqual(0, TargetScoring.Score(TargetType.Bullseye, new Vector2(0.4f, 0f), r).points, "off the face");
        }

        [Test]
        public void PrecisionIsTheSameRingsAtAThirdOfTheSizeWorthHalfAsMuchAgain()
        {
            var r = Rules();
            Assert.AreEqual(Mathf.RoundToInt(r.MaxPoints * 1.5f), TargetScoring.Score(TargetType.Precision, Vector2.zero, r).points);
            var big = TargetScoring.Score(TargetType.Bullseye, new Vector2(0.09f, 0f), r);
            var small = TargetScoring.Score(TargetType.Precision, new Vector2(0.03f, 0f), r);
            Assert.AreEqual(big.ringIndex, small.ringIndex, "3 cm on the precision face = 9 cm on the bullseye");
            Assert.AreEqual(0, TargetScoring.Score(TargetType.Precision, new Vector2(0.11f, 0f), r).points, "outside the 20 cm face");
            Assert.AreEqual(15, TargetScoring.MaxPoints(TargetType.Precision, r));
        }

        [Test]
        public void SteelScoresAnyHitOnThePlate()
        {
            Assert.AreEqual(10, TargetScoring.Score(TargetType.Steel, new Vector2(0.14f, 0f), null).points);
            Assert.AreEqual(10, TargetScoring.Score(TargetType.Steel, new Vector2(0f, -0.149f), null).points);
            Assert.AreEqual(0, TargetScoring.Score(TargetType.Steel, new Vector2(0.11f, 0.11f), null).points, "the square corner beyond the round plate");
        }

        [Test]
        public void SilhouetteZones()
        {
            Assert.AreEqual(10, TargetScoring.Score(TargetType.Silhouette, new Vector2(0f, 0f), null).points, "A");
            Assert.AreEqual(10, TargetScoring.Score(TargetType.Silhouette, new Vector2(0.07f, 0.11f), null).points, "A corner");
            Assert.AreEqual(7, TargetScoring.Score(TargetType.Silhouette, new Vector2(0.1f, 0f), null).points, "C beside A");
            Assert.AreEqual(7, TargetScoring.Score(TargetType.Silhouette, new Vector2(0f, -0.25f), null).points, "C below A");
            Assert.AreEqual(4, TargetScoring.Score(TargetType.Silhouette, new Vector2(0.2f, -0.1f), null).points, "D flank");
            Assert.AreEqual(4, TargetScoring.Score(TargetType.Silhouette, new Vector2(0.035f, 0.172f), null).points, "neck counts as D");
            Assert.AreEqual(10, TargetScoring.Score(TargetType.Silhouette, new Vector2(0.02f, 0.28f), null).points, "head A");
            Assert.AreEqual(6, TargetScoring.Score(TargetType.Silhouette, new Vector2(0.07f, 0.27f), null).points, "head outside A");
            Assert.AreEqual(0, TargetScoring.Score(TargetType.Silhouette, new Vector2(0.225f, 0.165f), null).points, "rounded shoulder corner");
            Assert.AreEqual(0, TargetScoring.Score(TargetType.Silhouette, new Vector2(0.15f, 0.3f), null).points, "beside the head");
            Assert.AreEqual(0, TargetScoring.Score(TargetType.Silhouette, new Vector2(0f, -0.4f), null).points, "below the torso");
            Assert.IsTrue(TargetScoring.InTorso(new Vector2(0.2f, 0f)));
        }
    }
}
