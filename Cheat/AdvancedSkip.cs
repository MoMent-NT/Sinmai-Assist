using System;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using MAI2.Util;
using Manager;
using Process;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace SinmaiAssist.Cheat;

// 预览与当前游戏进程绑定，所有游戏对象只在主线程访问。
internal static class AdvancedSkip
{
    private static readonly Random Seeds = new Random();
    private static GameProcess current;
    private static AdvancedTarget? target;
    private static readonly GameScoreList[] active = new GameScoreList[2];
    private static long nextSearch;
    private static bool consumed;
    private static AdvancedChart[] charts;
    private static CancellationTokenSource cancellation;
    private static Task<SearchResult> search;
    private static DxDomain available;
    private static bool boundsOnly;

    private sealed class SearchResult
    {
        public DxDomain Domain;
        public string Error;
        public readonly ScorePlan[] Plans = new ScorePlan[2];
    }

    public static bool Playing => current != null;
    public static bool Busy => Playing && target.HasValue && !consumed && Error == null && !Ready;
    public static bool Ready { get; private set; }
    public static string Error { get; private set; }
    public static bool WaitingForDx => boundsOnly && Error == "Enter a DX score";
    public static int? MaxDx(int player) => charts?[player]?.MaxDx;
    public static string AvailableDx => available?.Description;
    public static string Preview(int player) => Ready ? charts[player]?.Preview : null;

    private static void InvalidatePreview()
    {
        cancellation?.Cancel();
        cancellation?.Dispose();
        cancellation = null;
        search = null;
        Ready = false;
        FastSkip.SkipButton = false;
        Error = null;
    }

    public static void Clear(string error = null)
    {
        InvalidatePreview();
        charts = null;
        available = null;
        Error = error;
        nextSearch = error == null ? 0 : Stopwatch.GetTimestamp() + Stopwatch.Frequency / 4;
    }

    public static void Leave()
    {
        Clear();
        current = null;
        consumed = false;
        Array.Clear(active, 0, active.Length);
    }

    public static void SetTarget(AdvancedTarget? value, bool onlyBounds = false)
    {
        bool sameConstraints = target?.Achievement == value?.Achievement && target?.Combo == value?.Combo &&
            target?.MaxCombo == value?.MaxCombo;
        if (sameConstraints && target?.DxScore == value?.DxScore && target?.DxEnd == value?.DxEnd &&
            boundsOnly == onlyBounds) return;
        if (!sameConstraints) available = null;
        InvalidatePreview();
        target = value;
        boundsOnly = onlyBounds;
        nextSearch = Playing && value.HasValue ? Stopwatch.GetTimestamp() + Stopwatch.Frequency / 8 : 0;
    }

    private static string CheckSession(GameProcess process, MethodInfo isPartyPlay, bool checkSlots)
    {
        var operation = Singleton<OperationManager>.Instance;
        if (operation == null || operation.IsAliveServer)
            return "Offline guest play only";
        if (isPartyPlay == null || (bool)isPartyPlay.Invoke(process, null) || GameManager.IsAdvDemo ||
            GameManager.IsTutorial || GameManager.IsTrialPlay) return "Local play only";

        bool any = false;
        for (int i = 0; i < active.Length; i++)
        {
            var user = Singleton<UserDataManager>.Instance.GetUserData(i);
            bool joined = user != null && (user.IsEntry || user.IsActiveUser);
            if (charts != null && joined != (charts[i] != null)) return "Players changed";
            active[i] = null;
            if (!joined) continue;
            any = true;
            if (!user.IsGuest()) return $"{i + 1}P: guest play only";
            var score = Singleton<GamePlayManager>.Instance.GetGameScore(i);
            if (score == null || !score.IsEnable || score.ScoreTotal == null || score.ScoreTotal._allPerfectScore == 0)
                return $"{i + 1}P: waiting for chart";
            if (score.UserType != UserData.UserIDType.Guest || score.IsTrackSkip || score.IsCourse ||
                score.IsChallenge || score.IsLifeTrackSkip || score.IsKaleidxScope || score.IsExTrack ||
                score.StartLife != 0 || score.SessionInfo.musicId <= 0 || score.SessionInfo.difficulty < 0 ||
                score.SessionInfo.difficulty >= (int)MusicDifficultyID.End)
                return $"{i + 1}P: unsupported chart";
            if (charts != null && !charts[i].Matches(score, checkSlots)) return $"{i + 1}P: chart changed";
            active[i] = score;
        }
        if (!any) return "No active player";
        if (active[0]?.SessionInfo.isUtageCoop == true || active[1]?.SessionInfo.isUtageCoop == true)
        {
            if (active[0] == null || active[1] == null) return "Waiting for both Utage players";
            var left = active[0].SessionInfo;
            var right = active[1].SessionInfo;
            if (!left.isUtageCoop || !right.isUtageCoop || left.musicId != right.musicId ||
                left.difficulty != right.difficulty || active[0].TrackNo != active[1].TrackNo)
                return "Utage chart pair mismatch";
        }
        return null;
    }

