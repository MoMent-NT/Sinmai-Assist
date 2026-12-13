using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace SinmaiAssist.Cheat;

internal enum Hit { Critical, Perfect, Perfect2, Great, Great2, Great3, Good, Miss }

internal readonly struct Points
{
    public readonly Hit Hit;
    public readonly int Base, Bonus;
    public int Dx => Hit switch
    {
        Hit.Critical => 3,
        Hit.Perfect or Hit.Perfect2 => 2,
        Hit.Great or Hit.Great2 or Hit.Great3 => 1,
        _ => 0
    };

    public Points(Hit hit, int score, int bonus = 0) => (Hit, Base, Bonus) = (hit, score, bonus);
}

internal sealed class ScorePlan
{
    public Hit[] Hits;
    public int Dx;
    public decimal Achievement;
    public Medal Combo;
    public int MaxCombo;
}

// 相同计分表的音符共用一组判定数量。
internal sealed class ScorePlanner
{
    private sealed class Group
    {
        public int[] Slots;
        public Hit[] Variants = { Hit.Critical };
        public int Flexible => Variants.Length - 1;
        public Choice[] Choices;
        public int[] Counts;
        public Bounds Rest;
    }

    private sealed class Choice
    {
        public Hit Hit;
        public int BaseLoss, BonusLoss, DxLoss;
        public bool Marker;
        public Bounds Remaining;
    }

    private struct Bounds
    {
        public int Base, Bonus, Dx, BaseStep, BonusStep, BasePerDx, BonusPerDx, Misses;
        public int NonMissBase, MissExtra, MinMissBase;
        public int FreeDx, DxPerBase, DxPerBonus;
        public bool Marker;
    }

    private readonly Group[] groups;
    private readonly Points[][] chart;
    private readonly AdvancedTarget target;
    private readonly int noteCount, maxBase, maxBonus;
    private readonly ComboLayout layout;
    private readonly int[] missCounts;
    private readonly int minMisses, maxMisses;
    private ScoreEnvelope envelope;
    private ScoreEnvelope seedEnvelope;
    private int reservedBase, reservedBonus, reservedMisses;
    private bool seeded;
    private int minLoss, maxLoss, foundLow, foundHigh;
    private readonly List<(int Base, int Bonus, int Error)> candidates = new();
    private int budget, reserve;
    private CancellationToken cancel;
    private const int MaxNodes = 1500000;
    public bool LimitReached => budget < 0;
    public int MaxDx => noteCount * 3;

