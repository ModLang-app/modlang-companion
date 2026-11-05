// modLang Companion 순수 로직 (Unity/Verse 비의존, System.* 만 사용). net472 + net8 공용.
using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace ModlangCompanion
{
    /// 로그에서 개인정보(사용자 경로, SteamID)를 가리고, 과도하게 큰 로그를 잘라낸다.
    public static class LogMask
    {
        public const int MaxChars = 2900000;
        public const int HeadChars = 20000;

        const string UserPlaceholder = "<user>";
        const string NameChars = @"[^\\/\r\n""'<>|:*?]+";

        // C:\Users\<name>\ 와 C:/Users/<name>/ (드라이브 문자 아무거나, Users 대소문자 무시)
        static readonly Regex WindowsUserRe = new Regex(
            @"[A-Za-z]:[\\/]Users[\\/](?<name>" + NameChars + @")[\\/]",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        static readonly Regex HomeUserRe = new Regex(
            @"/home/(?<name>" + NameChars + @")/", RegexOptions.Compiled);

        static readonly Regex MacUserRe = new Regex(
            @"/Users/(?<name>" + NameChars + @")/", RegexOptions.Compiled);

        static readonly Regex SteamIdRe = new Regex(
            @"(?<!\d)7656119\d{10}(?!\d)", RegexOptions.Compiled);

        static readonly Regex EmailRe = new Regex(
            @"[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}", RegexOptions.Compiled);

        // 옥텟은 evaluator 에서 0-255 를 검증하며, 127.0.0.1 은 건드리지 않는다.
        static readonly Regex Ipv4Re = new Regex(
            @"(?<![\d.])(?:\d{1,3}\.){3}\d{1,3}(?![\d.])", RegexOptions.Compiled);

        /// 사용자 경로/SteamID/이메일/IPv4 를 플레이스홀더로 치환하고 치환 횟수를 돌려준다. (127.0.0.1 은 유지)
        public static string Mask(string text, out int count)
        {
            count = 0;
            if (string.IsNullOrEmpty(text)) return text ?? "";

            int n = 0;

            string s = WindowsUserRe.Replace(text, m =>
            {
                bool forward = m.Value.Length > 2 && m.Value[2] == '/';
                if (m.Groups["name"].Value != UserPlaceholder) n++;
                return forward ? "C:/Users/" + UserPlaceholder + "/"
                               : "C:\\Users\\" + UserPlaceholder + "\\";
            });

            s = HomeUserRe.Replace(s, m => { n++; return "/home/" + UserPlaceholder + "/"; });
            s = MacUserRe.Replace(s, m => { n++; return "/Users/" + UserPlaceholder + "/"; });
            s = SteamIdRe.Replace(s, m => { n++; return "<steamid>"; });
            s = EmailRe.Replace(s, m => { n++; return "<email>"; });
            s = Ipv4Re.Replace(s, m =>
            {
                string v = m.Value;
                if (v == "127.0.0.1") return v; // 루프백은 그대로 둔다
                foreach (string o in v.Split('.'))
                {
                    int x;
                    if (!int.TryParse(o, out x) || x < 0 || x > 255) return v; // 유효하지 않은 옥텟은 그대로
                }
                n++;
                return "<ip>";
            });

            count = n;
            return s;
        }

        /// 너무 긴 로그는 앞 HeadChars + 뒤 MaxChars 만 남긴다.
        public static string Truncate(string text)
        {
            if (text == null) return "";
            if (text.Length <= MaxChars) return text;
            return text.Substring(0, HeadChars)
                 + "\n[modLang] … truncated …\n"
                 + text.Substring(text.Length - MaxChars);
        }

        /// 앞에서부터 n 줄만 남긴다(줄바꿈 \n 으로 다시 연결).
        public static string FirstLines(string text, int n)
        {
            if (string.IsNullOrEmpty(text) || n <= 0) return "";
            string[] parts = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            int take = Math.Min(n, parts.Length);
            var sb = new StringBuilder();
            for (int i = 0; i < take; i++)
            {
                if (i > 0) sb.Append('\n');
                sb.Append(parts[i]);
            }
            return sb.ToString();
        }
    }

    /// 번역 파이프라인의 순수 텍스트/JSON/XML 유틸.
    public static class TransUtil
    {
        public const string KoreanFolder = "Korean (한국어)";

        const string Marker = "\n[modLang] … truncated …\n";
        const string TruncateMarker = "\n[modLang] … truncated …\n";

        static readonly Regex TokenRe = new Regex(@"\{[^{}]*\}|\[[^\[\]]*\]", RegexOptions.Compiled);

        // ---- 플레이스홀더 ----

        public static List<string> Tokens(string s)
        {
            var list = new List<string>();
            if (string.IsNullOrEmpty(s)) return list;
            foreach (Match m in TokenRe.Matches(s)) list.Add(m.Value);
            list.Sort(StringComparer.Ordinal);
            return list;
        }

        public static bool PlaceholdersMatch(string src, string dst)
        {
            List<string> a = Tokens(src);
            List<string> b = Tokens(dst);
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++)
                if (!string.Equals(a[i], b[i], StringComparison.Ordinal)) return false;
            return true;
        }

        // ---- 응답 파싱 ----

        public static string StripFences(string s)
        {
            if (s == null) return "";
            s = s.Trim();
            if (s.StartsWith("```", StringComparison.Ordinal))
            {
                int nl = s.IndexOf('\n');
                s = nl < 0 ? "" : s.Substring(nl + 1);
                s = s.TrimEnd();
                if (s.EndsWith("```", StringComparison.Ordinal)) s = s.Substring(0, s.Length - 3);
            }
            return s.Trim();
        }

        public static string ExtractContent(string chatJson)
        {
            if (string.IsNullOrEmpty(chatJson)) return null;
            try
            {
                var root = MiniJson.Parse(chatJson) as Dictionary<string, object>;
                if (root == null) return null;

                object choices;
                if (!root.TryGetValue("choices", out choices)) return null;
                var arr = choices as List<object>;
                if (arr == null || arr.Count == 0) return null;

                var first = arr[0] as Dictionary<string, object>;
                if (first == null) return null;

                object message;
                if (!first.TryGetValue("message", out message)) return null;
                var msg = message as Dictionary<string, object>;
                if (msg == null) return null;

                object content;
                if (!msg.TryGetValue("content", out content)) return null;
                return content as string;
            }
            catch
            {
                return null;
            }
        }

        public static Dictionary<string, string> ParseIdMap(string content)
        {
            var map = new Dictionary<string, string>();
            if (string.IsNullOrEmpty(content)) return map;
            try
            {
                string s = StripFences(content);
                int first = s.IndexOf('{');
                int last = s.LastIndexOf('}');
                if (first < 0 || last <= first) return map;

                s = s.Substring(first, last - first + 1);
                var obj = MiniJson.Parse(s) as Dictionary<string, object>;
                if (obj == null) return map;

                foreach (var kv in obj)
                {
                    var str = kv.Value as string;
                    if (str != null) map[kv.Key] = str;
                }
            }
            catch
            {
                // 파싱 실패는 빈 사전으로 수렴
            }
            return map;
        }

        // ---- 패키지 ID / 폴더 ----

        public static string SanitizePackageId(string id)
        {
            if (string.IsNullOrEmpty(id)) return "unknown";
            string lower = id.ToLowerInvariant();
            var sb = new StringBuilder(lower.Length);
            for (int i = 0; i < lower.Length; i++)
            {
                char c = lower[i];
                if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '.') sb.Append(c);
            }
            string s = sb.ToString();
            while (s.IndexOf("..", StringComparison.Ordinal) >= 0)
                s = s.Replace("..", ".");
            s = s.Trim('.');
            return s.Length == 0 ? "unknown" : s;
        }

        public static string PersonalPackageId(string id)
        {
            return "modlang.personal." + SanitizePackageId(id);
        }

        public static string PersonalFolderName(string id)
        {
            return "modLang_Personal_" + SanitizePackageId(id).Replace('.', '_');
        }

        // ---- XML ----

        public static string XmlEscape(string s)
        {
            if (s == null) return "";
            var sb = new StringBuilder(s.Length + 8);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                switch (c)
                {
                    case '&': sb.Append("&amp;"); break;
                    case '<': sb.Append("&lt;"); break;
                    case '>': sb.Append("&gt;"); break;
                    case '"': sb.Append("&quot;"); break;
                    case '\'': sb.Append("&apos;"); break;
                    default:
                        if (c == '\t' || c == '\n' || c == '\r') sb.Append(c);
                        else if (c >= 0x20 && c != '\uFFFE' && c != '\uFFFF') sb.Append(c);
                        break;
                }
            }
            return sb.ToString();
        }

        static bool IsXmlName(string n)
        {
            try { System.Xml.XmlConvert.VerifyName(n); return true; } catch { return false; }
        }

        public static string LanguageDataXml(IEnumerable<KeyValuePair<string, string>> entries)
        {
            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<LanguageData>\n");

            if (entries != null)
            {
                foreach (var kv in entries)
                {
                    if (kv.Key == null || !IsXmlName(kv.Key)) continue;

                    // 실제 개행은 RimWorld 관례대로 백슬래시+n 두 문자로 기록한다.
                    string raw = (kv.Value ?? "").Replace("\r\n", "\n").Replace('\r', '\n');
                    string value = XmlEscape(raw).Replace("\n", "\\n");

                    sb.Append("  <").Append(kv.Key).Append('>')
                      .Append(value)
                      .Append("</").Append(kv.Key).Append(">\n");
                }
            }

            sb.Append("</LanguageData>\n");
            return sb.ToString();
        }

        public static string AboutXml(string modName, string originalPackageId, string personalPackageId, bool partial = false)
        {
            string name = "[개인용] " + (modName ?? "") + " 한국어 (modLang 개인 번역)" + (partial ? " (일부)" : "");
            string desc =
                "Personal machine translation of \"" + (modName ?? "") + "\", produced locally with the user's own AI API key. "
                + "For personal use only. It must not be uploaded, redistributed or shared anywhere.\n"
                + "이 번역은 사용자 본인의 AI API 키로 만든 개인용 기계 번역입니다. 개인적 사용 목적으로만 쓰세요. "
                + "업로드하거나 공유·배포해서는 안 됩니다.";

            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<ModMetaData>\n");
            sb.Append("  <name>").Append(XmlEscape(name)).Append("</name>\n");
            sb.Append("  <author>modLang Companion (local)</author>\n");
            sb.Append("  <packageId>").Append(XmlEscape(personalPackageId ?? "")).Append("</packageId>\n");
            sb.Append("  <description>").Append(XmlEscape(desc)).Append("</description>\n");
            sb.Append("  <supportedVersions>\n    <li>1.6</li>\n  </supportedVersions>\n");
            if (!string.IsNullOrEmpty(originalPackageId))
                sb.Append("  <loadAfter>\n    <li>").Append(XmlEscape(originalPackageId)).Append("</li>\n  </loadAfter>\n");
            sb.Append("</ModMetaData>\n");
            return sb.ToString();
        }

        // ---- 엔드포인트 ----

        public static bool IsSafeEndpoint(string url)
        {
            if (string.IsNullOrEmpty(url)) return false;

            Uri u;
            if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out u)) return false;
            if (string.IsNullOrEmpty(u.Host)) return false;

            if (string.Equals(u.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) return true;
            if (!string.Equals(u.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)) return false;

            // http 는 정확히 localhost / 127.0.0.1 이면서 루프백일 때만 허용 (userinfo/서브도메인 트릭 차단).
            bool loopbackHost = string.Equals(u.Host, "localhost", StringComparison.OrdinalIgnoreCase)
                                || u.Host == "127.0.0.1";
            return loopbackHost && u.IsLoopback;
        }

        public static string EndpointHost(string url)
        {
            if (!string.IsNullOrEmpty(url))
            {
                Uri u;
                if (Uri.TryCreate(url.Trim(), UriKind.Absolute, out u) && !string.IsNullOrEmpty(u.Host)) return u.Host;
            }
            return "?";
        }

        // ---- 용어집 / 프롬프트 ----

        public static List<KeyValuePair<string, string>> MatchGlossary(
            IEnumerable<string> batchEnglish,
            List<KeyValuePair<string, string>> glossary,
            int max)
        {
            var result = new List<KeyValuePair<string, string>>();
            if (glossary == null || max <= 0) return result;

            var sb = new StringBuilder();
            if (batchEnglish != null)
            {
                foreach (string s in batchEnglish)
                {
                    if (string.IsNullOrEmpty(s)) continue;
                    if (sb.Length > 0) sb.Append('\n');
                    sb.Append(s);
                }
            }
            if (sb.Length == 0) return result;
            string haystack = sb.ToString();

            foreach (var kv in glossary)
            {
                if (result.Count >= max) break;

                string en = kv.Key;
                if (string.IsNullOrEmpty(en) || en.Length < 3) continue;

                string pattern = @"(?<![\p{L}\p{N}_])" + Regex.Escape(en) + @"(?![\p{L}\p{N}_])";
                try
                {
                    if (Regex.IsMatch(haystack, pattern, RegexOptions.IgnoreCase)) result.Add(kv);
                }
                catch
                {
                    // 이상한 패턴은 무시
                }
            }
            return result;
        }

        public static string SystemPrompt(List<KeyValuePair<string, string>> glossaryTerms)
        {
            var sb = new StringBuilder();
            sb.Append("You translate RimWorld mod strings from English to Korean. ")
              .Append("Keep placeholders such as {0}, {PAWN_nameDef}, [PAWN_pronoun], <color=...> tags ")
              .Append("and literal \\n sequences exactly as in the source. ")
              .Append("Keep the game's tone (polite/neutral game text). ")
              .Append("Return ONLY a JSON object mapping each given id to its Korean translation, ")
              .Append("no commentary, no code fences.");

            if (glossaryTerms != null && glossaryTerms.Count > 0)
            {
                sb.Append('\n').Append("Use these official RimWorld Korean terms:");
                foreach (var kv in glossaryTerms)
                    sb.Append('\n').Append(kv.Key).Append(" -> ").Append(kv.Value);
            }
            return sb.ToString();
        }

        public static string BuildRequestJson(string model, string systemPrompt,
            List<KeyValuePair<string, string>> idToEnglish)
        {
            var sb = new StringBuilder();
            sb.Append("{\"model\":\"").Append(MiniJson.Escape(model ?? "")).Append("\",");
            sb.Append("\"messages\":[");
            sb.Append("{\"role\":\"system\",\"content\":\"").Append(MiniJson.Escape(systemPrompt ?? "")).Append("\"},");
            sb.Append("{\"role\":\"user\",\"content\":\"")
              .Append(MiniJson.Escape(BuildUserObject(idToEnglish)))
              .Append("\"}");
            sb.Append("],\"temperature\":0.2}");
            return sb.ToString();
        }

        public static string BuildUserObject(List<KeyValuePair<string, string>> pairs)
        {
            var sb = new StringBuilder();
            sb.Append('{');
            if (pairs != null)
            {
                for (int i = 0; i < pairs.Count; i++)
                {
                    if (i > 0) sb.Append(',');
                    sb.Append('"').Append(MiniJson.Escape(pairs[i].Key)).Append("\":\"")
                      .Append(MiniJson.Escape(pairs[i].Value ?? "")).Append('"');
                }
            }
            sb.Append('}');
            return sb.ToString();
        }

        public static string MaskKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return "";
            if (key.Length <= 4) return "••••";
            return "••••" + key.Substring(key.Length - 4);
        }
    }

    /// 옵트인 익명 사용자 오류 리포트를 만든다(서버 스키마와 정확히 일치해야 함).
    public static class UserReport
    {
        public const string ConsentVersion = "2026-11-06";
        public const int MaxGroups = 20;
        public const int MaxMods = 1000;
        public const int BudgetBytes = 48000;
        public const int MaxBytes = 65536;

        static readonly Regex EmailRx = new Regex(@"[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}", RegexOptions.Compiled);
        static readonly Regex Ipv4Rx = new Regex(@"\b\d{1,3}(?:\.\d{1,3}){3}\b", RegexOptions.Compiled);
        static readonly Regex WinPathRx = new Regex(@"[A-Za-z]:[\\/]\S*", RegexOptions.Compiled);
        static readonly Regex UnixPathRx = new Regex(@"(?<![\w<])/(?:[\w.\-<>]+/)+[\w.\-<>]*", RegexOptions.Compiled);
        static readonly Regex HashRx = new Regex(@"<[0-9a-f]{16,}>", RegexOptions.Compiled);
        static readonly Regex HexRx = new Regex(@"0x[0-9A-Fa-f]+", RegexOptions.Compiled);
        static readonly Regex DigitRx = new Regex(@"\d+", RegexOptions.Compiled);
        static readonly Regex WsRx = new Regex(@"\s+", RegexOptions.Compiled);
        static readonly Regex PidRx = new Regex(@"^[a-z0-9_.\-]{1,100}$", RegexOptions.Compiled);
        static readonly Regex GameVerRx = new Regex(@"^[0-9A-Za-z][0-9A-Za-z._ -]{0,39}$", RegexOptions.Compiled);
        static readonly Regex FrameRx = new Regex(@"^[A-Za-z0-9_.<>+`]{1,120}$", RegexOptions.Compiled);

        /// 서명 정규화(멱등). 개인정보/숫자 마스킹 후 160자로 자른다.
        public static string NormalizeSignature(string message)
        {
            string s = message ?? "";
            s = EmailRx.Replace(s, "<email>");
            s = Ipv4Rx.Replace(s, "<ip>");
            s = WinPathRx.Replace(s, "<path>");
            s = UnixPathRx.Replace(s, "<path>");
            s = HashRx.Replace(s, "<hash>");
            s = HexRx.Replace(s, "<hex>");
            s = DigitRx.Replace(s, "#");
            s = WsRx.Replace(s, " ").Trim();
            if (s.Length > 160) s = s.Substring(0, 160);
            if (s.Length == 0) return "?";
            return s;
        }

        /// "at " 프레임에서 메서드명만 허용 문자로 추출(<=120, 없으면 null).
        public static string FrameMethod(string frame)
        {
            if (frame == null) return null;
            if (!frame.StartsWith("at ", StringComparison.Ordinal)) return null;
            string rest = frame.Substring(3);
            int i = 0;
            while (i < rest.Length && !char.IsWhiteSpace(rest[i])) i++;
            string tok = rest.Substring(0, i);
            StringBuilder sb = new StringBuilder();
            for (int k = 0; k < tok.Length; k++)
            {
                char c = tok[k];
                if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9')
                    || c == '_' || c == '.' || c == '<' || c == '>' || c == '+' || c == '`')
                    sb.Append(c);
            }
            string res = sb.ToString();
            if (res.Length > 120) res = res.Substring(0, 120);
            return res.Length == 0 ? null : res;
        }

        /// 분석 응답 + mods + game_version으로 제출용 JSON 문자열을 만든다.
        public static string BuildSubmission(Dictionary<string, object> analysis, List<string> mods, string gameVersion)
        {
            string verdict = "warn";
            List<object> rawGroups = null;
            if (analysis != null)
            {
                object v; if (analysis.TryGetValue("verdict", out v)) { string vs = v as string; if (vs == "fail" || vs == "warn" || vs == "ok") verdict = vs; }
                object g; if (analysis.TryGetValue("groups", out g)) rawGroups = g as List<object>;
            }

            string gv = null;
            if (gameVersion != null && GameVerRx.IsMatch(gameVersion)) gv = gameVersion;

            List<string> cleanMods = new List<string>();
            if (mods != null)
            {
                HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
                for (int i = 0; i < mods.Count && cleanMods.Count < MaxMods; i++)
                {
                    string m = mods[i];
                    if (m == null) continue;
                    string lm = m.ToLowerInvariant();
                    if (!PidRx.IsMatch(lm)) continue;
                    if (seen.Add(lm)) cleanMods.Add(lm);
                }
            }

            List<Dictionary<string, object>> cleanGroups = new List<Dictionary<string, object>>();
            if (rawGroups != null)
            {
                for (int i = 0; i < rawGroups.Count && cleanGroups.Count < MaxGroups; i++)
                {
                    var gd = rawGroups[i] as Dictionary<string, object>;
                    if (gd != null) cleanGroups.Add(gd);
                }
            }

            // 예산 초과 시 마지막 mod부터 버린다.
            while (true)
            {
                string json = RenderSubmission(gv, verdict, cleanMods, cleanGroups);
                if (Encoding.UTF8.GetByteCount(json) <= BudgetBytes) return json;
                if (cleanMods.Count == 0) return json;
                cleanMods.RemoveAt(cleanMods.Count - 1);
            }
        }

        /// 리포트할 그룹이 있는지.
        public static bool HasReportable(Dictionary<string, object> analysis)
        {
            if (analysis == null) return false;
            object g; if (!analysis.TryGetValue("groups", out g)) return false;
            var list = g as List<object>;
            return list != null && list.Count > 0;
        }

        /// 제출 직전 안전 검증. OK면 null, 아니면 짧은 영문 오류.
        public static string Validate(string json)
        {
            if (json == null) return "invalid json";
            if (Encoding.UTF8.GetByteCount(json) > MaxBytes) return "too large";
            var d = MiniJson.Parse(json) as Dictionary<string, object>;
            if (d == null) return "invalid json";

            string[] top = { "v", "game_version", "verdict", "mods", "groups", "consent", "consent_version" };
            foreach (string k in d.Keys) if (Array.IndexOf(top, k) < 0) return "unknown key: " + k;
            if (d.Count != 7) return "missing keys";

            object ov; if (!d.TryGetValue("v", out ov) || !(ov is double) || (double)ov != 1.0) return "bad v";

            object ogv; if (!d.TryGetValue("game_version", out ogv)) return "missing game_version";
            if (ogv != null) { string gvs = ogv as string; if (gvs == null || !GameVerRx.IsMatch(gvs)) return "bad game_version"; }

            object ovd; if (!d.TryGetValue("verdict", out ovd)) return "missing verdict";
            string verd = ovd as string;
            if (verd != "fail" && verd != "warn" && verd != "ok") return "bad verdict";

            object om; if (!d.TryGetValue("mods", out om)) return "missing mods";
            var mods = om as List<object>;
            if (mods == null) return "bad mods";
            if (mods.Count > MaxMods) return "too many mods";
            foreach (object m in mods) { string ms = m as string; if (ms == null || !PidRx.IsMatch(ms)) return "bad mod"; }

            object og; if (!d.TryGetValue("groups", out og)) return "missing groups";
            var groups = og as List<object>;
            if (groups == null) return "bad groups";
            if (groups.Count > MaxGroups) return "too many groups";
            foreach (object go in groups)
            {
                var gd = go as Dictionary<string, object>;
                if (gd == null) return "bad group";
                string err = ValidateGroup(gd);
                if (err != null) return err;
            }

            object oc; if (!d.TryGetValue("consent", out oc) || !(oc is bool) || !(bool)oc) return "consent not true";

            object ocv; if (!d.TryGetValue("consent_version", out ocv)) return "missing consent_version";
            string cv = ocv as string;
            if (cv != ConsentVersion) return "consent_version mismatch";

            return null;
        }

        static string ValidateGroup(Dictionary<string, object> gd)
        {
            string[] allowed = { "severity", "signature", "count", "suspects", "frames" };
            foreach (string k in gd.Keys) if (Array.IndexOf(allowed, k) < 0) return "unknown group key: " + k;
            if (gd.Count != 5) return "missing group keys";

            object os; if (!gd.TryGetValue("severity", out os)) return "missing severity";
            string sev = os as string;
            if (sev != "fatal" && sev != "check" && sev != "ignore") return "bad severity";

            object osig; if (!gd.TryGetValue("signature", out osig)) return "missing signature";
            string sig = osig as string;
            if (sig == null || sig.Length < 1 || sig.Length > 160) return "bad signature";

            object ocnt; if (!gd.TryGetValue("count", out ocnt)) return "missing count";
            if (!(ocnt is double)) return "bad count";
            double cd = (double)ocnt;
            if (cd < 1 || cd != Math.Floor(cd) || cd > int.MaxValue) return "bad count";

            object osu; if (!gd.TryGetValue("suspects", out osu)) return "missing suspects";
            var suspects = osu as List<object>;
            if (suspects == null) return "bad suspects";
            if (suspects.Count > 8) return "too many suspects";
            foreach (object so in suspects)
            {
                var sd = so as Dictionary<string, object>;
                if (sd == null) return "bad suspect";
                string err = ValidateSuspect(sd);
                if (err != null) return err;
            }

            object ofr; if (!gd.TryGetValue("frames", out ofr)) return "missing frames";
            var frames = ofr as List<object>;
            if (frames == null) return "bad frames";
            if (frames.Count > 3) return "too many frames";
            foreach (object fo2 in frames) { string fr = fo2 as string; if (fr == null || !FrameRx.IsMatch(fr)) return "bad frame"; }

            return null;
        }

        static string ValidateSuspect(Dictionary<string, object> sd)
        {
            string[] allowed = { "package_id", "reason" };
            foreach (string k in sd.Keys) if (Array.IndexOf(allowed, k) < 0) return "unknown suspect key: " + k;
            if (sd.Count != 2) return "missing suspect keys";

            object op; if (!sd.TryGetValue("package_id", out op)) return "missing package_id";
            string pid = op as string;
            if (pid == null || !PidRx.IsMatch(pid)) return "bad package_id";

            object or; if (!sd.TryGetValue("reason", out or)) return "missing reason";
            string reason = or as string;
            if (reason != "frame" && reason != "message" && reason != "patch" && reason != "name") return "bad reason";

            return null;
        }

        static string RenderSubmission(string gameVersion, string verdict, List<string> mods, List<Dictionary<string, object>> groups)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("{\n");
            sb.Append("  \"v\": 1,\n");
            sb.Append("  \"game_version\": ");
            if (gameVersion == null) sb.Append("null");
            else sb.Append('"').Append(MiniJson.Escape(gameVersion)).Append('"');
            sb.Append(",\n");
            sb.Append("  \"verdict\": \"").Append(MiniJson.Escape(verdict)).Append("\",\n");

            sb.Append("  \"mods\": ");
            if (mods.Count == 0) sb.Append("[]");
            else
            {
                sb.Append("[\n");
                for (int i = 0; i < mods.Count; i++)
                {
                    sb.Append("    \"").Append(MiniJson.Escape(mods[i])).Append('"');
                    if (i < mods.Count - 1) sb.Append(',');
                    sb.Append('\n');
                }
                sb.Append("  ]");
            }
            sb.Append(",\n");

            sb.Append("  \"groups\": ");
            if (groups.Count == 0) sb.Append("[]");
            else
            {
                sb.Append("[\n");
                for (int i = 0; i < groups.Count; i++)
                {
                    RenderGroup(sb, groups[i]);
                    if (i < groups.Count - 1) sb.Append(',');
                    sb.Append('\n');
                }
                sb.Append("  ]");
            }
            sb.Append(",\n");

            sb.Append("  \"consent\": true,\n");
            sb.Append("  \"consent_version\": \"").Append(ConsentVersion).Append("\"\n");
            sb.Append("}");
            return sb.ToString();
        }

        static void RenderGroup(StringBuilder sb, Dictionary<string, object> gd)
        {
            string sev = "check";
            object so; if (gd.TryGetValue("severity", out so)) { string ss = so as string; if (ss == "fatal" || ss == "check" || ss == "ignore") sev = ss; }

            string sig = "?";
            object mo; if (gd.TryGetValue("message", out mo)) sig = NormalizeSignature(mo as string);
            if (sig.Length == 0) sig = "?";

            int count = 1;
            object co; if (gd.TryGetValue("count", out co) && co is double) { int cc = (int)(double)co; if (cc > 1) count = cc; }

            List<KeyValuePair<string, string>> suspects = new List<KeyValuePair<string, string>>();
            object su; if (gd.TryGetValue("suspects", out su))
            {
                var list = su as List<object>;
                if (list != null)
                {
                    HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
                    for (int i = 0; i < list.Count && suspects.Count < 8; i++)
                    {
                        var sd = list[i] as Dictionary<string, object>;
                        if (sd == null) continue;
                        object po; string pid = sd.TryGetValue("package_id", out po) ? po as string : null;
                        if (pid == null) continue;
                        pid = pid.ToLowerInvariant();
                        if (!PidRx.IsMatch(pid)) continue;
                        if (!seen.Add(pid)) continue;
                        string reason = "frame";
                        object eo; if (sd.TryGetValue("evidence", out eo)) { string ev = eo as string; if (ev == "frame" || ev == "message" || ev == "patch" || ev == "name") reason = ev; }
                        suspects.Add(new KeyValuePair<string, string>(pid, reason));
                    }
                }
            }

            List<string> frames = new List<string>();
            object fo; if (gd.TryGetValue("frames", out fo))
            {
                var list = fo as List<object>;
                if (list != null)
                {
                    for (int i = 0; i < list.Count && frames.Count < 3; i++)
                    {
                        string fv = FrameMethod(list[i] as string);
                        if (fv != null) frames.Add(fv);
                    }
                }
            }

            sb.Append("    {\n");
            sb.Append("      \"severity\": \"").Append(sev).Append("\",\n");
            sb.Append("      \"signature\": \"").Append(MiniJson.Escape(sig)).Append("\",\n");
            sb.Append("      \"count\": ").Append(count.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append(",\n");

            sb.Append("      \"suspects\": ");
            if (suspects.Count == 0) sb.Append("[]");
            else
            {
                sb.Append("[\n");
                for (int i = 0; i < suspects.Count; i++)
                {
                    sb.Append("        {\n");
                    sb.Append("          \"package_id\": \"").Append(MiniJson.Escape(suspects[i].Key)).Append("\",\n");
                    sb.Append("          \"reason\": \"").Append(suspects[i].Value).Append("\"\n");
                    sb.Append("        }");
                    if (i < suspects.Count - 1) sb.Append(',');
                    sb.Append('\n');
                }
                sb.Append("      ]");
            }
            sb.Append(",\n");

            sb.Append("      \"frames\": ");
            if (frames.Count == 0) sb.Append("[]");
            else
            {
                sb.Append("[\n");
                for (int i = 0; i < frames.Count; i++)
                {
                    sb.Append("        \"").Append(MiniJson.Escape(frames[i])).Append('"');
                    if (i < frames.Count - 1) sb.Append(',');
                    sb.Append('\n');
                }
                sb.Append("      ]");
            }
            sb.Append('\n');
            sb.Append("    }");
        }
    }
}
