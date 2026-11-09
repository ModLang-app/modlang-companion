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
            // 표식만 있고(게임 초기화 경고 없음) 모드 관리 도구를 쓰는 중이면:
            // 관리 도구가 자기 창에서 목록을 비우거나 불러오는 정상 변경이지 게임 초기화가 아니다.
            if (!gameSaidReset && (ModManagers.Detect(backup) != null || ModManagers.Detect(current) != null)) return false;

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

    /// 순서 안내 한 건 — Id 모드를 After 바로 뒤로 옮긴다(After == null 이면 맨 위로).
    public class OrderMove
    {
        public string Id;
        public string After;
    }

    /// 인게임 모드 관리 도구 — 자기 창에서 활성 목록 사본을 들고 있다가 창을 닫을 때 ModsConfig 로 다시 쓴다.
    /// (Mod Manager (Continued) 공개 소스: Page_BetterModConfig.PostClose → ModsConfig.Save,
    ///  ModButtonManager.Notify_ModListChanged → ModsConfig.SetActiveToList)
    public static class ModManagers
    {
        public static readonly string[] Known = { "mlie.modmanager", "fluffy.modmanager" };

        /// ids 중 알려진 관리 도구 ID(정규화 형태)가 있으면 그 첫 번째, 없으면 null.
        public static string Detect(IEnumerable<string> ids)
        {
            if (ids == null) return null;
            var set = new HashSet<string>(StringComparer.Ordinal);
            foreach (var id in ids) set.Add(OrderGuard.Norm(id));
            foreach (var k in Known) if (set.Contains(k)) return k;
            return null;
        }

        public static string Name(string pid)
        {
            string n = OrderGuard.Norm(pid);
            if (n == "mlie.modmanager") return "Mod Manager (Continued)";
            if (n == "fluffy.modmanager") return "Mod Manager";
            return pid;
        }

        public static bool ShouldWriteList(IEnumerable<string> active) { return Detect(active) == null; }

        /// 지금 순서에 차례로 적용하면 제안 순서(공통 모드 기준)가 되는 최소 이동 안내.
        /// 두 목록에 다 있는 모드만 보고, 최장 증가 부분 수열 밖의 모드만 옮긴다.
        public static List<OrderMove> Moves(IList<string> current, IList<string> proposed)
        {
            var moves = new List<OrderMove>();
            if (current == null || proposed == null) return moves;

            var currentSet = new HashSet<string>(StringComparer.Ordinal);
            foreach (var id in current) currentSet.Add(OrderGuard.Norm(id));

            var P = new List<string>();
            var seenP = new HashSet<string>(StringComparer.Ordinal);
            foreach (var id in proposed)
            {
                string n = OrderGuard.Norm(id);
                if (n.Length == 0) continue;
                if (!currentSet.Contains(n)) continue;
                if (!seenP.Add(n)) continue;
                P.Add(n);
            }

            var C = new List<string>();
            var seenC = new HashSet<string>(StringComparer.Ordinal);
            foreach (var id in current)
            {
                string n = OrderGuard.Norm(id);
                if (n.Length == 0) continue;
                if (!seenC.Add(n)) continue;
                if (!seenP.Contains(n)) continue;
                C.Add(n);
            }
            if (P.Count == 0) return moves;

            var posInP = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < P.Count; i++) posInP[P[i]] = i;
            var seq = new int[C.Count];
            for (int i = 0; i < C.Count; i++) seq[i] = posInP[C[i]];
            var inLis = LongestIncreasing(seq);

            var stable = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < C.Count; i++) if (inLis[i]) stable.Add(C[i]);

            for (int i = 0; i < P.Count; i++)
            {
                if (stable.Contains(P[i])) continue;
                moves.Add(new OrderMove { Id = P[i], After = i == 0 ? null : P[i - 1] });
            }
            return moves;
        }

        /// moves 를 차례로 적용한 새 목록(정규화 형태). After 를 못 찾으면 맨 위로.
        public static List<string> ApplyMoves(IList<string> list, IList<OrderMove> moves)
        {
            var result = new List<string>();
            if (list != null) foreach (var id in list) result.Add(OrderGuard.Norm(id));
            if (moves == null) return result;
            foreach (var m in moves)
            {
                if (m == null) continue;
                string id = OrderGuard.Norm(m.Id);
                if (id.Length == 0) continue;
                int idx = result.IndexOf(id);
                if (idx >= 0) result.RemoveAt(idx);
                int insertAt = 0;
                if (m.After != null)
                {
                    int ai = result.IndexOf(OrderGuard.Norm(m.After));
                    if (ai >= 0) insertAt = ai + 1;
                }
                result.Insert(insertAt, id);
            }
            return result;
        }

        /// O(n log n) 최장 증가 부분 수열 — seq 의 각 원소가 LIS 에 속하는지 표시해 돌려준다.
        static bool[] LongestIncreasing(int[] seq)
        {
            int n = seq.Length;
            var inLis = new bool[n];
            if (n == 0) return inLis;
            var prev = new int[n];
            for (int i = 0; i < n; i++) prev[i] = -1;
            var tails = new List<int>();
            for (int i = 0; i < n; i++)
            {
                int lo = 0, hi = tails.Count;
                while (lo < hi)
                {
                    int mid = (lo + hi) / 2;
                    if (seq[tails[mid]] < seq[i]) lo = mid + 1; else hi = mid;
                }
                if (lo > 0) prev[i] = tails[lo - 1];
                if (lo == tails.Count) tails.Add(i); else tails[lo] = i;
            }
            int k = tails[tails.Count - 1];
            while (k >= 0) { inLis[k] = true; k = prev[k]; }
            return inLis;
        }
    }
}
