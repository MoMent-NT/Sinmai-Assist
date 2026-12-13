using System;
using System.Collections.Generic;
using System.Threading;

namespace SinmaiAssist.Cheat;

// 约束基础失分、BREAK 失分与 DX 失分的联合上下界。
internal sealed class ScoreEnvelope
{
    internal readonly struct Vector : IEquatable<Vector>
    {
        public readonly int Base, Bonus, Dx;
        public Vector(int a, int b, int d) => (Base, Bonus, Dx) = (a, b, d);
        public long Dot(Vector v) => (long)Base * v.Base + (long)Bonus * v.Bonus + (long)Dx * v.Dx;
        public static Vector operator -(Vector a, Vector b) => new(a.Base-b.Base, a.Bonus-b.Bonus, a.Dx-b.Dx);
        public bool Equals(Vector other) => Base == other.Base && Bonus == other.Bonus && Dx == other.Dx;
        public override bool Equals(object obj) => obj is Vector other && Equals(other);
        public override int GetHashCode() => unchecked((Base * 397 ^ Bonus) * 397 ^ Dx);

        public Vector Cross(Vector v) => new(Bonus*v.Dx - Dx*v.Bonus, Dx*v.Base - Base*v.Dx, Base*v.Bonus - Bonus*v.Base);
        public Vector Reduced()
        {
            int gcd = Gcd(Gcd(Math.Abs(Base), Math.Abs(Bonus)), Math.Abs(Dx));
            return gcd == 0 ? default : new Vector(Base / gcd, Bonus / gcd, Dx / gcd);
        }
        private static int Gcd(int a, int b)
        {
            while (b != 0) (a,b) = (b,a%b);
            return a;
        }
    }

    private readonly struct Bound
    {
        public readonly Vector Axis;
        public readonly long Rest, PerSlot, Delta;
        public Bound(Vector axis, long rest, long slot, long delta) =>
            (Axis, Rest, PerSlot, Delta) = (axis, rest, slot, delta);
    }

    private readonly Bound[][][] bounds;

    // 每个表的最后两项为可自由调整的判定和满分判定。
    public ScoreEnvelope(Vector[][] tables, int[] sizes, CancellationToken token)
    {
        var edges = new HashSet<Vector> { new(1,0,0), new(0,1,0), new(0,0,1) };
        foreach (var table in tables)
            for (int i = 0; i < table.Length; i++)
                for (int j = i + 1; j < table.Length; j++) edges.Add((table[i] - table[j]).Reduced());
        var axes = new HashSet<Vector>();
        foreach (var u in edges)
            foreach (var v in edges)
            {
                Vector normal = u.Cross(v).Reduced();
                if (!normal.Equals(default)) axes.Add(normal);
            }

        bounds = new Bound[tables.Length][][];
        for (int i = 0; i < tables.Length; i++)
        {
            bounds[i] = new Bound[tables[i].Length - 2][];
            for (int j = 0; j < bounds[i].Length; j++) bounds[i][j] = new Bound[axes.Count];
        }
        int k = 0;
        foreach (var axis in axes)
        {
            token.ThrowIfCancellationRequested();
            long rest = 0;
            for (int i = tables.Length - 1; i >= 0; i--)
            {
                var table = tables[i];
                long cap = Math.Max(0L, axis.Dot(table[table.Length-2]));
                for (int j = table.Length-3; j >= 0; j--)
                {
                    long cost = axis.Dot(table[j]);
                    bounds[i][j][k] = new Bound(axis, rest, cap, cap - cost);
                    cap = Math.Max(cap, cost);
                }
                rest += sizes[i] * cap;
            }
            k++;
        }
    }

    public bool Narrow(int group, int choice, int left, int a, int b, int dxLow, int dxHigh, ref int min, ref int max)
    {
        var limits = bounds[group][choice];
        for (int k = 0; k < limits.Length; k++)
        {
            ref readonly var bound = ref limits[k];
            var axis = bound.Axis;
            long required = axis.Dot(new Vector(a,b,axis.Dx < 0 ? dxHigh : dxLow));
            long slack = bound.Rest + left * bound.PerSlot - required;
            if (bound.Delta >= 0)
            {
                if (slack < min * bound.Delta) return false;
                if (slack < max * bound.Delta) max = (int)(slack / bound.Delta);
            }
            else
            {
                if (slack < max * bound.Delta) return false;
                if (slack < min * bound.Delta) min = (int)((-slack - bound.Delta - 1) / -bound.Delta);
            }
        }
        return min <= max;
    }
}
