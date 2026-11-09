using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using ModlangCompanion;

namespace ModlangCompanion.Tests
{
    /// 게임 안 「이 문장 신고」(T-091)의 순수 로직 — 검색·순위·모드 찾기·보낼 본문.
    internal static class TrReportTests
    {
        internal static void Run()
        {
            RunSlug();
            RunResolve();
            RunNormalize();
            RunSearch();
            RunValidate();
            RunPayload();
            RunResponse();
            RunKeyed();
        }

        static TrEntry E(string slug, string key, string ko, string en = "")
        {
            return new TrEntry { Slug = slug, PackageId = slug.Replace('_', '.'), ModName = slug, Key = key, Korean = ko, English = en };
        }

        static void RunSlug()
        {
            Program.Eq("slug packageId", "brrainz_rangefinder", TrReportLogic.Slugify("Brrainz.RangeFinder"));
            Program.Eq("slug runs", "a_b", TrReportLogic.Slugify("..A--b.."));
            Program.Eq("slug digits", "1114619043", TrReportLogic.Slugify("1114619043"));
            Program.Eq("slug null", "", TrReportLogic.Slugify(null));
        }

        static void RunResolve()
        {
            var slugs = new List<string> { "brrainz", "brrainz_rangefinder", "owlchemist_simplefx_smoke2" };
            Program.Eq("keyed longest slug", "brrainz_rangefinder",
                TrReportLogic.ResolveSlug("Languages/Korean/Keyed/brrainz_rangefinder_Keys.xml", true, slugs));
            Program.Eq("keyed short slug", "brrainz", TrReportLogic.ResolveSlug("brrainz_Keys.xml", true, slugs));
            Program.True("keyed needs suffix", TrReportLogic.ResolveSlug("brrainz.xml", true, slugs) == null);
            Program.Eq("definjected stem", "owlchemist_simplefx_smoke2",
                TrReportLogic.ResolveSlug("ThingDef/owlchemist_simplefx_smoke2.xml", false, slugs));
            Program.Eq("definjected backslash", "owlchemist_simplefx_smoke2",
                TrReportLogic.ResolveSlug("C:\\x\\DefInjected\\ThingDef\\owlchemist_simplefx_smoke2.xml", false, slugs));
            Program.True("definjected other file", TrReportLogic.ResolveSlug("Things.xml", false, slugs) == null);
            Program.True("resolve null", TrReportLogic.ResolveSlug(null, false, slugs) == null);
            Program.True("resolve no slugs", TrReportLogic.ResolveSlug("brrainz_Keys.xml", true, null) == null);
        }

        static void RunNormalize()
        {
            Program.Eq("normalize tags/space", "위험 지역입니다", TrReportLogic.NormalizeForSearch("  <color=#FF0000>위험</color>\n  지역입니다 "));
            Program.Eq("normalize lower", "abc 가", TrReportLogic.NormalizeForSearch("ABC\t가"));
            Program.Eq("normalize null", "", TrReportLogic.NormalizeForSearch(null));
        }

