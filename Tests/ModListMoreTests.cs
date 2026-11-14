using System;
using System.Collections.Generic;
using System.IO;
using ModlangCompanion;

namespace ModlangCompanion.Tests
{
    // T-134: 「모드 목록」 창 2·3단계 순수 로직 — 명세 docs/MODLIST_MANAGER.md 3절.
    // 1.7 준비 경고·패치 겹침/CE 안내·번역팩 갱신 필요·1.7 미선언·호환 패치 상태·거르기 추가·목록 메모·목록 비교·
    // 여러 모드 끄기(로그 의심 모드)·반 끄기 도우미·검증된 조합 읽기.
    internal static class ModListMoreTests
    {
        public static void Run()
        {
            RunReadiness();
            RunCheckWarnings();
            RunPackOutdated();
            RunNo17();
            RunPatchState();
            RunFilters();
            RunNote();
            RunDiff();
            RunDisableMany();
            RunBisectBasic();
            RunBisectDeps();
            RunBisectChain();
            RunBisectNotFound();
            RunBisectPersist();
            RunCombos();
        }

        static string J(IList<string> l) { return l == null ? "<null>" : string.Join(",", l); }
        static List<string> L(params string[] a) { return new List<string>(a); }
        static int Count(List<MlIssue> l, MlIssueKind k) { int n = 0; foreach (var i in l) if (i.Kind == k) n++; return n; }
        static MlIssue First(List<MlIssue> l, MlIssueKind k) { foreach (var i in l) if (i.Kind == k) return i; return null; }

        static string Sample(string name)
        {
            string dir = AppContext.BaseDirectory;
            for (int i = 0; i < 8 && dir != null; i++)
            {
                string p = Path.Combine(dir, "Tests", "Samples", name);
                if (File.Exists(p)) return File.ReadAllText(p);
                p = Path.Combine(dir, "Samples", name);
                if (File.Exists(p)) return File.ReadAllText(p);
                dir = Path.GetDirectoryName(dir.TrimEnd(Path.DirectorySeparatorChar));
            }
            throw new FileNotFoundException(name);
        }

        static void RunReadiness()
        {
            var items = Readiness17Logic.Parse(Sample("readiness17.json"));
            var r = ModListAnalyzer.FromReadiness(items, L("ludeon.rimworld", "fixture.core", "fixture.addon"));
            Program.EqI("r17: only warned mods in order", 1, r.Count);
            Program.Eq("r17 id", "fixture.core", r.Count > 0 ? r[0].Id : null);
            Program.Eq("r17 other = line key", "ModlangR17Likely", r.Count > 0 ? r[0].Other : null);
            Program.True("r17 kind/not severe", r.Count > 0 && r[0].Kind == MlIssueKind.Ready17 && !r[0].Severe);
            Program.EqI("r17 not in order -> none", 0, ModListAnalyzer.FromReadiness(items, L("ludeon.rimworld")).Count);
            Program.EqI("r17 null", 0, ModListAnalyzer.FromReadiness(null, L("fixture.core")).Count);
        }

        static void RunCheckWarnings()
        {
            string json = Sample("check.json");
            var all = L("fixture.core", "fixture.nc", "fixture.addon");
            var r = ModListAnalyzer.FromCheckJson(json, all);
            Program.EqI("clobber when both present", 1, Count(r, MlIssueKind.PatchClobber));
            var c = First(r, MlIssueKind.PatchClobber);
            Program.True("clobber ids", c != null && c.Id == "fixture.core" && c.Other == "fixture.nc" && !c.Severe);
            Program.EqI("ce existing", 1, Count(r, MlIssueKind.CeExistingPatch));
            var ce = First(r, MlIssueKind.CeExistingPatch);
            Program.True("ce id + title", ce != null && ce.Id == "fixture.addon" && ce.Other == "Fixture Addon CE Patch");
            r = ModListAnalyzer.FromCheckJson(json, L("fixture.core", "fixture.addon"));
            Program.EqI("clobber needs both", 0, Count(r, MlIssueKind.PatchClobber));
            Program.EqI("check json garbage", 0, ModListAnalyzer.FromCheckJson("{nope", all).Count);
            Program.EqI("check json null", 0, ModListAnalyzer.FromCheckJson(null, all).Count);
        }

        static Dictionary<string, string> Item(string pid, string korean, string at)
        {
            var d = new Dictionary<string, string> { { "package_id", pid }, { "korean", korean } };
            if (at != null) d["translated_at"] = at;
            return d;
        }

