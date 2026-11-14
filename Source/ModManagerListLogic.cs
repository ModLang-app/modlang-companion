using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace ModlangCompanion
{
    // Mod Manager (Continued) 가 저장하는 목록(<SaveDataFolder>/ModLists/<Name>.xml) 한 줄.
    public class MmListMod
    {
        public string Id;
        public string Name;
        public string SteamId;
    }

    // T-130: Mod Manager 목록 파일의 이름·XML·회전·저장 순수 로직. 게임 API 없이 컴파일된다.
    public static class ModManagerLists
    {
        public const string FolderName = "ModLists";
        public const string Marker = "<!-- written by modLang Companion"; // 이 주석이 있으면 우리가 쓴 파일
        public const int Keep = 5;

        static readonly Regex OurName = new Regex(
            @"^modLang-(sort|pack|list)-(\d{8}-\d{6})(?:-([2-9]))?\.xml$",
            RegexOptions.CultureInvariant);

        /// Mod Manager (Continued) 일 때만 참.
        public static bool Supports(string managerId)
        {
            if (string.IsNullOrEmpty(managerId)) return false;
            return OrderGuard.Norm(managerId) == "mlie.modmanager";
        }

        /// modLang-sort-20261114-165207 — 이름이 곧 시간순이다.
        public static string ListName(string kind, DateTime localNow)
        {
            if (kind != "sort" && kind != "pack" && kind != "list") throw new ArgumentException("kind", "kind");
            return "modLang-" + kind + "-" + localNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        }

        public static bool IsOurName(string fileName)
        {
            return !string.IsNullOrEmpty(fileName) && OurName.IsMatch(fileName);
        }

        /// 우리 이름 꼴 + 우리 표식이 있어야 우리 파일이다.
        public static bool IsOurFile(string fileName, string content)
        {
            return IsOurName(fileName)
                && content != null
                && content.IndexOf(Marker, StringComparison.Ordinal) >= 0;
        }

        public static string ToXml(string listName, IList<string> order, Func<string, MmListMod> lookup, out List<string> skipped)
        {
            skipped = new List<string>();
            if (order == null) return null;

            var ids = new List<string>();
            var names = new List<string>();
            var steam = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);

            foreach (var raw in order)
            {
                if (string.IsNullOrEmpty(raw) || raw.Trim().Length == 0) continue;
                string key = OrderGuard.Norm(raw);
                if (key.Length == 0 || !seen.Add(key)) continue;

                MmListMod mod = lookup != null ? lookup(raw) : null;
                if (mod == null) { skipped.Add(key); continue; }

                string id = !string.IsNullOrEmpty(mod.Id) ? mod.Id : raw;
                id = id.Trim().ToLowerInvariant();
                ids.Add(id);
                names.Add(CleanName(mod.Name, id));
                steam.Add(CleanSteam(mod.SteamId));
            }

            if (ids.Count == 0) return null; // Mod Manager 는 빈 목록을 거부한다

            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"utf-8\"?>\n");
            sb.Append(Comment(listName)).Append('\n');
            sb.Append("<ModList>\n");
            sb.Append("\t<Name>").Append(Esc(listName ?? "")).Append("</Name>\n");
            AppendList(sb, "modIds", ids);
            AppendList(sb, "modNames", names);
            AppendList(sb, "modSteamWorkshopIds", steam);
            sb.Append("</ModList>\n");
            return sb.ToString();
        }

        /// 우리 이름 꼴만 대상. 오래된 순(시각, 그다음 -2..-9 접미 번호)으로 지울 이름들.
        public static List<string> ToPrune(IEnumerable<string> names, int keep)
        {
            var all = new List<string>();
            if (names != null)
                foreach (var n in names) if (IsOurName(n)) all.Add(n);
            all.Sort(CompareOurName);

            var drop = new List<string>();
            int count = all.Count - Math.Max(0, keep);
            for (int i = 0; i < count; i++) drop.Add(all[i]);
            return drop;
        }

        /// 켜려는 모드를 (이미 있으면 그대로) 넣고 enableAfter 뒤에 놓는다.
        public static List<string> OrderWithEnabled(IList<string> current, string enableId, IList<string> enableAfter)
        {
            var cur = new List<string>();
            if (current != null) cur.AddRange(current);

            string norm = OwnMods.Norm(enableId);
            bool present = false;
            foreach (var id in cur)
                if (OwnMods.Norm(id) == norm) { present = true; break; }
            if (!present && norm.Length > 0) cur.Add(enableId);

            var map = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            map[norm] = enableAfter != null ? new List<string>(enableAfter) : new List<string>();
            return OwnMods.PlaceOwn(cur, cur, map);
        }

        public static string Save(string dir, string kind, IList<string> order, Func<string, MmListMod> lookup,
            DateTime localNow, int keep, out List<string> skipped, out string error)
        {
            error = null;
            skipped = new List<string>();

            string baseName = ListName(kind, localNow); // kind 가 틀리면 여기서 ArgumentException

            try { Directory.CreateDirectory(dir); }
            catch (IOException) { error = "io"; return null; }
            catch (UnauthorizedAccessException) { error = "io"; return null; }

            // 같은 초에 두 번 저장하면 -2 .. -9 로 비켜 간다. 절대 덮어쓰지 않는다.
            string name = null;
            string path = null;
            for (int i = 0; i < 9; i++)
            {
                string candidate = i == 0
                    ? baseName
                    : baseName + "-" + (i + 1).ToString(CultureInfo.InvariantCulture);
                string p = Path.Combine(dir, candidate + ".xml");
                if (!File.Exists(p)) { name = candidate; path = p; break; }
            }
            if (name == null) { error = "exists"; return null; }

            string xml = ToXml(name, order, lookup, out skipped);
            if (xml == null) { error = "empty"; return null; }

            byte[] bytes = new UTF8Encoding(false).GetBytes(xml);
            try
            {
                using (var fs = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    fs.Write(bytes, 0, bytes.Length);
            }
            catch (IOException)
            {
                error = File.Exists(path) ? "exists" : "io";
                return null;
            }
            catch (UnauthorizedAccessException) { error = "io"; return null; }

            // 회전 — 우리 표식이 있는 파일만, 최근 keep 개만. 실패는 무시.
            try
            {
                var candidates = new List<string>();
                foreach (var f in Directory.GetFiles(dir, "*.xml"))
                {
                    string fileName = Path.GetFileName(f);
                    if (!IsOurName(fileName)) continue;
                    string text;
                    try { text = File.ReadAllText(f); }
                    catch (IOException) { continue; }
                    catch (UnauthorizedAccessException) { continue; }
                    if (IsOurFile(fileName, text)) candidates.Add(fileName);
                }

                string justWritten = Path.GetFileName(path);
                foreach (var old in ToPrune(candidates, keep))
                {
                    if (old == justWritten) continue;
                    try { File.Delete(Path.Combine(dir, old)); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }

            return path;
        }

        static int CompareOurName(string a, string b)
        {
            Match ma = OurName.Match(a);
            Match mb = OurName.Match(b);
            int c = string.CompareOrdinal(ma.Groups[2].Value, mb.Groups[2].Value);
            if (c != 0) return c;
            return SuffixOf(ma).CompareTo(SuffixOf(mb));
        }

        static int SuffixOf(Match m)
        {
            Group g = m.Groups[3];
            if (!g.Success || g.Value.Length == 0) return 1;
            return g.Value[0] - '0';
        }

        static void AppendList(StringBuilder sb, string tag, List<string> values)
        {
            sb.Append("\t<").Append(tag).Append(">\n");
            foreach (var v in values) sb.Append("\t\t<li>").Append(Esc(v)).Append("</li>\n");
            sb.Append("\t</").Append(tag).Append(">\n");
        }

        // 줄바꿈·탭은 공백 하나로, 나머지 제어 문자는 버린다.
        static string CleanName(string name, string fallback)
        {
            string s = name;
            if (string.IsNullOrEmpty(s) || s.Trim().Length == 0) s = fallback;
            var sb = new StringBuilder(s.Length);
            foreach (char ch in s)
            {
                if (ch == '\r' || ch == '\n' || ch == '\t') { sb.Append(' '); continue; }
                if (ch < (char)0x20 || ch == (char)0x7F) continue;
                sb.Append(ch);
            }
            return sb.ToString().Trim();
        }

        // 숫자만 남는다. 비었거나 숫자가 아니면 "0".
        static string CleanSteam(string steam)
        {
            string s = (steam ?? "").Trim();
            if (s.Length == 0) return "0";
            foreach (char ch in s)
                if (ch < '0' || ch > '9') return "0";
            return s;
        }

        static string Comment(string listName)
        {
            string body = "(" + (listName ?? "") + "). "
                + "Mod Manager: Import mod list... > From mod list... Safe to delete.";
            return Marker + " " + body.Replace("--", "- -") + " -->";
        }

        static string Esc(string s)
        {
            return (s ?? "").Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
        }
    }
}
