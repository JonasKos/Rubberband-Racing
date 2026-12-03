using System;
using NUnit.Framework;
using RubberbandRacing.Net;

namespace RubberbandRacing.Tests
{
    public class VoteTallyTests
    {
        static readonly ulong[] Candidates = { 10, 20, 30 };

        [Test]
        public void MostVotesWins()
        {
            ulong pick = VoteManager.Tally(new ulong[] { 20, 10, 20 }, Candidates, new Random(1), out bool tie, out int total);
            Assert.AreEqual(20ul, pick);
            Assert.IsFalse(tie);
            Assert.AreEqual(3, total);
        }

        [Test]
        public void RerollCanWin()
        {
            ulong pick = VoteManager.Tally(new[] { VoteManager.Reroll, VoteManager.Reroll, 30ul }, Candidates, new Random(1), out _, out _);
            Assert.AreEqual(VoteManager.Reroll, pick);
        }

        [Test]
        public void TieIsBrokenAmongTiedOnly()
        {
            for (int seed = 0; seed < 50; seed++)
            {
                ulong pick = VoteManager.Tally(new ulong[] { 10, 30 }, Candidates, new Random(seed), out bool tie, out _);
                Assert.IsTrue(tie);
                Assert.That(pick == 10 || pick == 30, $"seed {seed} picked {pick}");
            }
        }

        [Test]
        public void NoVotesPicksARandomCandidate()
        {
            ulong pick = VoteManager.Tally(new ulong[0], Candidates, new Random(3), out _, out int total);
            Assert.AreEqual(0, total);
            CollectionAssert.Contains(Candidates, pick);
        }

        [Test]
        public void VotesForGoneBandsAreIgnored()
        {
            ulong pick = VoteManager.Tally(new ulong[] { 99, 99, 10 }, Candidates, new Random(1), out _, out int total);
            Assert.AreEqual(10ul, pick);
            Assert.AreEqual(1, total);
        }

        [Test]
        public void NoCandidatesMeansReroll()
        {
            Assert.AreEqual(VoteManager.Reroll, VoteManager.Tally(new ulong[0], new ulong[0], new Random(1), out _, out _));
        }
    }
}
