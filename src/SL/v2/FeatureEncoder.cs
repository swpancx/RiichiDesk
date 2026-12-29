using System;
using System.Collections.Generic;
using System.Linq;

namespace RiichiDesk.SL.V2
{
    public sealed class Features
    {
        public const int Channels = 58, TilesPerChannel = 34, Globals = 25;
        public readonly float[] X = new float[Channels * TilesPerChannel];
        public readonly float[] G;

        internal Features(SL.Features prefix)
        {
            Array.Copy(prefix.X, X, prefix.X.Length);
            G = prefix.G; // freshly allocated by v1 for this decision
        }
    }

    public static class FeatureEncoder
    {
        static int Outer(RiverTile r)
        {
            switch (r.Seat)
            {
                case 0: return r.Position.Y;
                case 1: return -r.Position.X;
                case 2: return -r.Position.Y;
                default: return r.Position.X;
            }
        }

        static int Inner(RiverTile r)
        {
            switch (r.Seat)
            {
                case 0: return r.Position.X;
                case 1: return r.Position.Y;
                case 2: return -r.Position.X;
                default: return -r.Position.Y;
            }
        }

        // LaterPlace has pairwise tolerances. Use an anchored band and a total
        // order inside it, so enumeration order and the width of a turned tile
        // cannot change row membership. Never mutate Frame.Rivers.
        public static RiverTile[] OrderedRiver(IEnumerable<RiverTile> rivers, int seat)
        {
            if (seat < 0 || seat >= 4) throw new ArgumentOutOfRangeException("seat");
            var tiles = rivers.Where(t => t.Seat == seat).ToArray();
            int positioned = tiles.Count(t => !t.Position.IsEmpty);
            if (positioned == 0) return tiles; // chronological MJAI
            if (positioned != tiles.Length)
                throw new ArgumentException("Mixed positioned and chronological river");
            var pending = tiles.OrderBy(Outer).ThenBy(Inner).ThenBy(t => t.Id)
                .ThenBy(t => t.Sideways).ThenBy(t => t.Highlighted).ThenBy(t => t.RiichiOffer).ToArray();
            int tolerance = seat % 2 == 0 ? 250 : 225;
            for (int start = 0, stop, band = 0; start < pending.Length; start = stop, ++band)
            {
                int limit = Outer(pending[start]) + tolerance;
                stop = start + 1;
                // No fourth row: keep the entire extended third row together.
                while (stop < pending.Length && (band == 2 || Outer(pending[stop]) <= limit))
                    ++stop;
                // Stable sort keeps the outer/ID/flag tie-breaks from pending.
                var row = pending.Skip(start).Take(stop - start).OrderBy(Inner).ToArray();
                Array.Copy(row, 0, tiles, start, row.Length);
            }
            return tiles;
        }

        public static Features Encode(Frame frame, Decision decision)
        {
            var result = new Features(SL.FeatureEncoder.Encode(frame, decision));
            var x = result.X;
            foreach (var r in frame.EarlierDiscards)
            {
                if (r.Seat < 0 || r.Seat >= 4 || r.Id < 0 || r.Id > 36)
                    throw new ArgumentException("Invalid earlier discard");
                x[(38+r.Seat)*34 + Tiles.Base(r.Id)] = 1;
            }
            for (int s = 0; s < 4; ++s)
            {
                var river = OrderedRiver(frame.Rivers, s);
                int settled = 0, marker = -1;
                for (int i = 0; i < river.Length; ++i)
                {
                    var tile = river[i];
                    int t = Tiles.Base(tile.Id);
                    x[(38+s)*34 + t] = 1;
                    if (i < 6) x[(42+s)*34 + t] += .25f;
                    x[(46+s)*34 + t] = (i+1) / (float)river.Length;
                    if (i+1 == river.Length) x[(50+s)*34 + t] = 1;
                    if (tile.Sideways && !tile.Highlighted) { ++settled; marker = t; }
                }
                if (settled == 1) x[(54+s)*34 + marker] = 1;
            }
            return result;
        }
    }
}
