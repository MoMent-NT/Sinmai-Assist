using MAI2.Util;
using Manager;
using MelonLoader;
using Process;
using SinmaiAssist.Cheat;
using SinmaiAssist.GUI;
using UnityEngine;
using Kind = NoteScore.EScoreType;

internal static class FlowTests
{
    private static void Draw(string click = null, string input = null, int? field = null)
    {
        GUILayout.Labels.Clear();
        GUILayout.Fields.Clear();
        GUILayout.Enabled.Clear();
        GUILayout.Click = click;
        GUILayout.Input = input;
        GUILayout.InputIndex = field;
        FastSkipPanel.OnGUI();
        GUILayout.Click = null;
        GUILayout.Input = null;
        GUILayout.InputIndex = null;
    }

    private static void Tick(GameProcess process, bool space = false)
    {
        DebugInput.Space = space;
        try { FastSkip.Skip(process); }
        finally { DebugInput.Space = false; }
    }

    private static void Preview(GameProcess process, string expectedError = null)
    {
        if (!SpinWait.SpinUntil(() =>
            {
                Tick(process);
                return expectedError == null ? AdvancedSkip.Ready :
                    !AdvancedSkip.Ready && AdvancedSkip.Error?.Contains(expectedError) == true;
            }, 3000))
            throw new TimeoutException($"Expected {expectedError ?? "automatic preview"}; got {AdvancedSkip.Error}");
        Draw();
    }

    private static GameScoreList Chart(int player, int count, bool includeBreak = true)
    {
        var score = new GameScoreList();
        score.SessionInfo.difficulty = 3 + player;
        score.SessionInfo.maxNotes = count;
        var list = NotesManager.Instance(player).Notes = new NoteDataList();
        for (int i = 0; i < count; i++)
        {
            var type = i == 0 ? Kind.Hold : i == count - 1 && includeBreak ? Kind.Break : Kind.Tap;
            list.Add(new NoteData(i, type, i * 10, i == 0 ? 25 : i * 10, ex:i == 3));
            score.ScoreTotal._allPerfectScore += NoteScore.GetJudgeScore(NoteJudge.ETiming.Critical, type);
            if (type == Kind.Break) score.ScoreTotal._breakBonusScore += 100;
        }
        list.Add(list[1]);
        list.Add(new NoteData(-1, Kind.Slide, 5, 10, connect:true));
        Singleton<GamePlayManager>.Instance.Scores[player] = score;
        return score;
    }

