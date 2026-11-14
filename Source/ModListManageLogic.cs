using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Xml;

namespace ModlangCompanion
{
    // T-132: 「모드 목록」 창 순수 로직 — 설치 모드 사실·편집·경고·거르기·이름 목록 파일.
    public class MlDep
    {
        public string Id;
        public string Name;
        public List<string> Alternatives = new List<string>();
    }

    public class MlMod
    {
        public string Id;
        public string Name;
        public bool Official;
        public bool Local;
        public List<string> Versions = new List<string>();
        public List<MlDep> Deps = new List<MlDep>();
        public List<string> Incompatible = new List<string>();
        public List<string> LoadAfter = new List<string>();
        public List<string> LoadBefore = new List<string>();
    }

    public enum MlIssueKind
    {
        NotInstalled, Duplicate, MissingDependency, Incompatible, OrderBroken, VersionUnsupported,
        ServerIncompatible, ServerMissingDependency, ServerUnsupported, ServerCycle,
        Ready17, PatchClobber, CeExistingPatch, PackOutdated
    }

    public class MlIssue
    {
        public MlIssueKind Kind;
        public string Id;
        public string Other;
        public bool Severe;
    }

    // 작업 사본(활성 순서) 편집. 목록은 정규화된 id 를 담는다.
    public static class ModListEdit
    {
        public static List<string> Clean(IEnumerable<string> ids)
        {
            var result = new List<string>();
            if (ids == null) return result;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var raw in ids)
            {
                string n = OrderGuard.Norm(raw);
                if (n.Length == 0) continue;
                if (!seen.Add(n)) continue;
                result.Add(n);
            }
            return result;
        }

        static int IndexOf(List<string> list, string normKey)
        {
            for (int i = 0; i < list.Count; i++)
                if (OrderGuard.Norm(list[i]) == normKey) return i;
            return -1;
        }

        // 대상 가운데 목록에서 가장 뒤에 있는 것 바로 뒤. 없으면 끝.
        static int InsertIndex(List<string> list, IEnumerable<string> after)
        {
            int last = -1;
            if (after != null)
                foreach (var raw in after)
                {
                    string t = OrderGuard.Norm(raw);
                    if (t.Length == 0) continue;
                    for (int i = 0; i < list.Count; i++)
                        if (OrderGuard.Norm(list[i]) == t && i > last) last = i;
                }
            return last >= 0 ? last + 1 : list.Count;
        }

        public static bool Move(List<string> list, string id, int delta)
        {
            if (list == null) return false;
            string k = OrderGuard.Norm(id);
            int i = IndexOf(list, k);
            if (i < 0) return false;
            int j = i + delta;
            if (j < 0) j = 0;
            if (j > list.Count - 1) j = list.Count - 1;
            if (i == j) return false;
            list.RemoveAt(i);
            list.Insert(j, k);
            return true;
        }

        public static bool MoveToTop(List<string> list, string id)
        {
            if (list == null) return false;
            string k = OrderGuard.Norm(id);
            int i = IndexOf(list, k);
            if (i <= 0) return false;
            list.RemoveAt(i);
            list.Insert(0, k);
            return true;
        }

        public static bool MoveToBottom(List<string> list, string id)
        {
            if (list == null) return false;
            string k = OrderGuard.Norm(id);
            int i = IndexOf(list, k);
            if (i < 0 || i == list.Count - 1) return false;
            list.RemoveAt(i);
            list.Add(k);
            return true;
        }

        public static int Enable(List<string> list, string id, IEnumerable<string> after)
        {
            if (list == null) return -1;
            string k = OrderGuard.Norm(id);
            if (k.Length == 0) return -1;
            int existing = IndexOf(list, k);
            if (existing >= 0) return existing;
            int at = InsertIndex(list, after);
            list.Insert(at, k);
            return at;
        }

        public static bool Disable(List<string> list, string id)
        {
            if (list == null) return false;
            int i = IndexOf(list, OrderGuard.Norm(id));
            if (i < 0) return false;
            list.RemoveAt(i);
            return true;
        }