        static void RunPackOutdated()
        {
            var items = new List<Dictionary<string, string>>
            {
                Item("a.mod", "published", "2026-11-12T03:04:05+00:00"),
                Item("b.mod", "published", "2026-11-01T00:00:00+00:00"),
                Item("c.mod", "published", null),
                Item("d.mod", "external", "2026-11-12T00:00:00+00:00"),
                Item("e.mod", "published", "2026-11-12T00:00:00+00:00"),
                Item("f.mod", "published", "not a date"),
            };
            var pack = L("a.mod", "b.mod", "c.mod", "d.mod", "f.mod"); // e.mod 은 팩에 없음(→ 「받기」, 갱신 아님)
            var installed = new DateTime(2026, 11, 5, 0, 0, 0, DateTimeKind.Utc);
            var order = L("a.mod", "b.mod", "c.mod", "d.mod", "e.mod", "f.mod");
            var r = ModListAnalyzer.PackOutdated(items, pack, installed, order);
            Program.EqI("outdated only newer translations in pack", 1, r.Count);
            Program.True("outdated a.mod", r.Count == 1 && r[0].Id == "a.mod" && r[0].Kind == MlIssueKind.PackOutdated && !r[0].Severe);
            Program.EqI("outdated: no install time -> none", 0, ModListAnalyzer.PackOutdated(items, pack, null, order).Count);
            Program.EqI("outdated: no pack -> none", 0, ModListAnalyzer.PackOutdated(items, null, installed, order).Count);
            Program.EqI("outdated: not in order -> none", 0, ModListAnalyzer.PackOutdated(items, pack, installed, L("b.mod")).Count);
            // 지역 시각으로 들어와도 UTC 로 견준다
            var local = new DateTime(2026, 11, 12, 12, 0, 0, DateTimeKind.Local).ToUniversalTime();
            Program.EqI("outdated: compared in utc", 0, ModListAnalyzer.PackOutdated(items, pack, local.AddHours(1), order).Count);
        }

        static void RunNo17()
        {
            Program.True("no17: declared without 1.7", ModListAnalyzer.No17(new MlMod { Id = "a", Versions = L("1.5", "1.6") }));
            Program.True("no17: declares 1.7", !ModListAnalyzer.No17(new MlMod { Id = "a", Versions = L("1.6", "1.7") }));
            Program.True("no17: no declaration -> false", !ModListAnalyzer.No17(new MlMod { Id = "a" }));
            Program.True("no17: official -> false", !ModListAnalyzer.No17(new MlMod { Id = "ludeon.rimworld", Official = true, Versions = L("1.6") }));
            Program.True("no17: null -> false", !ModListAnalyzer.No17(null));
        }

        static CompatPatchInfo P(int id, params string[] pids) { return new CompatPatchInfo { Id = id, Pids = new List<string>(pids) }; }

        static void RunPatchState()
        {
            var installed = new List<CompatPatchInfo> { P(1, "a.mod", "b.mod") };
            var offered = new List<CompatPatchInfo> { P(1, "a.mod", "b.mod"), P(2, "a.mod", "c.mod"), P(3, "x.mod", "a.mod") };
            var s = ModListAnalyzer.PatchStates(installed, offered, L("a.mod", "b.mod", "c.mod"));
            Program.True("patch state a", s.ContainsKey("a.mod") && s["a.mod"].Installed == 1 && s["a.mod"].Available == 1);
            Program.True("patch state b", s.ContainsKey("b.mod") && s["b.mod"].Installed == 1 && s["b.mod"].Available == 0);
            Program.True("patch state c", s.ContainsKey("c.mod") && s["c.mod"].Installed == 0 && s["c.mod"].Available == 1);
            Program.True("patch state x not in order", !s.ContainsKey("x.mod"));
            Program.EqI("patch state null", 0, ModListAnalyzer.PatchStates(null, null, L("a.mod")).Count);
        }

        static void RunFilters()
        {
            var row = new MlRowInfo { Id = "a.mod", Name = "A", NeedsUpdate = true, No17 = true, PatchCount = 2 };
            Program.True("filter needs update", ModListFilter.Matches(row, null, MlFilterKind.NeedsUpdate));
            Program.True("filter no17", ModListFilter.Matches(row, null, MlFilterKind.No17));
            Program.True("filter has patch", ModListFilter.Matches(row, null, MlFilterKind.HasPatch));
            var plain = new MlRowInfo { Id = "b.mod", Name = "B" };
            Program.True("filter needs update false", !ModListFilter.Matches(plain, null, MlFilterKind.NeedsUpdate));
            Program.True("filter no17 false", !ModListFilter.Matches(plain, null, MlFilterKind.No17));
            Program.True("filter has patch false", !ModListFilter.Matches(plain, null, MlFilterKind.HasPatch));
        }

