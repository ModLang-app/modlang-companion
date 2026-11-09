using System.Collections.Generic;
using ModlangCompanion;

namespace ModlangCompanion.Tests
{
    // pipeline T-101(결정 0042) — 팩 경로 허용(출처·라이선스 파일)과 배포를 멈춘 번역 알림(파일은 지우지 않음).
    internal static class PackLogicTests
    {
        public static void Run()
        {
            // 허용 경로: About/About.xml, Languages/ 이하, LICENSE_ATTRIBUTION/<이름>.txt(한 단계, .txt 만)
            Program.True("pack.path.about", PackLogic.IsSafePackPath("About/About.xml"));
            Program.True("pack.path.lang", PackLogic.IsSafePackPath("Languages/Korean/Keyed/aa_mod_Keys.xml"));
            Program.True("pack.path.attr", PackLogic.IsSafePackPath("LICENSE_ATTRIBUTION/aa_mod.txt"));
            Program.True("pack.path.attr.xml", !PackLogic.IsSafePackPath("LICENSE_ATTRIBUTION/aa_mod.xml"));
            Program.True("pack.path.attr.nested", !PackLogic.IsSafePackPath("LICENSE_ATTRIBUTION/a/b.txt"));
            Program.True("pack.path.attr.dotdot", !PackLogic.IsSafePackPath("LICENSE_ATTRIBUTION/../x.txt"));
            Program.True("pack.path.attr.empty", !PackLogic.IsSafePackPath("LICENSE_ATTRIBUTION/.txt"));
            Program.True("pack.path.other", !PackLogic.IsSafePackPath("Other/x.txt"));
            Program.True("pack.path.about.other", !PackLogic.IsSafePackPath("About/Preview.png"));
            Program.True("pack.path.abs", !PackLogic.IsSafePackPath("/Languages/x.xml"));
            Program.True("pack.path.drive", !PackLogic.IsSafePackPath("C:Languages/x.xml"));
            Program.True("pack.path.backslash", !PackLogic.IsSafePackPath("Languages\\x.xml"));
            Program.True("pack.path.dotdot", !PackLogic.IsSafePackPath("Languages/../../x.xml"));
            Program.True("pack.path.null", !PackLogic.IsSafePackPath(null));

            // 설치된 팩 About.xml 의 loadAfter = 팩에 든 모드 packageId
            string about = "<ModMetaData><name>modLang Korean Pack</name><packageId>modlang.koreanpack</packageId>"
                + "<loadAfter><li>Erin.VTE</li><li>a.mod</li><li></li></loadAfter><description>x</description></ModMetaData>";
            var pids = PackLogic.InstalledPackageIds(about);
            Program.EqI("pack.pids.count", 2, pids.Count);
            Program.Eq("pack.pids.0", "Erin.VTE", pids[0]);
            Program.EqI("pack.pids.null", 0, PackLogic.InstalledPackageIds(null).Count);
            Program.EqI("pack.pids.none", 0, PackLogic.InstalledPackageIds("<ModMetaData/>").Count);

            // /v1/check 항목 중: 설치된 팩에 들어 있는데 이제 배포 안 하는 것(forbidden·personal)
            var items = new List<Dictionary<string, string>>
            {
                new Dictionary<string, string> { { "package_id", "erin.vte" }, { "name", "Vanilla Textures Expanded" }, { "korean", "forbidden" },
                    { "withheld_reason", "원작 라이선스(CC BY-NC-ND 4.0)가 변경·재배포를 허용하지 않아 번역 팩을 배포하지 않습니다." } },
                new Dictionary<string, string> { { "package_id", "a.mod" }, { "name", "A" }, { "korean", "published" } },
                new Dictionary<string, string> { { "package_id", "b.mod" }, { "name", "B" }, { "korean", "forbidden" } },
            };
            var w = PackLogic.Withdrawn(pids, items);
            Program.EqI("pack.withdrawn.count", 1, w.Count);
            Program.Eq("pack.withdrawn.pid", "erin.vte", w[0].PackageId);
            Program.Eq("pack.withdrawn.name", "Vanilla Textures Expanded", w[0].Name);
            Program.True("pack.withdrawn.reason", w[0].Reason.Contains("CC BY-NC-ND 4.0"));

            var items2 = new List<Dictionary<string, string>>
            {
                new Dictionary<string, string> { { "package_id", "A.MOD" }, { "korean", "personal" } },
            };
            var w2 = PackLogic.Withdrawn(pids, items2);
            Program.EqI("pack.withdrawn.personal", 1, w2.Count);
            Program.Eq("pack.withdrawn.name.fallback", "A.MOD", w2[0].Name);
            Program.Eq("pack.withdrawn.reason.empty", "", w2[0].Reason);
            Program.EqI("pack.withdrawn.null", 0, PackLogic.Withdrawn(null, items).Count);

            // 알림 본문: 모드마다 한 줄(이름 — 이유), 최대 개수 넘으면 나머지 수
            string lines = PackLogic.WithdrawnLines(w, 10);
            Program.True("pack.lines.name", lines.Contains("Vanilla Textures Expanded"));
            Program.True("pack.lines.reason", lines.Contains("CC BY-NC-ND 4.0"));
            var many = new List<WithdrawnPack>();
            for (int i = 0; i < 12; i++) many.Add(new WithdrawnPack { PackageId = "p" + i, Name = "M" + i, Reason = "" });
            string cut = PackLogic.WithdrawnLines(many, 10);
            Program.True("pack.lines.cut", cut.Contains("M9") && !cut.Contains("M10") && cut.Contains("+2"));
        }
    }
}
