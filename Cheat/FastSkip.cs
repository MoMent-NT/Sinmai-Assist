using HarmonyLib;
using MAI2.Util;
using Manager;
using Manager.UserDatas;
using MelonLoader;
using Monitor;
using Process;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace SinmaiAssist.Cheat;

internal class FastSkip
{
    private enum GameSequence
    {
        Init, Sync, Start, StartWait, Play, PlayEnd, Result, ResultEnd, FinalWait, Release
    }

    internal enum SkipMode { Default, Custom, Advanced }
    public static SkipMode Mode { get; private set; }
    public static bool SkipButton = false;
    public static bool Force1Miss = false;
    public static int CustomAchivement = 0;
    
    private static bool _isSkip = false;
    private static bool _Miss = false;

    public static void SelectMode(SkipMode mode)
    {
        if (mode == Mode) return;
        AdvancedSkip.Leave();
        Mode = mode;
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(GameProcess), "OnRelease")]
    public static void EndTrack() => AdvancedSkip.Leave();

    private static bool MarkConnectSlideJudged(NoteData note)
    {
        if (!note.type.isConnectSlide()) return false;

        note.isJudged = true;
        return true;
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(GameProcess), "OnUpdate")]
    public static void Skip(GameProcess __instance)
    {
        bool clicked = SkipButton;
        SkipButton = false;
        bool advanced = Mode == SkipMode.Advanced;
        bool pausedForSkip = false;
        try
        {
            System.Type processBaseType = typeof(GameProcess).BaseType;
            GameSequence _sequence = (GameSequence)typeof(GameProcess).GetField("_sequence", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(__instance);
            var UpdateSubbMonitorDataMethod = typeof(GameProcess).GetMethod("UpdateSubbMonitorData", BindingFlags.NonPublic | BindingFlags.Instance);
            var SetReleaseMethod = typeof(GameProcess).GetMethod("SetRelease", BindingFlags.NonPublic | BindingFlags.Instance);
            var IsPartyPlayMethod = typeof(GameProcess).GetMethod("IsPartyPlay", BindingFlags.NonPublic | BindingFlags.Instance);
            if (advanced)
            {
                bool wasReady = AdvancedSkip.Ready;
                AdvancedSkip.Update(__instance, _sequence == GameSequence.Play && !GameManager.IsNoteCheckMode, IsPartyPlayMethod);
                if (!wasReady || !AdvancedSkip.Ready) return;
            }
            var containerField = processBaseType.GetField("container", BindingFlags.NonPublic | BindingFlags.Instance);
            ProcessDataContainer container = (ProcessDataContainer)containerField.GetValue(__instance);
            if (_sequence >= GameSequence.Play && _sequence < GameSequence.Release && !GameManager.IsNoteCheckMode)
            {
                _isSkip = false;
                if (DebugInput.GetKeyDown(KeyCode.Space) || clicked)
                {
                    _isSkip = true;
                    GameMonitor[] monitors = (GameMonitor[])typeof(GameProcess).GetField("_monitors", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(__instance);
                    AdvancedChart[] plans = null;
                    if (advanced)
                    {
                        plans = AdvancedSkip.Take(__instance, IsPartyPlayMethod);
                        if (plans == null) return;
                        if (monitors == null || monitors.Length > plans.Length ||
                            plans.Any(p => p != null && (p.Player >= monitors.Length || monitors[p.Player] == null)) ||
                            UpdateSubbMonitorDataMethod == null || SetReleaseMethod == null || container == null)
                        {
                            AdvancedSkip.Clear("Game not ready");
                            return;
                        }
                    }
                    if (Mode == SkipMode.Custom || advanced)
                    {
                        for (int i = 0; i < monitors.Length; i++)
                        {
                            if (advanced && plans[i] == null) continue;
                            monitors[i].Seek(0);
                        }
                        NotesManager.StartPlay(0);
                        NotesManager.Pause(true);
                        pausedForSkip = advanced;
                        bool IsPartyPlay = !advanced && (bool)IsPartyPlayMethod.Invoke(__instance, null);
                        Singleton<GamePlayManager>.Instance.Initialize(IsPartyPlay);
                        uint maxCombo = 0u;
                        for (int i = 0; i < monitors.Length; i++)
                        {
                            if (advanced ? plans[i] != null : Singleton<UserDataManager>.Instance.GetUserData(i).IsEntry)
                            {
                                if (advanced) plans[i].Apply(Singleton<GamePlayManager>.Instance.GetGameScore(i));
                                else monitors[i].ForceAchivement(CustomAchivement, 0);
                                maxCombo += Singleton<GamePlayManager>.Instance.GetGameScore(i).MaxCombo;
                            }
                        }
                        if (advanced && plans[0]?.Cooperative == true)
                        {
                            var left = Singleton<GamePlayManager>.Instance.GetGameScore(0);
                            var right = Singleton<GamePlayManager>.Instance.GetGameScore(1);
                            left.CalcUpdateUtageSpecial(right);
                            right.CalcUpdateUtageSpecial(left);
                        }
                        GameScoreList gameScore = advanced ? null : Singleton<GamePlayManager>.Instance.GetGameScore(2);
                        if (gameScore != null && gameScore.IsEnable && !gameScore.IsHuman())
                        {
                            for (int i = 0; i < 2; i++)
                            {
                                if (Singleton<UserDataManager>.Instance.GetUserData(i).IsEntry && GameManager.SelectGhostID[i] != GhostManager.GhostTarget.End)
                                {
                                    UserGhost ghostToEnum = Singleton<GhostManager>.Instance.GetGhostToEnum(GameManager.SelectGhostID[i]);
                                    gameScore.SetForceAchivement_Battle((float)GameManager.ConvAchiveIntToDecimal(ghostToEnum.Achievement));
                                    break;
                                }
                            }
                        }
                        for (int i = 0; i < monitors.Length; i++)
                        {
                            if (advanced ? plans[i] != null : Singleton<UserDataManager>.Instance.GetUserData(i).IsEntry)
                            {
                                Singleton<GamePlayManager>.Instance.GetGameScore(i).SetChain(maxCombo);
                            }
                        }
                    }
                    if (_isSkip)
                    {
                        for (int i = 0; i < monitors.Length; i++)
                        {
                            if (advanced ? plans[i] != null : Singleton<UserDataManager>.Instance.GetUserData(i).IsEntry)
                            {
                                UpdateSubbMonitorDataMethod.Invoke(__instance, new object[] { i });
                                Message[] message = (Message[])typeof(GameProcess).GetField("_message", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(__instance);
                                container.processManager.SendMessage(message[i]);
                                Singleton<GamePlayManager>.Instance.SetSyncResult(i);
                            }
                        }
                        SetReleaseMethod.Invoke(__instance, null);
                        pausedForSkip = false;
                    }
                }
            }
        }
        catch (Exception e)
        {
            if (advanced) AdvancedSkip.Clear(e is InvalidOperationException ? e.Message : "Advanced failed; check the log");
            MelonLogger.Error(e);
        }
        finally
        {
            if (pausedForSkip) NotesManager.Pause(false);
        }
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(GameScoreList), "SetForceAchivement")]
    public static bool SetForceAchivement(int achivement, int dxscore, GameScoreList __instance)
    {
        _Miss = false;
        decimal targetAchive = achivement;
        if (targetAchive >= 100.0m && targetAchive <= 100.4m) targetAchive = 100.3m;

        int monitorIndex = (int)typeof(GameScoreList).GetField("_monitorIndex", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(__instance);
        NoteDataList noteList = NotesManager.Instance(monitorIndex).getReader().GetNoteList();
        HashSet<string> judgedSlots = new HashSet<string>();
        List<(NoteData note, NoteScore.EScoreType scoreType, NoteJudge.ETiming timing)> judgments = new List<(NoteData, NoteScore.EScoreType, NoteJudge.ETiming)>();

        // 101满分路径
        if (targetAchive >= 101.0m)
        {
            bool forcedMiss = false;
            foreach (NoteData note in noteList)
            {
                if (MarkConnectSlideJudged(note)) continue;
                if (note.indexNote < 0) continue;
                NoteScore.EScoreType st = GamePlayManager.NoteType2ScoreType(note.type);

                // 每个note的每个槽位只判定一次
                if (!judgedSlots.Add(note.indexNote + "_" + st)) continue;
                
                NoteJudge.ETiming timing = NoteJudge.ETiming.Critical;
                if (Force1Miss && !forcedMiss && st != NoteScore.EScoreType.End)
                {
                    timing = NoteJudge.ETiming.TooFast;
                    forcedMiss = true;
                    _Miss = true;
                }

                judgments.Add((note, st, timing));
            }
        }
        else
        {
            // 非满分路径
            decimal factor = targetAchive / 100.0m;
            long budgetBase;
            long budgetBonus;
            if (targetAchive > 100.0m)
            {
                budgetBase = (long)((decimal)__instance.ScoreTotal._allPerfectScore * ((targetAchive - 1.0m) * 0.01m));
                budgetBonus = __instance.ScoreTotal._breakBonusScore;
            }
            else
            {
                budgetBase = (long)((decimal)__instance.ScoreTotal._allPerfectScore * factor);
                budgetBonus = (long)((decimal)__instance.ScoreTotal._breakBonusScore * factor);
            }

            NoteJudge.ETiming[] NoteArray = new NoteJudge.ETiming[7] {
                NoteJudge.ETiming.Critical, NoteJudge.ETiming.FastGreat, NoteJudge.ETiming.FastGreat2nd,
                NoteJudge.ETiming.LateGreat, NoteJudge.ETiming.LateGreat2nd, NoteJudge.ETiming.LateGreat3rd, NoteJudge.ETiming.LateGood
            };

            bool forcedMissInBudgetPath = false;
            foreach (NoteData note in noteList)
            {
                if (MarkConnectSlideJudged(note)) continue;
                if (note.indexNote < 0) continue;
                NoteScore.EScoreType st = GamePlayManager.NoteType2ScoreType(note.type);
                if (!judgedSlots.Add(note.indexNote + "_" + st)) continue;

                if (st == NoteScore.EScoreType.End) {
                    judgments.Add((note, st, NoteJudge.ETiming.Critical));
                    continue;
                }

                if (Force1Miss && !forcedMissInBudgetPath)
                {
                    judgments.Add((note, st, NoteJudge.ETiming.TooFast));
                    forcedMissInBudgetPath = true;
                    _Miss = true;
                    continue;
                }

                bool flag = false;
                foreach (NoteJudge.ETiming eTiming in NoteArray) {
                    long cBase = NoteScore.GetJudgeScore(eTiming, st);
                    long cBonus = (st == NoteScore.EScoreType.Break) ? NoteScore.GetJudgeScore(eTiming, NoteScore.EScoreType.BreakBonus) : 0;
                    if (budgetBase >= cBase && budgetBonus >= cBonus) {
                        budgetBase -= cBase; budgetBonus -= cBonus;
                        judgments.Add((note, st, eTiming));
                        flag = true; break;
                    }
                }
                if (!flag) { judgments.Add((note, st, NoteJudge.ETiming.TooFast)); _Miss = true; }
            }
        }

        // 判定分配保持原顺序，结算按时间提交；同一时刻由 OrderBy 保留原顺序。
        foreach (var judgment in judgments.OrderBy(result =>
                     result.note.type.isSlide() || result.note.type.isHold() ? result.note.end.msec : result.note.time.msec))
        {
            __instance.SetResult(judgment.note.indexNote, judgment.scoreType, judgment.timing);
            if (judgment.scoreType == NoteScore.EScoreType.Break && judgment.timing != NoteJudge.ETiming.TooFast)
            {
                __instance.SetResult(judgment.note.indexNote, NoteScore.EScoreType.BreakBonus, judgment.timing);
            }
        }
        return false;
    }
}
