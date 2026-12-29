using System;
using System.Linq;
using System.Collections.Generic;

namespace RiichiDesk.SL
{
    public sealed class Masks
    {
        public readonly bool[] D = new bool[37], R = new bool[37], A = new bool[7];
        public string Head = "skip", Reason = "";
        // Action, base target, sorted physical IDs consumed from hand.
        public readonly List<int[]> Candidates = new List<int[]>();
    }

    public static class LegalMask
    {
        public const int Pass = 0, ChiLow = 1, ChiMiddle = 2, ChiHigh = 3,
                         Pon = 4, Kan = 5, Riichi = 6;

        public static float[] MaskedLogits(float[] scores, bool[] allowed)
        {
            if (scores.Length != allowed.Length || (scores.Length != 7 && scores.Length != 37)
                || !allowed.Any(x => x)) throw new ArgumentException("Empty or mismatched legal set");
            var result = new float[scores.Length];
            for (int i = 0; i < scores.Length; i++)
            {
                if (allowed[i] && (float.IsNaN(scores[i]) || float.IsInfinity(scores[i])))
                    throw new ArgumentException("Non-finite score");
                result[i] = allowed[i] ? scores[i] : float.NegativeInfinity;
            }
            return result;
        }

        static Masks Skip(string reason) { return new Masks { Reason = reason }; }

        public static int[] TopK(float[] scores, bool[] allowed, int k = 3)
        {
            if (k <= 0) throw new ArgumentOutOfRangeException("k");
            var masked = MaskedLogits(scores, allowed);
            return Enumerable.Range(0, allowed.Length).Where(i => allowed[i])
                .OrderByDescending(i => masked[i]).ThenBy(i => i).Take(k).ToArray();
        }

        static int CompareCandidates(int[] a, int[] b)
        {
            for (int i = 0; i < Math.Min(a.Length, b.Length); i++)
                if (a[i] != b[i]) return a[i].CompareTo(b[i]);
            return a.Length.CompareTo(b.Length);
        }

        static Masks Response(Frame f, bool canKan, HashSet<Command> ui)
        {
            var offer = FeatureEncoder.Offer(f);
            if (offer == null) return Skip("offer");
            if (f.EstimatedWall == 0 || f.Open == 4) return Skip("no_call");
            if (ui != null && (!ui.Contains(Command.Pass) || ui.Contains(Command.Riichi))) return Skip("ui");
            int t = Tiles.Base(offer.Id);
            var hand = f.Ids;
            var counts = Tiles.Counts(hand);
            var result = new Masks { Head = "A" };
            // Enumerate by required base ranks, then expand the real red/non-red choices.
            for (int action = ChiLow; action <= Pon; action++)
            {
                int a = t, b = t;
                if (action == Pon)
                {
                    if (counts[t] < 2 || (ui != null && !ui.Contains(Command.Pon))) continue;
                }
                else
                {
                    if (offer.Seat != 1 || t >= 27 || (ui != null && !ui.Contains(Command.Chi))) continue;
                    int lo = t - (action-ChiLow);
                    if (lo < 0 || lo/9 != (lo+2)/9) continue;
                    int[] pair = Enumerable.Range(lo,3).Where(x => x != t).ToArray();
                    a = pair[0];
                    b = pair[1];
                }
                foreach (int x in hand.Where(v => Tiles.Base(v) == a).Distinct())
                foreach (int y in hand.Where(v => Tiles.Base(v) == b).Distinct())
                {
                    if (a == b && x > y) continue;
                    var rest = hand.ToList();
                    if (!rest.Remove(x) || !rest.Remove(y)) continue;
                    var meld = new TileGroup { Called = t, Ids = new[] { x, y, t } };
                    if (!rest.Any(id => !meld.Forbids(id))) continue;
                    result.A[action] = true;
                    result.Candidates.Add(new[] { action, t, Math.Min(x,y), Math.Max(x,y) });
                }
            }
            if (canKan && counts[t] == 3 && (ui == null || ui.Contains(Command.Kan)))
            {
                result.A[Kan] = true;
                result.Candidates.Add(new[] { Kan, t }.Concat(hand.Where(id => Tiles.Base(id) == t)
                    .OrderBy(id => id)).ToArray());
            }
            if (result.Candidates.Count == 0) return Skip("no_call");
            result.Candidates.Sort(CompareCandidates);
            result.A[Pass] = true;
            return result;
        }

        static bool Tenpai(Strategy strategy, int[] hand, int[] fixedTiles, int open)
        {
            if (strategy.Shanten(hand, open) != 0) return false;
            if (open == 0) return true;
            // A concealed kan can already contain all copies of the only wait.
            // Do not reject dead waits merely because the other tiles are on the table.
            for (int t = 0; t < 34; t++)
            {
                if (hand[t] + fixedTiles[t] >= 4) continue;
                hand[t]++;
                bool wins = strategy.Shanten(hand, open) == -1;
                hand[t]--;
                if (wins) return true;
            }
            return false;
        }