    private static void StartSearch(AdvancedChart[] players)
    {
        var planners = new[] { players[0]?.Planner, players[1]?.Planner };
        var goal = target.Value;
        var result = new SearchResult { Domain = available };
        bool onlyBounds = boundsOnly;
        int seed = Seeds.Next();
        cancellation = new CancellationTokenSource();
        var token = cancellation.Token;
        search = Task.Run(() =>
        {
            var rng = new Random(seed);
            int? selected = null;
            if (goal.DxScore.HasValue || onlyBounds)
            {
                result.Domain ??= DxDomain.Compute(planners, token, out result.Error);
                if (result.Error != null) return result;
                if (onlyBounds) { result.Error = "Enter a DX score"; return result; }
                for (int i = 0; i < planners.Length; i++)
                {
                    if (planners[i] == null) continue;
                    string error = goal.DxError(planners[i].MaxDx);
                    if (error == null) continue;
                    result.Error = $"{i + 1}P: {error}";
                    return result;
                }
                selected = result.Domain.Pick(goal.DxScore.Value, goal.DxEnd ?? goal.DxScore.Value, rng);
                if (!selected.HasValue)
                {
                    result.Error = goal.DxEnd.HasValue ? "No reachable DX in range" : "DX score not reachable";
                    return result;
                }
            }
            for (int i = 0; i < planners.Length; i++)
            {
                if (planners[i] == null) continue;
                result.Plans[i] = planners[i].Solve(rng, token, selected);
                if (result.Plans[i] != null) continue;
                string reason = planners[i].LimitReached ? "search limit reached" : "no matching result";
                result.Error = $"{i + 1}P: {reason}";
                break;
            }
            return result;
        }, token);
    }

    public static void Update(GameProcess process, bool playing, MethodInfo isPartyPlay)
    {
        if (!ReferenceEquals(process, current) || !playing)
        {
            if (current != null) Leave();
            if (!playing) return;
            current = process;
        }
        if (consumed || (charts == null && Error != null && Stopwatch.GetTimestamp() < nextSearch)) return;
        string invalid = CheckSession(process, isPartyPlay, false);
        if (invalid != null) { Clear(invalid); return; }
        if (charts == null)
        {
            var players = new AdvancedChart[active.Length];
            for (int i = 0; i < active.Length; i++)
                if (active[i] != null) players[i] = new AdvancedChart(i, active[i]);
            for (int i = 0; i < players.Length; i++)
                if (players[i] != null && !players[i].ValidTotals(players[1 - i]))
                {
                    Clear($"{i + 1}P: chart totals mismatch");
                    return;
                }
            Error = null;
            charts = players;
        }
        if (!target.HasValue || Ready || Error != null || Stopwatch.GetTimestamp() < nextSearch) return;
        if (search == null)
        {
            foreach (var chart in charts)
            {
                if (chart == null) continue;
                string error = target.Value.ChartError(chart.NoteCount);
                if (error == null) continue;
                Error = $"{chart.Player + 1}P: {error}";
                return;
            }
            foreach (var chart in charts) chart?.Prepare(target.Value);
            StartSearch(charts);
            return;
        }
        if (!search.IsCompleted) return;
        var results = search.GetAwaiter().GetResult();
        search = null;
        cancellation.Dispose();
        cancellation = null;
        available = results.Domain;
        Error = results.Error;
        if (Error != null) return;
        foreach (var chart in charts)
        {
            if (chart == null) continue;
            chart.SetPreview(results.Plans[chart.Player], target.Value);
        }
        Ready = true;
    }

    public static AdvancedChart[] Take(GameProcess process, MethodInfo isPartyPlay)
    {
        if (!Ready || !ReferenceEquals(current, process)) return null;
        string error = CheckSession(process, isPartyPlay, true);
        var result = charts;
        Clear(error);
        consumed = error == null;
        return error == null ? result : null;
    }
}