        static void RunSearch()
        {
            var a = E("brrainz_rangefinder", "RF_Label", "거리측정기", "Range finder");
            var b = E("vanilla_x", "Downed", "{PAWN_nameDef}이(가) 쓰러졌습니다", "{PAWN_nameDef} is down");
            var c = E("vanilla_x", "Danger", "<color=red>위험</color> 지역입니다", "Danger zone");
            var d = E("vanilla_y", "Range.description", "사격 거리를 늘려 줍니다", "Extends range");
            var entries = new List<TrEntry> { d, c, b, a };

            var r1 = TrReportLogic.Search(entries, "거리측정기");
            Program.True("exact found first", r1.Count >= 1 && r1[0].Entry == a);

            var r2 = TrReportLogic.Search(entries, "거리");
            Program.True("partial finds both", r2.Any(m => m.Entry == a) && r2.Any(m => m.Entry == d));
            Program.True("partial closer length first", r2[0].Entry == a);
            Program.True("partial excludes others", !r2.Any(m => m.Entry == b || m.Entry == c));

            var r3 = TrReportLogic.Search(entries, "철수가 쓰러졌습니다");
            Program.True("template with resolved name", r3.Count >= 1 && r3[0].Entry == b);

            var r4 = TrReportLogic.Search(entries, "위험 지역입니다");
            Program.True("tags ignored", r4.Count >= 1 && r4[0].Entry == c);

            var r5 = TrReportLogic.Search(entries, "  사격   거리를 ");
            Program.True("whitespace-insensitive", r5.Count >= 1 && r5[0].Entry == d);

            Program.EqI("too short query", 0, TrReportLogic.Search(entries, "가").Count);
            Program.EqI("blank query", 0, TrReportLogic.Search(entries, "   ").Count);
            Program.EqI("no match", 0, TrReportLogic.Search(entries, "없는문장xyz").Count);
            Program.EqI("null entries", 0, TrReportLogic.Search(null, "거리").Count);
            Program.EqI("null query", 0, TrReportLogic.Search(entries, null).Count);

            var many = new List<TrEntry>();
            for (int i = 0; i < 200; i++) many.Add(E("m", "K" + i, "같은 문장 " + i));
            Program.EqI("default cap", TrReportLogic.MaxResults, TrReportLogic.Search(many, "같은 문장").Count);
            Program.EqI("custom cap", 5, TrReportLogic.Search(many, "같은 문장", 5).Count);

            var withNull = new List<TrEntry> { null, E("m", "K", null), a };
            Program.True("null-safe entries", TrReportLogic.Search(withNull, "거리측정기").Count == 1);

            var r6 = TrReportLogic.Search(entries, "거리측정기");
            for (int i = 1; i < r6.Count; i++) Program.True("sorted by score " + i, r6[i - 1].Score >= r6[i].Score);
        }

        static void RunValidate()
        {
            Program.True("validate ok", TrReportLogic.Validate("term", "", "") == null);
            foreach (var k in TrReportLogic.Kinds) Program.True("validate kind " + k, TrReportLogic.Validate(k, null, null) == null);
            Program.Eq("validate kind bad", "ModlangTrErrKind", TrReportLogic.Validate("bogus", "", ""));
            Program.Eq("validate kind empty", "ModlangTrErrKind", TrReportLogic.Validate("", "", ""));
            Program.Eq("validate suggest", "ModlangTrErrSuggest", TrReportLogic.Validate("term", new string('가', 301), ""));
            Program.Eq("validate note", "ModlangTrErrNote", TrReportLogic.Validate("term", "", new string('가', 501)));
            Program.True("validate limits inclusive", TrReportLogic.Validate("term", new string('가', 300), new string('가', 500)) == null);
            Program.True("six kinds", TrReportLogic.Kinds.Length == 6 && TrReportLogic.Kinds.Contains("mistranslation") && TrReportLogic.Kinds.Contains("garbled"));
        }

        static Dictionary<string, object> Parse(string json)
        {
            return MiniJson.Parse(json) as Dictionary<string, object>;
        }

