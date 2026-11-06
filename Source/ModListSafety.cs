using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace ModlangCompanion
{
    /// 모드 목록 백업 파일 — 게임의 ModsConfig.xml 과 같은 모양이라 사용자가 손으로 복사해 써도 된다.
    /// 게임 API 없이 도는 순수 로직(시험 프로젝트에서도 컴파일된다).
    public static class ModListBackupFormat
    {
        public const string Prefix = "ModsConfig.modlang-backup-";
        public const string Suffix = ".xml";
        public const int Keep = 5;

        /// ModsConfig.modlang-backup-20261107-153012-123.xml — 이름순이 곧 시간순이다.
        public static string FileName(DateTime localNow)
        {
            return Prefix + localNow.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture) + Suffix;
        }

        public static bool IsBackupName(string name)
        {
            return !string.IsNullOrEmpty(name)
                && name.StartsWith(Prefix, StringComparison.Ordinal)
                && name.EndsWith(Suffix, StringComparison.Ordinal);
        }

        /// 파일 이름에 든 시각. 못 읽으면 false.
        public static bool TryParseTime(string name, out DateTime when)
        {
            when = DateTime.MinValue;
            if (!IsBackupName(name)) return false;
            string core = name.Substring(Prefix.Length, name.Length - Prefix.Length - Suffix.Length);
            return DateTime.TryParseExact(core, "yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture, DateTimeStyles.None, out when);
        }

        public static string ToXml(string version, IList<string> activeMods, IList<string> knownExpansions, string reason, DateTime localNow)
        {
            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"utf-8\"?>\n");
            sb.Append("<!-- modLang Companion backup: ").Append(Comment(reason)).Append(" @ ")
              .Append(localNow.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)).Append(" -->\n");
            sb.Append("<ModsConfigData>\n");
            sb.Append("  <version>").Append(Esc(version ?? "")).Append("</version>\n");
            sb.Append("  <activeMods>\n");
            if (activeMods != null)
                foreach (var id in activeMods) sb.Append("    <li>").Append(Esc(id ?? "")).Append("</li>\n");
            sb.Append("  </activeMods>\n");
            sb.Append("  <knownExpansions>\n");
            if (knownExpansions != null)
                foreach (var id in knownExpansions) sb.Append("    <li>").Append(Esc(id ?? "")).Append("</li>\n");
            sb.Append("  </knownExpansions>\n");
            sb.Append("</ModsConfigData>\n");
            return sb.ToString();
        }

        static readonly Regex Li = new Regex("<li>\\s*([^<]*?)\\s*</li>", RegexOptions.CultureInvariant);

        /// &lt;tag&gt; 블록 안의 &lt;li&gt; 값들(소문자). 블록이 없으면 빈 목록.
        public static List<string> ParseList(string xml, string tag)
        {
            var list = new List<string>();
            if (string.IsNullOrEmpty(xml)) return list;
            int a = xml.IndexOf("<" + tag + ">", StringComparison.Ordinal);
            if (a < 0) return list;
            int b = xml.IndexOf("</" + tag + ">", a, StringComparison.Ordinal);
            if (b < 0) return list;
            string inner = xml.Substring(a, b - a);
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (Match m in Li.Matches(inner))
            {
                string v = Unesc(m.Groups[1].Value).Trim().ToLowerInvariant();
                if (v.Length == 0 || !seen.Add(v)) continue;
                list.Add(v);
            }
            return list;
        }

        public static List<string> ParseActive(string xml) { return ParseList(xml, "activeMods"); }

        /// 오래된 순으로 지울 이름들(최근 keep 개만 남김).
        public static List<string> ToPrune(IEnumerable<string> names, int keep)
        {
            var all = new List<string>();
            foreach (var n in names) if (IsBackupName(n)) all.Add(n);
            all.Sort(StringComparer.Ordinal);
            var drop = new List<string>();
            for (int i = 0; i < all.Count - Math.Max(0, keep); i++) drop.Add(all[i]);
            return drop;
        }

        static string Esc(string s)
        {
            return s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
        }

        static string Unesc(string s)
        {
            return s.Replace("&lt;", "<").Replace("&gt;", ">").Replace("&amp;", "&");
        }

        static string Comment(string s)
        {
            return (s ?? "").Replace("--", "- -").Replace("\n", " ");
        }
    }

    /// 한 모드가 About.xml 에 선언한 순서 규칙. after = 이 모드보다 먼저 와야 하는 것, before = 뒤에 와야 하는 것.
    public class ModOrderRule
    {
        public string Id;
        public string Name;
        public List<string> After = new List<string>();
        public List<string> Before = new List<string>();
    }

    /// 순서 위반 하나. Later 가 Earlier 뒤에 와야 하는데 앞에 있다.
    public class OrderViolation
    {
        public string Earlier;     // 먼저 와야 하는 모드
        public string Later;       // 나중에 와야 하는 모드
        public string DeclaredBy;  // 규칙을 선언한 모드
        public string Kind;        // loadAfter / loadBefore / dependency …

        public string Key { get { return Earlier + ">" + Later; } }

        public override string ToString()
        {
            return Later + " must load after " + Earlier + " (" + Kind + " in " + DeclaredBy + ")";
        }
    }

    /// 정렬 제안이 모드 스스로 선언한 순서를 깨는지 본다.
    public static class OrderGuard
    {
        /// 패키지 ID 비교용 — 소문자, 끝의 _steam 제거.
        public static string Norm(string id)
        {
            string s = (id ?? "").Trim().ToLowerInvariant();
            if (s.EndsWith("_steam", StringComparison.Ordinal)) s = s.Substring(0, s.Length - "_steam".Length);
            return s;
        }

        /// order 에서 깨진 규칙들(두 모드가 모두 목록에 있을 때만).
        public static List<OrderViolation> Find(IList<string> order, IEnumerable<ModOrderRule> rules, Func<ModOrderRule, string, string> kindOf = null)
        {
            var pos = new Dictionary<string, int>(StringComparer.Ordinal);
            if (order != null)
                for (int i = 0; i < order.Count; i++)
                {
                    string k = Norm(order[i]);
                    if (!pos.ContainsKey(k)) pos[k] = i;
                }

            var found = new List<OrderViolation>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            if (rules == null) return found;

            foreach (var r in rules)
            {
                if (r == null) continue;
                string me = Norm(r.Id);
                int mi;
                if (!pos.TryGetValue(me, out mi)) continue;

                if (r.After != null)
                    foreach (var raw in r.After)
                    {
                        string other = Norm(raw);
                        int oi;
                        if (other == me || !pos.TryGetValue(other, out oi)) continue;
                        if (oi > mi) Add(found, seen, other, me, r.Id, kindOf != null ? kindOf(r, raw) : "loadAfter");
                    }

                if (r.Before != null)
                    foreach (var raw in r.Before)
                    {
                        string other = Norm(raw);
                        int oi;
                        if (other == me || !pos.TryGetValue(other, out oi)) continue;
                        if (oi < mi) Add(found, seen, me, other, r.Id, kindOf != null ? kindOf(r, raw) : "loadBefore");
                    }
            }
            return found;
        }

        /// 제안 순서에서 새로 깨지는 규칙들 — 지금 순서에서도 이미 깨져 있던 것은 빼고.
        public static List<OrderViolation> NewViolations(IList<string> current, IList<string> proposed, IEnumerable<ModOrderRule> rules, Func<ModOrderRule, string, string> kindOf = null)
        {
            var list = new List<ModOrderRule>();
            if (rules != null) list.AddRange(rules);
            var before = new HashSet<string>(StringComparer.Ordinal);
            foreach (var v in Find(current, list, kindOf)) before.Add(v.Key);
            var result = new List<OrderViolation>();
            foreach (var v in Find(proposed, list, kindOf))
                if (!before.Contains(v.Key)) result.Add(v);
            return result;
        }

        static void Add(List<OrderViolation> found, HashSet<string> seen, string earlier, string later, string by, string kind)
        {
            var v = new OrderViolation { Earlier = earlier, Later = later, DeclaredBy = by, Kind = kind };
            if (seen.Add(v.Key)) found.Add(v);
        }
    }

    /// "게임이 모드 목록을 초기화했다" 판단.
    public static class ResetDetect
    {
        /// 되돌리기를 권할지.
        /// current: 지금 활성 목록, isOfficial: 공식(본편·DLC) 여부, backup: 가장 최근 백업의 활성 목록,
        /// gameSaidReset: 이번 실행 로그에 게임의 "Resetting mods config" 경고가 있었는지,
        /// pendingChange: 동반 모드가 목록을 바꾼 뒤 아직 정상 시작을 확인하지 못했는지.
        public static bool ShouldOffer(IList<string> current, Func<string, bool> isOfficial, IList<string> backup,
                                       bool gameSaidReset, bool pendingChange, string selfId)
        {
            if (backup == null || backup.Count == 0) return false;
            if (!gameSaidReset && !pendingChange) return false;

            string self = OrderGuard.Norm(selfId);
            int backupExtra = 0;
            foreach (var id in backup)
            {
                string n = OrderGuard.Norm(id);
                if (n == self) continue;
                if (!isOfficial(n)) backupExtra++;
            }
            if (backupExtra == 0) return false; // 백업에도 공식 외 모드가 없으면 되돌릴 게 없다

            if (current != null)
                foreach (var id in current)
                {
                    string n = OrderGuard.Norm(id);
                    if (n == self) continue;
                    if (!isOfficial(n)) return false; // 공식 외 모드가 남아 있으면 초기화된 목록이 아니다
                }
            return true;
        }
    }
}
