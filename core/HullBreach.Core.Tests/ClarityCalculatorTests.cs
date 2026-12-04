using HullBreach.Core;
using Xunit;

namespace HullBreach.Core.Tests
{
    public class ClarityCalculatorTests
    {
        private static readonly Vector3D Origin = new Vector3D(0, 0, 0);

        [Fact]
        public void WithinClearRange_ReturnsFullClarity()
        {
            var listener = new Vector3D(3, 0, 0);
            float clarity = ClarityCalculator.GetClarity(Origin, listener, clearRange: 5f, silentRange: 10f, activeInterferenceZoneCount: 0);
            Assert.Equal(1f, clarity);
        }

        [Fact]
        public void ExactlyAtClearRange_ReturnsFullClarity()
        {
            var listener = new Vector3D(5, 0, 0);
            float clarity = ClarityCalculator.GetClarity(Origin, listener, clearRange: 5f, silentRange: 10f, activeInterferenceZoneCount: 0);
            Assert.Equal(1f, clarity);
        }

        [Fact]
        public void BeyondSilentRange_ReturnsZero()
        {
            var listener = new Vector3D(50, 0, 0);
            float clarity = ClarityCalculator.GetClarity(Origin, listener, clearRange: 5f, silentRange: 10f, activeInterferenceZoneCount: 0);
            Assert.Equal(0f, clarity);
        }

        [Fact]
        public void ExactlyAtSilentRange_ReturnsZero()
        {
            var listener = new Vector3D(10, 0, 0);
            float clarity = ClarityCalculator.GetClarity(Origin, listener, clearRange: 5f, silentRange: 10f, activeInterferenceZoneCount: 0);
            Assert.Equal(0f, clarity);
        }

        [Fact]
        public void Midpoint_BetweenClearAndSilent_IsHalf()
        {
            // clearRange 0, silentRange 10, distance 5 -> t = 0.5 -> clarity 0.5
            var listener = new Vector3D(5, 0, 0);
            float clarity = ClarityCalculator.GetClarity(Origin, listener, clearRange: 0f, silentRange: 10f, activeInterferenceZoneCount: 0);
            Assert.Equal(0.5f, clarity, 3);
        }

        [Fact]
        public void SingleInterferenceZone_ReducesClarityByPenalty()
        {
            var listener = new Vector3D(0, 0, 0); // same spot, would be fully clear otherwise
            float clarity = ClarityCalculator.GetClarity(
                Origin, listener, clearRange: 5f, silentRange: 10f,
                activeInterferenceZoneCount: 1, interferencePenaltyPerZone: 0.3f);
            Assert.Equal(0.7f, clarity, 3);
        }

        [Fact]
        public void MultipleInterferenceZones_StackPenalties()
        {
            var listener = new Vector3D(0, 0, 0);
            float clarity = ClarityCalculator.GetClarity(
                Origin, listener, clearRange: 5f, silentRange: 10f,
                activeInterferenceZoneCount: 3, interferencePenaltyPerZone: 0.3f);
            // 1.0 - 0.9 = 0.1
            Assert.Equal(0.1f, clarity, 3);
        }

        [Fact]
        public void InterferencePenalty_ClampsAtZero_NeverNegative()
        {
            var listener = new Vector3D(0, 0, 0);
            float clarity = ClarityCalculator.GetClarity(
                Origin, listener, clearRange: 5f, silentRange: 10f,
                activeInterferenceZoneCount: 10, interferencePenaltyPerZone: 0.3f);
            Assert.Equal(0f, clarity);
        }

        [Fact]
        public void RelayBeaconBoost_RestoresClarityPastSilentRange()
        {
            var listener = new Vector3D(50, 0, 0); // would be 0 clarity otherwise
            float clarity = ClarityCalculator.GetClarity(
                Origin, listener, clearRange: 5f, silentRange: 10f,
                activeInterferenceZoneCount: 0, relayClarityBoost: 1f);
            Assert.Equal(1f, clarity);
        }

        [Fact]
        public void RelayBoost_ClampsAtOne_NeverExceedsFullClarity()
        {
            var listener = new Vector3D(3, 0, 0); // already full clarity
            float clarity = ClarityCalculator.GetClarity(
                Origin, listener, clearRange: 5f, silentRange: 10f,
                activeInterferenceZoneCount: 0, relayClarityBoost: 1f);
            Assert.Equal(1f, clarity);
        }

        [Fact]
        public void ExtendingClearRange_LikeASignalSkillNode_KeepsFartherListenersClear()
        {
            var listener = new Vector3D(7, 0, 0);

            // Base case: distance 7 is between clearRange 5 and silentRange 10 -> degraded.
            float baseClarity = ClarityCalculator.GetClarity(Origin, listener, clearRange: 5f, silentRange: 10f, activeInterferenceZoneCount: 0);
            Assert.True(baseClarity < 1f);

            // Signal node effect: clearRange extended to 8 -> distance 7 is now fully clear.
            float withSignalNode = ClarityCalculator.GetClarity(Origin, listener, clearRange: 8f, silentRange: 10f, activeInterferenceZoneCount: 0);
            Assert.Equal(1f, withSignalNode);
        }
    }
}
