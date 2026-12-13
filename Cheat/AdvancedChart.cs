using System;
using System.Collections.Generic;
using System.Linq;
using Manager;
using MelonLoader;
using ScoreType = NoteScore.EScoreType;
using Timing = NoteJudge.ETiming;

namespace SinmaiAssist.Cheat;

// 单侧谱面的计分槽位和预览结果。
internal sealed class AdvancedChart
{
    private readonly GameScoreList source;
    private readonly int track, music, difficulty, declaredNotes;
    private readonly string sideFile;
    private readonly int basePoints, bonusPoints;
    private readonly uint scoreBase, scoreBonus;
    public bool Cooperative { get; }
    private readonly (int Index, ScoreType Type, bool Ex)[] slots;
    private readonly Points[][] chart;
    public int NoteCount => slots.Length;
    public int MaxDx => slots.Length * 3;
    public ScorePlanner Planner { get; private set; }
    public readonly int Player;
    public ScorePlan Plan { get; private set; }
    public string Preview { get; private set; }

    private static Timing ToTiming(Hit hit) => hit switch
    {
        Hit.Critical => Timing.Critical,
        Hit.Perfect => Timing.FastPerfect,
        Hit.Perfect2 => Timing.FastPerfect2nd,
        Hit.Great => Timing.FastGreat,
        Hit.Great2 => Timing.FastGreat2nd,
        Hit.Great3 => Timing.FastGreat3rd,
        Hit.Good => Timing.FastGood,
        Hit.Miss => Timing.TooFast,
        _ => throw new ArgumentOutOfRangeException(nameof(hit))
    };

    private static Points[] ReadTable(ScoreType type, bool ex)
    {
        var table = new List<Points>();
        foreach (Hit hit in Enum.GetValues(typeof(Hit)))
        {
            if (ex && hit != Hit.Critical && hit != Hit.Miss) continue;
            var timing = ToTiming(hit);
            int points = (int)NoteScore.GetJudgeScore(timing, type);
            int bonus = type == ScoreType.Break && hit != Hit.Miss
                ? (int)NoteScore.GetJudgeScore(timing, ScoreType.BreakBonus) : 0;
            table.Add(new Points(hit, points, bonus));
        }
        return table.ToArray();
    }

    private static (int Index, ScoreType Type, bool Ex)[] ReadSlots(int player)
    {
        var notes = NotesManager.Instance(player).getReader().GetNoteList();
        var seen = new HashSet<(int, ScoreType)>();
        return notes.Where(n => n.indexNote >= 0 && !n.type.isConnectSlide())
            .Select(n => (Note: n, Type: GamePlayManager.NoteType2ScoreType(n.type)))
            .Where(x => x.Type != ScoreType.End && x.Type != ScoreType.BreakBonus && seen.Add((x.Note.indexNote, x.Type)))
            .OrderBy(x => x.Note.type.isSlide() || x.Note.type.isHold() ? x.Note.end.msec : x.Note.time.msec)
            .Select(x => (x.Note.indexNote, x.Type, x.Note.type.isEx())).ToArray();
    }

    public AdvancedChart(int player, GameScoreList score)
    {
        Player = player;
        source = score;
        track = score.TrackNo;
        music = score.SessionInfo.musicId;
        difficulty = score.SessionInfo.difficulty;
        declaredNotes = score.SessionInfo.notesData?.maxNotes ?? 0;
        sideFile = score.SessionInfo.dPScoreFilePathAdd;
        Cooperative = score.SessionInfo.isUtageCoop;
        scoreBase = score.ScoreTotal._allPerfectScore;
        scoreBonus = score.ScoreTotal._breakBonusScore;
        slots = ReadSlots(player);
        var tables = new Dictionary<(ScoreType, bool), Points[]>();
        chart = new Points[slots.Length][];
        for (int i = 0; i < slots.Length; i++)
        {
            var key = (slots[i].Type, slots[i].Ex);
            if (!tables.TryGetValue(key, out var table))
                tables.Add(key, table = ReadTable(key.Type, key.Ex));
            chart[i] = table;
        }
        basePoints = chart.Sum(t => t[0].Base);
        bonusPoints = chart.Sum(t => t[0].Bonus);
    }

