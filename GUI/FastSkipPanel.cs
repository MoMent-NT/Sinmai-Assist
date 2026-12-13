using SinmaiAssist.Cheat;
using UnityEngine;

namespace SinmaiAssist.GUI;

public class FastSkipPanel
{
    private const string AccControl = "FastSkip.Advanced.Achievement";
    private static bool _editingAcc;
    private static readonly string[] Modes = { "Default", "Custom", "Advanced" };
    private static readonly string[] DxModes = { "Fixed", "Range" };
    private static readonly Medal[] ComboChoices = { Medal.None, Medal.FC, Medal.FCPlus, Medal.AP, Medal.APPlus };
    private static readonly string[] Medals = System.Array.ConvertAll(ComboChoices, AdvancedTarget.Label);
    private static string _scoreInput = "0";
    private static bool _useAchievement = true, _useDx, _useCombo, _useMaxCombo;
    private static string _achievement = "101.0000", _dx = "";
    private static string _dxLow = "", _dxHigh = "", _maxCombo = "";
    private static int _medal = System.Array.IndexOf(ComboChoices, Medal.None);
    private static int _dxMode;
    
    public static void OnGUI()
    {
        GUILayout.Label("Skip Mode", MainGUI.Style.Title);
        int mode = GUILayout.Toolbar((int)FastSkip.Mode, Modes, MainGUI.Style.Button, GUILayout.Height(26f));
        if (mode >= 0 && mode < Modes.Length) FastSkip.SelectMode((FastSkip.SkipMode)mode);
        if (FastSkip.Mode == FastSkip.SkipMode.Advanced)
        {
            DrawAdvanced();
            return;
        }
        if (GUILayout.Button("Skip", new GUIStyle(MainGUI.Style.Button){ fontSize=20 }, GUILayout.Height(45f))) FastSkip.SkipButton = true;
        if (FastSkip.Mode == FastSkip.SkipMode.Custom)
        {
            GUILayout.Label($"Custom Setting", MainGUI.Style.Title);
            GUILayout.BeginHorizontal();
            GUILayout.Label($"Custom Score(0 - 101): ", MainGUI.Style.Text);
            _scoreInput = GUILayout.TextField(_scoreInput);
            GUILayout.EndHorizontal();
            if (int.TryParse(_scoreInput, out int scoreValue))
            {
                if (scoreValue >= 0f && scoreValue <= 101f)
                {
                    FastSkip.CustomAchivement = scoreValue;
                    GUILayout.Label($"Custom Score: {scoreValue} %", MainGUI.Style.Text);
                }
                else
                {
                    GUILayout.Label("Error: Please enter a value between 0 and 101.", MainGUI.Style.ErrorMessage);
                }
            }
            else
            {
                GUILayout.Label("Error: Please enter a valid int value.", MainGUI.Style.ErrorMessage);
            }
            FastSkip.Force1Miss = GUILayout.Toggle(FastSkip.Force1Miss, "Force Add 1 miss");
        }
    }

    private static void ScoreRow(string name, ref bool enabled, ref string text, string suffix, bool isAcc = false)
    {
        GUILayout.BeginHorizontal();
        enabled = GUILayout.Toggle(enabled, name, GUILayout.Width(112f));
        bool previous = UnityEngine.GUI.enabled;
        UnityEngine.GUI.enabled = previous && enabled;
        if (isAcc) UnityEngine.GUI.SetNextControlName(AccControl);
        text = GUILayout.TextField(text, GUILayout.Width(88f));
        UnityEngine.GUI.enabled = previous;
        GUILayout.Label(suffix, MainGUI.Style.Text, GUILayout.Width(92f));
        GUILayout.EndHorizontal();
    }

    private static string Maximum(int divisor)
    {
        int? p1 = AdvancedSkip.MaxDx(0) / divisor, p2 = AdvancedSkip.MaxDx(1) / divisor;
        if (p1.HasValue && p2.HasValue && p1 != p2) return $"1P / {p1}\n2P / {p2}";
        return "/ " + ((p1 ?? p2)?.ToString() ?? "-");
    }