    public ScorePlanner(Points[][] chart, AdvancedTarget target, Func<decimal, int> toUnits)
    {
        this.target = target;
        this.chart = chart;
        noteCount = chart.Length;
        maxBase = chart.Sum(t => t[0].Base);
        maxBonus = chart.Sum(t => t[0].Bonus);
        if (maxBase <= 0 || chart.Any(t => t[0].Hit != Hit.Critical))
            throw new ArgumentException("Invalid chart totals");

        if (target.ChartError(noteCount) != null) return;
        minMisses = target.MaxCombo.HasValue ? noteCount / (target.MaxCombo.Value + 1) : target.Combo == Medal.None ? 1 : 0;
        maxMisses = target.Combo >= Medal.FC ? 0 : noteCount - (target.MaxCombo ?? 0);
        // 未指定达成率时，合并具有相同判定选项的计分表。
        var tables = new Dictionary<int, Points[]>();
        Points[] TableFor(int i)
        {
            var table = chart[i];
            if (target.Achievement.HasValue || target.Combo >= Medal.AP) return table;
            int mask = 0;
            foreach (var p in table) mask |= 1 << (int)p.Hit;
            if (!tables.TryGetValue(mask, out var canonical)) tables.Add(mask, canonical = table);
            return canonical;
        }
        groups = Enumerable.Range(0, chart.Length).GroupBy(TableFor)
            .OrderByDescending(g => target.Achievement.HasValue ? g.Key[0].Bonus : 0).ThenBy(g => g.Key.Length == 2 ? 0 : 1)
            .ThenByDescending(g => g.Key[0].Base).ThenBy(g => g.Count())
            .Select(g => MakeGroup(g.Key, g.ToArray())).ToArray();
        missCounts = new int[groups.Length];
        if (target.MaxCombo.HasValue && target.MaxCombo < noteCount)
        {
            layout = new ComboLayout(target.MaxCombo.Value, groups.Select(g => g.Slots).ToArray(), noteCount);
            if (target.Achievement.HasValue && !layout.Prepare(chart, maxBase, maxBonus, target.Achievement.Value)) return;
            if (layout.Minimum != null)
            {
                for (int i = 0; i < groups.Length; i++)
                {
                    int required = layout.Minimum[i];
                    if (required == 0) continue;
                    var miss = groups[i].Choices.Single(c => c.Hit == Hit.Miss);
                    reservedBase += required * miss.BaseLoss;
                    reservedBonus += required * miss.BonusLoss;
                    reservedMisses += required;
                }
            }
        }
        var bounds = PrepareBounds();
        if (target.Combo == Medal.APPlus && maxBonus == 0) return;
        if (!target.Achievement.HasValue)
        {
            candidates.Add((0, 0, 0));
            return;
        }

        // 按 BREAK 失分枚举误差范围内的基础分档位。
        int goal = target.Achievement.Value;
        int step = Math.Max(1, bounds.BaseStep);
        for (int b = 0; b <= bounds.Bonus; b += Math.Max(1, bounds.BonusStep))
        {
            decimal bonus = maxBonus == 0 ? 0 : (decimal)(maxBonus - b) / maxBonus;
            decimal ideal = maxBase * (1m - (goal / 10000m - bonus) / 100m);
            decimal margin = (AdvancedTarget.Tolerance + 1m) * maxBase / 1000000m;
            int start = Math.Max(0, (int)decimal.Floor((ideal - margin) / step) * step);
            for (int a = start; a <= bounds.Base && a <= ideal + margin; a += step)
            {
                int error = Math.Abs(toUnits(Achievement(a, b)) - goal);
                if (error <= AdvancedTarget.Tolerance) candidates.Add((a, b, error));
            }
        }
        candidates.Sort((x, y) => x.Error != y.Error ? x.Error.CompareTo(y.Error) : x.Bonus.CompareTo(y.Bonus));
    }

    private decimal Achievement(int a, int b) => (maxBase - a) * 100m / maxBase +
        (maxBonus == 0 ? 0 : (decimal)(maxBonus - b) / maxBonus);

    private Group MakeGroup(Points[] table, int[] slots)
    {
        Points top = table[0];
        var group = new Group { Slots = slots };
        var choices = new List<Choice>();
        foreach (var p in table.Skip(1))
        {
            if (p.Base > top.Base || p.Bonus > top.Bonus || p.Base < 0 || p.Bonus < 0)
                throw new ArgumentException("Invalid judgment table");
            if (p.Hit == Hit.Miss && maxMisses == 0 ||
                p.Hit == Hit.Good && target.Combo >= Medal.FCPlus ||
                p.Dx == 1 && target.Combo >= Medal.AP ||
                target.Combo == Medal.APPlus && (p.Base < top.Base || p.Bonus < top.Bonus)) continue;
            if (choices.Any(c => c.BaseLoss == top.Base - p.Base && c.BonusLoss == top.Bonus - p.Bonus &&
                c.DxLoss == 3 - p.Dx && (c.Hit == Hit.Miss) == (p.Hit == Hit.Miss))) continue;
            choices.Add(new Choice
            {
                Hit = p.Hit, BaseLoss = top.Base - p.Base, BonusLoss = top.Bonus - p.Bonus, DxLoss = 3 - p.Dx,
                Marker = target.Combo switch
                {
                    Medal.None => p.Hit == Hit.Miss,
                    Medal.FC => p.Hit == Hit.Good,
                    Medal.FCPlus => p.Dx == 1,
                    Medal.AP => p.Dx == 2 && p.Bonus < top.Bonus,
                    _ => false
                }
            });
        }
        // 可独立改变 DX 且不改变约束的连续判定档位。
        var variants = new List<Hit> { Hit.Critical };
        for (int loss = 1; loss <= 3; loss++)
        {
            var option = choices.FirstOrDefault(c => c.Hit != Hit.Miss && !c.Marker && c.DxLoss == loss &&
                (!target.Achievement.HasValue || c.BaseLoss == 0 && c.BonusLoss == 0));
            if (option == null) break;
            variants.Add(option.Hit);
            choices.RemoveAll(c => c.Hit != Hit.Miss && !c.Marker && c.DxLoss == loss &&
                (!target.Achievement.HasValue || c.BaseLoss == 0 && c.BonusLoss == 0));
        }
        group.Variants = variants.ToArray();
        group.Choices = choices.OrderByDescending(c => c.Hit == Hit.Miss)
            .ThenByDescending(c => c.BaseLoss).ThenByDescending(c => c.BonusLoss).ToArray();
        group.Counts = new int[choices.Count];
        return group;
    }