        public static int Place(List<string> list, string id, IEnumerable<string> after)
        {
            if (list == null) return -1;
            string k = OrderGuard.Norm(id);
            if (k.Length == 0) return -1;
            int cur = IndexOf(list, k);
            if (cur >= 0) list.RemoveAt(cur);
            int at = InsertIndex(list, after);
            list.Insert(at, k);
            return at;
        }

        public static List<string> Merge(IList<string> current, IList<string> incoming)
        {
            var result = Clean(current);
            var inc = Clean(incoming);
            var present = new HashSet<string>(result, StringComparer.Ordinal);

            for (int i = 0; i < inc.Count; i++)
            {
                string id = inc[i];
                if (present.Contains(id)) continue;

                int at = -1;
                for (int j = i - 1; j >= 0; j--)
                    if (present.Contains(inc[j])) { at = result.IndexOf(inc[j]) + 1; break; }
                if (at < 0)
                    for (int j = i + 1; j < inc.Count; j++)
                        if (present.Contains(inc[j])) { at = result.IndexOf(inc[j]); break; }
                if (at < 0) at = result.Count;

                result.Insert(at, id);
                present.Add(id);
            }
            return result;
        }

        // ids 가운데 (keep==null||!keep(normId)) 이고 목록에 있는 것을 제거. 제거된 id 를 원래 순서대로 반환.
        public static List<string> DisableMany(List<string> list, IEnumerable<string> ids, Func<string, bool> keep)
        {
            var removed = new List<string>();
            if (list == null || ids == null) return removed;

            var targets = new HashSet<string>(StringComparer.Ordinal);
            foreach (var raw in ids)
            {
                string n = OrderGuard.Norm(raw);
                if (n.Length == 0) continue;
                if (keep != null && keep(n)) continue;
                targets.Add(n);
            }
            if (targets.Count == 0) return removed;

            for (int i = 0; i < list.Count; i++)
            {
                string n = OrderGuard.Norm(list[i]);
                if (!targets.Contains(n)) continue;
                removed.Add(n);
                list.RemoveAt(i);
                i--;
            }
            return removed;
        }

