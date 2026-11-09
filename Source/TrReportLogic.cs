using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace ModlangCompanion
{
    /// 불러온 modLang 번역팩의 문장 하나(T-091).
    public class TrEntry
    {
        public string Slug = "";
        public string PackageId = "";
        public string ModName = "";
        public string Key = "";
        public string Korean = "";
        public string English = "";
    }

    /// 검색 결과 한 줄 — 점수가 클수록 앞.
    public class TrMatch
    {
        public TrEntry Entry;
        public int Score;
    }

    /// 「이 문장 신고」의 순수 로직(게임 API 없음 — 시험 프로젝트에서도 컴파일된다).
    public static class TrReportLogic
    {
        public const string Path = "/v1/translation-reports";
        public const int MaxText = 300, MaxSuggest = 300, MaxNote = 500, MaxKey = 300, MaxGameVersion = 40, MaxResults = 50, MinQuery = 2;
        public static readonly string[] Kinds = { "mistranslation", "awkward", "term", "english", "garbled", "other" };

        private static readonly Regex NonSlugRegex = new Regex("[^a-z0-9]+", RegexOptions.Compiled);
        private static readonly Regex TagRegex = new Regex("<[^<>]*>", RegexOptions.Compiled);
        private static readonly Regex BracePlaceholderRegex = new Regex(@"\{[^{}]*\}", RegexOptions.Compiled);
        private static readonly Regex BracketPlaceholderRegex = new Regex(@"\[[^\[\]]*\]", RegexOptions.Compiled);
        private static readonly Regex JosaPlaceholderRegex = new Regex(@"[가-힣]{1,2}\([가-힣]{1,2}\)", RegexOptions.Compiled);

        private sealed class ScoredMatch
        {
            public TrEntry Entry;
            public int Score;
            public int Distance;
        }

        public static string KindLabelKey(string kind)
        {
            return "ModlangTrKind_" + kind;
        }

        public static string Slugify(string packageId)
        {
            if (packageId == null) return "";
            string s = packageId.ToLowerInvariant();
            s = NonSlugRegex.Replace(s, "_");
            return s.Trim('_');
        }

        public static string ResolveSlug(string fileName, bool keyed, ICollection<string> slugs)
        {
            if (fileName == null || slugs == null || slugs.Count == 0) return null;

            int sep = fileName.LastIndexOfAny(new[] { '/', '\\' });
            string name = sep >= 0 ? fileName.Substring(sep + 1) : fileName;
            int dot = name.LastIndexOf('.');
            if (dot >= 0) name = name.Substring(0, dot);
            name = name.ToLowerInvariant();
            if (name.Length == 0) return null;

            if (keyed)
            {
                string best = null;
                foreach (string s in slugs)
                {
                    if (string.IsNullOrEmpty(s)) continue;
                    if (name.Length > s.Length + 1 && name.StartsWith(s + "_", StringComparison.Ordinal))
                    {
                        if (best == null || s.Length > best.Length) best = s;
                    }
                }
                return best;
            }

            foreach (string s in slugs)
            {
                if (string.Equals(s, name, StringComparison.Ordinal)) return s;
            }
            return null;
        }

        public static string NormalizeForSearch(string s)
        {
            if (s == null) return "";
            s = TagRegex.Replace(s, "");
            s = s.ToLowerInvariant();

            var sb = new StringBuilder(s.Length);
            bool pendingSpace = false;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (char.IsWhiteSpace(c))
                {
                    pendingSpace = true;
                }
                else
                {
                    if (pendingSpace && sb.Length > 0) sb.Append(' ');
                    sb.Append(c);
                    pendingSpace = false;
                }
            }
            return sb.ToString();
        }

        public static List<TrMatch> Search(IList<TrEntry> entries, string query, int max = MaxResults)
        {
            var result = new List<TrMatch>();
            if (entries == null || query == null) return result;

            string q = NormalizeForSearch(query);
            if (q.Length < MinQuery) return result;
            string qc = RemoveSpaces(q);

            var hits = new List<ScoredMatch>();
            foreach (TrEntry entry in entries)
            {
                if (entry == null) continue;
                string k = NormalizeForSearch(entry.Korean);
                if (k.Length == 0) continue;
                string kc = RemoveSpaces(k);

                int score = Score(k, kc, q, qc);
                if (score <= 0) continue;

                hits.Add(new ScoredMatch
                {
                    Entry = entry,
                    Score = score,
                    Distance = Math.Abs(kc.Length - qc.Length)
                });
            }

            hits.Sort(CompareHits);
            int take = max <= 0 ? MaxResults : max;
            int n = Math.Min(take, hits.Count);
            for (int i = 0; i < n; i++)
            {
                result.Add(new TrMatch { Entry = hits[i].Entry, Score = hits[i].Score });
            }
            return result;
        }

        public static string Validate(string kind, string suggestion, string note)
        {
            if (string.IsNullOrEmpty(kind) || Array.IndexOf(Kinds, kind) < 0) return "ModlangTrErrKind";
            if ((suggestion ?? "").Trim().Length > MaxSuggest) return "ModlangTrErrSuggest";
            if ((note ?? "").Trim().Length > MaxNote) return "ModlangTrErrNote";
            return null;
        }

        public static string BuildPayload(TrEntry entry, string kind, string suggestion, string note, string gameVersion)
        {
            if (entry == null) return null;
            if (Validate(kind, suggestion, note) != null) return null;

            string text = (entry.Korean ?? "").Trim();
            if (text.Length == 0) return null;
            if (string.IsNullOrEmpty(entry.Slug) && string.IsNullOrEmpty(entry.PackageId)) return null;

            string slug = entry.Slug ?? "";
            string packageId = entry.PackageId ?? "";
            string key = Cut(entry.Key ?? "", MaxKey);
            text = Cut(text, MaxText);
            string version = Cut((gameVersion ?? "").Trim(), MaxGameVersion);
            string sug = (suggestion ?? "").Trim();
            string noteText = (note ?? "").Trim();

            var sb = new StringBuilder();
            sb.Append('{');
            AppendJsonString(sb, "slug", slug);
            sb.Append(',');
            AppendJsonString(sb, "package_id", packageId);
            sb.Append(',');
            AppendJsonString(sb, "key", key);
            sb.Append(',');
            AppendJsonString(sb, "text_ko", text);
            sb.Append(',');
            AppendJsonString(sb, "kind", kind);
            sb.Append(',');
            AppendJsonString(sb, "suggestion", sug);
            sb.Append(',');
            AppendJsonString(sb, "note", noteText);
            sb.Append(',');
            AppendJsonString(sb, "game_version", version);
            sb.Append('}');
            return sb.ToString();
        }

        public static string ResponseMessageKey(long code)
        {
            if (code >= 200 && code <= 299) return "ModlangTrThanks";
            if (code == 429) return "ModlangTrLimit";
            if (code == 404) return "ModlangTrUnknownMod";
            return "ModlangTrFailed";
        }

        private static int Score(string k, string kc, string q, string qc)
        {
            if (k == q || kc == qc) return 1000;
            if (k.Contains(q) || kc.Contains(qc)) return 900;
            if (kc.Length >= 4 && qc.Contains(kc)) return 800;
            if (TemplateMatches(kc, qc)) return 750;

            var parts = q.Split(' ');
            int total = 0;
            int found = 0;
            foreach (string part in parts)
            {
                if (part.Length < 2) continue;
                total++;
                if (k.IndexOf(part, StringComparison.Ordinal) >= 0) found++;
            }
            if (total == 0) return 0;

            double frac = (double)found / total;
            if (frac < 0.6) return 0;
            return 400 + (int)(299 * frac);
        }

        private static bool TemplateMatches(string kc, string qc)
        {
            string t = BracePlaceholderRegex.Replace(kc, "\u0001");
            t = BracketPlaceholderRegex.Replace(t, "\u0001");
            t = JosaPlaceholderRegex.Replace(t, "\u0001");

            string[] segments = t.Split(new[] { '\u0001' }, StringSplitOptions.RemoveEmptyEntries);
            if (segments.Length == 0) return false;

            int total = 0;
            foreach (string segment in segments) total += segment.Length;
            if (total < 3) return false;

            int pos = 0;
            foreach (string segment in segments)
            {
                int idx = qc.IndexOf(segment, pos, StringComparison.Ordinal);
                if (idx < 0) return false;
                pos = idx + segment.Length;
            }
            return true;
        }

        private static int CompareHits(ScoredMatch a, ScoredMatch b)
        {
            int c = b.Score.CompareTo(a.Score);
            if (c != 0) return c;

            c = a.Distance.CompareTo(b.Distance);
            if (c != 0) return c;

            c = string.CompareOrdinal(a.Entry.Slug ?? "", b.Entry.Slug ?? "");
            if (c != 0) return c;

            return string.CompareOrdinal(a.Entry.Key ?? "", b.Entry.Key ?? "");
        }

        private static string RemoveSpaces(string s)
        {
            if (s.IndexOf(' ') < 0) return s;
            var sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] != ' ') sb.Append(s[i]);
            }
            return sb.ToString();
        }

        private static string Cut(string s, int max)
        {
            if (s == null) return "";
            return s.Length <= max ? s : s.Substring(0, max);
        }

        private static void AppendJsonString(StringBuilder sb, string name, string value)
        {
            sb.Append('"').Append(name).Append("\":\"").Append(MiniJson.Escape(value ?? "")).Append('"');
        }
    }
}
