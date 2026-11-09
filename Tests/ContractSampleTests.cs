using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using ModlangCompanion;

namespace ModlangCompanion.Tests
{
    // T-022 저장소 간 계약 — web 골든 시험이 pipeline 의 실제 게시 코드로 만든 스냅샷에서 뽑은 /v1 응답 표본
    // (Tests/Samples/*.json, 다시 만들기: Tests/Samples/regen.sh)을 동반 모드의 **실제 파싱 코드**로 읽는다.
    // 손으로 만든 JSON 이 아니라서 web 응답 모양이 바뀌면 여기서 깨진다.
    internal static class ContractSampleTests
    {
        static string SamplesDir()
        {
            string d = AppContext.BaseDirectory;
            for (int i = 0; i < 8 && d != null; i++)
            {
                string c = Path.Combine(d, "Tests", "Samples");
                if (File.Exists(Path.Combine(c, "check.json"))) return c;
                c = Path.Combine(d, "Samples");
                if (File.Exists(Path.Combine(c, "check.json"))) return c;
                d = Path.GetDirectoryName(d.TrimEnd(Path.DirectorySeparatorChar));
            }
            return null;
        }

        static string Read(string dir, string name) { return File.ReadAllText(Path.Combine(dir, name), Encoding.UTF8); }

        static Dictionary<string, string> Item(List<Dictionary<string, string>> items, string pid)
        {
            foreach (var it in items) { string p; if (it.TryGetValue("package_id", out p) && p == pid) return it; }
            return null;
        }