    public static void Run(Action<bool, string> check)
    {
        var process = new GameProcess();
        var users = Singleton<UserDataManager>.Instance.Users;
        var network = Singleton<OperationManager>.Instance;
        var game = Singleton<GamePlayManager>.Instance;
        var p1 = Chart(0, 1000);
        var p2 = Chart(1, 800);
        Draw("Advanced");
        check(GUILayout.Toggles["Achievement"] && !GUILayout.Toggles["DX Score"] && !GUILayout.Toggles["Combo"], "Defaults");
        check(!GUILayout.Toggles["Max Combo"] && GUILayout.Fields.SequenceEqual(new[]{"101.0000", "", ""}), "Default field values");
        check(GUILayout.Labels.Contains("/ -"), "No denominator before chart entry");
        check(!GUILayout.Enabled.ContainsKey("Preview") && !GUILayout.Enabled["Skip"] && GUI.enabled, "No chart, no preview button");
        Draw(input:"99.");
        Draw(input:"99.5");
        Draw();
        check(GUILayout.Fields[0] == "99.5", "Keep text unchanged while editing");
        GUI.FocusControl(null);
        Draw();
        Draw();
        check(GUILayout.Fields[0] == "99.5000", "Pad fractional ACC after focus leaves");
        foreach (var key in new[] { KeyCode.Return, KeyCode.KeypadEnter })
        {
            Draw(input:"101");
            Event.current = new Event { type = EventType.KeyDown, keyCode = key };
            Draw();
            Event.current = new Event();
            Draw();
            check(GUILayout.Fields[0] == "101.0000" && GUI.Focus == null, "Pad integer ACC on Enter");
        }
        Tick(process, true);
        Draw();
        check(GUILayout.Labels.Contains("/ 3000") && AdvancedSkip.MaxDx(1) == null, "Max before preview, DX disabled");
        Preview(process);
        string initial = AdvancedSkip.Preview(0);
        check(initial.Contains("101.0000%") && initial.Contains("AP+"), "Automatic preview on track start");
        for (int i=0; i<20; i++) { Draw(); Tick(process); }
        check(ReferenceEquals(initial, AdvancedSkip.Preview(0)), "No reroll on repaint");
        Draw("Combo");
        check(GUILayout.Labels.Any(s => s.Contains("None requires a Miss")) && !GUILayout.Enabled["Skip"], "Combo initially selects None");
        Draw("Combo");
        Preview(process);
        check(AdvancedSkip.Preview(0).Contains("AP+") && !AdvancedSkip.Preview(0).Contains("Miss"), "Disabled None does not constrain ACC");
        Draw("DX Score");
        Preview(process, "Enter a DX score");
        check(GUILayout.Labels.Contains("Available DX: 2002 - 3000") && !GUILayout.Enabled["Skip"], "ACC domain before DX is entered");
        Draw(input:"2001", field:1);
        Preview(process, "DX score not reachable");
        check(AdvancedSkip.AvailableDx == "2002 - 3000" && !GUILayout.Enabled["Skip"], "ACC domain independent of DX");
        Tick(process, true);
        Draw(input:"", field:1);
        Draw("DX Score");
        Draw("Achievement");
        check(!AdvancedSkip.Busy && !AdvancedSkip.Ready && !GUILayout.Enabled["Skip"], "All disabled");
        Draw("DX Score");
        check(!GUILayout.Enabled["Skip"] && GUILayout.Labels.Contains("/ 3000"), "Blank DX keeps maximum");
        Draw(input:"95.20");
        check(!GUILayout.Enabled["Skip"] && GUILayout.Labels.Contains("/ 3000"), "Fraction rejected, maximum still visible");
        Draw(input:"2856");
        Preview(process);
        check(AdvancedSkip.Preview(0).Contains("DX   2856 / 3000"), "Solo raw DX points");
        p1 = Chart(0, 700);
        Tick(process,true);
        Preview(process,"1P: DX 2856 exceeds max 2100");
        check(GUILayout.Fields[1] == "2856" && GUILayout.Labels.Contains("/ 2100") && !GUILayout.Enabled["Skip"], "Changed chart preserves target, blocks excess");
        p1 = Chart(0, 1000);
        Preview(process);
        check(AdvancedSkip.Preview(0).Contains("2856 / 3000"), "Automatic recovery without editing target");
        Draw("DX Score");
        Draw("Skip");
        Tick(process, true);
        Draw("Achievement", "101.01");
        check(!AdvancedSkip.Busy && !GUILayout.Enabled["Skip"], "Invalid achievement");
        Draw(input:"101");
        Preview(process);
        check(AdvancedSkip.Ready && AdvancedSkip.Preview(1) == null && GUILayout.Enabled["Skip"], "Solo preview");
        check(!NotesManager.Instance(0).Notes.Last().isJudged && p1.Judgments.Count == 0, "Preview did not judge notes");
        Draw(input:"100.9999");
        check(!AdvancedSkip.Ready && !GUILayout.Enabled["Skip"], "Edited target invalidates preview");
        Tick(process, true);
        Preview(process);
        check(AdvancedSkip.Preview(0)?.Contains("+0.0001") == true, "Visible nearest delta");
        users[1].IsEntry = true;
        Tick(process, true);
        check(!AdvancedSkip.Ready && AdvancedSkip.Error == "Players changed", "Player joined");
        Preview(process);
        check(AdvancedSkip.Preview(1) != null, "Automatic preview after 2P joins");
        Draw(input:"101");
        Draw("DX Score");
        Preview(process, "2P: DX 2856 exceeds max 2400");
        check(GUILayout.Labels.Contains("1P / 3000\n2P / 2400") && !GUILayout.Enabled["Skip"], "Two maxima visible on overflow");
        Tick(process, true);
        Draw("Achievement", "2285");
        Draw("Achievement");
        Draw("Combo");
        Draw("AP+");
        Preview(process);
        check(AdvancedSkip.Preview(0)?.Contains("DX   2285 / 3000") == true && AdvancedSkip.Preview(1)?.Contains("DX   2285 / 2400") == true, "One exact score on different charts");
        check(AdvancedSkip.AvailableDx == "2002 - 2400", "Shared ACC domain intersection");
        check(GUILayout.Labels.Contains("1P / 1000\n2P / 800"), "Separate maximum combo limits");
        Draw("Range");
        check(!AdvancedSkip.Ready && !GUILayout.Enabled["Skip"] && GUILayout.Fields.Count == 4, "Changing mode discards fixed preview");
        Draw(input:"2090", field:1);
        Draw(input:"2000", field:2);
        check(!GUILayout.Enabled["Skip"] && GUILayout.Labels.Any(s => s.Contains("minimum exceeds")), "Range reversed");
        Draw(input:"1500", field:1);
        Preview(process, "No reachable DX in range");
        Tick(process,true);
        Draw(input:"2002", field:2);
        Preview(process);
        check(AdvancedSkip.Preview(0).Contains("DX   2002 / 3000") && AdvancedSkip.Preview(1).Contains("DX   2002 / 2400"), "Only valid endpoint selected");
        Draw(input:"2400", field:2);
        check(!AdvancedSkip.Ready && !GUILayout.Enabled["Skip"], "Changing upper bound clears both previews");
        Preview(process);
        string rolled = AdvancedSkip.Preview(0);
        int sharedDx = int.Parse(rolled.Split("DX   ")[1].Split(' ')[0]);
        check(sharedDx is >= 2002 and <= 2400 && AdvancedSkip.Preview(1).Contains($"DX   {sharedDx} / 2400"), "Shared random draw");
        for (int i = 0; i < 15; i++) { Draw(); Tick(process); }
        check(ReferenceEquals(rolled, AdvancedSkip.Preview(0)), "Range preview stable through repaints");
        Draw("Fixed");
        check(GUILayout.Fields[1] == "2285", "Fixed input survives switching");
        Draw("Max Combo", "600", field:2);
        Preview(process, "1P: AP+ requires Max Combo 1000");
        check(!GUILayout.Enabled["Skip"] && AdvancedSkip.AvailableDx == null, "Max Combo conflict clears range");
        Tick(process, true);
        Draw(input:"1000", field:2);
        Preview(process, "2P: Max Combo exceeds 800");
        check(AdvancedSkip.Preview(0) == null && AdvancedSkip.Preview(1) == null && !GUILayout.Enabled["Skip"], "Both previews blocked by second player");
        Draw(input:"600", field:2);
        Draw("Max Combo");
        Preview(process);
        check(AdvancedSkip.AvailableDx == "2002 - 2400" && GUILayout.Enabled["Skip"], "Domain restored after conflict");
        Draw(input:"bad", field:1);
        check(!AdvancedSkip.Ready && AdvancedSkip.Preview(0) == null && !GUILayout.Enabled["Skip"] &&
            AdvancedSkip.AvailableDx == "2002 - 2400", "Invalid DX invalidates only the preview");
        Tick(process, true);
        Draw(input:"2285", field:1);
        Preview(process);
        Draw(input:"bad", field:0);
        check(!AdvancedSkip.Ready && AdvancedSkip.AvailableDx == null && !GUILayout.Enabled["Skip"], "Invalid ACC invalidates the domain");
        Tick(process, true);
        Draw(input:"101", field:0);
        Preview(process);
        p2.SessionInfo.difficulty = 2;
        Tick(process,true);
        check(!AdvancedSkip.Ready && AdvancedSkip.Error.Contains("chart changed"), "Changed difficulty");
        Preview(process);
        network.IsAliveServer = true;
        Tick(process,true);
        check(!AdvancedSkip.Ready && AdvancedSkip.Error.Contains("Offline"), "Online at execution");
        network.IsAliveServer = false;
        network.IsAliveAimeServer = true;
        network.Offline = false;
        Preview(process);
        check(AdvancedSkip.Ready, "Card reader state does not exclude local guests");
        network.IsAliveAimeServer = false;
        network.Offline = true;
        users[1].Guest = false;
        Preview(process, "2P: guest");
        check(!AdvancedSkip.Ready && AdvancedSkip.Error.Contains("2P"), "Non-guest 2P");
        users[1].Guest = true;
        p2.UserType = UserData.UserIDType.Ghost;
        Preview(process, "2P: unsupported");
        p2.UserType = UserData.UserIDType.Guest;
        process.Party = true;
        Preview(process, "Local play only");
        check(!AdvancedSkip.Ready, "Party play");
        process.Party = false;
        p2.IsChallenge = true;
        Preview(process, "2P: unsupported");
        check(!AdvancedSkip.Ready, "Unsupported play");
        p2 = Chart(1, 800, false);
        Preview(process, "2P: no matching");
        check(!AdvancedSkip.Ready && AdvancedSkip.Error.Contains("2P: no matching"), "2P impossible");
        Draw("Skip");
        Tick(process,true);
        p2 = Chart(1,800);
        Preview(process);
        NotesManager.Instance(1).Notes[10].indexNote = 820;
        Tick(process, true);
        check(!AdvancedSkip.Ready && AdvancedSkip.Error.Contains("chart changed"), "Changed slots");
        NotesManager.Instance(1).Notes[10].indexNote = 10;
        check(game.Resets == 0 && process.Seeks == 0 && process.Releases == 0 && process.Messages == 0, "Rejected requests have no side effects");
        Preview(process);
        Draw("Skip");
        Draw();
        Tick(process);
        Tick(process,true);
        check(game.Resets == 1 && process.Seeks == 2 && process.Releases == 1 && process.Messages == 2 && game.Syncs == 2, "One click, one settlement");
        check(p1.DxScore == 2285 && p2.DxScore == 2285 && p1.GetAchivement() == 101 && p2.GetAchivement() == 101, "Preview matches results");
        check(p1.MaxCombo == 1000 && p2.MaxCombo == 800, "BREAK bonus excluded from Max Combo");
        check(p1.Judgments.Count == 1001 && p1.Judgments.Last().Type == Kind.BreakBonus && NotesManager.Instance(0).Notes.Last().isJudged, "BREAK and connected slides");
        check(p1.Judgments.Take(3).Select(j => j.Index).SequenceEqual(new[]{1,2,0}), "Hold end order");
        check(p1.Judgments.Single(j => j.Index == 3).Timing == NoteJudge.ETiming.Critical, "EX restriction");
        FastSkip.EndTrack();
        check(!AdvancedSkip.Playing && !AdvancedSkip.Ready && AdvancedSkip.MaxDx(0) == null && AdvancedSkip.MaxDx(1) == null, "Release clears preview and maxima");
        process = new GameProcess();
        Tick(process);
        users[1].IsEntry = false;
        Draw("DX Score");
        Preview(process);
        string fixedPreview = AdvancedSkip.Preview(0);
        Tick(process,true);
        check(process.Releases == 1 && fixedPreview.Contains($"{p1.DxScore} / 3000"), "Random DX stable until execution");
        Tick(process, true);
        check(!AdvancedSkip.Busy && !AdvancedSkip.Ready && process.Releases == 1, "No repeat after settlement");
        FastSkip.EndTrack();
        Tick(process);
        Draw("Default");
        check(!AdvancedSkip.Busy && !AdvancedSkip.Playing && !AdvancedSkip.Ready, "Changing modes cancels search");
        Draw("Skip");
        Tick(process);
        check(process.Releases == 2 && process.Forced == 0, "Default still skips");
        Draw("Custom", "99");
        Draw("Skip");
        Tick(process);
        check(process.Releases == 3 && process.Forced == 1 && FastSkip.CustomAchivement == 99, "Custom path");
        Draw("Advanced");
        Tick(process);
        Preview(process);
        process.Finish();
        Tick(process,true);
        check(process.Releases == 3 && !AdvancedSkip.Ready, "Play ended");
        process = new GameProcess();
        users[0] = null;
        users[1].IsEntry = true;
        game.Scores = [p1, p2];
        Tick(process);
        Preview(process);
        check(AdvancedSkip.Preview(0) == null && AdvancedSkip.Preview(1)?.Contains("/ 2400") == true, "2P only preview");
        Tick(process, true);
        check(process.Seeks == 1 && process.Releases == 1 && process.Messages == 1 &&
            p1.Judgments.Count == 0 && p2.Judgments.Count == 801, "2P only settlement without ghost or 1P data");
        FastSkip.EndTrack();
        process = new GameProcess();
        users[1].IsEntry = false;
        users[1].IsActiveUser = true;
        Draw("None");
        Tick(process, true);
        check(!GUILayout.Enabled["Skip"] && GUILayout.Labels.Any(s => s.Contains("requires a Miss")), "None and ACC 101 conflict");
        Draw("Achievement");
        Draw("DX Score", "2398");
        Preview(process, "2P: Miss requires DX <= 2397");
        check(!GUILayout.Enabled["Skip"] && GUILayout.Labels.Contains("/ 2400"), "None DX conflict");
        Draw(input:"2160");
        Preview(process);
        check(AdvancedSkip.Preview(1).Contains("None   Miss ") && AdvancedSkip.Preview(1).Contains("DX   2160 / 2400"), "Active guest only, None and exact DX");
        Draw("Skip");
        Tick(process);
        check(process.Releases == 1 && p2.DxScore == 2160 && p2.Judgments.Any(j => j.Timing == NoteJudge.ETiming.TooFast), "Actual miss and exact DX");
        FastSkip.EndTrack();
        process = new GameProcess();
        users[0] = new UserData { IsEntry = true };
        Draw("Range");
        Draw(input:"2100", field:1);
        Draw(input:"2180", field:2);
        Draw("Max Combo", "600", field:3);
        Preview(process);
        check(AdvancedSkip.Preview(0).Contains("Max Combo 600") && AdvancedSkip.Preview(1).Contains("Max Combo 600"), "Shared max combo preview");
        string first = AdvancedSkip.Preview(0), second = AdvancedSkip.Preview(1);
        Draw("Skip");
        Tick(process);
        check(process.Releases == 1 && p1.MaxCombo == 600 && p2.MaxCombo == 600, "Longest actual runs match shared target");
        check(p1.DxScore is >= 2100 and <= 2180 && p1.DxScore == p2.DxScore &&
            first.Contains($"DX   {p1.DxScore} /") && second.Contains($"DX   {p2.DxScore} /"), "Settled DX matches shared range preview");
        FastSkip.EndTrack();
        process = new GameProcess();
        Draw("DX Score");
        Draw("Combo");
        Draw(input:"0", field:3);
        Preview(process);
        check(AdvancedSkip.Preview(0).Contains("Max Combo 0") && AdvancedSkip.Preview(1).Contains("Max Combo 0"), "Only Max Combo enabled");
        Tick(process,true);
        check(p1.MaxCombo == 0 && p2.MaxCombo == 0 && p1.DxScore == 0 && p2.DxScore == 0, "Max Combo zero is all misses");
        FastSkip.EndTrack();
        CheckUtage(check);
        CheckUnlocks(check);
        check(MelonLogger.Errors.Count == 0, string.Join("\n", MelonLogger.Errors));
        Console.WriteLine("PASS: simulated panel, two-player preview and settlement, offline guards, legacy modes");
    }