    private static void DrawDx()
    {
        bool previous = UnityEngine.GUI.enabled;
        GUILayout.BeginHorizontal();
        _useDx = GUILayout.Toggle(_useDx, "DX Score", GUILayout.Width(112f));
        UnityEngine.GUI.enabled = previous && _useDx;
        int mode = GUILayout.Toolbar(_dxMode, DxModes, MainGUI.Style.Button, GUILayout.Width(178f), GUILayout.Height(23f));
        if (mode >= 0 && mode < DxModes.Length) _dxMode = mode;
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        if (_dxMode == 0)
            _dx = GUILayout.TextField(_dx, GUILayout.Width(192f));
        else
        {
            _dxLow = GUILayout.TextField(_dxLow, GUILayout.Width(85f));
            GUILayout.Label("-", MainGUI.Style.Title, GUILayout.Width(14f));
            _dxHigh = GUILayout.TextField(_dxHigh, GUILayout.Width(85f));
        }
        UnityEngine.GUI.enabled = previous;
        GUILayout.Label(Maximum(1), MainGUI.Style.Text, GUILayout.Width(92f));
        GUILayout.EndHorizontal();
    }

    private static void DrawAdvanced()
    {
        bool previous = UnityEngine.GUI.enabled;
        try
        {
            var evt = Event.current;
            bool enter = evt != null && evt.type == EventType.KeyDown &&
                (evt.keyCode == KeyCode.Return || evt.keyCode == KeyCode.KeypadEnter) &&
                UnityEngine.GUI.GetNameOfFocusedControl() == AccControl;
            ScoreRow("Achievement", ref _useAchievement, ref _achievement, "%", isAcc: true);
            DrawDx();
            _useCombo = GUILayout.Toggle(_useCombo, "Combo");
            UnityEngine.GUI.enabled = previous && _useCombo;
            int selected = GUILayout.Toolbar(_medal, Medals, MainGUI.Style.Button, GUILayout.Height(25f));
            if (selected >= 0 && selected < Medals.Length) _medal = selected;
            UnityEngine.GUI.enabled = previous;
            ScoreRow("Max Combo", ref _useMaxCombo, ref _maxCombo, Maximum(3));

            if (enter) UnityEngine.GUI.FocusControl(null);
            bool focused = _useAchievement && UnityEngine.GUI.GetNameOfFocusedControl() == AccControl;
            if (enter || _editingAcc && !focused) _achievement = AdvancedTarget.FormatAchievement(_achievement);
            _editingAcc = focused;

            string acc = _useAchievement ? _achievement : null;
            string longest = _useMaxCombo ? _maxCombo : null;
            Medal medal = _useCombo ? ComboChoices[_medal] : Medal.Any;
            string dx = _useDx ? (_dxMode == 0 ? _dx : _dxLow) : null;
            string end = _useDx && _dxMode == 1 ? _dxHigh : null;
            bool valid = AdvancedTarget.TryParse(acc, dx, medal, out var target, out string error, longest, end);
            if (!valid && _useDx && AdvancedTarget.TryParse(acc, null, medal, out var constraints, out _, longest, boundsOnly: true))
                AdvancedSkip.SetTarget(constraints, onlyBounds: true);
            else
                AdvancedSkip.SetTarget(valid ? target : null);
            if (_useDx)
                GUILayout.Label("Available DX: " + (AdvancedSkip.AvailableDx ?? (AdvancedSkip.Busy ? "..." : "-")),
                    MainGUI.Style.Text, GUILayout.Width(300f), GUILayout.Height(20f));
            if (AdvancedSkip.Error != null && !AdvancedSkip.WaitingForDx) error = AdvancedSkip.Error;
            string status = !AdvancedSkip.Playing ? "Waiting for local play" : AdvancedSkip.Busy ? "Calculating..." :
                AdvancedSkip.Ready ? "Preview" : "Offline guests";
            GUILayout.Label(error ?? status, error == null ? MainGUI.Style.Title : MainGUI.Style.ErrorMessage,
                GUILayout.Width(300f), GUILayout.Height(22f));
            for (int i = 0; i < 2; i++)
                GUILayout.Label(AdvancedSkip.Preview(i) ?? $"{i + 1}P   -", MainGUI.Style.Text, GUILayout.Height(39f));

            UnityEngine.GUI.enabled = previous && valid && AdvancedSkip.Ready;
            if (GUILayout.Button("Skip", MainGUI.Style.Button, GUILayout.Height(30f))) FastSkip.SkipButton = true;
        }
        finally { UnityEngine.GUI.enabled = previous; }
    }
}
