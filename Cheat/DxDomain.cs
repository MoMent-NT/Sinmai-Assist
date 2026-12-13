using System;
using System.Collections.Generic;
using System.Threading;

namespace SinmaiAssist.Cheat;

// 已参玩谱面共同可达的 DX 整数分，包含端点但不填补空缺。
internal sealed class DxDomain
{
    private readonly int[] scores;
    public string Description { get; }

    private DxDomain(int[] scores)
    {
        this.scores = scores;
        if (scores.Length == 0) { Description = "None"; return; }
        int low = scores[0], high = scores[scores.Length - 1];
        if (scores.Length == high - low + 1)
            Description = low == high ? low.ToString() : $"{low} - {high}";
        else if (scores.Length <= 5)
            Description = string.Join(", ", scores);
        else
            Description = $"{low} - {high} ({scores.Length} values, gaps)";
    }

    public static DxDomain Compute(ScorePlanner[] planners, CancellationToken token, out string error)
    {
        error = null;
        bool[] common = null;
        for (int i = 0; i < planners.Length; i++)
        {
            if (planners[i] == null) continue;
            var available = planners[i].Available(token);
            if (available == null) { error = $"{i + 1}P: DX search limit reached"; return null; }
            if (Array.IndexOf(available, true) < 0)
            {
                error = $"{i + 1}P: no matching result";
                return new DxDomain(Array.Empty<int>());
            }
            if (common == null) common = available;
            else for (int dx = 0; dx < common.Length; dx++) common[dx] &= dx < available.Length && available[dx];
        }
        var points = new List<int>();
        if (common != null)
            for (int dx = 0; dx < common.Length; dx++)
                if (common[dx]) points.Add(dx);
        if (points.Count == 0) error = "No shared DX score";
        return new DxDomain(points.ToArray());
    }

    public int? Pick(int low, int high, Random random)
    {
        int start = Array.BinarySearch(scores, low);
        if (start < 0) start = ~start;
        int end = Array.BinarySearch(scores, high);
        end = end < 0 ? ~end : end + 1;
        return start < end ? scores[random.Next(start, end)] : null;
    }
}
