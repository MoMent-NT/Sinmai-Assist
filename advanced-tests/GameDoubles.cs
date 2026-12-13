using Manager;
using Monitor;
using UnityEngine;
using Kind = NoteScore.EScoreType;
using Timing = NoteJudge.ETiming;

// 仅测试工程使用的游戏和界面接口。
namespace HarmonyLib
{
    public class HarmonyPatch : Attribute { public HarmonyPatch(Type type, string name) {} }
    public class HarmonyPostfix : Attribute { }
    public class HarmonyPrefix : Attribute { }
}
namespace MelonLoader
{
    public static class MelonLogger
    {
        public static List<string> Errors = new();
        public static void Error(Exception e) => Errors.Add(e.ToString());
        public static void Warning(string text) => Errors.Add(text);
    }
}
namespace MAI2.Util
{
    public static class Singleton<T> where T:new() { public static T Instance = new(); }
}
namespace UnityEngine
{
    public enum KeyCode { Space, Return, KeypadEnter }
    public enum EventType { Repaint, KeyDown }
    public class Event
    {
        public static Event current = new();
        public EventType type;
        public KeyCode keyCode;
    }
    public static class DebugInput
    {
        public static bool Space;
        public static bool GetKeyDown(KeyCode code) => Space;
    }
    public static class GUI
    {
        public static bool enabled = true;
        public static string Next, Focus;
        public static void SetNextControlName(string name) => Next = name;
        public static string GetNameOfFocusedControl() => Focus;
        public static void FocusControl(string name) => Focus = name;
    }
    public class GUIStyle { public GUIStyle(GUIStyle other = null) {} public int fontSize; public float fixedWidth; }
    public static class GUILayout
    {
        public static string Click, Input;
        public static string ClickSection;
        public static int? InputIndex;
        public static readonly Dictionary<string,bool> Enabled = new();
        public static readonly Dictionary<string,bool> Toggles = new();
        public static readonly List<string> Labels = new();
        public static readonly List<string> Fields = new();
        public static int Width(float x) => (int)x;
        public static int Height(float x) => (int)x;
        public static void BeginHorizontal() {}
        public static void EndHorizontal() {}
        public static void Label(string text, GUIStyle style, params int[] options) => Labels.Add(text);
        public static bool Button(string name, GUIStyle style, params int[] options)
        {
            Enabled[name] = GUI.enabled;
            return GUI.enabled && Click == name && (ClickSection == null || Labels.Contains(ClickSection) &&
                Labels.LastOrDefault(s => s is "Unlock Music" or "Batch Unlock" or "MaiMile") == ClickSection);
        }
        public static int Toolbar(int n, string[] names, GUIStyle style, params int[] options) =>
            GUI.enabled && names.Contains(Click) ? Array.IndexOf(names, Click) : n;
        public static bool Toggle(bool value, string name, params int[] options) =>
            Toggles[name] = GUI.enabled && Click == name ? !value : value;
        public static string TextField(string text, params int[] options)
        {
            if (Input != null && GUI.enabled && (!InputIndex.HasValue || Fields.Count == InputIndex))
            {
                GUI.FocusControl(GUI.Next);
                text = Input;
                Input = null;
            }
            GUI.Next = null;
            Fields.Add(text);
            return text;
        }
    }
}
namespace SinmaiAssist
{
    public static class SinmaiAssist { public const uint GameVersion = 26000; }
}
namespace SinmaiAssist.Utils
{
    public static class User { public static void ExportBackupData(long index) => throw new NotSupportedException(); }
    public static class GameMessageManager
    {
        public static readonly string[] Messages = new string[2];
        public static void SendMessage(int index, string message) => Messages[index] = message;
    }
}
namespace SinmaiAssist.GUI
{
    public static class MainGUI
    {
        public static class Style
        {
            public static GUIStyle Button = new(), Title = new(), Text = new(), ErrorMessage = new();
        }
    }
}
namespace Monitor
{
    public class GameMonitor
    {
        public int Seeks, Forced;
        public void Seek(int n) => Seeks++;
        public void ForceAchivement(int value, int dx) => Forced++;
    }
}
namespace Process
{
    public class Message { }
    public class ProcessDataContainer
    {
        public ProcessDataContainer processManager => this;
        public int Messages;
        public void SendMessage(Message msg) => Messages++;
    }
    public class ProcessBase { protected ProcessDataContainer container = new(); }
    public class GameProcess : ProcessBase
    {
        private int _sequence = 4;
        private readonly Message[] _message = [new(), new()];
        private readonly GameMonitor[] _monitors = [new(), new()];
        public int Releases, Updates;
        public bool Party;
        public int Seeks => _monitors.Sum(m => m.Seeks);
        public int Forced => _monitors.Sum(m => m.Forced);
        public int Messages => container.Messages;
        public void Finish() => _sequence = 5;
        public int State => _sequence;
        private bool IsPartyPlay() => Party;
        private void UpdateSubbMonitorData(int player) => Updates++;
        private void SetRelease() => Releases++;
    }
}
public static class NoteJudge
{
    public enum ETiming { TooFast, FastGood, FastGreat3rd, FastGreat2nd, FastGreat, FastPerfect2nd, FastPerfect,
        Critical, LatePerfect, LatePerfect2nd, LateGreat, LateGreat2nd, LateGreat3rd, LateGood, TooLate }
}
public static class NoteScore
{
    public enum EScoreType { Tap, Hold, Slide, Break, Touch, BreakBonus, End }
    public static uint GetJudgeScore(Timing timing, Kind kind)
    {
        int d = Math.Abs((int)timing - 7);
        if (kind == Kind.BreakBonus) return new uint[]{100,75,50,40,40,40,30,0}[d];
        if (kind == Kind.Break) return new uint[]{2500,2500,2500,2000,1500,1250,1000,0}[d];
        uint full = kind switch {Kind.Hold => 1000, Kind.Slide => 1500, _ => 500};
        return d switch {<=2 => full, <=5 => full * 4 / 5, 6 => full / 2, _ => 0};
    }
}
namespace Manager.UserDatas { public class UserGhost { public int Achievement; } }
namespace Manager
{
    public class GhostManager
    {
        public enum GhostTarget { End }
        public UserDatas.UserGhost GetGhostToEnum(GhostTarget target) => new();
    }
    public class OperationManager
    {
        public bool IsAliveServer, IsAliveAimeServer;
        public bool Offline = true;
        public bool IsAimeOffline() => Offline;
    }
    public class UserData
    {
        public enum Collection { Icon = 1, Plate, Title, Partner, Frame }
        public enum MusicUnlock { Base, Master, ReMaster }
        public (string UserName, ulong UserID, int Point) Detail;
        public readonly HashSet<(MusicUnlock Level, int Id)> Unlocked = new();
        public bool IsUnlockMusic(MusicUnlock level, int id) => Unlocked.Contains((level, id));
        public bool AddUnlockMusic(MusicUnlock level, int id) => Unlocked.Add((level, id));
        public bool AddCollections(Collection type, int id, bool isNew) => throw new NotSupportedException();
        public void AddPresentMile(int amount) => throw new NotSupportedException();
        public enum UserIDType { Guest, Exist, Ghost, Npc }
        public bool IsEntry, IsActiveUser, Guest = true;
        public bool IsGuest() => Guest;
    }
    public class UserDataManager
    {
        public UserData[] Users = [new(){IsEntry=true}, new()];
        public UserData GetUserData(long i) => Users[i];
    }
    public class DataManager
    {
        public Dictionary<int,object> GetMusics() => new() { [11878] = new(), [11879] = new(), [11880] = new() };
    }
    public enum MusicDifficultyID { Basic, Advanced, Expert, Master, ReMaster, Strong, End }
    public static class GameManager
    {
        public static bool IsNoteCheckMode, IsAdvDemo, IsTutorial, IsTrialPlay;
        public static GhostManager.GhostTarget[] SelectGhostID = new GhostManager.GhostTarget[2];
        public static decimal ConvAchiveIntToDecimal(int value) => value / 10000m;
        public static int ConvAchiveDecimalToInt(decimal value) => (int)(value * 10000m);
    }
    public record NoteType(Kind Kind, bool Ex=false, bool Connect=false)
    {
        public bool isEx() => Ex;
        public bool isConnectSlide() => Connect;
        public bool isSlide() => Kind == Kind.Slide;
        public bool isHold() => Kind == Kind.Hold;
    }
    public record NoteTime(int msec);
    public class NoteData(int index, Kind kind, int start, int finish, bool ex=false, bool connect=false)
    {
        public int indexNote = index;
        public NoteType type = new(kind, ex, connect);
        public NoteTime time = new(start), end = new(finish);
        public bool isJudged;
    }
    public class NoteDataList : List<NoteData> {}
    public class NotesManager
    {
        private static readonly NotesManager[] Readers = [new(),new()];
        public static NotesManager Instance(int i) => Readers[i];
        public static bool Paused;
        public static void Pause(bool value) => Paused = value;
        public static void StartPlay(int time) {}
        public NoteDataList Notes = new();
        public NotesManager getReader() => this;
        public NoteDataList GetNoteList() => Notes;
    }
    public class NotesTotal { public uint _allPerfectScore, _breakBonusScore; }
    public class Session
    {
        public int musicId = 42, difficulty, maxNotes;
        public bool isUtageCoop;
        public string dPScoreFilePathAdd;
        public Session notesData => this;
    }
    public class GameScoreList
    {
        public UserData.UserIDType UserType = UserData.UserIDType.Guest;
        public bool IsEnable=true, IsTrackSkip, IsCourse, IsChallenge, IsLifeTrackSkip, IsKaleidxScope, IsExTrack;
        public bool IsHuman() => UserType == UserData.UserIDType.Exist;
        public uint StartLife, DxScore, MaxCombo;
        public int TrackNo = 1;
        public Session SessionInfo = new();
        public NotesTotal ScoreTotal = new();
        public int CoopUpdates;
        public GameScoreList Partner;
        public void CalcUpdateUtageSpecial(GameScoreList other)
        {
            if (!SessionInfo.isUtageCoop || !other.SessionInfo.isUtageCoop || other == this ||
                Judgments.Count == 0 || other.Judgments.Count == 0)
                throw new InvalidOperationException("Cooperative scores not ready");
            Partner = other;
            CoopUpdates++;
        }
        public List<(int Index,Kind Type,Timing Timing)> Judgments = new();
        public void SetChain(uint chain) {}
        public void SetForceAchivement_Battle(float value) {}
        public void SetResult(int index, Kind type, Timing timing) => Judgments.Add((index,type,timing));
        public void CalcUpdate()
        {
            MaxCombo = 0;
            uint run = 0;
            foreach (var j in Judgments)
            {
                if (j.Type == Kind.BreakBonus) continue;
                run = j.Timing is Timing.TooFast or Timing.TooLate ? 0 : run + 1;
                MaxCombo = Math.Max(MaxCombo, run);
            }
            DxScore = (uint)Judgments.Where(j => j.Type != Kind.BreakBonus).Sum(j => Math.Abs((int)j.Timing - 7) switch
                { 0=>3, <=2=>2, <=5=>1, _=>0 });
        }
        public decimal GetAchivement()
        {
            decimal basic=0,bonus=0;
            foreach(var j in Judgments)
                if(j.Type == Kind.BreakBonus) bonus += NoteScore.GetJudgeScore(j.Timing,j.Type);
                else basic += NoteScore.GetJudgeScore(j.Timing,j.Type);
            return basic*100m/ScoreTotal._allPerfectScore + (ScoreTotal._breakBonusScore == 0 ? 0 : bonus/ScoreTotal._breakBonusScore);
        }
    }
    public class GamePlayManager
    {
        public GameScoreList[] Scores = [new(),new(),new(){IsEnable=false}];
        public int Resets, Syncs;
        public GameScoreList GetGameScore(int i) => Scores[i];
        public void Initialize(bool party) { Resets++; foreach(var s in Scores) s.Judgments.Clear(); }
        public void SetSyncResult(int index) => Syncs++;
        public static Kind NoteType2ScoreType(NoteType type) => type.Kind;
    }
}