    private static int Gcd(int a, int b)
    {
        while (b != 0) (a, b) = (b, a % b);
        return a;
    }

    private Bounds PrepareBounds()
    {
        var rest = new Bounds { MinMissBase = int.MaxValue };
        for (int i = groups.Length - 1; i >= 0; i--)
        {
            var group = groups[i];
            group.Rest = rest;
            var remaining = new Bounds { Dx = group.Flexible, FreeDx = group.Flexible,
                MissExtra = rest.MissExtra, MinMissBase = rest.MinMissBase,
                DxPerBase = rest.DxPerBase, DxPerBonus = rest.DxPerBonus, BaseStep = rest.BaseStep,
                BonusStep = rest.BonusStep, Marker = rest.Marker,
                BasePerDx = rest.BasePerDx, BonusPerDx = rest.BonusPerDx };
            for (int j = group.Choices.Length - 1; j >= 0; j--)
            {
                var c = group.Choices[j];
                remaining.Base = Math.Max(remaining.Base, c.BaseLoss);
                remaining.Bonus = Math.Max(remaining.Bonus, c.BonusLoss);
                remaining.Dx = Math.Max(remaining.Dx, c.DxLoss);
                remaining.BasePerDx = Math.Max(remaining.BasePerDx, (c.BaseLoss + c.DxLoss - 1) / c.DxLoss);
                remaining.BonusPerDx = Math.Max(remaining.BonusPerDx, (c.BonusLoss + c.DxLoss - 1) / c.DxLoss);
                remaining.BaseStep = Gcd(remaining.BaseStep, c.BaseLoss);
                remaining.BonusStep = Gcd(remaining.BonusStep, c.BonusLoss);
                remaining.Marker |= c.Marker;
                if (c.Hit == Hit.Miss)
                {
                    remaining.Misses = 1;
                    remaining.MissExtra = Math.Max(remaining.MissExtra, c.BaseLoss - remaining.NonMissBase);
                    remaining.MinMissBase = Math.Min(remaining.MinMissBase, c.BaseLoss);
                }
                else remaining.NonMissBase = Math.Max(remaining.NonMissBase, c.BaseLoss);
                int extra = Math.Max(0, c.DxLoss - group.Flexible);
                if (c.BaseLoss > 0)
                    remaining.DxPerBase = Math.Max(remaining.DxPerBase, (extra * 10000 + c.BaseLoss - 1) / c.BaseLoss);
                else if (c.BonusLoss > 0)
                    remaining.DxPerBonus = Math.Max(remaining.DxPerBonus, (extra * 10000 + c.BonusLoss - 1) / c.BonusLoss);
                else remaining.FreeDx = Math.Max(remaining.FreeDx, c.DxLoss);
                c.Remaining = remaining;
            }
            int count = group.Slots.Length;
            rest.Base += remaining.Base * count;
            rest.Bonus += remaining.Bonus * count;
            rest.Dx += remaining.Dx * count;
            rest.Misses += remaining.Misses * count;
            rest.NonMissBase += remaining.NonMissBase * count;
            rest.MissExtra = remaining.MissExtra;
            rest.MinMissBase = remaining.MinMissBase;
            rest.FreeDx += remaining.FreeDx * count;
            rest.DxPerBase = remaining.DxPerBase;
            rest.DxPerBonus = remaining.DxPerBonus;
            rest.BaseStep = remaining.BaseStep;
            rest.BonusStep = remaining.BonusStep;
            rest.BasePerDx = remaining.BasePerDx;
            rest.BonusPerDx = remaining.BonusPerDx;
            rest.Marker = remaining.Marker;
        }
        return rest;
    }