        public static void Run()
        {
            string dir = SamplesDir();
            Program.True("contract.samples.found", dir != null);
            if (dir == null) return;

            // POST /v1/check — CheckClient·PackInstaller·PackLogic 가 쓰는 ParseItems
            string check = Read(dir, "check.json");
            var items = MiniJson.ParseItems(check);
            Program.EqI("contract.check.count", 13, items.Count);
            var core = Item(items, "fixture.core");
            Program.True("contract.check.core", core != null);
            if (core != null)
            {
                Program.Eq("contract.check.core.korean", "published", core["korean"]);
                Program.Eq("contract.check.core.slug", "fixture_core", core["slug"]);
            }
            var adult = Item(items, "fixture.rjw.addon");
            Program.True("contract.check.adult", adult != null && adult.ContainsKey("adult") && adult["adult"] == "true");
            var unknown = Item(items, "unknown.mod");
            Program.True("contract.check.unknown", unknown != null && unknown["korean"] == "unknown" && unknown["slug"] == null);
            var nd = Item(items, "fixture.nd");
            Program.True("contract.check.withheld", nd != null && nd["korean"] == "forbidden"
                && nd.ContainsKey("withheld_reason") && !string.IsNullOrEmpty(nd["withheld_reason"]));
            var withdrawn = PackLogic.Withdrawn(new List<string> { "fixture.nd", "fixture.core" }, items);
            Program.EqI("contract.check.withdrawn.count", 1, withdrawn.Count);
            if (withdrawn.Count == 1) Program.Eq("contract.check.withdrawn.pid", "fixture.nd", withdrawn[0].PackageId);
            int published = 0;
            foreach (var it in items) { string k; if (it.TryGetValue("korean", out k) && k == "published") published++; }
            Program.True("contract.check.published", published >= 3);

            // POST /v1/sort — SortResult.Parse(SortLogic.cs)
            var sort = SortResult.Parse(Read(dir, "sort.json"));
            Program.True("contract.sort.order", sort.order.IndexOf("fixture.core") >= 0
                && sort.order.IndexOf("fixture.core") < sort.order.IndexOf("fixture.addon"));
            Program.True("contract.sort.unknown", sort.unknown.Contains("unknown.mod"));
            Program.True("contract.sort.incompatible", sort.incompatible.Count >= 1 && sort.incompatible[0].Count == 2);
            Program.True("contract.sort.missing", sort.missingDeps.ContainsKey("fixture.rjw.addon"));
            Program.True("contract.sort.unsupported", sort.unsupported.Contains("fixture.old"));
            // web 은 cycles 를 목록의 목록으로 준다 — 문자열 배열로 읽으면 늘 비어 순환 경고가 사라졌다(T-022 에서 찾음)
            bool cyc = false;
            foreach (var c in sort.cycles) if (c.Contains("fixture.cyca") && c.Contains("fixture.cycb")) cyc = true;
            Program.True("contract.sort.cycles", cyc);

            // POST /v1/pack.json — PackInstaller 의 ParseStringMap/ParseStringArray + IsSafePackPath
            string pack = Read(dir, "pack.json");
            var files = MiniJson.ParseStringMap(pack, "files");
            var included = MiniJson.ParseStringArray(pack, "included");
            Program.True("contract.pack.about", files.ContainsKey("About/About.xml"));
            Program.True("contract.pack.included", included.Contains("fixture_core"));
            bool allSafe = files.Count > 0, hasLicense = false;
            foreach (var kv in files)
            {
                if (!PackLogic.IsSafePackPath(kv.Key)) allSafe = false;
                if (kv.Key.StartsWith("LICENSE_ATTRIBUTION/", StringComparison.Ordinal)) hasLicense = true;
            }
            Program.True("contract.pack.safe", allSafe);
            Program.True("contract.pack.license", hasLicense);
            Program.Eq("contract.pack.package_id", "modlang.koreanpack", MiniJson.ParseString(pack, "package_id"));

            // GET /v1/compatpatches — CompatPatchLogic.ParseList/Applicable
            var patches = CompatPatchLogic.ParseList(Read(dir, "compatpatches.json"));
            Program.EqI("contract.cp.count", 2, patches.Count);
            var active = new List<string> { "fixture.core", "fixture.addon" };
            var plain = CompatPatchLogic.Applicable(patches, active, false);
            Program.True("contract.cp.plain", plain.Count == 1 && plain[0].Id == 7 && plain[0].Sha256.Length == 64);
            Program.EqI("contract.cp.optin", 2, CompatPatchLogic.Applicable(patches, active, true).Count);

            // POST /v1/translation-reports
            var tr = MiniJson.Parse(Read(dir, "translation_reports.json")) as Dictionary<string, object>;
            Program.True("contract.tr.accepted", tr != null && tr.ContainsKey("accepted") && tr["accepted"] is bool && (bool)tr["accepted"]);

            // POST /v1/logs/analyze — LogResultDialog 가 읽는 키 + UserReport(제보) 경로
            var log = MiniJson.Parse(Read(dir, "logs_analyze.json")) as Dictionary<string, object>;
            Program.True("contract.log.dict", log != null);
            if (log != null)
            {
                Program.True("contract.log.verdict", log["verdict"] is string);
                Program.True("contract.log.summary", log["summary"] is string);
                var groups = log["groups"] as List<object>;
                Program.True("contract.log.groups", groups != null && groups.Count > 0);
                bool found = false;
                foreach (var g in groups ?? new List<object>())
                {
                    var gd = g as Dictionary<string, object>;
                    if (gd == null || !(gd["suspects"] is List<object>)) continue;
                    foreach (var s in (List<object>)gd["suspects"])
                    {
                        var sd = s as Dictionary<string, object>;
                        if (sd != null && (sd["package_id"] as string ?? "").ToLowerInvariant() == "fixture.core"
                            && sd["framework"] is bool && sd["advice"] is List<object>) found = true;
                    }
                }
                Program.True("contract.log.suspect", found);
                Program.True("contract.log.reportable", UserReport.HasReportable(log));
                string sub = UserReport.BuildSubmission(log, new List<string> { "fixture.core" }, "1.6.4871 rev598");
                Program.True("contract.log.submission", UserReport.Validate(sub) == null);
            }

            // POST /v1/readiness17 — Readiness17Logic.Parse/Warnings
            var r17 = Readiness17Logic.Parse(Read(dir, "readiness17.json"));
            Program.True("contract.r17.count", r17.Count >= 2);
            Readiness17Item rc = null;
            foreach (var it in r17) if (it.PackageId == "fixture.core") rc = it;
            Program.True("contract.r17.core", rc != null && rc.Harmony3 == "likely" && rc.Fix == "modlang.fix.fixturecore");
            Program.True("contract.r17.warn", Readiness17Logic.Warnings(r17).Count >= 1);
        }
    }
}
