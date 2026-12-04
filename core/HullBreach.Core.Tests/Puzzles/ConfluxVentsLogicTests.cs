using HullBreach.Core.Puzzles;
using Xunit;

namespace HullBreach.Core.Tests.Puzzles
{
    public class ConfluxVentsLogicTests
    {
        [Fact]
        public void CorrectSequenceInOrder_Solves()
        {
            var logic = new ConfluxVentsLogic(new[] { 1, 2, 3 }, timeLimitSeconds: 10f);

            Assert.Equal(PuzzleOutcome.InProgress, logic.PullVent(1));
            Assert.Equal(PuzzleOutcome.InProgress, logic.PullVent(2));
            Assert.Equal(PuzzleOutcome.Solved, logic.PullVent(3));
        }

        [Fact]
        public void WrongVent_FailsImmediately()
        {
            var logic = new ConfluxVentsLogic(new[] { 1, 2, 3 }, timeLimitSeconds: 10f);

            Assert.Equal(PuzzleOutcome.InProgress, logic.PullVent(1));
            Assert.Equal(PuzzleOutcome.Failed, logic.PullVent(3)); // skipped 2
        }

        [Fact]
        public void TimeRunningOut_FailsEvenWithNoWrongInput()
        {
            var logic = new ConfluxVentsLogic(new[] { 1, 2, 3 }, timeLimitSeconds: 5f);

            logic.PullVent(1);
            Assert.Equal(PuzzleOutcome.InProgress, logic.Tick(4f));
            Assert.Equal(PuzzleOutcome.Failed, logic.Tick(2f)); // total 6s > 5s limit
        }

        [Fact]
        public void OnceFailed_FurtherInputIsIgnored_StaysFailed()
        {
            var logic = new ConfluxVentsLogic(new[] { 1, 2 }, timeLimitSeconds: 10f);
            logic.PullVent(9); // wrong -> fail
            Assert.Equal(PuzzleOutcome.Failed, logic.PullVent(1)); // would have been correct first vent
        }

        [Fact]
        public void OnceSolved_FurtherTicksDoNotFlipToFailed()
        {
            var logic = new ConfluxVentsLogic(new[] { 1 }, timeLimitSeconds: 5f);
            logic.PullVent(1);
            Assert.Equal(PuzzleOutcome.Solved, logic.Tick(100f));
        }
    }
}