    // 同一组判定的普通 Perfect 与 Critical 可覆盖一整段连续 DX 分数。
    public bool[] Available(CancellationToken token = default)
    {
        cancel = token;
        budget = MaxNodes;
        reserve = 0;
        var scores = new bool[MaxDx + 1];
        var gaps = new Stack<(int Low, int High)>();
        gaps.Push((3 * minMisses, MaxDx));
        while (gaps.Count != 0)
        {
            var gap = gaps.Pop();
            if (!Find(gap.Low, gap.High, true))
            {
                if (LimitReached) return null;
                continue;
            }
            for (int loss = Math.Max(gap.Low, foundLow); loss <= Math.Min(gap.High, foundHigh); loss++)
                scores[MaxDx - loss] = true;
            if (foundLow > gap.Low) gaps.Push((gap.Low, foundLow - 1));
            if (foundHigh < gap.High) gaps.Push((foundHigh + 1, gap.High));
        }
        return scores;
    }

    public ScorePlan Solve(Random random, CancellationToken token = default, int? selectedDx = null)
    {
        cancel = token;
        budget = MaxNodes;
        reserve = 0;
        int? dx = selectedDx ?? target.DxScore;
        if (target.Combo == Medal.Any && !target.Achievement.HasValue && !dx.HasValue && !target.MaxCombo.HasValue) return null;
        if (target.DxError(MaxDx) != null || dx < 0 || dx > MaxDx) return null;
        int low = MaxDx - (selectedDx ?? target.DxEnd ?? dx ?? MaxDx);
        int high = MaxDx - (dx ?? 0);
        if (!Find(low, high)) return null;
        int loss = random.Next(Math.Max(foundLow, low), Math.Min(foundHigh, high) + 1);
        return Materialize(random, loss);
    }

    private bool Find(int low, int high, bool domain = false)
    {
        minLoss = low;
        maxLoss = high;
        if (low > high || high < minMisses * 3) return false;
        if (envelope == null && target.Achievement.HasValue && candidates.Count > 0 && noteCount >= 16)
        {
            var tables = groups.Select(g => g.Choices.Select(c => new ScoreEnvelope.Vector(c.BaseLoss, c.BonusLoss, c.DxLoss))
                .Concat(new[] { new ScoreEnvelope.Vector(0, 0, g.Flexible), default }).ToArray()).ToArray();
            var sizes = groups.Select(g => g.Slots.Length).ToArray();
            envelope = new ScoreEnvelope(tables, sizes, cancel);
            if (layout?.Minimum != null)
            {
                for (int i = 0; i < sizes.Length; i++) sizes[i] -= layout.Minimum[i];
                seedEnvelope = new ScoreEnvelope(tables, sizes, cancel);
            }
        }
        int start = 0;
        while (start < candidates.Count)
        {
            int end = start + 1;
            while (end < candidates.Count && (domain || candidates[end].Error == candidates[start].Error)) end++;
            if (end > start + 1 || layout?.Minimum != null)
            {
                for (int i = start; i < end; i++)
                {
                    reserve = Math.Max(0, budget - 128);
                    if (TryCandidate(candidates[i], true)) return true;
                    if (LimitReached) return false;
                }
            }
            reserve = 0;
            for (int i = start; i < end; i++)
            {
                if (TryCandidate(candidates[i], false)) return true;
                if (LimitReached) return false;
            }
            start = end;
        }
        return false;
    }

