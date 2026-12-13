using System.Diagnostics;
using System.Globalization;
using SinmaiAssist.Cheat;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
int checks = 0;
void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
    checks++;
}

static int Units(decimal value) => (int)(value * 10000);
static AdvancedTarget Target(string ach, string dx = null, Medal medal = Medal.Any, string maxCombo = null, string end = null)
{
    if (!AdvancedTarget.TryParse(ach, dx, medal, out var target, out var error, maxCombo, end)) throw new Exception(error);
    return target;
}

foreach (var text in new[] { "", " ", "-1", "100.12345", "1,9", "101.0001", "NaN", "1e2", "1.2.3" })
{
    Check(!AdvancedTarget.TryParse(text, null, Medal.Any, out _, out _), text);
    Check(AdvancedTarget.FormatAchievement(text) == text, $"Invalid ACC retained: {text}");
}
foreach (var (text, padded) in new[] { ("0", "0.0000"), ("99.", "99.0000"), ("99.5", "99.5000"),
    ("99.05", "99.0500"), ("100.002", "100.0020"), ("100.6723", "100.6723"), ("101", "101.0000") })
    Check(AdvancedTarget.FormatAchievement(text) == padded && Target(text).Achievement == Target(padded).Achievement, "ACC padding: " + text);
Check(!AdvancedTarget.TryParse(null, null, Medal.Any, out _, out _), "All disabled");
foreach (var text in new[] { "", " ", "-1", "+3", "95.20", "95%", "1e2", "2,856", "2147483648" })
    Check(!AdvancedTarget.TryParse(null, text, Medal.Any, out _, out _), $"Invalid DX: {text}");
Check(!AdvancedTarget.TryParse("100.6723", null, Medal.APPlus, out _, out _), "AP+ conflict");
Check(!AdvancedTarget.TryParse("101.0000", null, Medal.None, out _, out _), "None with max ACC");
Check(Target(null, "3000", Medal.None).DxError(3000) != null, "None with max DX");
Check(Target(null, "2998", Medal.None).DxError(3000) != null, "None needs at least three points of loss");
Check(Target(null, "2997", Medal.None).DxError(3000) == null, "One miss fits");
Check(Target(null, null, Medal.None).Combo == Medal.None, "None is an explicit target");
var shared = Target("100.6723", "2856");
Check(shared.Achievement == 1006723 && shared.DxScore == 2856, "Exact score input");
Check(shared.DxError(3000) == null && shared.DxError(2400) != null, "Per-chart upper limit");
Check(Target(null, "0").DxScore == 0 && Target("101").DxScore == null, "Zero is not disabled");
Check(!AdvancedTarget.TryParse(null, "9", Medal.Any, out _, out _, null, "8"), "Reversed DX range");
Check(!AdvancedTarget.TryParse(null, null, Medal.Any, out _, out _, "1.5"), "Non-integer combo");
Check(Target(null,null,Medal.FC,"3").ChartError(4) != null, "FC requires every note");
Check(Target(null,null,Medal.None,"4").ChartError(4) != null, "None cannot be full combo");
Check(Target(null,null,Medal.Any,"5").ChartError(4) != null, "Max combo above notes");
Check(Target("101",null,Medal.Any,"3").ChartError(4) != null, "Full score with miss");

int utage = Array.IndexOf(args, "--utage");
if (utage >= 0)
{
    if (utage + 1 >= args.Length) throw new ArgumentException("--utage requires a music directory");
    UtageTests.Run(args[utage + 1], Target("101"), Check);
    Console.WriteLine($"PASS: {checks} assertions");
    return;
}

// 模拟判定表，覆盖普通音符、EX 和 BREAK。
static Points[] Normal(int full) => [new(Hit.Critical, full), new(Hit.Perfect, full),
    new(Hit.Great, full * 4 / 5), new(Hit.Good, full / 2), new(Hit.Miss, 0)];
var tap = Normal(500);
var hold = Normal(1000);
var slide = Normal(1500);
Points[] ex = [new(Hit.Critical, 500), new(Hit.Miss, 0)];
Points[] br = [new(Hit.Critical, 2500, 100), new(Hit.Perfect, 2500, 75), new(Hit.Perfect2, 2500, 50),
    new(Hit.Great, 2000, 40), new(Hit.Great2, 1500, 40), new(Hit.Great3, 1250, 40), new(Hit.Good, 1000, 30), new(Hit.Miss, 0)];