    private static void CheckUtage(Action<bool, string> check)
    {
        var users = Singleton<UserDataManager>.Instance.Users;
        var game = Singleton<GamePlayManager>.Instance;
        users[1] = new UserData();
        Draw("Max Combo");
        Draw("Achievement", "101");
        var process = new GameProcess();
        var single = Chart(0, 348);
        single.SessionInfo.musicId = 100018;
        single.SessionInfo.difficulty = (int)MusicDifficultyID.Strong;
        Preview(process);
        check(AdvancedSkip.MaxDx(0) == 1044 && AdvancedSkip.Preview(0).Contains("101.0000%"), "Single Utage and Strong");
        single.SessionInfo.difficulty = (int)MusicDifficultyID.End;
        Tick(process, true);
        check(process.Seeks == 0 && AdvancedSkip.Error.Contains("unsupported"), "Reject difficulty sentinel");
        single.SessionInfo.difficulty = 0;
        single.SessionInfo.maxNotes++;
        Preview(process, "totals mismatch");
        single.SessionInfo.maxNotes--;
        Preview(process);
        Tick(process, true);
        check(process.Releases == 1 && single.MaxCombo == 348 && single.CoopUpdates == 0, "Single Utage settlement");
        FastSkip.EndTrack();

        process = new GameProcess();
        var left = Chart(0, 644);
        var right = Chart(1, 777);
        foreach (var score in new[] { left, right })
        {
            score.SessionInfo.musicId = 110532;
            score.SessionInfo.difficulty = 0;
            score.SessionInfo.isUtageCoop = true;
            score.SessionInfo.maxNotes = 1421;
        }
        left.SessionInfo.dPScoreFilePathAdd = "_L.ma2";
        right.SessionInfo.dPScoreFilePathAdd = "_R.ma2";
        int resets = game.Resets;
        Preview(process, "both Utage players");
        users[1].IsEntry = true;
        right.SessionInfo.musicId++;
        Preview(process, "pair mismatch");
        right.SessionInfo.musicId--;
        right.SessionInfo.maxNotes--;
        Preview(process, "totals mismatch");
        right.SessionInfo.maxNotes++;
        Draw("DX Score", "1800", field:1);
        Preview(process, "1P: DX 2180 exceeds max 1932");
        check(!GUILayout.Enabled["Skip"] && game.Resets == resets, "Range exceeding the shorter side is rejected");
        Draw("Fixed", "1800", field:1);
        Preview(process);
        check(AdvancedSkip.MaxDx(0) == 1932 && AdvancedSkip.MaxDx(1) == 2331 &&
            AdvancedSkip.AvailableDx == "1556 - 1932", "Separate maxima and shared cooperative DX domain");
        left.SessionInfo.dPScoreFilePathAdd = "_R.ma2";
        Tick(process, true);
        check(AdvancedSkip.Error.Contains("chart changed") && AdvancedSkip.AvailableDx == null, "Side change discards preview");
        left.SessionInfo.dPScoreFilePathAdd = "_L.ma2";
        Preview(process);
        right.ScoreTotal._breakBonusScore++;
        Tick(process, true);
        check(AdvancedSkip.Error.Contains("chart changed") && game.Resets == resets, "Changed totals prevent reset");
        right.ScoreTotal._breakBonusScore--;
        Preview(process);
        Tick(process, true);
        check(process.Releases == 1 && process.Seeks == 2 && left.DxScore == 1800 && right.DxScore == 1800 &&
            left.MaxCombo == 644 && right.MaxCombo == 777, "Cooperative settlement uses both charts");
        check(left.CoopUpdates == 1 && right.CoopUpdates == 1 && left.Partner == right && right.Partner == left,
            "Each cooperative score receives its partner after judgments");
        FastSkip.EndTrack();

        process = new GameProcess();
        Draw("DX Score");
        var local = left.ScoreTotal;
        left.ScoreTotal = new NotesTotal { _allPerfectScore = local._allPerfectScore + right.ScoreTotal._allPerfectScore,
            _breakBonusScore = local._breakBonusScore + right.ScoreTotal._breakBonusScore };
        Preview(process);
        check(AdvancedSkip.MaxDx(0) == 1932 && AdvancedSkip.MaxDx(1) == 2331, "Combined score totals do not double per-side DX");
        FastSkip.EndTrack();
        left.ScoreTotal = local;
        users[0].IsEntry = false;
        right.SessionInfo.isUtageCoop = false;
        process = new GameProcess();
        Preview(process);
        check(AdvancedSkip.MaxDx(0) == null && AdvancedSkip.MaxDx(1) == 2331, "Forced right chart on 2P only");
        right.SessionInfo.dPScoreFilePathAdd = "_L.ma2";
        Tick(process, true);
        check(process.Seeks == 0 && AdvancedSkip.Error.Contains("chart changed"), "Forced side change invalidates equal note counts");
        Preview(process);
        Tick(process, true);
        check(process.Releases == 1 && process.Seeks == 1 && right.CoopUpdates == 1, "Single-side override has no partner update");
        FastSkip.EndTrack();
        Console.WriteLine("PASS: single, cooperative, forced-side Utage and chart changes");
    }