        static void RunPayload()
        {
            var a = new TrEntry { Slug = "brrainz_rangefinder", PackageId = "brrainz.rangefinder", ModName = "Range Finder", Key = "RF_Label", Korean = "  거리\"측정기 ", English = "Range finder" };
            string json = TrReportLogic.BuildPayload(a, "term", " 거리 측정기 ", "", "1.6.4633 rev1261");
            var d = Parse(json);
            Program.True("payload parses", d != null);
            if (d == null) return;
            var want = new[] { "slug", "package_id", "key", "text_ko", "kind", "suggestion", "note", "game_version" };
            Program.True("payload only allowed keys", d.Count == want.Length && want.All(d.ContainsKey));
            Program.Eq("payload slug", "brrainz_rangefinder", d["slug"] as string);
            Program.Eq("payload pid", "brrainz.rangefinder", d["package_id"] as string);
            Program.Eq("payload key", "RF_Label", d["key"] as string);
            Program.Eq("payload text trimmed + quote", "거리\"측정기", d["text_ko"] as string);
            Program.Eq("payload kind", "term", d["kind"] as string);
            Program.Eq("payload suggestion trimmed", "거리 측정기", d["suggestion"] as string);
            Program.Eq("payload note", "", d["note"] as string);
            Program.Eq("payload version", "1.6.4633 rev1261", d["game_version"] as string);
            Program.True("payload no english source", json.IndexOf("Range finder", StringComparison.Ordinal) < 0);
            Program.True("payload no mod name", json.IndexOf("Range Finder", StringComparison.Ordinal) < 0);

            var longEntry = new TrEntry { Slug = "s", PackageId = "p", Key = new string('k', 400), Korean = new string('가', 400) };
            var d2 = Parse(TrReportLogic.BuildPayload(longEntry, "other", null, null, new string('9', 60)));
            Program.True("payload long parses", d2 != null);
            if (d2 != null)
            {
                Program.EqI("payload text cut", TrReportLogic.MaxText, ((string)d2["text_ko"]).Length);
                Program.EqI("payload key cut", TrReportLogic.MaxKey, ((string)d2["key"]).Length);
                Program.EqI("payload version cut", TrReportLogic.MaxGameVersion, ((string)d2["game_version"]).Length);
                Program.Eq("payload null suggestion", "", d2["suggestion"] as string);
            }

            Program.True("payload bad kind null", TrReportLogic.BuildPayload(a, "bogus", "", "", "1.6") == null);
            Program.True("payload long suggestion null", TrReportLogic.BuildPayload(a, "term", new string('가', 301), "", "1.6") == null);
            Program.True("payload null entry", TrReportLogic.BuildPayload(null, "term", "", "", "1.6") == null);
            Program.True("payload empty korean", TrReportLogic.BuildPayload(new TrEntry { Slug = "s", Korean = "  " }, "term", "", "", "1.6") == null);
            Program.True("payload no mod id", TrReportLogic.BuildPayload(new TrEntry { Korean = "가나" }, "term", "", "", "1.6") == null);
            Program.Eq("api path", "/v1/translation-reports", TrReportLogic.Path);
        }

        static void RunResponse()
        {
            Program.Eq("resp 200", "ModlangTrThanks", TrReportLogic.ResponseMessageKey(200));
            Program.Eq("resp 429", "ModlangTrLimit", TrReportLogic.ResponseMessageKey(429));
            Program.Eq("resp 404", "ModlangTrUnknownMod", TrReportLogic.ResponseMessageKey(404));
            Program.Eq("resp 500", "ModlangTrFailed", TrReportLogic.ResponseMessageKey(500));
            Program.Eq("resp 0", "ModlangTrFailed", TrReportLogic.ResponseMessageKey(0));
        }

        /// 한/영 Keyed 파일이 같은 키를 갖고, 종류 라벨·응답 문구 키가 모두 있는지.
        static void RunKeyed()
        {
            string root = AppContext.BaseDirectory;
            while (root != null && !Directory.Exists(Path.Combine(root, "Languages"))) root = Path.GetDirectoryName(root);
            Program.True("keyed repo root found", root != null);
            if (root == null) return;
            var ko = Keys(Path.Combine(root, "Languages", "Korean", "Keyed", "ModlangTrReport.xml"));
            var en = Keys(Path.Combine(root, "Languages", "English", "Keyed", "ModlangTrReport.xml"));
            Program.True("keyed ko exists", ko.Count > 0);
            Program.True("keyed same keys", ko.SetEquals(en));
            var need = new List<string> { "ModlangTrReportButton", "ModlangTrThanks", "ModlangTrLimit", "ModlangTrUnknownMod", "ModlangTrFailed",
                "ModlangTrErrKind", "ModlangTrErrSuggest", "ModlangTrErrNote" };
            foreach (var k in TrReportLogic.Kinds) need.Add(TrReportLogic.KindLabelKey(k));
            foreach (var k in need) Program.True("keyed has " + k, ko.Contains(k) && en.Contains(k));
        }

        static HashSet<string> Keys(string path)
        {
            var set = new HashSet<string>();
            if (!File.Exists(path)) return set;
            var doc = new XmlDocument();
            doc.Load(path);
            foreach (XmlNode n in doc.DocumentElement.ChildNodes)
                if (n.NodeType == XmlNodeType.Element) set.Add(n.Name);
            return set;
        }
    }
}