        static void RunNote()
        {
            string xml = NamedModLists.ToXml("메모 목록", L("a.mod"), null, new DateTime(2026, 11, 14), "CE 빼고 <시험>\n둘째 줄");
            var p = NamedModLists.ParseAny(xml);
            Program.Eq("note roundtrip", "CE 빼고 <시험>\n둘째 줄", p.Note);
            Program.Eq("note list still parses ids", "a.mod", J(p.Ids));
            p = NamedModLists.ParseAny(NamedModLists.ToXml("x", L("a.mod"), null, new DateTime(2026, 11, 14)));
            Program.True("no note -> empty", string.IsNullOrEmpty(p.Note));
        }

        static void RunDiff()
        {
            var d = ModListDiff.Compare(L("core", "a", "b", "c", "x"), L("core", "c", "a", "b", "y"));
            Program.Eq("diff only a", "x", J(d.OnlyA));
            Program.Eq("diff only b", "y", J(d.OnlyB));
            Program.Eq("diff moved", "c", J(d.Moved));
            Program.True("diff same", ModListDiff.Compare(L("a", "b"), L("A", "b_steam")).Same);
            Program.True("diff not same", !d.Same);
        }

        static void RunDisableMany()
        {
            var l = L("ludeon.rimworld", "a.mod", "b.mod", "modlang.companion", "c.mod");
            var off = ModListEdit.DisableMany(l, L("B.MOD", "ludeon.rimworld", "modlang.companion", "zz.none", "c.mod"),
                id => id.StartsWith("ludeon.", StringComparison.Ordinal) || id == "modlang.companion");
            Program.Eq("disable many result list", "ludeon.rimworld,a.mod,modlang.companion", J(l));
            Program.Eq("disable many returned", "b.mod,c.mod", J(off));
        }

        // 원인 c.mod 을 흉내 내는 시험 — 켜진 목록에 c.mod 이 있으면 「문제 그대로」.
        static int Solve(ModBisect b, string culprit, Func<string, IEnumerable<string>> deps, int maxSteps)
        {
            int steps = 0;
            while (!b.Done && steps < maxSteps)
            {
                var order = b.NextOrder(deps);
                steps++;
                bool problem = culprit != null && order.Contains(culprit);
                b.Report(problem);
            }
            return steps;
        }

        static readonly Func<string, IEnumerable<string>> NoDeps = id => new List<string>();

        static void RunBisectBasic()
        {
            var orig = L("ludeon.rimworld", "brrainz.harmony", "m1", "m2", "m3", "m4", "m5", "m6", "m7", "m8", "modlang.companion");
            var b = ModBisect.Start(orig, id => !id.StartsWith("ludeon.", StringComparison.Ordinal) && id != "modlang.companion" && id != "brrainz.harmony", "/tmp/backup.xml");
            Program.Eq("bisect suspects", "m1,m2,m3,m4,m5,m6,m7,m8", J(b.Suspects));
            Program.True("bisect not done at start", !b.Done);
            var first = b.NextOrder(NoDeps);
            Program.Eq("bisect first half disabled", "m1,m2,m3,m4", J(b.Disabled));
            Program.Eq("bisect first order keeps rest in order", "ludeon.rimworld,brrainz.harmony,m5,m6,m7,m8,modlang.companion", J(first));
            b.Report(true); // 문제 그대로 → 끈 것은 무죄
            Program.Eq("bisect after still-problem", "m5,m6,m7,m8", J(b.Suspects));
            int steps = Solve(b, "m7", NoDeps, 10);
            Program.True("bisect found m7", b.Done && b.Culprit == "m7");
            Program.True("bisect steps log2", steps <= 2);
            Program.EqI("bisect step counter", 3, b.Step);
            Program.Eq("bisect backup kept", "/tmp/backup.xml", b.BackupPath);
        }

        static void RunBisectDeps()
        {
            // lib 를 끄면 lib 에 기대는 addon 도 같이 꺼야 한다(빠진 의존으로 게임이 목록을 초기화하지 않게).
            var orig = L("core", "lib", "x1", "x2", "addon");
            Func<string, IEnumerable<string>> deps = id => id == "addon" ? L("lib") : new List<string>();
            var b = ModBisect.Start(orig, id => id != "core", null);
            var order = b.NextOrder(deps); // 앞 절반 = lib, x1 → addon 도 꺼짐
            Program.Eq("bisect closure disabled", "lib,x1,addon", J(b.Disabled));
            Program.Eq("bisect closure order", "core,x2", J(order));
            b.Report(false); // 문제 사라짐 → 원인은 꺼 둔 것 안에
            Program.Eq("bisect closure suspects", "lib,x1,addon", J(b.Suspects));
        }

