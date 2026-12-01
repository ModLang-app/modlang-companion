using System.IO;
using System.Xml;
using ModlangCompanion;

namespace ModlangCompanion.Tests
{
    // T-165 — 새 판 알림의 순수 로직(판 비교·요청 조건·응답 파싱·링크 검사)과 About.xml 판·Keyed 문구 짝.
    internal static class UpdateCheckTests
    {
        public static void Run()
        {
            // 판 비교: 숫자 단위로, 빠진 자리는 0.
            Program.EqI("upd.cmp.eq", 0, UpdateCheckLogic.Compare("2.2.0", "2.2.0") ?? 99);
            Program.EqI("upd.cmp.eqShort", 0, UpdateCheckLogic.Compare("2.2", "2.2.0") ?? 99);
            Program.EqI("upd.cmp.newerPatch", 1, UpdateCheckLogic.Compare("2.2.1", "2.2.0") ?? 99);
            Program.EqI("upd.cmp.newerMinor10", 1, UpdateCheckLogic.Compare("2.10.0", "2.9.9") ?? 99);
            Program.EqI("upd.cmp.older", -1, UpdateCheckLogic.Compare("2.1.9", "2.2.0") ?? 99);
            Program.EqI("upd.cmp.vPrefix", 1, UpdateCheckLogic.Compare("v3.0.0", "2.2.0") ?? 99);
            Program.True("upd.cmp.junk", UpdateCheckLogic.Compare("2.2.0-beta", "2.2.0") == null);
            Program.True("upd.cmp.empty", UpdateCheckLogic.Compare("", "2.2.0") == null);
            Program.True("upd.cmp.null", UpdateCheckLogic.Compare(null, "2.2.0") == null);
            Program.True("upd.cmp.neg", UpdateCheckLogic.Compare("-1.0", "2.2.0") == null);
            Program.True("upd.cmp.tooMany", UpdateCheckLogic.Compare("1.2.3.4.5", "2.2.0") == null);
            Program.True("upd.cmp.huge", UpdateCheckLogic.Compare("99999999999.0", "2.2.0") == null);

            // 요청 조건: 동의 + 창작마당 설치 아님 + 이번 실행에서 아직 안 함.
            Program.True("upd.q.ok", UpdateCheckLogic.ShouldCheck(true, false, false));
            Program.True("upd.q.noconsent", !UpdateCheckLogic.ShouldCheck(false, false, false));
            Program.True("upd.q.workshop", !UpdateCheckLogic.ShouldCheck(true, true, false));
            Program.True("upd.q.once", !UpdateCheckLogic.ShouldCheck(true, false, true));

            // 응답 파싱.
            const string gh = "https://github.com/ModLang-app/modlang-companion/releases/tag/v2.3.0";
            var info = UpdateCheckLogic.Parse("{\"schema\":1,\"version\":\"2.3.0\",\"url\":\"" + gh + "\",\"published_at\":\"2026-12-10\",\"extra\":1}");
            Program.True("upd.parse.ok", info != null);
            Program.Eq("upd.parse.ver", "2.3.0", info != null ? info.Version : null);
            Program.Eq("upd.parse.url", gh, info != null ? info.Url : null);
            Program.True("upd.parse.schema2", UpdateCheckLogic.Parse("{\"schema\":2,\"version\":\"2.3.0\",\"url\":\"" + gh + "\"}") == null);
            Program.True("upd.parse.noSchema", UpdateCheckLogic.Parse("{\"version\":\"2.3.0\",\"url\":\"" + gh + "\"}") == null);
            Program.True("upd.parse.badVer", UpdateCheckLogic.Parse("{\"schema\":1,\"version\":\"latest\",\"url\":\"" + gh + "\"}") == null);
            Program.True("upd.parse.numVer", UpdateCheckLogic.Parse("{\"schema\":1,\"version\":2.3,\"url\":\"" + gh + "\"}") == null);
            Program.True("upd.parse.noUrl", UpdateCheckLogic.Parse("{\"schema\":1,\"version\":\"2.3.0\"}") == null);
            Program.True("upd.parse.404", UpdateCheckLogic.Parse("{\"detail\":\"not_released\"}") == null);
            Program.True("upd.parse.html", UpdateCheckLogic.Parse("<html>oops</html>") == null);
            Program.True("upd.parse.null", UpdateCheckLogic.Parse(null) == null);

            // 링크 검사: https 이고 우리 GitHub 저장소·modlang.app·설정한 서버 주소의 호스트만.
            const string api = "https://modlang.app";
            Program.True("upd.url.gh", UpdateCheckLogic.IsSafeDownloadUrl(gh, api));
            Program.True("upd.url.ghCase", UpdateCheckLogic.IsSafeDownloadUrl("https://github.com/modlang-app/modlang-companion/releases", api));
            Program.True("upd.url.site", UpdateCheckLogic.IsSafeDownloadUrl("https://modlang.app/companion", api));
            Program.True("upd.url.ownServer", UpdateCheckLogic.IsSafeDownloadUrl("http://localhost:8520/companion", "http://localhost:8520"));
            Program.True("upd.url.otherGhOwner", !UpdateCheckLogic.IsSafeDownloadUrl("https://github.com/evil/modlang-companion/releases", api));
            Program.True("upd.url.ghPrefixTrick", !UpdateCheckLogic.IsSafeDownloadUrl("https://github.com/ModLang-app-evil/x", api));
            Program.True("upd.url.http", !UpdateCheckLogic.IsSafeDownloadUrl("http://github.com/ModLang-app/modlang-companion", api));
            Program.True("upd.url.otherHost", !UpdateCheckLogic.IsSafeDownloadUrl("https://evil.example/ModLang-app/", api));
            Program.True("upd.url.lookalike", !UpdateCheckLogic.IsSafeDownloadUrl("https://modlang.app.evil.example/", api));
            Program.True("upd.url.userinfo", !UpdateCheckLogic.IsSafeDownloadUrl("https://modlang.app@evil.example/", api));
            Program.True("upd.url.file", !UpdateCheckLogic.IsSafeDownloadUrl("file:///etc/passwd", api));
            Program.True("upd.url.js", !UpdateCheckLogic.IsSafeDownloadUrl("javascript:alert(1)", api));
            Program.True("upd.url.null", !UpdateCheckLogic.IsSafeDownloadUrl(null, api));
            Program.True("upd.url.relative", !UpdateCheckLogic.IsSafeDownloadUrl("/companion", api));

            // 알림 판정: 더 새 판 + 안전한 링크일 때만.
            var newer = new UpdateInfo { Version = "2.3.0", Url = gh };
            Program.True("upd.notice.newer", UpdateCheckLogic.NoticeFor("2.2.0", newer, api) != null);
            Program.True("upd.notice.same", UpdateCheckLogic.NoticeFor("2.3.0", newer, api) == null);
            Program.True("upd.notice.older", UpdateCheckLogic.NoticeFor("2.4.0", newer, api) == null);
            Program.True("upd.notice.badUrl", UpdateCheckLogic.NoticeFor("2.2.0", new UpdateInfo { Version = "2.3.0", Url = "https://evil.example/" }, api) == null);
            Program.True("upd.notice.junkCurrent", UpdateCheckLogic.NoticeFor("dev", newer, api) == null);
            Program.True("upd.notice.null", UpdateCheckLogic.NoticeFor("2.2.0", null, api) == null);

            // 코드 속 판 = About.xml modVersion(릴리스 zip 이름·알림 비교가 같은 값을 쓴다).
            Program.Eq("upd.version.aboutXml", AboutModVersion(), UpdateCheckLogic.CurrentVersion);
            Program.Eq("upd.path", "/v1/companion/latest", UpdateCheckLogic.Path);

            // Keyed 문구: 한/영 모두 같은 키가 있다.
            foreach (var key in new[] { "ModlangUpdateAvailable", "ModlangUpdateOpen" })
            {
                Program.True("upd.keyed.en." + key, HasKey("English", key));
                Program.True("upd.keyed.ko." + key, HasKey("Korean", key));
            }
        }

        static string Find(params string[] rel)
        {
            string dir = Directory.GetCurrentDirectory();
            for (int i = 0; i < 5 && dir != null; i++)
            {
                string p = Path.Combine(dir, Path.Combine(rel));
                if (File.Exists(p)) return p;
                dir = Path.GetDirectoryName(dir);
            }
            return null;
        }

        static string AboutModVersion()
        {
            string p = Find("About", "About.xml");
            if (p == null) return "<no About.xml>";
            var doc = new XmlDocument();
            doc.Load(p);
            var n = doc.DocumentElement.SelectSingleNode("modVersion");
            return n != null ? n.InnerText.Trim() : "<no modVersion>";
        }

        static bool HasKey(string lang, string key)
        {
            string p = Find("Languages", lang, "Keyed", "ModlangUpdate.xml");
            if (p == null) return false;
            var doc = new XmlDocument();
            doc.Load(p);
            return doc.DocumentElement.SelectSingleNode(key) != null;
        }
    }
}