    private bool TryCandidate((int Base, int Bonus, int Error) candidate, bool quick)
    {
        cancel.ThrowIfCancellationRequested();
        bool needMarker = target.Combo is Medal.None or Medal.FC or Medal.FCPlus || target.Combo == Medal.AP && maxBonus > 0;
        seeded = quick && layout?.Minimum != null;
        if (seeded && (candidate.Base < reservedBase || candidate.Bonus < reservedBonus)) return false;
        return seeded
            ? Search(0, 0, groups[0].Slots.Length - layout.Minimum[0], candidate.Base - reservedBase,
                candidate.Bonus - reservedBonus, 3 * reservedMisses, 0, reservedMisses, false)
            : Search(0, 0, groups[0].Slots.Length, candidate.Base, candidate.Bonus, 0, 0, 0, needMarker);
    }

    private static bool Fits(int loss, int available, int step) =>
        loss == 0 || (loss <= available && step > 0 && loss % step == 0);

    // 逐组分配判定，保留普通音符可独立调整的 DX 余量。
    private bool Search(int i, int j, int left, int a, int b, int loss, int flexible, int misses, bool needMarker)
    {
        if (--budget < reserve) return false;
        if ((budget & 1023) == 0) cancel.ThrowIfCancellationRequested();
        if (misses > maxMisses || loss > maxLoss || loss + 3 * Math.Max(0, minMisses - misses) > maxLoss) return false;
        if (i == groups.Length)
        {
            if (needMarker || misses < minMisses || loss + flexible < minLoss ||
                target.Achievement.HasValue && (a != 0 || b != 0)) return false;
            if (layout != null && !layout.TryPlace(missCounts, ref budget, cancel)) return false;
            foundLow = loss;
            foundHigh = loss + flexible;
            return true;
        }

        var group = groups[i];
        if (j == group.Choices.Length)
        {
            int next = i + 1 < groups.Length ? groups[i + 1].Slots.Length : 0;
            if (seeded && i + 1 < groups.Length) next -= layout.Minimum[i + 1];
            return Search(i + 1, 0, next, a, b, loss, flexible + group.Flexible * left, misses, needMarker);
        }

        var choice = group.Choices[j];
        var bound = choice.Remaining;
        if (needMarker && !bound.Marker) return false;
        if (misses + left * bound.Misses + group.Rest.Misses < minMisses ||
            loss + flexible + left * bound.Dx + group.Rest.Dx < minLoss) return false;
        int room = maxLoss - loss;
        if (room == 0 && needMarker) return false;
        int min = 0, max = Math.Min(left, room / choice.DxLoss);
        bool miss = choice.Hit == Hit.Miss;
        if (miss)
        {
            min = Math.Max(0, minMisses - misses - group.Rest.Misses);
            max = Math.Min(max, maxMisses - misses);
            if (seeded) max = Math.Min(max, layout.Maximum[i] - layout.Minimum[i]);
        }
        if (target.Achievement.HasValue)
        {
            if (!Fits(a, left * bound.Base + group.Rest.Base, bound.BaseStep) ||
                !Fits(b, left * bound.Bonus + group.Rest.Bonus, bound.BonusStep)) return false;
            // 只有剩余的断连名额能超过非 Miss 判定的最大失分。
            long baseCap = (long)left * bound.NonMissBase + group.Rest.NonMissBase;
            if (a > baseCap + (long)(maxMisses - misses) * bound.MissExtra ||
                a < (long)Math.Max(0, minMisses - misses) * bound.MinMissBase) return false;
            if (a > (long)room * bound.BasePerDx || b > (long)room * bound.BonusPerDx) return false;
            long extra = ((long)a * bound.DxPerBase + (long)b * bound.DxPerBonus) / 10000;
            if (loss + flexible + left * bound.FreeDx + group.Rest.FreeDx + extra < minLoss) return false;
            if (choice.BaseLoss > 0) max = Math.Min(max, a / choice.BaseLoss);
            if (choice.BonusLoss > 0) max = Math.Min(max, b / choice.BonusLoss);
            var limits = seeded ? seedEnvelope : envelope;
            if (min > max || limits != null && !limits.Narrow(i,j,left,a,b,
                Math.Max(0, minLoss - loss - flexible), room, ref min, ref max)) return false;
        }
        for (int k = 0; k <= max - min && budget >= reserve; k++)
        {
            int count = target.Achievement.HasValue ? max - k : min + k;
            group.Counts[j] = count + (miss && seeded ? layout.Minimum[i] : 0);
            if (miss) missCounts[i] = group.Counts[j];
            if (Search(i, j + 1, left - count, a - count * choice.BaseLoss,
                b - count * choice.BonusLoss, loss + count * choice.DxLoss, flexible, misses + (miss ? count : 0),
                needMarker && !(count > 0 && choice.Marker))) return true;
        }
        return false;
    }