        static void RunBisectChain()
        {
            // a ← b ← c 사슬: 앞 절반(a,b)을 끄면 c 까지 다 꺼져 나눠지지 않는다 → 뒤 절반(c)을 시험.
            var orig = L("a", "b", "c");
            Func<string, IEnumerable<string>> deps = id => id == "b" ? L("a") : id == "c" ? L("b") : new List<string>();
            var b = ModBisect.Start(orig, id => true, null);
            b.NextOrder(deps);
            Program.Eq("bisect chain picks splittable half", "c", J(b.Disabled));
            int steps = Solve(b, "a", deps, 10);
            Program.True("bisect chain finds a", b.Done && b.Culprit == "a");
            Program.True("bisect chain terminates", steps < 10);
        }

        static void RunBisectNotFound()
        {
            var b = ModBisect.Start(L("core", "m1", "m2", "m3"), id => id != "core", null);
            // 다 꺼도 문제가 그대로 → 후보 밖(본편·라이브러리·설정) 원인. 시험마다 「그대로 있음」.
            for (int i = 0; i < 10 && !b.Done; i++) { b.NextOrder(NoDeps); b.Report(true); }
            Program.True("bisect none -> done, no culprit", b.Done && b.Culprit == null);
            var one = ModBisect.Start(L("core", "m1"), id => id != "core", null);
            Program.True("bisect single suspect still needs a test", !one.Done);
            Solve(one, "m1", NoDeps, 5);
            Program.True("bisect single confirmed", one.Done && one.Culprit == "m1");
            var none = ModBisect.Start(L("core"), id => id != "core", null);
            Program.True("bisect no candidates -> done", none.Done && none.Culprit == null);
        }

        static void RunBisectPersist()
        {
            var b = ModBisect.Start(L("core", "m1", "m2", "m3", "m4"), id => id != "core", "C:\\Users\\x\\backup 1.xml");
            b.NextOrder(NoDeps);
            string text = b.Serialize();
            var c = ModBisect.Parse(text);
            Program.True("bisect parse ok", c != null);
            Program.Eq("bisect parse original", J(b.Original), c != null ? J(c.Original) : null);
            Program.Eq("bisect parse suspects", J(b.Suspects), c != null ? J(c.Suspects) : null);
            Program.Eq("bisect parse disabled", J(b.Disabled), c != null ? J(c.Disabled) : null);
            Program.EqI("bisect parse step", b.Step, c != null ? c.Step : -1);
            Program.Eq("bisect parse backup", b.BackupPath, c != null ? c.BackupPath : null);
            Program.True("bisect parse garbage -> null", ModBisect.Parse("hello") == null);
            Program.True("bisect parse null -> null", ModBisect.Parse(null) == null);
            Program.True("bisect awaiting report after next", c != null && c.AwaitingReport);
            c.Report(true);
            Program.True("bisect not awaiting after report", !c.AwaitingReport);
        }

        static void RunCombos()
        {
            string json = "{\"schema\":1,\"generated_at\":\"2026-11-13T00:00:00+00:00\",\"combos\":[" +
                "{\"name\":\"qol 기본 추천\",\"members\":[\"brrainz.harmony\",\"A.Mod\"],\"load\":\"ok\",\"ingame\":\"ok\",\"errors\":0,\"culprits\":[],\"checked_at\":\"2026-11-12T00:00:00+00:00\",\"ok\":true}," +
                "{\"name\":\"VE 핵심\",\"members\":[\"a.b\",\"c.d\"],\"load\":\"ok\",\"ingame\":\"ok\",\"errors\":2,\"culprits\":[\"c.d\"],\"checked_at\":null,\"ok\":false}," +
                "{\"name\":\"\",\"members\":[\"x.y\"]},{\"members\":[\"x.y\"]},{\"name\":\"no members\",\"members\":[]}]}";
            var list = ComboLogic.Parse(json);
            Program.EqI("combos parsed (skip nameless/empty)", 2, list.Count);
            Program.Eq("combo name", "qol 기본 추천", list.Count > 0 ? list[0].Name : null);
            Program.Eq("combo members normalized", "brrainz.harmony,a.mod", list.Count > 0 ? J(list[0].Members) : null);
            Program.True("combo ok", list.Count > 0 && list[0].Ok && list[0].Errors == 0 && list[0].CheckedAt == "2026-11-12T00:00:00+00:00");
            Program.True("combo bad", list.Count > 1 && !list[1].Ok && list[1].Errors == 2 && J(list[1].Culprits) == "c.d" && list[1].CheckedAt == null);
            Program.EqI("combos garbage", 0, ComboLogic.Parse("<html>").Count);
            Program.EqI("combos null", 0, ComboLogic.Parse(null).Count);
        }
    }
}
