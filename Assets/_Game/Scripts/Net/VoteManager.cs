using System;
using System.Collections.Generic;
using Unity.Netcode;

namespace RubberbandRacing.Net
{
    public struct VoteEntry : IEquatable<VoteEntry>, INetworkSerializeByMemcpy
    {
        public ulong voter;
        public ulong target;

        public bool Equals(VoteEntry o) => voter == o.voter && target == o.target;
        public override bool Equals(object obj) => obj is VoteEntry o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(voter, target);
    }

    /// <summary>
    /// Band vote (plan 1): each player clicks one candidate band or Reroll; votes can be changed until the phase
    /// ends. The host validates (candidate exists, self-vote only if the lobby allows it) and tallies: most votes
    /// wins, ties are broken at random, and no votes at all picks a random candidate.
    /// </summary>
    public class VoteManager : NetworkBehaviour
    {
        /// <summary>Vote target meaning "throw again".</summary>
        public const ulong Reroll = ulong.MaxValue;

        public NetworkList<VoteEntry> Votes;

        void Awake()
        {
            Votes = new NetworkList<VoteEntry>();
        }

        public int CountFor(ulong target)
        {
            int n = 0;
            foreach (var v in Votes) if (v.target == target) n++;
            return n;
        }

        /// <summary>This client's current vote, or null.</summary>
        public ulong? MyVote
        {
            get
            {
                if (!IsSpawned) return null;
                ulong me = NetworkManager.LocalClientId;
                foreach (var v in Votes) if (v.voter == me) return v.target;
                return null;
            }
        }

        /// <summary>Can this client vote for this band (own band only if the lobby allows it)?</summary>
        public bool CanVoteFor(ulong bandId)
        {
            var gm = GamePhaseManager.Instance;
            if (bandId == Reroll) return true;
            var band = GamePhaseManager.FindBand(bandId);
            if (band == null) return false;
            return gm.AllowSelfVote.Value || !band.IsLocalPlayerBand;
        }

        public void CastVote(ulong target) => CastVoteRpc(target);

        [Rpc(SendTo.Server)]
        void CastVoteRpc(ulong target, RpcParams rpcParams = default)
        {
            var gm = GamePhaseManager.Instance;
            if (gm == null || gm.Phase.Value != GamePhase.Vote) return;
            ulong voter = rpcParams.Receive.SenderClientId;
            if (target != Reroll)
            {
                if (!gm.Candidates.Contains(target)) return;
                var band = GamePhaseManager.FindBand(target);
                if (band == null) return;
                bool own = band.OwnerClientId == voter && !band.IsBot.Value;
                if (own && !gm.AllowSelfVote.Value) return;
            }
            for (int i = 0; i < Votes.Count; i++)
            {
                if (Votes[i].voter != voter) continue;
                Votes[i] = new VoteEntry { voter = voter, target = target };
                return;
            }
            Votes.Add(new VoteEntry { voter = voter, target = target });
        }

        public void ServerClear()
        {
            if (IsServer) Votes.Clear();
        }

        public bool ServerAllHumansVoted()
        {
            var ids = NetworkManager.ConnectedClientsIds;
            if (ids.Count == 0) return false;
            foreach (var id in ids)
            {
                bool voted = false;
                foreach (var v in Votes) voted |= v.voter == id;
                if (!voted) return false;
            }
            return true;
        }

        /// <summary>Winning target (a candidate band id or <see cref="Reroll"/>).</summary>
        public ulong ServerTally(NetworkList<ulong> candidates, Random rng, out bool tie, out int totalVotes)
        {
            var targets = new List<ulong>();
            foreach (var v in Votes) targets.Add(v.target);
            var cands = new List<ulong>();
            foreach (var c in candidates) cands.Add(c);
            return Tally(targets, cands, rng, out tie, out totalVotes);
        }

        /// <summary>
        /// Pure tally: most votes wins (votes for non-candidates are ignored), ties are broken at random, and with no
        /// votes a random candidate wins (Reroll if there are none).
        /// </summary>
        public static ulong Tally(IEnumerable<ulong> voteTargets, IList<ulong> candidates, Random rng, out bool tie, out int totalVotes)
        {
            var counts = new Dictionary<ulong, int>();
            totalVotes = 0;
            foreach (var target in voteTargets)
            {
                if (target != Reroll && !candidates.Contains(target)) continue;
                counts.TryGetValue(target, out int c);
                counts[target] = c + 1;
                totalVotes++;
            }
            tie = false;
            if (totalVotes == 0)
            {
                if (candidates.Count == 0) return Reroll;
                return candidates[rng.Next(candidates.Count)];
            }
            int best = 0;
            foreach (var kv in counts) best = Math.Max(best, kv.Value);
            var top = new List<ulong>();
            foreach (var kv in counts) if (kv.Value == best) top.Add(kv.Key);
            top.Sort(); // deterministic order before the random pick
            tie = top.Count > 1;
            return top[rng.Next(top.Count)];
        }
    }
}
