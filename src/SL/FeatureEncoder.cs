using System;
using System.Linq;

namespace RiichiDesk.SL
{
    public enum Window { Draw, Response, AfterCall, RiichiDiscard, Skip, DrawDiscard }

    public sealed class Decision
    {
        public readonly Window Window;
        public readonly int LastCall; // index in Frame.Groups, never a model feature
        public readonly bool CheckButtons;
        public readonly bool Blocked;
        public bool IsRiichiDiscard { get { return Window == Window.RiichiDiscard; } }

        public Decision(Window window, int lastCall = -1, bool checkButtons = false, bool blocked = false)
        {
            if (!Enum.IsDefined(typeof(Window), window)) throw new ArgumentException("window");
            Window = window;
            LastCall = lastCall;
            CheckButtons = checkButtons;
            Blocked = blocked;
        }
    }

    public sealed class Features
    {
        public const int Channels = 38, TilesPerChannel = 34, Globals = 25;
        // Contiguous channel-major storage for [1,38,34] and [1,25].
        public readonly float[] X = new float[Channels * TilesPerChannel];
        public readonly float[] G = new float[Globals];
    }

    public static class FeatureEncoder
    {
        internal static RiverTile Offer(Frame frame)
        {
            var marked = frame.Rivers.Where(r => r.Seat != 0 && r.Highlighted).Take(2).ToArray();
            return marked.Length == 1 ? marked[0] : null;
        }

        internal static bool ScoresValid(TableState table)
        {
            return table != null && table.Scores != null && table.Scores.Length == 4 &&
                table.Deposits >= 0 && table.Deposits <= 9 &&
                table.Scores.All(n => n >= 0 && n <= 999999 && n % 100 == 0) &&
                table.Scores.Sum() + 1000 * table.Deposits == 100000;
        }

        static bool ValidGroup(TileGroup group)
        {
            var ids = group.Ids.Select(Tiles.Base).OrderBy(t => t).ToArray();
            if (group.Called >= 0 && (group.Called > 36 || !ids.Contains(Tiles.Base(group.Called))))
                return false;
            if (ids.Length == 4) return ids[0] == ids[3];
            return ids.Length == 3 && group.Called >= 0 && (ids[0] == ids[2] ||
                (ids[2] < 27 && ids[0] / 9 == ids[2] / 9 &&
                 ids[0] + 1 == ids[1] && ids[1] + 1 == ids[2]));
        }

        internal static void Validate(Frame f)
        {
            if (f.Indicators.Length > 5 || f.Riichi.Length != 4 ||
                (f.PassedAfterRiichi != null && f.PassedAfterRiichi.Length != 4) ||
                f.Rivers.Any(r => r.Seat < 0 || r.Seat > 3) ||
                f.Groups.Any(m => m.Seat != 0) || f.OpponentGroups.Any(m => m.Seat < 1 || m.Seat > 3))
                throw new ArgumentException("Invalid frame dimensions or seat");
            var meld = f.Groups.SelectMany(m => m.Ids);
            if (!meld.OrderBy(t => t).SequenceEqual(f.Meld.OrderBy(t => t)))
                throw new ArgumentException("Frame.Meld and Groups disagree");
            if (f.Ids.Concat(f.Meld).Concat(f.ExposedIds).Concat(f.RiverIds).Concat(f.Indicators)
                    .Any(t => t < 0 || t > 36) ||
                f.Groups.Concat(f.OpponentGroups).Any(m => !ValidGroup(m)))
                throw new ArgumentException("Invalid tile or group");
        }

        public static Features Encode(Frame f, Decision decision)
        {
            Validate(f);
            var result = new Features();
            var x = result.X;
            var g = result.G;
            int[] ids = f.Ids, counts = Tiles.Counts(ids), known = f.Known;
            for (int t = 0; t < 34; ++t)
            {
                for (int k = 0; k < 4 && k < counts[t]; ++k) x[34*k + t] = 1;
                x[37*34 + t] = known[t] / 4f;
                if (f.PassedAfterRiichi != null)
                    for (int s = 1; s < 4; ++s)
                        if ((f.PassedAfterRiichi[s] & (1UL << t)) != 0) x[(28+s)*34 + t] = 1;
            }
            foreach (int tile in ids)
                if (tile >= 34) x[4*34 + Tiles.Base(tile)] = 1;
            foreach (var tile in f.Rivers)
                x[(5+tile.Seat)*34 + Tiles.Base(tile.Id)] += .25f;
            foreach (var group in f.Groups.Concat(f.OpponentGroups))
            {
                int s = group.Seat, t = group.Ids.Select(Tiles.Base).Min();
                if (group.Ids.Length == 4)
                    x[((group.Called < 0 ? 21 : 17)+s)*34 + t] = 1;
                else if (group.Ids.All(id => Tiles.Base(id) == t))
                    x[(13+s)*34 + t] = 1;
                else x[(9+s)*34 + t] += .25f;
                if (group.Called >= 0)
                    foreach (int tile in group.Ids)
                        if (tile >= 34) x[(25+s)*34 + Tiles.Base(tile)] = 1;
            }
            foreach (int ind in f.Indicators)
            {
                x[32*34 + Tiles.Base(ind)] += .25f;
                x[36*34 + Tiles.DoraAfter(ind)] += .25f;
            }

            for (int s = 0; s < 4; ++s) g[s] = f.Riichi[s] ? 1 : 0;
            var offered = decision.Window == Window.Response ? Offer(f) : null;
            if (offered != null)
            {
                x[(32+offered.Seat)*34 + Tiles.Base(offered.Id)] = 1;
                if (offered.RiichiOffer) g[offered.Seat] = 1;
            }
            if (f.RoundWind == 27 || f.RoundWind == 28) g[4+f.RoundWind-27] = 1;
            if (f.SeatWind >= 27 && f.SeatWind <= 30) g[6+f.SeatWind-27] = 1;
            int wall = f.EstimatedWall;
            if (wall >= 0 && wall <= 69) { g[10] = wall / 70f; g[11] = 1; }
            var table = f.Table ?? new TableState();
            if (ScoresValid(table))
            {
                for (int s = 0; s < 4; ++s) g[12+s] = (table.Scores[s]-25000) / 25000f;
                g[16] = 1;
            }
            if (table.HandNumber >= 1 && table.HandNumber <= 4) g[16+table.HandNumber] = 1;
            g[21] = table.Honba >= 0 && table.Honba < 10 ? table.Honba / 10f : -1;
            g[22] = table.Deposits >= 0 && table.Deposits < 10 ? table.Deposits / 10f : -1;
            // Count red fives only in hand and exposed groups. A concealed kan
            // still contributes four physical tiles to indicator-based dora.
            int total = ids.Count(t => t >= 34) +
                f.Groups.Where(m => m.Called >= 0).Sum(m => m.Ids.Count(t => t >= 34));
            foreach (int tile in ids.Concat(f.Meld))
                total += f.Indicators.Count(i => Tiles.DoraAfter(i) == Tiles.Base(tile));
            g[23] = total / 16f;
            g[24] = decision.IsRiichiDiscard ? 1 : 0;
            return result;
        }
    }
}