        public static List<string> Replace(IList<string> incoming, Func<string, bool> installed, out List<string> missing)
        {
            missing = new List<string>();
            var result = new List<string>();
            foreach (var id in Clean(incoming))
            {
                if (installed != null && installed(id)) result.Add(id);
                else missing.Add(id);
            }
            return result;
        }
    }

    // 로컬 경고 5종(의존·비호환·순서·버전·미설치) + 서버 경고 합치기.
    public static partial class ModListAnalyzer
    {
        public static List<MlIssue> Analyze(IList<string> order, IDictionary<string, MlMod> installed, string gameVersion)
        {
            var issues = new List<MlIssue>();
            if (order == null) return issues;

            var byId = new Dictionary<string, MlMod>(StringComparer.Ordinal);
            if (installed != null)
                foreach (var kv in installed)
                {
                    if (kv.Value == null) continue;
                    string k = OrderGuard.Norm(kv.Key);
                    if (k.Length == 0 || byId.ContainsKey(k)) continue;
                    byId[k] = kv.Value;
                }

            var seq = new List<string>();
            var present = new HashSet<string>(StringComparer.Ordinal);
            var dupReported = new HashSet<string>(StringComparer.Ordinal);
            var notInstalled = new HashSet<string>(StringComparer.Ordinal);
            var pairs = new List<KeyValuePair<string, MlMod>>();

            foreach (var raw in order)
            {
                string id = OrderGuard.Norm(raw);
                if (id.Length == 0) continue;

                if (present.Contains(id))
                {
                    if (dupReported.Add(id)) issues.Add(new MlIssue { Kind = MlIssueKind.Duplicate, Id = id });
                    continue;
                }
                present.Add(id);
                seq.Add(id);

                MlMod m;
                if (!byId.TryGetValue(id, out m))
                {
                    if (notInstalled.Add(id)) issues.Add(new MlIssue { Kind = MlIssueKind.NotInstalled, Id = id });
                    continue;
                }
                pairs.Add(new KeyValuePair<string, MlMod>(id, m));
            }

            string gv = gameVersion == null ? "" : gameVersion.Trim();
            var pairKeys = new HashSet<string>(StringComparer.Ordinal);

            foreach (var p in pairs)
            {
                string mid = p.Key;
                MlMod m = p.Value;

                if (m.Deps != null)
                    foreach (var dep in m.Deps)
                    {
                        if (dep == null) continue;
                        string did = OrderGuard.Norm(dep.Id);
                        bool ok = did.Length > 0 && present.Contains(did);
                        if (!ok && dep.Alternatives != null)
                            foreach (var alt in dep.Alternatives)
                                if (present.Contains(OrderGuard.Norm(alt))) { ok = true; break; }
                        if (!ok) issues.Add(new MlIssue { Kind = MlIssueKind.MissingDependency, Id = mid, Other = did, Severe = true });
                    }

                if (m.Incompatible != null)
                    foreach (var raw in m.Incompatible)
                    {
                        string other = OrderGuard.Norm(raw);
                        if (other.Length == 0 || other == mid || !present.Contains(other)) continue;
                        string key = string.CompareOrdinal(mid, other) < 0 ? mid + ">" + other : other + ">" + mid;
                        if (!pairKeys.Add(key)) continue;
                        issues.Add(new MlIssue { Kind = MlIssueKind.Incompatible, Id = mid, Other = other, Severe = true });
                    }

                if (gv.Length > 0 && !m.Official && m.Versions != null && m.Versions.Count > 0)
                {
                    bool ok = false;
                    foreach (var v in m.Versions)
                        if (v != null && v.Trim() == gv) { ok = true; break; }
                    if (!ok) issues.Add(new MlIssue { Kind = MlIssueKind.VersionUnsupported, Id = mid });
                }
            }

            var rules = new List<ModOrderRule>();
            foreach (var p in pairs)
            {
                MlMod m = p.Value;
                var rule = new ModOrderRule { Id = p.Key, Name = m.Name };
                var seenAfter = new HashSet<string>(StringComparer.Ordinal);
                if (m.LoadAfter != null)
                    foreach (var a in m.LoadAfter)
                    {
                        string n = OrderGuard.Norm(a);
                        if (n.Length > 0 && seenAfter.Add(n)) rule.After.Add(n);
                    }
                if (m.Deps != null)
                    foreach (var dep in m.Deps)
                    {
                        if (dep == null) continue;
                        string n = OrderGuard.Norm(dep.Id);
                        if (n.Length > 0 && seenAfter.Add(n)) rule.After.Add(n);
                    }
                if (m.LoadBefore != null)
                    foreach (var b in m.LoadBefore)
                    {
                        string n = OrderGuard.Norm(b);
                        if (n.Length > 0) rule.Before.Add(n);
                    }
                rules.Add(rule);
            }

            foreach (var v in OrderGuard.Find(seq, rules))
                issues.Add(new MlIssue { Kind = MlIssueKind.OrderBroken, Id = v.Later, Other = v.Earlier, Severe = false });

            return issues;
        }

        public static List<MlIssue> FromServer(SortResult r, IList<string> order)
        {
            var issues = new List<MlIssue>();
            if (r == null) return issues;

            var present = new HashSet<string>(StringComparer.Ordinal);
            if (order != null)
                foreach (var raw in order)
                {
                    string n = OrderGuard.Norm(raw);
                    if (n.Length > 0) present.Add(n);
                }

            var pairs = new HashSet<string>(StringComparer.Ordinal);
            if (r.incompatible != null)
                foreach (var pair in r.incompatible)
                {
                    if (pair == null || pair.Count < 2) continue;
                    string a = OrderGuard.Norm(pair[0]);
                    string b = OrderGuard.Norm(pair[1]);
                    if (a.Length == 0 || b.Length == 0 || a == b) continue;
                    if (!present.Contains(a) || !present.Contains(b)) continue;
                    string key = string.CompareOrdinal(a, b) < 0 ? a + ">" + b : b + ">" + a;
                    if (!pairs.Add(key)) continue;
                    issues.Add(new MlIssue { Kind = MlIssueKind.ServerIncompatible, Id = a, Other = b, Severe = true });
                }

            if (r.missingDeps != null)
                foreach (var kv in r.missingDeps)
                {
                    string key = OrderGuard.Norm(kv.Key);
                    if (key.Length == 0 || !present.Contains(key) || kv.Value == null) continue;
                    foreach (var d in kv.Value)
                    {
                        string dep = OrderGuard.Norm(d);
                        if (dep.Length == 0) continue;
                        issues.Add(new MlIssue { Kind = MlIssueKind.ServerMissingDependency, Id = key, Other = dep, Severe = true });
                    }
                }

            if (r.unsupported != null)
                foreach (var u in r.unsupported)
                {
                    string id = OrderGuard.Norm(u);
                    if (id.Length == 0 || !present.Contains(id)) continue;
                    issues.Add(new MlIssue { Kind = MlIssueKind.ServerUnsupported, Id = id });
                }

            if (r.cycles != null)
            {
                var done = new HashSet<string>(StringComparer.Ordinal);
                foreach (var cyc in r.cycles)
                {
                    if (cyc == null || cyc.Count == 0) continue;
                    for (int i = 0; i < cyc.Count; i++)
                    {
                        string id = OrderGuard.Norm(cyc[i]);
                        if (id.Length == 0 || !present.Contains(id) || !done.Add(id)) continue;
                        string next = OrderGuard.Norm(cyc[(i + 1) % cyc.Count]);
                        issues.Add(new MlIssue { Kind = MlIssueKind.ServerCycle, Id = id, Other = next });
                    }
                }
            }

            return issues;
        }

        public static HashSet<string> Flagged(IEnumerable<MlIssue> issues)
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            if (issues == null) return set;
            foreach (var i in issues)
            {
                if (i == null) continue;
                string id = OrderGuard.Norm(i.Id);
                if (id.Length > 0) set.Add(id);
                if (i.Kind == MlIssueKind.Incompatible || i.Kind == MlIssueKind.ServerIncompatible)
                {
                    string other = OrderGuard.Norm(i.Other);
                    if (other.Length > 0) set.Add(other);
                }
            }
            return set;
        }
    }

    public enum MlFilterKind { All, Issues, NeedsKorean, HasKorean, Official, Modlang, Local, NeedsUpdate, No17, HasPatch }

    public class MlRowInfo
    {
        public string Id;
        public string Name;
        public bool Official;
        public bool Own;
        public bool Local;
        public bool HasIssue;
        public string KoreanGroup; // "todo" | "translated" | null
        public bool NeedsUpdate;
        public bool No17;
        public int PatchCount;
    }

    public static class ModListFilter
    {
        public static bool Matches(MlRowInfo row, string query, MlFilterKind kind)
        {
            if (row == null) return false;

            string q = query == null ? "" : query.Trim();
            if (q.Length > 0)
            {
                bool hit = (row.Name != null && row.Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)
                        || (row.Id != null && row.Id.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0);
                if (!hit) return false;
            }

            switch (kind)
            {
                case MlFilterKind.All: return true;
                case MlFilterKind.Issues: return row.HasIssue;
                case MlFilterKind.NeedsKorean: return row.KoreanGroup == "todo";
                case MlFilterKind.HasKorean: return row.KoreanGroup == "translated";
                case MlFilterKind.Official: return row.Official;
                case MlFilterKind.Modlang: return row.Own;
                case MlFilterKind.Local: return row.Local;
                case MlFilterKind.NeedsUpdate: return row.NeedsUpdate;
                case MlFilterKind.No17: return row.No17;
                case MlFilterKind.HasPatch: return row.PatchCount > 0;
            }
            return false;
        }
    }

    public class MlParsedList
    {
        public string Format;
        public string Name;
        public List<string> Ids = new List<string>();
        public List<string> Names = new List<string>();
        public string Note;
    }

    // 이름 → 안전한 파일 이름, 우리 목록 XML 쓰기·읽기, 아무 형식 읽기(내용으로 판별).
    public static class NamedModLists
    {
        public const string Marker = "<!-- written by modLang Companion (mod list)";
        public const string Extension = ".xml";

        public static string SafeName(string name)
        {
            if (name == null) return null;

            var sb = new StringBuilder(name.Length);
            foreach (char ch in name)
            {
                if (char.IsControl(ch)) continue;
                if (char.IsLetterOrDigit(ch) || ch == ' ' || ch == '-' || ch == '_' || ch == '.' || ch == '(' || ch == ')')
                    sb.Append(ch);
                else
                    sb.Append('_');
            }

            string original = sb.ToString().Trim();
            string s = original.TrimEnd('.', ' ').TrimStart(' ');
            if (s.Length == 0) return original.Length > 0 ? "_" : null;

            if (s.Length > 60) s = s.Substring(0, 60);
            s = s.TrimEnd('.', ' ');
            if (s.Length == 0) s = "_";

            if (IsReserved(s.ToUpperInvariant())) s = "_" + s;
            return s;
        }

        static bool IsReserved(string upper)
        {
            if (upper == "CON" || upper == "PRN" || upper == "AUX" || upper == "NUL") return true;
            if (upper.Length == 4 && (upper.StartsWith("COM", StringComparison.Ordinal) || upper.StartsWith("LPT", StringComparison.Ordinal)))
                return upper[3] >= '1' && upper[3] <= '9';
            return false;
        }

        public static string ToXml(string name, IList<string> ids, Func<string, string> nameOf, DateTime savedAt)
        {
            return ToXml(name, ids, nameOf, savedAt, null);
        }

        public static string ToXml(string name, IList<string> ids, Func<string, string> nameOf, DateTime savedAt, string note)
        {
            string stamp = savedAt.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture);
            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"utf-8\"?>\n");
            sb.Append(Marker).Append(' ').Append(stamp).Append(" -->\n");
            sb.Append("<modLangModList version=\"1\">\n");
            sb.Append("\t<name>").Append(Esc(name)).Append("</name>\n");
            sb.Append("\t<saved>").Append(stamp).Append("</saved>\n");
            if (!string.IsNullOrEmpty(note))
                sb.Append("\t<note>").Append(Esc(note)).Append("</note>\n");
            sb.Append("\t<mods>\n");
            if (ids != null)
                foreach (var id in ids)
                {
                    string modName = (nameOf != null && id != null) ? nameOf(id) : null;
                    sb.Append("\t\t<li><id>").Append(Esc(id)).Append("</id><name>").Append(Esc(modName)).Append("</name></li>\n");
                }
            sb.Append("\t</mods>\n");
            sb.Append("</modLangModList>\n");
            return sb.ToString();
        }

        public static MlParsedList ParseAny(string text)
        {
            var result = new MlParsedList();
            if (string.IsNullOrEmpty(text)) return result;
            string trimmed = text.Trim();
            if (trimmed.Length == 0) return result;

            if (trimmed[0] == '<') return ParseXml(trimmed);
            return ParseText(text);
        }

        static MlParsedList ParseXml(string trimmed)
        {
            var result = new MlParsedList();
            if (trimmed.IndexOf("<!DOCTYPE", StringComparison.OrdinalIgnoreCase) >= 0) return result; // DTD 금지

            XmlDocument doc = new XmlDocument();
            try
            {
                var settings = new XmlReaderSettings();
                settings.DtdProcessing = DtdProcessing.Prohibit;
                settings.XmlResolver = null;
                using (var reader = XmlReader.Create(new System.IO.StringReader(trimmed), settings))
                    doc.Load(reader);
            }
            catch
            {
                return result; // 깨진 XML — 던지지 않는다
            }

            XmlElement root = doc.DocumentElement;
            if (root == null) return result;

            if (root.Name == "modLangModList")
            {
                result.Format = "modlang";
                result.Name = ChildText(root, "name");
                XmlElement noteEl = Child(root, "note");
                if (noteEl != null) result.Note = noteEl.InnerText;
                XmlElement mods = Child(root, "mods");
                if (mods != null)
                    foreach (var li in ChildElements(mods, "li"))
                    {
                        XmlElement idEl = Child(li, "id");
                        string id = idEl != null ? idEl.InnerText.Trim() : "";
                        if (id.Length == 0) continue;
                        XmlElement nameEl = Child(li, "name");
                        result.Ids.Add(id);
                        result.Names.Add(nameEl != null ? nameEl.InnerText : "");
                    }
                if (result.Ids.Count == 0) result.Format = null;
                return result;
            }

            if (root.Name == "ModList" && Child(root, "modIds") != null)
            {
                var ids = new List<string>();
                foreach (var li in ChildElements(Child(root, "modIds"), "li")) ids.Add(li.InnerText);
                var names = new List<string>();
                XmlElement namesEl = Child(root, "modNames");
                if (namesEl != null)
                    foreach (var li in ChildElements(namesEl, "li")) names.Add(li.InnerText);
                ApplyNormalized(result, ids, names);
                if (result.Ids.Count == 0) return result;
                result.Format = "modmanager";
                result.Name = ChildText(root, "Name");
                return result;
            }

            XmlElement activeMods = Descendant(root, "activeMods");
            if (activeMods != null)
            {
                var ids = new List<string>();
                foreach (var li in ChildElements(activeMods, "li")) ids.Add(li.InnerText);
                ApplyNormalized(result, ids, null);
                if (result.Ids.Count == 0) return result;
                result.Format = "modsconfig";
                return result;
            }

            XmlElement idsEl = Descendant(root, "ids");
            if (idsEl == null) idsEl = Descendant(root, "modIds");
            if (idsEl != null)
            {
                var ids = new List<string>();
                foreach (var li in ChildElements(idsEl, "li")) ids.Add(li.InnerText);
                var names = new List<string>();
                XmlElement namesEl = Descendant(root, "names");
                if (namesEl != null)
                    foreach (var li in ChildElements(namesEl, "li")) names.Add(li.InnerText);
                ApplyNormalized(result, ids, names);
                if (result.Ids.Count == 0) return result;
                result.Format = "rml";
                return result;
            }

            return result; // 모르는 뿌리
        }

        static MlParsedList ParseText(string text)
        {
            var result = new MlParsedList();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var rawLine in text.Split('\n'))
            {
                string line = rawLine.Trim();
                if (line.Length == 0) continue;
                if (line[0] == '#') continue;
                if (line.StartsWith("//", StringComparison.Ordinal)) continue;

                bool hasSpace = false;
                foreach (char ch in line)
                    if (char.IsWhiteSpace(ch)) { hasSpace = true; break; }
                if (hasSpace) continue;
                if (line.IndexOf('.') < 0) continue;

                string n = OrderGuard.Norm(line);
                if (n.Length == 0 || !seen.Add(n)) continue;
                result.Ids.Add(n);
            }
            if (result.Ids.Count > 0) result.Format = "text";
            return result;
        }

        // 정규화·중복 제거. 이름 목록 길이가 원본과 같을 때만 같은 순서로 맞춘다.
        static void ApplyNormalized(MlParsedList result, List<string> rawIds, List<string> rawNames)
        {
            bool aligned = rawNames != null && rawNames.Count == rawIds.Count;
            if (!aligned && rawNames != null) result.Names.AddRange(rawNames);

            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < rawIds.Count; i++)
            {
                string n = OrderGuard.Norm(rawIds[i]);
                if (n.Length == 0 || !seen.Add(n)) continue;
                result.Ids.Add(n);
                if (aligned) result.Names.Add(rawNames[i] ?? "");
            }
        }

        static XmlElement Child(XmlElement parent, string name)
        {
            if (parent == null) return null;
            foreach (XmlNode node in parent.ChildNodes)
            {
                var e = node as XmlElement;
                if (e != null && e.Name == name) return e;
            }
            return null;
        }

        static string ChildText(XmlElement parent, string name)
        {
            XmlElement e = Child(parent, name);
            return e != null ? e.InnerText.Trim() : null;
        }

        static List<XmlElement> ChildElements(XmlElement parent, string name)
        {
            var list = new List<XmlElement>();
            if (parent == null) return list;
            foreach (XmlNode node in parent.ChildNodes)
            {
                var e = node as XmlElement;
                if (e != null && e.Name == name) list.Add(e);
            }
            return list;
        }

        static XmlElement Descendant(XmlElement root, string name)
        {
            if (root == null) return null;
            XmlNodeList nodes = root.GetElementsByTagName(name);
            return nodes.Count > 0 ? nodes[0] as XmlElement : null;
        }

        static string Esc(string s)
        {
            return (s ?? "").Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");
        }
    }
}
