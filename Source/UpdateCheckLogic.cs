using System;
using System.Collections.Generic;
using System.Globalization;

namespace ModlangCompanion
{
    /// 서버가 알려 준 최신 판(T-165, `GET /v1/companion/latest`).
    public class UpdateInfo
    {
        public string Version = "";
        public string Url = "";
    }

    /// 새 판 알림의 순수 로직(T-165, 오너 결정 2026-12-02). 게임 API 없이 컴파일된다 — 시험 프로젝트가 같은 코드를 쓴다.
    /// - 동의한 뒤에만, 창작마당 설치본이 아닐 때만(창작마당은 Steam 이 갱신), 한 실행에 한 번만 묻는다.
    /// - 서버에 아무것도 보내지 않는다(본문 없는 GET). 판 비교는 내 PC 에서.
    /// - 실패·이상한 응답·안전하지 않은 링크는 조용히 무시한다.
    public static class UpdateCheckLogic
    {
        public const string Path = "/v1/companion/latest";

        /// 이 빌드의 판 — `About/About.xml` 의 `modVersion` 과 같아야 한다(단위 시험·tools/make_release.sh 가 확인).
        public const string CurrentVersion = "2.2.0";

        /// 내려받기 링크로 허용하는 GitHub 저장소 주인(대소문자 무시).
        public const string GitHubOwner = "ModLang-app";

        const int MaxParts = 4;
        const int MaxPart = 100000;

        /// 숫자 판("2.2.0", 앞의 v 허용) 비교. a&gt;b 면 1, 같으면 0, 작으면 -1. 읽을 수 없으면 null.
        public static int? Compare(string a, string b)
        {
            var x = ParseVersion(a);
            var y = ParseVersion(b);
            if (x == null || y == null) return null;
            for (int i = 0; i < MaxParts; i++)
            {
                int xi = i < x.Count ? x[i] : 0;
                int yi = i < y.Count ? y[i] : 0;
                if (xi != yi) return xi > yi ? 1 : -1;
            }
            return 0;
        }

        static List<int> ParseVersion(string v)
        {
            if (string.IsNullOrEmpty(v)) return null;
            string s = v.Trim();
            if (s.StartsWith("v", StringComparison.OrdinalIgnoreCase)) s = s.Substring(1);
            var parts = s.Split('.');
            if (parts.Length < 1 || parts.Length > MaxParts) return null;
            var result = new List<int>();
            foreach (var p in parts)
            {
                if (p.Length == 0 || p.Length > 6) return null;
                int n;
                if (!int.TryParse(p, NumberStyles.None, CultureInfo.InvariantCulture, out n)) return null;
                if (n < 0 || n > MaxPart) return null;
                result.Add(n);
            }
            return result;
        }

        /// 물어볼지: 동의 + 창작마당 설치본 아님 + 이번 실행에서 아직 안 물음.
        public static bool ShouldCheck(bool consented, bool fromWorkshop, bool alreadyChecked)
        {
            return consented && !fromWorkshop && !alreadyChecked;
        }

        /// `{"schema":1,"version":"x.y.z","url":"https://…"}` → UpdateInfo. 모양이 어긋나면 null.
        public static UpdateInfo Parse(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            Dictionary<string, object> root;
            try { root = MiniJson.Parse(json) as Dictionary<string, object>; }
            catch (Exception) { return null; }
            if (root == null) return null;
            object schema;
            if (!root.TryGetValue("schema", out schema) || !(schema is double) || (double)schema != 1) return null;
            object ver, url;
            if (!root.TryGetValue("version", out ver) || !(ver is string)) return null;
            if (!root.TryGetValue("url", out url) || !(url is string)) return null;
            string vs = ((string)ver).Trim();
            string us = ((string)url).Trim();
            if (ParseVersion(vs) == null || us.Length == 0 || us.Length > 500) return null;
            return new UpdateInfo { Version = vs, Url = us };
        }

        /// 열어도 되는 내려받기 링크인가: https 이고 (github.com/ModLang-app/… 또는 modlang.app),
        /// 또는 설정한 서버 주소와 같은 스킴·호스트·포트(로컬 시험 서버 포함). 사용자 정보(@)가 든 주소는 거부.
        public static bool IsSafeDownloadUrl(string url, string apiBase)
        {
            if (string.IsNullOrEmpty(url)) return false;
            Uri u;
            if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out u)) return false;
            if (!string.IsNullOrEmpty(u.UserInfo)) return false;
            string host = (u.Host ?? "").ToLowerInvariant();

            Uri b;
            if (!string.IsNullOrEmpty(apiBase) && Uri.TryCreate(apiBase.Trim(), UriKind.Absolute, out b)
                && string.IsNullOrEmpty(b.UserInfo)
                && (b.Scheme == Uri.UriSchemeHttps || (b.Scheme == Uri.UriSchemeHttp && b.IsLoopback))
                && u.Scheme == b.Scheme
                && string.Equals(host, (b.Host ?? "").ToLowerInvariant(), StringComparison.Ordinal)
                && u.Port == b.Port)
                return true;

            if (u.Scheme != Uri.UriSchemeHttps || !u.IsDefaultPort) return false;
            if (host == "modlang.app") return true;
            if (host == "github.com")
            {
                var segs = u.AbsolutePath.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
                return segs.Length >= 1 && string.Equals(segs[0], GitHubOwner, StringComparison.OrdinalIgnoreCase);
            }
            return false;
        }

        /// 알릴 것: 서버 판이 지금 판보다 새롭고 링크가 안전할 때만 그 정보, 아니면 null.
        public static UpdateInfo NoticeFor(string current, UpdateInfo latest, string apiBase)
        {
            if (latest == null) return null;
            var c = Compare(latest.Version, current);
            if (c == null || c.Value <= 0) return null;
            if (!IsSafeDownloadUrl(latest.Url, apiBase)) return null;
            return latest;
        }
    }
}