    // 分谱的曲目资料可记录双侧合计，判定和 DX 上限始终按本侧计算。
    public bool ValidTotals(AdvancedChart other)
    {
        if (NoteCount == 0 || basePoints == 0) return false;
        bool localScore = scoreBase == basePoints && scoreBonus == bonusPoints;
        bool localCount = declaredNotes == 0 || declaredNotes == NoteCount;
        if (Cooperative)
        {
            if (other == null || !other.Cooperative) return false;
            if (!localCount && declaredNotes != NoteCount + other.NoteCount) return false;
            return localScore || scoreBase == basePoints + other.basePoints && scoreBonus == bonusPoints + other.bonusPoints;
        }
        bool singleSide = sideFile == "_L.ma2" || sideFile == "_R.ma2";
        return localScore && (localCount || singleSide && declaredNotes > NoteCount);
    }

    public void Prepare(AdvancedTarget target)
    {
        Planner = new ScorePlanner(chart, target, GameManager.ConvAchiveDecimalToInt);
    }

    public bool Matches(GameScoreList score, bool checkSlots) =>
        ReferenceEquals(score, source) && score.TrackNo == track && score.SessionInfo.musicId == music &&
        score.SessionInfo.difficulty == difficulty && score.SessionInfo.isUtageCoop == Cooperative &&
        score.SessionInfo.dPScoreFilePathAdd == sideFile && (score.SessionInfo.notesData?.maxNotes ?? 0) == declaredNotes &&
        score.ScoreTotal._allPerfectScore == scoreBase && score.ScoreTotal._breakBonusScore == scoreBonus &&
        (!checkSlots || slots.SequenceEqual(ReadSlots(Player)));

    public void SetPreview(ScorePlan plan, AdvancedTarget target)
    {
        Plan = plan;
        int units = GameManager.ConvAchiveDecimalToInt(plan.Achievement);
        string delta = target.Achievement.HasValue
            ? $"  {(units - target.Achievement.Value) / 10000m:+0.0000;-0.0000;0.0000}" : "";
        string miss = plan.Combo == Medal.None ? $"   Miss {plan.Hits.Count(h => h == Hit.Miss)}" : "";
        Preview = $"{Player + 1}P   {units / 10000m:F4}%{delta}   {AdvancedTarget.Label(plan.Combo)}{miss}\n" +
            $"       DX   {plan.Dx} / {MaxDx}    Max Combo {plan.MaxCombo}";
    }

    public void Apply(GameScoreList score)
    {
        foreach (NoteData note in NotesManager.Instance(Player).getReader().GetNoteList())
            if (note.type.isConnectSlide()) note.isJudged = true;

        for (int i = 0; i < slots.Length; i++)
        {
            var slot = slots[i];
            var timing = ToTiming(Plan.Hits[i]);
            score.SetResult(slot.Index, slot.Type, timing);
            if (slot.Type == ScoreType.Break && Plan.Hits[i] != Hit.Miss)
                score.SetResult(slot.Index, ScoreType.BreakBonus, timing);
        }
        score.CalcUpdate();
        if (Cooperative && scoreBase != basePoints) return;
        int actual = GameManager.ConvAchiveDecimalToInt(score.GetAchivement());
        int expected = GameManager.ConvAchiveDecimalToInt(Plan.Achievement);
        if (actual != expected || score.DxScore != Plan.Dx || score.MaxCombo != Plan.MaxCombo)
            MelonLogger.Warning($"Advanced {Player + 1}P: expected {expected / 10000m:F4}% DX {Plan.Dx} Max Combo {Plan.MaxCombo}, actual {actual / 10000m:F4}% DX {score.DxScore} Max Combo {score.MaxCombo}");
    }
}
