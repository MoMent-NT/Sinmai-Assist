using System;
using System.Threading;

namespace SinmaiAssist.Cheat;

// 在结算顺序上为各音符组安排断连位置。
internal sealed class ComboLayout
{
    private readonly int length;
    private readonly int[][] slots;
    private readonly int[] kind;
    private readonly int[] quota, outside, selected, nextGroup;
    private readonly bool[] misses;
    private int[] lastCounts;
    private bool lastResult;
    private int[] seed;
    public int[] Minimum { get; private set; }
    public int[] Maximum { get; private set; }

    public ComboLayout(int length, int[][] slots, int notes)
    {
        this.length = length;
        this.slots = slots;
        kind = new int[notes];
        for (int g = 0; g < slots.Length; g++)
            foreach (int index in slots[g]) kind[index] = g;
        quota = new int[slots.Length];
        outside = new int[slots.Length];
        selected = new int[notes + 1];
        nextGroup = new int[notes + 1];
        misses = new bool[notes];
    }

    public bool IsMiss(int index) => misses[index];

    // 从两端计算最长段不超过指定长度时，结束在每个断点的最小失分。
    private int[] Paths(long[] loss, int direction, long[] costs)
    {
        int n = loss.Length;
        var prev = new int[n];
        var queue = new int[n + 1];
        int head = 0, tail = 0;
        for (int step = 0; step < n; step++)
        {
            int i = direction == 1 ? step : n - 1 - step;
            while (head < tail && (i - queue[head]) * direction > length + 1) head++;
            prev[i] = step <= length ? -1 : queue[head];
            costs[i] = loss[i] + (prev[i] < 0 ? 0 : costs[prev[i]]);
            while (head < tail && costs[queue[tail - 1]] >= costs[i]) tail--;
            queue[tail++] = i;
        }
        return prev;
    }

    // 枚举最长段的起点，并保留一组可直接使用的断点约束。
    public bool Prepare(Points[][] chart, int maxBase, int maxBonus, int goal)
    {
        int n = chart.Length;
        long weight = 100L * Math.Max(1, maxBonus);
        long Value(Points point) => point.Base * weight + (long)point.Bonus * maxBase;
        long full = maxBase * weight + (long)maxBonus * maxBase;
        var loss = new long[n];
        var floor = new long[n + 1];
        for (int i = 0; i < n; i++)
        {
            long best = Value(chart[i][0]), least = best;
            loss[i] = best;
            foreach (var point in chart[i])
                if (point.Hit == Hit.Miss) loss[i] = best - Value(point);
                else least = Math.Min(least, Value(point));
            floor[i + 1] = floor[i] + least;
        }
        var left = new long[n];
        var right = new long[n];
        var back = Paths(loss, 1, left);
        var ahead = Paths(loss, -1, right);
        int start = -1;
        long cheapest = long.MaxValue;
        decimal unit = (decimal)maxBase * Math.Max(1, maxBonus) / 10000m;
        decimal low = (goal - AdvancedTarget.Tolerance - 1) * unit;
        decimal high = (goal + AdvancedTarget.Tolerance + 1) * unit;
        for (int i = 0; i + length <= n; i++)
        {
            int end = i + length;
            long cost = (i == 0 ? 0 : left[i - 1]) + (end == n ? 0 : right[end]);
            if (cost >= cheapest || full - cost < low || floor[end] - floor[i] > high) continue;
            cheapest = cost;
            start = i;
        }
        if (start < 0) return false;
        seed = new int[n];
        Minimum = new int[slots.Length];
        Maximum = new int[slots.Length];
        for (int i = start; i < start + length; i++) seed[i] = -1;
        for (int i = start - 1; i >= 0; i = back[i]) seed[i] = 1;
        for (int i = start + length; i < n && i >= 0; i = ahead[i]) seed[i] = 1;
        for (int i = 0; i < n; i++)
        {
            if (seed[i] == 1) Minimum[kind[i]]++;
            if (seed[i] != -1) Maximum[kind[i]]++;
        }
        return true;
    }

