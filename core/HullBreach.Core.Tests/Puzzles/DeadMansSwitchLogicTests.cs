using HullBreach.Core.Puzzles;
using Xunit;

namespace HullBreach.Core.Tests.Puzzles
{
    public class DeadMansSwitchLogicTests
    {
        [Fact]
        public void AllPlatesReleaseWithinWindow_Solves()
        {
            var logic = new DeadMansSwitchLogic(plateCount: 3, syncWindowSeconds: 0.5f);

            Assert.Equal(PuzzleOutcome.InProgress, logic.RegisterRelease(10.0f));
            Assert.Equal(PuzzleOutcome.InProgress, logic.RegisterRelease(10.2f));
            Assert.Equal(PuzzleOutcome.Solved, logic.RegisterRelease(10.4f)); // spread 0.4s <= 0.5s window
        }

        [Fact]
        public void ReleasesTooSpreadOut_Fails()
        {
            var logic = new DeadMansSwitchLogic(plateCount: 3, syncWindowSeconds: 0.5f);

            logic.RegisterRelease(10.0f);
            logic.RegisterRelease(10.2f);
            Assert.Equal(PuzzleOutcome.Failed, logic.RegisterRelease(11.0f)); // spread 1.0s > 0.5s window
        }

        [Fact]
        public void DoesNotEvaluate_UntilAllPlatesHaveReported()
        {
            var logic = new DeadMansSwitchLogic(plateCount: 4, syncWindowSeconds: 0.5f);

            // Three plates release far apart -- should NOT fail yet, since
            // the 4th hasn't reported. Evaluation only happens once every
            // plate has registered a release.
            Assert.Equal(PuzzleOutcome.InProgress, logic.RegisterRelease(0f));
            Assert.Equal(PuzzleOutcome.InProgress, logic.RegisterRelease(5f));
            Assert.Equal(PuzzleOutcome.InProgress, logic.RegisterRelease(10f));
        }

        [Fact]
        public void OrderOfReleases_DoesNotMatter_OnlySpreadDoes()
        {
            var logic = new DeadMansSwitchLogic(plateCount: 2, syncWindowSeconds: 0.5f);
            logic.RegisterRelease(10.3f); // later timestamp registered first
            Assert.Equal(PuzzleOutcome.Solved, logic.RegisterRelease(10.0f));
        }
    }
}
