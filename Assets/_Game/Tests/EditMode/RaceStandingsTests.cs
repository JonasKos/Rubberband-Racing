using NUnit.Framework;
using RubberbandRacing.Race;

namespace RubberbandRacing.Tests
{
    public class RaceStandingsTests
    {
        static RaceStandings.Entry E(ulong id, float progress, double finish = -1) =>
            new RaceStandings.Entry { id = id, progress = progress, finished = finish >= 0, finishTime = finish };

        [Test]
        public void FinishersFirstByTime_ThenByProgress()
        {
            var entries = new[] { E(1, 900f), E(2, 4000f, 70.5), E(3, 1500f), E(4, 4000f, 68.2), E(5, -20f) };
            var order = RaceStandings.Rank(entries);
            Assert.AreEqual(new[] { 3, 1, 2, 0, 4 }, order);
        }

        [Test]
        public void TiesBrokenById()
        {
            var entries = new[] { E(7, 100f), E(3, 100f) };
            Assert.AreEqual(new[] { 1, 0 }, RaceStandings.Rank(entries));
        }
    }
}
