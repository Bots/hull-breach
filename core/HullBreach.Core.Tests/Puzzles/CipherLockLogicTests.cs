using HullBreach.Core.Puzzles;
using Xunit;

namespace HullBreach.Core.Tests.Puzzles
{
    public class CipherLockLogicTests
    {
        [Fact]
        public void MatchingAttempt_Solves()
        {
            var logic = new CipherLockLogic(new[] { 4, 1, 7 }, lockoutSeconds: 10f);
            Assert.Equal(PuzzleOutcome.Solved, logic.Submit(new[] { 4, 1, 7 }));
        }

        [Fact]
        public void WrongOrder_Fails_EvenWithSameGlyphs()
        {
            var logic = new CipherLockLogic(new[] { 4, 1, 7 }, lockoutSeconds: 10f);
            Assert.Equal(PuzzleOutcome.Failed, logic.Submit(new[] { 1, 4, 7 }));
        }

        [Fact]
        public void LockoutTimerExpires_FailsWithNoSubmission()
        {
            var logic = new CipherLockLogic(new[] { 4, 1, 7 }, lockoutSeconds: 5f);
            Assert.Equal(PuzzleOutcome.InProgress, logic.Tick(4.9f));
            Assert.Equal(PuzzleOutcome.Failed, logic.Tick(0.2f));
        }

        [Fact]
        public void OnceSolved_LateTickDoesNotOverrideToFailed()
        {
            var logic = new CipherLockLogic(new[] { 1 }, lockoutSeconds: 5f);
            logic.Submit(new[] { 1 });
            Assert.Equal(PuzzleOutcome.Solved, logic.Tick(100f));
        }
    }
}