if (args.Contains("--sweep") || args.Contains("--combos"))
{
    int tested = 0, timedOut = 0, empty = 0, endpointFailures = 0;
    foreach (var (t,h,s,e,b) in new[] { (320,35,50,10,12), (650,100,150,60,40), (770,170,270,110,83) })
    {
        var notes = Enumerable.Repeat(tap,t).Concat(Enumerable.Repeat(hold,h)).Concat(Enumerable.Repeat(slide,s))
            .Concat(Enumerable.Repeat(ex,e)).Concat(Enumerable.Repeat(br,b)).ToArray();
        Console.WriteLine($"{notes.Length} notes / {b} BREAK");
        if (args.Contains("--combos"))
        {
            var random = new Random(17);
            random.Shuffle(notes);
            if (notes.Length == 427)
                Check(!CheckLongRun(notes, 425, 500000), "Independent reference for 50% / 425 combo");
            int n = notes.Length;
            int[] limits = [0, 1, 2, 5, 10, 19, 20, 21, 50, 99, 100, 101, n/3, n/2-1, n/2, n/2+1, n*3/4, n-2, n-1, n];
            foreach (string acc in new[] { "100.6723", "100", "99", "97", "95", "90", "80", "50" })
            {
                if (args.Contains("--low") && acc != "50") continue;
                var failed = new List<int>();
                var none = new List<int>();
                foreach(int length in limits)
                {
                    var planner = new ScorePlanner(notes, Target(acc,maxCombo:length.ToString()), Units);
                    var plan = planner.Solve(random);
                    tested++;
                    if (planner.LimitReached) failed.Add(length);
                    else if (plan == null) none.Add(length);
                    else Check(Longest(plan.Hits) == length && Math.Abs(Recount(notes,plan.Hits).Ach - Units(decimal.Parse(acc))) <= AdvancedTarget.Tolerance, "Combo sweep mismatch");
                    if (n == 1000 && acc == "99" && length is 750 or 998 or 999)
                        Check(plan != null, $"99% / {length} combo should be reachable");
                    if (n == 427 && acc == "50" && length == 425)
                        Check(plan == null && !planner.LimitReached, "50% / 425 combo should be impossible");
                }
                timedOut += failed.Count;
                empty += none.Count;
                Console.WriteLine($"{acc,8} LIMIT: {string.Join(',',failed)}; EMPTY: {string.Join(',',none)}");
            }
            continue;
        }
        foreach (string acc in new[] { "101", "100.5", "99", "98", "97", "95", "93", "90", "85", "80", "70", "60", "50", "30", "10", "1", "0" })
        {
            if (args.Contains("--low") && acc != "50" && acc != "30") continue;
            var timer = Stopwatch.StartNew();
            var planner = new ScorePlanner(notes, Target(acc), Units);
            var domain = planner.Available();
            tested++;
            if (domain == null) timedOut++;
            else if (!domain.Contains(true)) empty++;
            else
            {
                foreach (int dx in new[] { Array.IndexOf(domain, true), Array.LastIndexOf(domain, true) }.Distinct())
                {
                    var plan = planner.Solve(new Random(1), selectedDx:dx);
                    if (plan == null)
                    {
                        Console.WriteLine($"Endpoint failed: ACC {acc} DX {dx} limit={planner.LimitReached}");
                        endpointFailures++;
                        continue;
                    }
                    var actual = Recount(notes, plan.Hits);
                    Check(actual.Dx == dx && Math.Abs(actual.Ach - Units(decimal.Parse(acc))) <= AdvancedTarget.Tolerance, "Endpoint verification");
                }
            }
            var range = domain == null ? "LIMIT" : !domain.Contains(true) ? "EMPTY" : $"{Array.IndexOf(domain,true)}..{Array.LastIndexOf(domain,true)} ({domain.Count(x=>x)})";
            Console.WriteLine($"{acc,6} {range,-22} {timer.ElapsedMilliseconds}ms");
        }
    }
    Console.WriteLine($"Tested={tested} feasible={tested-timedOut-empty} empty={empty} limits={timedOut} endpoint failures={endpointFailures}");
    Check(timedOut == 0 && endpointFailures == 0 && (args.Contains("--combos") || empty == 0), "Sweep regression");
    return;
}

