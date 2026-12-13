using System.Xml.Linq;
using Manager;
using SinmaiAssist.Cheat;
using Kind = NoteScore.EScoreType;

// 使用本地曲库的音符统计构造测试谱面，不依赖游戏进程。
internal static class UtageTests
{
    public static void Run(string musicRoot, AdvancedTarget goal, Action<bool, string> check)
    {
        int singles = 0, pairs = 0;
        var random = new Random(42);
        foreach (var file in Directory.EnumerateFiles(musicRoot, "Music.xml", SearchOption.AllDirectories))
        {
            var music = XDocument.Load(file).Root;
            if ((int?)music.Element("genreName")?.Element("id") != 107) continue;
            int id = (int)music.Element("name").Element("id");
            bool pair = (int)music.Element("utagePlayStyle") == 1;
            var notes = music.Element("notesData").Elements("Notes").Single(n => (bool)n.Element("isEnable"));
            int total = (int)notes.Element("maxNotes");
            var path = Path.Combine(Path.GetDirectoryName(file), (string)notes.Element("file").Element("path"));
            var charts = new AdvancedChart[2];
            var scores = new GameScoreList[2];
            for (int i = 0; i < (pair ? 2 : 1); i++)
            {
                string suffix = pair ? i == 0 ? "_L.ma2" : "_R.ma2" : null;
                string side = pair ? Path.ChangeExtension(path, null) + suffix : path;
                var stats = File.ReadLines(side).Where(line => line.StartsWith("T_") || line.StartsWith("TTM_SCR_"))
                    .Select(line => line.Split('\t')).ToDictionary(parts => parts[0], parts => int.Parse(parts[1]));
                var list = NotesManager.Instance(i).Notes = new NoteDataList();
                void Add(Kind kind, bool ex, params string[] keys)
                {
                    int count = keys.Sum(key => stats.GetValueOrDefault("T_REC_" + key));
                    for (int n = 0; n < count; n++) list.Add(new NoteData(list.Count, kind, list.Count, list.Count, ex));
                }
                Add(Kind.Tap, false, "TAP", "STR");
                Add(Kind.Tap, true, "XTP", "XST");
                Add(Kind.Touch, false, "TTP");
                Add(Kind.Hold, false, "HLD", "THO");
                Add(Kind.Hold, true, "XHO");
                Add(Kind.Slide, false, "SLD");
                Add(Kind.Break, false, "BRK", "BHO", "BST", "BSL");
                Add(Kind.Break, true, "BXX", "BXH", "XBS");
                var score = scores[i] = new GameScoreList();
                score.SessionInfo.musicId = id;
                score.SessionInfo.isUtageCoop = pair;
                score.SessionInfo.dPScoreFilePathAdd = suffix;
                score.SessionInfo.maxNotes = total;
                score.ScoreTotal._allPerfectScore = (uint)stats["TTM_SCR_SS"];
                score.ScoreTotal._breakBonusScore = (uint)(stats["TTM_SCR_ALL"] - stats["TTM_SCR_SS"]);
                charts[i] = new AdvancedChart(i, score);
                check(charts[i].MaxDx == stats["T_NUM_ALL"] * 3, $"{side}: DX maximum");
            }
            check(charts.Sum(c => c?.NoteCount ?? 0) == total, $"{id}: XML total");
            foreach (var chart in charts.Where(c => c != null))
            {
                int i = chart.Player;
                check(chart.ValidTotals(charts[1 - i]), $"{id}/{i}: invalid totals");
                chart.Prepare(goal);
                var plan = chart.Planner.Solve(random, selectedDx:chart.MaxDx);
                check(plan?.Achievement == 101 && plan.Combo == Medal.APPlus, $"{id}/{i}: maximum plan");
                chart.SetPreview(plan, goal);
                chart.Apply(scores[i]);
                check(scores[i].GetAchivement() == 101 && scores[i].DxScore == chart.MaxDx &&
                    scores[i].MaxCombo == chart.NoteCount, $"{id}/{i}: settlement");
            }
            if (!pair) { singles++; continue; }
            pairs++;
            var planners = charts.Select(c => c.Planner).ToArray();
            var shared = DxDomain.Compute(planners, default, out string error);
            int high = charts.Min(c => c.MaxDx);
            if (error == "No shared DX score")
            {
                Console.WriteLine($"{id}: no shared DX at 101%");
                check(shared.Pick(0, high, random) == null, $"{id}: disjoint DX domains");
                foreach (var planner in planners)
                    check(planner.Solve(random)?.Achievement == 101, $"{id}: independent default DX");
                continue;
            }
            check(error == null && shared.Pick(high, high, random) == high, $"{id}: {error ?? "shared upper limit"}");
            foreach (var planner in planners)
                check(planner.Solve(random, selectedDx:high)?.Dx == high, $"{id}: shared DX");
            if (id == 110532) check(shared.Description == "1563 - 1932", "110532: asymmetric DX range");
        }
        check(singles + pairs > 0, "No Utage charts found");
        check(MelonLoader.MelonLogger.Errors.Count == 0, string.Join("\n", MelonLoader.MelonLogger.Errors));
        Console.WriteLine($"Utage stats: {singles} single, {pairs} paired, {singles + pairs * 2} sides");
    }
}