        public static Masks Build(Frame f, Decision decision, Strategy strategy)
        {
            FeatureEncoder.Validate(f);
            var window = decision.Window;
            var ui = decision.CheckButtons ? new HashSet<Command>(f.Buttons.Select(b => b.Kind)) : null;
            if (decision.Blocked || f.Replay || f.PossiblePrompt || window == Window.Skip || f.Riichi[0] ||
                (ui != null && ui.Any(c => c != Command.Chi && c != Command.Pon && c != Command.Kan &&
                 c != Command.Riichi && c != Command.Pass))) return Skip("pilot");
            var groups = f.Groups.Concat(f.OpponentGroups).ToList();
            int wall = f.EstimatedWall, kans = groups.Count(m => m.Ids.Length == 4);
            if (!f.Valid || f.Waiting != (window == Window.Response) ||
                groups.GroupBy(m => m.Seat).Any(g => g.Count() > 4) ||
                f.Known.Max() > 4 || wall < 0 || wall > 69 || kans > 4) return Skip("invalid");
            bool canKan = wall > 0 && kans < 4;
            if (window == Window.Response) return Response(f, canKan, ui);

            var result = new Masks { Head = "D" };
            TileGroup last = null;
            if (window == Window.AfterCall)
            {
                if (decision.LastCall < 0 || decision.LastCall >= f.Groups.Count) return Skip("last_call");
                last = f.Groups[decision.LastCall];
                if (last.Ids.Length != 3) return Skip("last_call");
            }
            foreach (var tile in f.Row)
                if (!tile.Disabled && (last == null || !last.Forbids(tile.Id))) result.D[tile.Id] = true;
            if (!result.D.Any(x => x)) return Skip("no_discard");
            if (last != null) return result;

            int[] counts = Tiles.Counts(f.Ids);
            if (f.Closed && strategy.Shanten(counts, f.Open) == -1) return Skip("pilot");
            // After passing, check the refreshed UI and hand, but never reopen A.
            if (window == Window.DrawDiscard)
                return ui != null && ui.Count != 0 ? Skip("ui") : result;

            bool validScores = FeatureEncoder.ScoresValid(f.Table);
            // A checked Draw UI can rule out riichi when scores are unread.
            // During the declaration discard the button has already disappeared.
            bool scoreOk = validScores ? f.Table.Scores[0] >= 1000
                : decision.IsRiichiDiscard || ui == null || ui.Contains(Command.Riichi);
            if (f.Closed && wall >= 4 && scoreOk)
            {
                var fixedTiles = Tiles.Counts(f.Meld);
                for (int id = 0; id < 37; id++)
                {
                    if (!result.D[id]) continue;
                    int t = Tiles.Base(id);
                    counts[t]--;
                    result.R[id] = Tenpai(strategy, counts, fixedTiles, f.Open);
                    counts[t]++;
                }
            }
            bool hasRiichi = result.R.Any(x => x);
            if (decision.IsRiichiDiscard)
            {
                if (!hasRiichi) return Skip("no_riichi");
                result.Head = "R";
                return result;
            }
            if (hasRiichi)
            {
                if (ui != null && !ui.Contains(Command.Riichi)) return Skip("ui");
                if (!validScores && ui == null) return Skip("unknown_score");
                result.A[Riichi] = true;
            }
            if (canKan)
            {
                for (int t = 0; t < 34; t++)
                {
                    if (counts[t] == 4 || (counts[t] == 1 && f.Groups.Any(m =>
                        m.Ids.Length == 3 && m.Ids.All(id => Tiles.Base(id) == t))))
                    {
                        var used = f.Ids.Where(id => Tiles.Base(id) == t).OrderBy(id => id);
                        result.Candidates.Add(new[] { Kan, t }.Concat(used).ToArray());
                    }
                }
                if (result.Candidates.Count > 1) return Skip("multiple_kan");
                result.A[Kan] = result.Candidates.Count == 1;
            }
            bool hasChoice = result.A.Any(x => x);
            if (ui != null && (result.A[Kan] != ui.Contains(Command.Kan) ||
                result.A[Riichi] != ui.Contains(Command.Riichi) || hasChoice != ui.Contains(Command.Pass) ||
                ui.Contains(Command.Pon) || ui.Contains(Command.Chi))) return Skip("ui");
            if (hasChoice) { result.A[Pass] = true; result.Head = "A"; }
            return result;
        }
    }
}