// 独立参考：固定最长段，累加仍可能命中目标的基础分和奖励分。
static bool CheckLongRun(Points[][] notes, int length, int goal)
{
    int maxBase = notes.Sum(t => t.Max(p => p.Base)), maxBonus = notes.Sum(t => t.Max(p => p.Bonus));
    int Score(int a, int b) => Units(a * 100m / maxBase + (maxBonus == 0 ? 0 : b * 1m / maxBonus));
    for (int start = 0; start + length <= notes.Length; start++)
    {
        int end = start + length;
        var options = notes.Select((table,i) => table.Where(p => i >= start && i < end ? p.Hit != Hit.Miss :
            i != start-1 && i != end || p.Hit == Hit.Miss).ToArray()).ToArray();
        int a = options.Sum(t => t.Min(p => p.Base)), b = options.Sum(t => t.Min(p => p.Bonus));
        var pairs = new HashSet<(int Base,int Bonus)>{(a,b)};
        foreach (var table in options)
        {
            int minBase = table.Min(p => p.Base), minBonus = table.Min(p => p.Bonus);
            var next = new HashSet<(int,int)>();
            foreach (var pair in pairs)
            foreach (var p in table)
            {
                int x = pair.Base + p.Base - minBase, y = pair.Bonus + p.Bonus - minBonus;
                if (Score(x,y) <= goal + AdvancedTarget.Tolerance) next.Add((x,y));
            }
            pairs = next;
            if (pairs.Count == 0) break;
        }
        if (pairs.Any(p => Math.Abs(Score(p.Base,p.Bonus) - goal) <= AdvancedTarget.Tolerance)) return true;
    }
    return false;
}

static (int Ach, int Dx, Medal Combo) Recount(Points[][] chart, Hit[] hits)
{
    var notes = chart.Select((t,i) => t.Single(p => p.Hit == hits[i])).ToArray();
    int bonus = chart.Sum(t => t[0].Bonus);
    decimal ach = notes.Sum(p => p.Base) * 100m / chart.Sum(t => t[0].Base) +
        (bonus == 0 ? 0 : notes.Sum(p => p.Bonus) * 1m / bonus);
    int dx = hits.Sum(h => h == Hit.Critical ? 3 : h <= Hit.Perfect2 ? 2 : h <= Hit.Great3 ? 1 : 0);
    Medal combo = hits.Max() switch
    {
        Hit.Miss => Medal.None, Hit.Good => Medal.FC,
        Hit.Great or Hit.Great2 or Hit.Great3 => Medal.FCPlus,
        _ => ach == 101m ? Medal.APPlus : Medal.AP
    };
    return (Units(ach), dx, combo);
}

var rng = new Random(123);
static int Longest(Hit[] hits) => string.Concat(hits.Select(h => h == Hit.Miss ? '|' : 'x'))
    .Split('|').Max(s => s.Length);
int cases = 0;
int ranges = 0;
foreach (Points[][] chart in new Points[][][] { [tap, tap, br, ex], [hold, slide, tap, br], [br, br, tap], [tap, ex] })
{
    var all = new HashSet<(int Ach, int Dx, Medal Combo)>();
    var sequences = new HashSet<(int Ach, int Dx, Medal Combo, int Max)>();
    var buffer = new Hit[chart.Length];
    void Enumerate(int i)
    {
        if (i == buffer.Length)
        {
            var r = Recount(chart, buffer);
            all.Add(r);
            sequences.Add((r.Ach, r.Dx, r.Combo, Longest(buffer)));
            return;
        }
        foreach (var p in chart[i]) { buffer[i] = p.Hit; Enumerate(i+1); }
    }
    Enumerate(0);
    foreach (var goal in all.Select(v => (v.Ach / 10000m).ToString("F4")).Distinct().Append(null))
    foreach (Medal medal in Enum.GetValues<Medal>())
    for (int longest = -1; longest <= chart.Length; longest++)
    {
        if (!AdvancedTarget.TryParse(goal, "0", medal, out var target, out _, longest < 0 ? null : longest.ToString())) continue;
        var expected = sequences.Where(v => (!target.Achievement.HasValue || Math.Abs(v.Ach-target.Achievement.Value) <= AdvancedTarget.Tolerance)
            && (medal == Medal.Any || medal == v.Combo) && (longest < 0 || longest == v.Max)).Select(v => v.Dx).ToHashSet();
        var planner = new ScorePlanner(chart, target, Units);
        var reachable = planner.Available();
        Check(reachable != null && expected.SetEquals(Enumerable.Range(0, reachable.Length).Where(dx => reachable[dx])),
            $"DX domain: {chart.Length} notes {goal} {medal} max={longest}");
        foreach (int dx in expected)
        {
            var solution = new ScorePlanner(chart, Target(goal, dx.ToString(), medal, longest < 0 ? null : longest.ToString()), Units).Solve(rng);
            Check(solution != null && solution.MaxCombo == Longest(solution.Hits) && (longest < 0 || solution.MaxCombo == longest), "Exact combo placement");
            Check(Recount(chart, solution.Hits) == (Units(solution.Achievement), dx, solution.Combo), "Exact DX and combo recount");
        }
        ranges++;
    }
    foreach (var outcome in all)
    foreach (int shift in new[] { 0, 3, 11 })
    foreach (Medal combo in Enum.GetValues<Medal>())
    foreach (bool useDx in new[] { false, true })
    {
        string goal = ((outcome.Ach + shift) / 10000m).ToString("F4");
        string dx = useDx ? outcome.Dx.ToString() : null;
        if (!AdvancedTarget.TryParse(goal, dx, combo, out var target, out _)) continue;
        int error = all.Where(v => (!useDx || v.Dx == outcome.Dx) && (combo == Medal.Any || combo == v.Combo))
            .Select(v => Math.Abs(v.Ach - target.Achievement.Value)).DefaultIfEmpty(int.MaxValue).Min();
        var planner = new ScorePlanner(chart, target, Units);
        var result = planner.Solve(rng);
        Check(!planner.LimitReached && (result != null) == (error <= AdvancedTarget.Tolerance), $"Feasibility: {goal} {dx} {combo} min={error}");
        if (result != null)
        {
            var actual = Recount(chart, result.Hits);
            Check(actual == (Units(result.Achievement), result.Dx, result.Combo), "Recount mismatch");
            Check(Math.Abs(actual.Ach - target.Achievement.Value) == error && (!useDx || actual.Dx == outcome.Dx)
                && (combo == Medal.Any || actual.Combo == combo), "Incorrect nearest match");
        }
        cases++;
    }
}
Console.WriteLine($"Exhaustive reference: {cases} target combinations matched");
Console.WriteLine($"Exhaustive reference: {ranges} DX domains matched");