    public bool TryPlace(int[] counts, ref int budget, CancellationToken token)
    {
        bool same = lastCounts != null;
        for (int i = 0; same && i < counts.Length; i++) same = lastCounts[i] == counts[i];
        if (same) return lastResult;
        lastCounts ??= new int[counts.Length];
        counts.CopyTo(lastCounts, 0);
        lastResult = false;
        int n = kind.Length;
        int total = 0;
        for (int g = 0; g < counts.Length; g++)
        {
            total += counts[g];
            outside[g] = slots[g].Length;
        }
        if (total < n / (length + 1) || total > n - length) return false;
        if (length == 0 || length == n)
        {
            for (int i = 0; i < n; i++) misses[i] = length == 0;
            return lastResult = true;
        }

        if (seed != null)
        {
            bool fits = true;
            for (int g = 0; g < counts.Length; g++)
            {
                quota[g] = counts[g] - Minimum[g];
                if (quota[g] < 0 || counts[g] > Maximum[g]) { fits = false; break; }
            }
            if (fits)
            {
                for (int i = 0; i < n; i++)
                {
                    misses[i] = seed[i] == 1 || seed[i] == 0 && quota[kind[i]] > 0;
                    if (misses[i] && seed[i] == 0) quota[kind[i]]--;
                }
                return lastResult = true;
            }
        }

        // 固定一段目标连击，段外只需保证没有更长的连击。
        for (int i = 0; i < length; i++) outside[kind[i]]--;
        for (int start = 0; start <= n - length; start++)
        {
            token.ThrowIfCancellationRequested();
            if (--budget < 0) { lastCounts = null; return false; }
            int end = start + length;
            if (start > 0)
            {
                outside[kind[start - 1]]++;
                outside[kind[end - 1]]--;
            }
            bool fits = true;
            for (int g = 0; g < counts.Length; g++)
                if (counts[g] > outside[g]) { fits = false; break; }
            if (!fits) continue;
            counts.CopyTo(quota, 0);
            if (start > 0 && --quota[kind[start - 1]] < 0) continue;
            if (end < n && --quota[kind[end]] < 0) continue;
            int depth = Cover(start, end, ref budget, token);
            if (budget < 0) { lastCounts = null; return false; }
            if (depth < 0) continue;
            Array.Clear(misses, 0, n);
            if (start > 0) misses[start - 1] = true;
            if (end < n) misses[end] = true;
            for (int i = 0; i < depth; i++) misses[selected[i]] = true;
            for (int i = 0; i < n; i++)
            {
                if (i >= start && i < end || misses[i] || quota[kind[i]] == 0) continue;
                misses[i] = true;
                quota[kind[i]]--;
            }
            return lastResult = true;
        }
        return false;
    }

    private int Cover(int start, int end, ref int budget, CancellationToken token)
    {
        int depth = 0;
        nextGroup[0] = 0;
        while (depth >= 0)
        {
            if (--budget < 0) return -1;
            if ((budget & 1023) == 0) token.ThrowIfCancellationRequested();
            int previous = depth == 0 ? -1 : selected[depth - 1];
            if (start - 1 - previous <= length + 1 && previous < end) previous = end;
            int limit = previous + length + 1;
            if (limit >= kind.Length) return depth;

            // 同组取当前允许的最晚断点，后续需要覆盖的区间最短。
            bool found = false;
            while (nextGroup[depth] < slots.Length)
            {
                int g = nextGroup[depth]++;
                if (quota[g] == 0) continue;
                int index = Array.BinarySearch(slots[g], limit);
                if (index < 0) index = ~index - 1;
                if (index < 0 || slots[g][index] <= previous) continue;
                quota[g]--;
                selected[depth++] = slots[g][index];
                nextGroup[depth] = 0;
                found = true;
                break;
            }
            if (!found && --depth >= 0) quota[kind[selected[depth]]]++;
        }
        return -1;
    }
}