    private static void CheckUnlocks(Action<bool, string> check)
    {
        var users = Singleton<UserDataManager>.Instance.Users;
        users[0] = new UserData { Guest = false };
        users[1] = new UserData { Guest = false };
        void DrawUser(int field, string value, string section = null)
        {
            GUILayout.Labels.Clear();
            GUILayout.Fields.Clear();
            GUILayout.InputIndex = field;
            GUILayout.Input = value;
            GUILayout.Click = section == null ? null : "Add";
            GUILayout.ClickSection = section;
            UserDataPanel.OnGUI();
            GUILayout.Click = GUILayout.ClickSection = GUILayout.Input = null;
            GUILayout.InputIndex = null;
        }
        DrawUser(6, "011878");
        DrawUser(7, "011880", "Batch Unlock");
        check(users.All(u => u.Unlocked.SetEquals([(UserData.MusicUnlock.Base,11878), (UserData.MusicUnlock.Base,11880)])), "Batch excludes only 011879 on both sides");
        check(SinmaiAssist.Utils.GameMessageManager.Messages.All(m => m.EndsWith("Unlocked: 2")), "Batch total excludes 011879");
        DrawUser(5, "011879", "Unlock Music");
        check(users.All(u => u.IsUnlockMusic(UserData.MusicUnlock.Base,11879)), "Direct unlock accepts 011879");
        DrawUser(6, "11879");
        DrawUser(7, "11879", "Batch Unlock");
        check(users.All(u => u.Unlocked.Count == 3) && SinmaiAssist.Utils.GameMessageManager.Messages.All(m => m.EndsWith("Unlocked: 0")), "Batch does not upgrade 11879");
        DrawUser(5, "11879", "Unlock Music");
        check(users.All(u => u.IsUnlockMusic(UserData.MusicUnlock.Master,11879) && u.IsUnlockMusic(UserData.MusicUnlock.ReMaster,11879)), "Direct unlock still upgrades 11879");
    }
}
