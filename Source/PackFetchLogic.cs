using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace ModlangCompanion
{
    /// 내용 주소 팩 한 건. Name = "<slug>-<sha256 앞 16자리>".
    public class PackRef
    {
        public string Slug;
        public string Name;
        public string Url;       // "/v1/packs/<Name>.zip"
        public string Sha256;    // 소문자 hex 64자
        public string PackageId; // 항목 "pack_package_id"
    }

    /// 모드별 팩 받기·합치기의 순수 로직(게임 API 없음 — 시험 프로젝트에서도 컴파일된다).
    public static class PackFetchLogic
    {
        public const int MaxPackZipBytes = 8 * 1024 * 1024;
        public const int MaxPackEntries = 4000;
        public const int MaxEntryBytes = 8 * 1024 * 1024;
        public const int MaxBundleEntries = 500;
        public const int GetThreshold = 8;   // 빠진 수가 이하면 개별 GET
        public const int Concurrency = 4;

        public static bool UseBundle(int missingCount) { return missingCount > GetThreshold; }

        /// 묶음에서 받지 못한 것(순서 유지) — 묶음이 실패하면 이것만 모드별 GET 으로 받는다(T-166).
        public static List<PackRef> NotReceived(List<PackRef> wanted, Dictionary<string, byte[]> got)
        {
            var rest = new List<PackRef>();
            if (wanted == null) return rest;
            foreach (var r in wanted)
            {
                if (r == null) continue;
                if (got != null && got.ContainsKey(r.Name)) continue;
                rest.Add(r);
            }
            return rest;
        }

        /// 모드별 GET 이 실패했을 때 pack.json 으로 물러날지. 서버가 붐벼 거절한 것(503·429·413)이면 아니다 —
        /// pack.json 은 서버가 zip 을 풀어 다시 만드는 더 비싼 경로라 붐빔을 키운다(T-166, 2026-12-02 부하 시험).
        /// 낡은 주소(404)·sha 불일치 같은 실패는 예전대로 pack.json 으로.
        public static bool PackJsonAfterGetFailure(long responseCode)
        {
            return !(RetryPolicy.IsRetryable(responseCode) || responseCode == 413);
        }

        const string LudeonDisclaimer =
            "Portions of the materials used to create this content/mod are trademarks and/or copyrighted works of Ludeon Studios Inc. " +
            "All rights reserved by Ludeon. This content/mod is not official and is not endorsed by Ludeon.";

        static readonly Regex SlugRe = new Regex("^[a-z0-9_]+$", RegexOptions.CultureInvariant);
        static readonly Regex CacheRe = new Regex("^[a-z0-9_]+-[0-9a-f]{16}\\.zip$", RegexOptions.CultureInvariant);

        // ---------------- 계획 ----------------

        /// 서버 목록에서 받을 팩을 고른다. 옛 서버거나 항목이 없으면 null(→ pack.json).
        public static List<PackRef> Plan(List<Dictionary<string, string>> items)
        {
            if (items == null) return null;

            var result = new List<PackRef>();
            var seenSlugs = new HashSet<string>(StringComparer.Ordinal);
            bool anyPackUrl = false;

            foreach (var it in items)
            {
                if (it == null) continue;

                string korean;
                it.TryGetValue("korean", out korean);
                if (!string.Equals(korean, "published", StringComparison.Ordinal)) continue;

                string slug;
                it.TryGetValue("slug", out slug);
                if (string.IsNullOrEmpty(slug) || !SlugRe.IsMatch(slug)) continue;

                if (!seenSlugs.Add(slug)) continue; // 첫 것만

                string url, sha;
                bool hasUrl = it.TryGetValue("pack_url", out url);
                bool hasSha = it.TryGetValue("pack_sha256", out sha);
                if (hasUrl) anyPackUrl = true;

                if (!hasUrl && !hasSha) continue; // 서버가 zip 을 안 줬다

                if (!IsHex64(sha)) return null;
                string name = slug + "-" + sha.Substring(0, 16);
                string expected = "/v1/packs/" + name + ".zip";
                if (!string.Equals(url, expected, StringComparison.Ordinal)) return null;

                string pid;
                it.TryGetValue("pack_package_id", out pid);
                if (string.IsNullOrEmpty(pid)) it.TryGetValue("package_id", out pid);
                if (pid == null) pid = "";

                result.Add(new PackRef { Slug = slug, Name = name, Url = url, Sha256 = sha, PackageId = pid });
            }

            if (!anyPackUrl) return null;   // 옛 서버
            if (result.Count == 0) return null;
            return result;
        }

        static bool IsHex64(string s)
        {
            if (s == null || s.Length != 64) return false;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))) return false;
            }
            return true;
        }

        // ---------------- 검증·이름 ----------------

        public static bool Verify(byte[] zip, PackRef r)
        {
            if (zip == null || r == null) return false;
            if (zip.Length < 1 || zip.Length > MaxPackZipBytes) return false;
            return string.Equals(CompatPatchLogic.Sha256Hex(zip), r.Sha256, StringComparison.Ordinal);
        }

        public static string CacheFileName(PackRef r) { return r.Name + ".zip"; }

        public static bool IsCacheFileName(string fileName)
        {
            if (string.IsNullOrEmpty(fileName)) return false;
            return CacheRe.IsMatch(fileName);
        }

        public static string BundleBody(List<PackRef> refs)
        {
            var sb = new StringBuilder();
            sb.Append("{\"packs\":[");
            for (int i = 0; i < (refs != null ? refs.Count : 0); i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append('"').Append(MiniJson.Escape(refs[i].Name)).Append('"');
            }
            sb.Append("]}");
            return sb.ToString();
        }

        // ---------------- 묶음 나누기 ----------------

        /// 묶음 zip 을 풀어 wanted 의 Name 별로 검증 통과한 것만 돌려준다.
        public static Dictionary<string, byte[]> SplitBundle(byte[] bundle, List<PackRef> wanted)
        {
            var result = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            if (wanted == null) return result;

            Dictionary<string, byte[]> entries;
            try
            {
                entries = MiniZip.Read(bundle, MaxBundleEntries, MaxPackZipBytes);
            }
            catch
            {
                return result;
            }

            foreach (var r in wanted)
            {
                if (r == null) continue;
                byte[] bytes;
                if (!entries.TryGetValue(r.Name + ".zip", out bytes)) continue;
                if (!Verify(bytes, r)) continue;
                result[r.Name] = bytes;
            }
            return result;
        }

        // ---------------- About.xml ----------------

        public static string AboutXml(List<string> packageIds)
        {
            var sb = new StringBuilder();
            sb.Append("<ModMetaData><name>modLang Korean Pack</name><author>modLang</author>")
              .Append("<packageId>modlang.koreanpack</packageId>")
              .Append("<supportedVersions><li>1.6</li></supportedVersions><loadAfter>");
            if (packageIds != null)
            {
                foreach (var id in packageIds)
                    sb.Append("<li>").Append(HtmlEscape(id)).Append("</li>");
            }
            sb.Append("</loadAfter><description>Korean translations for the selected mods.\n\n")
              .Append(LudeonDisclaimer)
              .Append("</description></ModMetaData>");
            return sb.ToString();
        }

        static string HtmlEscape(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(s.Length + 8);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                switch (c)
                {
                    case '&': sb.Append("&amp;"); break;   // & 를 먼저
                    case '<': sb.Append("&lt;"); break;
                    case '>': sb.Append("&gt;"); break;
                    case '"': sb.Append("&quot;"); break;
                    case '\'': sb.Append("&#x27;"); break;
                    default: sb.Append(c); break;
                }
            }
            return sb.ToString();
        }

        // ---------------- 합치기 ----------------

        /// 서버 pack.json 과 같은 규칙으로 파일들을 합친다. 실패하면 null.
        public static Dictionary<string, string> Merge(List<PackRef> refs, Dictionary<string, byte[]> zipsByName, out List<string> included)
        {
            included = new List<string>();
            if (refs == null || zipsByName == null) return null;

            // About.xml 은 모든 ref 의 package_id 로 먼저 만든다
            var pids = new List<string>(refs.Count);
            foreach (var r in refs) pids.Add(r != null ? r.PackageId : "");

            var files = new Dictionary<string, string>(StringComparer.Ordinal);
            files["About/About.xml"] = AboutXml(pids);

            var written = new HashSet<string>(StringComparer.Ordinal);
            written.Add("about/about.xml");

            foreach (var r in refs)
            {
                if (r == null) return null;
                byte[] zip;
                if (!zipsByName.TryGetValue(r.Name, out zip)) return null;

                Dictionary<string, byte[]> entries;
                try
                {
                    entries = MiniZip.Read(zip, MaxPackEntries, MaxEntryBytes);
                }
                catch
                {
                    return null;
                }

                // MiniZip 은 삭제가 없어 Dictionary 열거 순서 = 중앙 디렉터리 순서
                foreach (var kv in entries)
                {
                    string name = kv.Key;
                    string lower = name.ToLowerInvariant();
                    if (lower.StartsWith("about/", StringComparison.Ordinal)) continue; // About 은 우리 것만
                    if (!written.Add(lower)) continue;                                  // 먼저 온 팩이 이김
                    if (!PackLogic.IsSafePackPath(name)) return null;
                    files[name] = new UTF8Encoding(false).GetString(kv.Value);
                }

                included.Add(r.Slug);
            }
            return files;
        }
    }

    /// 서버가 붐빌 때(503 + Retry-After, 또는 속도 제한 429) 다시 묻는 규칙(T-166). 순수 로직 — 시험 프로젝트에서도 컴파일된다.
    /// 거절된 요청은 서버가 계산을 시작하지 않은 것이라(web loadshed) 다시 보내도 안전하다.
    public static class RetryPolicy
    {
        public const int MaxRetries = 3;
        public const float MaxDelaySeconds = 30f;
        const float BaseDelaySeconds = 2f;

        public static bool IsRetryable(long responseCode)
        {
            return responseCode == 503 || responseCode == 429;
        }

        /// Retry-After 의 초 값(0 이상 정수). HTTP 날짜 형식·잘못된 값은 null.
        public static int? ParseRetryAfter(string value)
        {
            if (string.IsNullOrEmpty(value)) return null;
            string v = value.Trim();
            if (v.Length == 0 || v.Length > 6) return null;
            for (int i = 0; i < v.Length; i++)
                if (v[i] < '0' || v[i] > '9') return null;
            return int.Parse(v, System.Globalization.CultureInfo.InvariantCulture);
        }

        /// attempt 번째(0부터) 다시 묻기 전 기다릴 초. jitter01 은 [0,1) 난수.
        /// Retry-After 가 있으면 그 값 이상(흔들림은 더하기만, 최대 1.5배), 없으면 2·4·8초 × (0.5~1.5). 상한 30초.
        public static float Delay(int attempt, string retryAfter, double jitter01)
        {
            if (jitter01 < 0) jitter01 = 0;
            if (jitter01 >= 1) jitter01 = 0.999;
            int? ra = ParseRetryAfter(retryAfter);
            double d;
            if (ra.HasValue)
            {
                d = Math.Max(1, ra.Value) * (1.0 + 0.5 * jitter01);
            }
            else
            {
                int n = Math.Max(0, Math.Min(attempt, 10));
                d = BaseDelaySeconds * Math.Pow(2, n) * (0.5 + jitter01);
            }
            if (d > MaxDelaySeconds) d = MaxDelaySeconds;
            return (float)d;
        }

        /// attempt = 이미 다시 물은 횟수. 다시 물어야 하면 true 와 기다릴 초.
        public static bool ShouldRetry(long responseCode, int attempt, string retryAfter, double jitter01, out float delaySeconds)
        {
            delaySeconds = 0f;
            if (!IsRetryable(responseCode) || attempt < 0 || attempt >= MaxRetries) return false;
            delaySeconds = Delay(attempt, retryAfter, jitter01);
            return true;
        }
    }
}