    private static void Shuffle<T>(T[] indices, Random random)
    {
        for (int i = indices.Length - 1; i > 0; i--)
        {
            int j = random.Next(i + 1);
            (indices[i], indices[j]) = (indices[j], indices[i]);
        }
    }

    private ScorePlan Materialize(Random random, int dxLoss)
    {
        int loss = 0, capacity = 0;
        var hits = new Hit[noteCount];
        var flexible = new List<(int Index, Hit[] Variants)>();
        foreach (var group in groups)
        {
            var free = (int[])group.Slots.Clone();
            int size = 0;
            foreach (int index in group.Slots)
            {
                if (layout != null && layout.IsMiss(index)) hits[index] = Hit.Miss;
                else free[size++] = index;
            }
            Array.Resize(ref free, size);
            Shuffle(free, random);
            int pos = 0;
            for (int j = 0; j < group.Counts.Length; j++)
            {
                var c = group.Choices[j];
                int count = group.Counts[j];
                loss += count * c.DxLoss;
                if (layout != null && c.Hit == Hit.Miss) continue;
                for (int n = 0; n < count; n++) hits[free[pos++]] = c.Hit;
            }
            if (group.Flexible > 0)
            {
                capacity += (free.Length - pos) * group.Flexible;
                while (pos < free.Length) flexible.Add((free[pos++], group.Variants));
            }
        }
        var slots = flexible.ToArray();
        Shuffle(slots, random);
        foreach (var slot in slots)
        {
            int span = slot.Variants.Length - 1;
            capacity -= span;
            int take = random.Next(Math.Max(0, dxLoss - loss - capacity), Math.Min(span, dxLoss - loss) + 1);
            hits[slot.Index] = slot.Variants[take];
            loss += take;
        }
        int a = maxBase, b = maxBonus, dx = 0;
        for (int i = 0; i < hits.Length; i++)
        {
            foreach (var point in chart[i])
            {
                if (point.Hit != hits[i]) continue;
                a -= point.Base;
                b -= point.Bonus;
                dx += point.Dx;
                break;
            }
        }
        if (dx != MaxDx - dxLoss) throw new InvalidOperationException("DX mismatch");
        Medal combo = hits.Contains(Hit.Miss) ? Medal.None : hits.Contains(Hit.Good) ? Medal.FC :
            hits.Any(h => h is Hit.Great or Hit.Great2 or Hit.Great3) ? Medal.FCPlus :
            b == 0 && maxBonus > 0 ? Medal.APPlus : Medal.AP;
        int longest = 0, run = 0;
        foreach (var hit in hits)
        {
            run = hit == Hit.Miss ? 0 : run + 1;
            longest = Math.Max(longest, run);
        }
        if (target.MaxCombo.HasValue && longest != target.MaxCombo) throw new InvalidOperationException("Combo mismatch");
        return new ScorePlan { Hits = hits, Dx = dx, MaxCombo = longest,
            Achievement = Achievement(a, b), Combo = combo };
    }
}