// 逐个位置穷举两类音符的断连分布，核对各组 Miss 数量与最长连击。
const int layoutNotes = 9;
int layouts = 0;
for (int pattern = 0; pattern < 1 << layoutNotes; pattern++)
{
    var groups = new[] { 0, 1 }.Select(g => Enumerable.Range(0, layoutNotes)
        .Where(i => ((pattern >> i) & 1) == g).ToArray()).ToArray();
    var possible = new HashSet<(int First, int Second, int Combo)>();
    for (int mask = 0; mask < 1 << layoutNotes; mask++)
    {
        int first = 0, second = 0, run = 0, longest = 0;
        for (int i = 0; i < layoutNotes; i++)
        {
            if ((mask & (1 << i)) == 0) { longest = Math.Max(longest, ++run); continue; }
            run = 0;
            if ((pattern & (1 << i)) == 0) first++; else second++;
        }
        possible.Add((first, second, longest));
    }
    for (int length = 0; length <= layoutNotes; length++)
    {
        var layout = new ComboLayout(length, groups, layoutNotes);
        for (int a = 0; a <= groups[0].Length; a++)
        for (int b = 0; b <= groups[1].Length; b++)
        {
            int budget = 10000;
            bool found = layout.TryPlace([a,b], ref budget, default);
            Check(budget >= 0 && found == possible.Contains((a,b,length)), $"Placement: {pattern} {a}/{b} max={length}");
            if (found)
            {
                var hits = Enumerable.Range(0, layoutNotes).Select(i => layout.IsMiss(i) ? Hit.Miss : Hit.Critical).ToArray();
                Check(Longest(hits) == length && groups[0].Count(layout.IsMiss) == a && groups[1].Count(layout.IsMiss) == b,
                    "Placement preserved both quotas and the longest run");
            }
            layouts++;
        }
    }
}
Console.WriteLine($"Exhaustive reference: {layouts} ordered combo layouts matched");

var holeTarget = Target(null, "0", end:"6");
var holePlanner = new ScorePlanner([ex,ex], holeTarget, Units);
var sparse = DxDomain.Compute([holePlanner, null], default, out var domainError);
Check(domainError == null && sparse.Description == "0, 3, 6", "Non-contiguous DX domain");
Check(sparse.Pick(1,2,rng) == null && sparse.Pick(1,5,rng) == 3, "Gaps are not selectable");
var draws = Enumerable.Range(0,80).Select(_ => sparse.Pick(0,6,rng)).ToHashSet();
Check(draws.SetEquals(new int?[]{0,3,6}), "Draws cover reachable points only");
var disjoint = DxDomain.Compute([new ScorePlanner([ex], Target("100"), Units),
    new ScorePlanner([ex,ex], Target("100"), Units)],default,out domainError);
Check(domainError == "No shared DX score" && disjoint.Pick(0,6,rng)==null, "Disjoint domains");

var big = Enumerable.Repeat(tap, 650).Concat(Enumerable.Repeat(hold, 100)).Concat(Enumerable.Repeat(slide, 150))
    .Concat(Enumerable.Repeat(ex, 60)).Concat(Enumerable.Repeat(br, 40)).ToArray();
var example = new ScorePlanner(big,Target("100.6723","2856", Medal.None, "600"),Units).Solve(rng);
Check(example != null && Longest(example.Hits) == 600 && Recount(big,example.Hits) == (1006723,2856,Medal.None), "Example with all four constraints");
foreach (var t in new[] { Target("101"), Target("100.6723"), Target("99"), Target("100.6723",null,Medal.Any,"600"),
    Target(null,null,Medal.Any,"600"), Target(null,null,Medal.Any,"0"), Target(null,null,Medal.Any,"1000") })
{
    var planner = new ScorePlanner(big,t,Units);
    var sw = Stopwatch.StartNew();
    var domain = planner.Available();
    int min = domain == null ? -1 : Array.IndexOf(domain,true), max = domain == null ? -1 : Array.LastIndexOf(domain,true);
    Console.WriteLine($"ACC {t.Achievement} MC {t.MaxCombo}: DX {min} .. {max}, count {domain?.Count(x => x)}, limit={planner.LimitReached} {sw.ElapsedMilliseconds}ms");
    Check(domain != null && min >= 0 && !planner.LimitReached, "Large chart DX domain");
    var result = planner.Solve(rng);
    Check(result != null && domain[result.Dx] && (!t.MaxCombo.HasValue || Longest(result.Hits) == t.MaxCombo), "Large chart combo and DX");
    Console.WriteLine($"  sample {result?.Dx} MC={result?.MaxCombo} limit={planner.LimitReached}");
}
Check(new ScorePlanner(big, Target(null, "3001"), Units).Solve(rng) == null, "No score above chart max");
Check(new ScorePlanner(big, Target(null, "2147483647"), Units).Solve(rng) == null, "No oversized score");
var tests = new[] {Target("100.6723"), shared, Target("100.6723","2856",Medal.FCPlus), Target("100"), Target("99"),
    Target("99", "2856"), Target("80"), Target("0"), Target("101"), Target(null, "2856"), Target(null,"1200"),
    Target(null,"100"), Target("101", "3000"), Target(null,"2997", Medal.None),
    Target(null,"0"), Target(null,null,Medal.FC), Target(null,null,Medal.FCPlus), Target(null,null,Medal.AP),
    Target(null,null,Medal.APPlus), Target(null,"2856",Medal.FCPlus), Target("101", "2856", Medal.APPlus),
    Target("100.7500", "2856", Medal.AP), Target("99.0000", "2856", Medal.FC),
    Target(null, null, Medal.None), Target(null, "2856", Medal.None), Target("100.6723", "2856", Medal.None)};
foreach (var goal in tests)
{
    var watch=Stopwatch.StartNew();
    var planner = new ScorePlanner(big,goal,Units);
    var plan=planner.Solve(rng);
    Console.WriteLine($"{goal.Achievement}/{goal.DxScore}/{goal.Combo}: {plan?.Achievement:F4} {plan?.Dx} {plan?.Combo} limit={planner.LimitReached} {watch.ElapsedMilliseconds}ms");
    Check(!planner.LimitReached, "Search limit");
    Check(plan != null, "Expected reachable target");
    var actual=Recount(big,plan.Hits);
    if (goal.Combo == Medal.None) Check(plan.Hits.Contains(Hit.Miss), "None requires a Miss");
    if (goal.Achievement == 1006723) Check(actual.Ach == 1006723, "Exact example must beat approximate hits");
    Check(actual == (Units(plan.Achievement), plan.Dx, plan.Combo), "Large chart recount");
    Check((goal.DxScore == null || actual.Dx == goal.DxScore) && (goal.Combo == Medal.Any || goal.Combo == actual.Combo)
        && Math.Abs(actual.Ach - (goal.Achievement ?? actual.Ach)) <= AdvancedTarget.Tolerance, "Large chart goal");
}
var repeated = new ScorePlanner(big, Target("100.75"), Units);
var scores = Enumerable.Range(0,32).Select(_ => repeated.Solve(rng)).ToArray();
Check(scores.All(p => p.Achievement == 100.75m) && scores.Select(p => p.Dx).Distinct().Count() > 1, "Random DX");
FlowTests.Run(Check);
Console.WriteLine($"PASS: {checks} assertions, {scores.Select(p => p.Dx).Distinct().Count()} distinct DX values");
