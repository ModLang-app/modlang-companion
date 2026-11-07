using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace ModlangCompanion
{
    /// 서버 목록(/v1/compatpatches)의 패치 하나.
    public class CompatPatchInfo
    {
        public int Id;
        public List<string> Pids = new List<string>();   // 소문자
        public List<string> Names = new List<string>();
        public string Kind = "";
        public bool Experimental;
        public string Summary = "";
        public string VerifiedAt = "";
        public string Sha256 = "";                        // 소문자 hex 64자
        public long Size;
    }

    /// 다음 동기화에서 할 일 — 그대로 둘 것(keep), 새로 받을 것(download), 지울 것(remove).
    public class CompatPlan
    {
        public List<int> Keep = new List<int>();
        public List<int> Download = new List<int>();
        public List<int> Remove = new List<int>();
    }

    /// 호환 패치 받기의 순수 로직(게임 API 없음 — 시험 프로젝트에서도 컴파일된다).
    /// 계약: web/docs/API.md 「호환 패치」. 검증 규칙은 pipeline patchgen.validate_patch 와 같은 허용 목록을 쓴다.
    public static class CompatPatchLogic
    {
        public const string PackageId = "modlang.compatpatches";
        public const string FolderName = "modLang_CompatPatches";
        public const string RecordName = "modlang_compat.json";
        public const int MaxPatchBytes = 16384;      // pipeline MAX_PATCH_BYTES 와 같다
        public const int MaxZipBytes = 256 * 1024;
        public const int MaxPidsQueryChars = 7500;   // web 의 pids max_length=8000 보다 작게

        public static readonly HashSet<string> OuterClasses = new HashSet<string>
        {
            "PatchOperationFindMod", "PatchOperationSequence", "PatchOperationTest"
        };

        public static readonly HashSet<string> InnerClasses = new HashSet<string>
        {
            "PatchOperationReplace", "PatchOperationAdd", "PatchOperationRemove", "PatchOperationAttributeSet"
        };

        const string NamePat = "[A-Za-z_][A-Za-z0-9_.]*";
        static readonly string SegPat = NamePat + "(?:\\[(?:@Class=\"[A-Za-z0-9_.+]{1,120}\"|[1-9]\\d{0,2})\\])?";
        static readonly Regex XPathRe = new Regex(
            "^/?Defs/(" + NamePat + ")\\[defName=\"([A-Za-z0-9_.\\-]{1,120})\"\\]((?:/" + SegPat + "){0,8})$",
            RegexOptions.CultureInvariant);
        static readonly Regex HexRe = new Regex("^[0-9a-f]{64}$", RegexOptions.CultureInvariant);
        static readonly Regex AttrRe = new Regex("^[A-Za-z]{1,40}$", RegexOptions.CultureInvariant);

        public static string PatchFile(int id) { return "Patches/modlang_compat_" + id.ToString(CultureInfo.InvariantCulture) + ".xml"; }

        // ---------------- 목록 ----------------

        /// /v1/compatpatches 응답 → 패치 목록. 형식이 어긋난 항목은 버린다(id·pids·sha256 이 없으면 쓸 수 없다).
        public static List<CompatPatchInfo> ParseList(string json)
        {
            var result = new List<CompatPatchInfo>();
            var root = MiniJson.Parse(json) as Dictionary<string, object>;
            if (root == null) return result;
            object patches;
            if (!root.TryGetValue("patches", out patches)) return result;
            var arr = patches as List<object>;
            if (arr == null) return result;
            var seen = new HashSet<int>();
            foreach (var o in arr)
            {
                var p = FromObject(o as Dictionary<string, object>);
                if (p != null && seen.Add(p.Id)) result.Add(p);
            }
            return result;
        }

        public static CompatPatchInfo FromObject(Dictionary<string, object> d)
        {
            if (d == null) return null;
            var p = new CompatPatchInfo();
            object v;
            if (!d.TryGetValue("id", out v) || !(v is double)) return null;
            double id = (double)v;
            if (id < 1 || id > int.MaxValue || id != Math.Floor(id)) return null;
            p.Id = (int)id;
            p.Pids = StrList(d, "pids", true);
            p.Names = StrList(d, "names", false);
            if (p.Pids.Count < 1 || p.Pids.Count > 2) return null;
            p.Kind = Str(d, "kind");
            p.Summary = Str(d, "summary");
            p.VerifiedAt = Str(d, "verified_at");
            p.Sha256 = Str(d, "sha256").ToLowerInvariant();
            if (!HexRe.IsMatch(p.Sha256)) return null;
            p.Experimental = d.TryGetValue("experimental", out v) && v is bool && (bool)v;
            if (d.TryGetValue("size", out v) && v is double) p.Size = (long)(double)v;
            return p;
        }

        static string Str(Dictionary<string, object> d, string key)
        {
            object v;
            return d.TryGetValue(key, out v) && v is string ? (string)v : "";
        }

        static List<string> StrList(Dictionary<string, object> d, string key, bool lower)
        {
            var r = new List<string>();
            object v;
            if (!d.TryGetValue(key, out v)) return r;
            var arr = v as List<object>;
            if (arr == null) return r;
            foreach (var o in arr)
            {
                var s = o as string;
                if (string.IsNullOrEmpty(s)) continue;
                r.Add(lower ? s.Trim().ToLowerInvariant() : s.Trim());
            }
            return r;
        }

        /// 켜 둔 모드 목록에서 쓸 수 있는 패치만 — 패치의 모든 모드가 켜져 있고, 실험(CE) 패치는 사용자가 켠 경우만.
        public static List<CompatPatchInfo> Applicable(List<CompatPatchInfo> list, IEnumerable<string> activeIds, bool experimentalOptIn)
        {
            var active = new HashSet<string>();
            if (activeIds != null) foreach (var a in activeIds) if (!string.IsNullOrEmpty(a)) active.Add(a.Trim().ToLowerInvariant());
            var r = new List<CompatPatchInfo>();
            if (list == null) return r;
            foreach (var p in list)
            {
                if (p == null || p.Pids == null || p.Pids.Count == 0) continue;
                if (p.Experimental && !experimentalOptIn) continue;
                bool all = true;
                foreach (var pid in p.Pids) if (!active.Contains(pid)) { all = false; break; }
                if (all) r.Add(p);
            }
            return r;
        }

        /// 목록 요청 경로. pids 가 너무 길면 빼고 보낸다(전부 받아 내 PC 에서 거른다 — 보내는 것이 줄 뿐이다).
        public static string ListPath(IList<string> activeIds, bool experimentalOptIn)
        {
            var sb = new StringBuilder();
            if (activeIds != null)
            {
                foreach (var id in activeIds)
                {
                    if (string.IsNullOrEmpty(id)) continue;
                    if (sb.Length > 0) sb.Append(',');
                    sb.Append(id.ToLowerInvariant());
                }
            }
            string q = "/v1/compatpatches?experimental=" + (experimentalOptIn ? "1" : "0");
            if (sb.Length > 0 && sb.Length <= MaxPidsQueryChars) q += "&pids=" + Uri.EscapeDataString(sb.ToString());
            return q;
        }

        // ---------------- 동기화 계획 ----------------

        /// installed: 로컬에 있는 패치 id → sha256. offered: 이번에 쓸 패치.
        /// 같은 sha 면 그대로, 다르거나 없으면 받기, 목록에서 빠진 id(내림·모드 끔·실험 끔)는 지우기.
        public static CompatPlan Plan(Dictionary<int, string> installed, List<CompatPatchInfo> offered)
        {
            var plan = new CompatPlan();
            var offeredIds = new HashSet<int>();
            if (offered != null)
            {
                foreach (var p in offered)
                {
                    if (p == null || !offeredIds.Add(p.Id)) continue;
                    string sha;
                    if (installed != null && installed.TryGetValue(p.Id, out sha) && string.Equals(sha, p.Sha256, StringComparison.OrdinalIgnoreCase))
                        plan.Keep.Add(p.Id);
                    else
                        plan.Download.Add(p.Id);
                }
            }
            if (installed != null)
            {
                var ids = new List<int>(installed.Keys);
                ids.Sort();
                foreach (var id in ids) if (!offeredIds.Contains(id)) plan.Remove.Add(id);
            }
            return plan;
        }

        // ---------------- 해시·manifest ----------------

        public static string Sha256Hex(byte[] data)
        {
            using (var h = SHA256.Create())
            {
                var hash = h.ComputeHash(data ?? new byte[0]);
                var sb = new StringBuilder(64);
                foreach (var b in hash) sb.Append(b.ToString("x2", CultureInfo.InvariantCulture));
                return sb.ToString();
            }
        }

        /// manifest.json 이 목록 항목과 맞는지(id·patch_file·sha256·pids). 맞으면 null, 아니면 사유.
        public static string ValidateManifest(string manifestJson, CompatPatchInfo expected)
        {
            if (expected == null) return "no list entry";
            var d = MiniJson.Parse(manifestJson) as Dictionary<string, object>;
            var m = FromObject(d);
            if (m == null) return "manifest unreadable";
            if (m.Id != expected.Id) return "manifest id mismatch";
            if (Str(d, "patch_file") != PatchFile(expected.Id)) return "manifest patch_file mismatch";
            if (m.Sha256 != expected.Sha256) return "manifest sha256 mismatch";
            if (!SameSet(m.Pids, expected.Pids)) return "manifest pids mismatch";
            if (m.Experimental != expected.Experimental) return "manifest experimental mismatch";
            return null;
        }

        static bool SameSet(List<string> a, List<string> b)
        {
            var sa = new HashSet<string>(a ?? new List<string>());
            var sb = new HashSet<string>(b ?? new List<string>());
            return sa.SetEquals(sb);
        }

        /// 내려받은 zip 하나를 검증해 패치 XML 바이트를 돌려준다. 실패하면 null 과 사유.
        /// 들어 있어도 되는 것은 manifest.json 과 Patches/modlang_compat_&lt;id&gt;.xml 둘뿐이다.
        public static byte[] VerifyZip(byte[] zip, CompatPatchInfo expected, out string error)
        {
            error = null;
            if (expected == null) { error = "no list entry"; return null; }
            if (zip == null || zip.Length == 0 || zip.Length > MaxZipBytes) { error = "zip size out of range"; return null; }
            Dictionary<string, byte[]> entries;
            try { entries = MiniZip.Read(zip, 4, MaxPatchBytes); }
            catch (Exception e) { error = "zip unreadable: " + e.Message; return null; }

            string patchName = PatchFile(expected.Id);
            foreach (var name in entries.Keys)
            {
                if (name != "manifest.json" && name != patchName) { error = "unexpected file in zip: " + name; return null; }
            }
            byte[] manifest, xml;
            if (!entries.TryGetValue("manifest.json", out manifest)) { error = "manifest.json missing"; return null; }
            if (!entries.TryGetValue(patchName, out xml)) { error = patchName + " missing"; return null; }

            error = ValidateManifest(Utf8(manifest), expected);
            if (error != null) return null;
            if (Sha256Hex(xml) != expected.Sha256) { error = "sha256 mismatch"; return null; }
            error = ValidatePatchXml(xml, expected);
            return error == null ? xml : null;
        }

        static string Utf8(byte[] b)
        {
            string s = Encoding.UTF8.GetString(b ?? new byte[0]);
            return s.Length > 0 && s[0] == '\uFEFF' ? s.Substring(1) : s;
        }

        // ---------------- 패치 XML 재검증 ----------------

        /// 게임에 넣기 전에 다시 본다(pipeline 생성기와 같은 허용 목록). 맞으면 null, 아니면 사유.
        /// - 루트 Patch, 최상위 Operation 하나, 그것은 PatchOperationFindMod(MayRequire 에 모든 pids)
        /// - 틀: FindMod/Sequence/Test(xpath=Defs 만), 안쪽: Replace/Add/Remove/AttributeSet 만
        /// - 안쪽 연산은 관련 모드 이름을 모두 확인한 FindMod 의 match 아래에서만(한쪽만 있으면 아무것도 안 함)
        /// - FindMod 는 관련 모드 이름만, xpath 는 Defs/&lt;Type&gt;[defName="X"]/… 문법만, 새 def 추가 금지
        public static string ValidatePatchXml(byte[] data, CompatPatchInfo info)
        {
            if (info == null) return "no list entry";
            if (data == null || data.Length == 0) return "empty patch";
            if (data.Length > MaxPatchBytes) return "patch too large";
            var doc = new XmlDocument();
            doc.XmlResolver = null;
            try
            {
                var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, IgnoreComments = true, IgnoreProcessingInstructions = true };
                using (var ms = new MemoryStream(data))
                using (var r = XmlReader.Create(ms, settings))
                {
                    doc.Load(r);
                }
            }
            catch (Exception e)
            {
                return "not valid XML: " + e.Message;
            }

            var root = doc.DocumentElement;
            if (root == null || root.Name != "Patch") return "root must be <Patch>";
            var tops = Elements(root);
            if (tops.Count != 1 || tops[0].Name != "Operation") return "patch must have exactly one top-level <Operation>";
            var top = tops[0];
            if (top.GetAttribute("Class") != "PatchOperationFindMod") return "top operation must be PatchOperationFindMod";

            var may = new HashSet<string>();
            foreach (var s in top.GetAttribute("MayRequire").Split(',')) if (s.Trim().Length > 0) may.Add(s.Trim().ToLowerInvariant());
            foreach (var pid in info.Pids) if (!may.Contains(pid)) return "MayRequire does not cover " + pid;

            var names = new HashSet<string>(info.Names ?? new List<string>());
            if (names.Count == 0) return "patch has no mod names";
            int ops = 0;
            string err = Walk(top, false, false, new HashSet<string>(), names, ref ops);
            if (err != null) return err;
            if (ops == 0) return "no inner operations";
            return null;
        }

        static string Walk(XmlElement node, bool inside, bool inNomatch, HashSet<string> confirmed, HashSet<string> names, ref int ops)
        {
            string cls = node.GetAttribute("Class");
            if (OuterClasses.Contains(cls))
            {
                if (cls == "PatchOperationFindMod")
                {
                    var here = new HashSet<string>(confirmed);
                    int modCount = 0;
                    foreach (var child in Elements(node))
                    {
                        if (child.Name == "mods")
                        {
                            foreach (var li in Elements(child))
                            {
                                string m = (li.InnerText ?? "").Trim();
                                if (li.Name != "li" || !names.Contains(m)) return "FindMod must name only the involved mods";
                                here.Add(m);
                                modCount++;
                            }
                        }
                    }
                    if (modCount == 0) return "FindMod without mods";
                    foreach (var child in Elements(node))
                    {
                        string e;
                        if (child.Name == "match") e = Walk(child, inside, inNomatch, here, names, ref ops);
                        else if (child.Name == "nomatch") e = Walk(child, inside, true, confirmed, names, ref ops);
                        else if (child.Name == "mods") e = null;
                        else e = "unexpected element in FindMod: " + child.Name;
                        if (e != null) return e;
                    }
                    return null;
                }
                if (cls == "PatchOperationTest")
                {
                    foreach (var child in Elements(node))
                        if (child.Name != "xpath") return "unexpected element in Test: " + child.Name;
                    if (Text(node, "xpath") != "Defs") return "Test is only allowed as the 'Defs' no-op";
                    return null;
                }
                // Sequence
                foreach (var child in Elements(node))
                {
                    if (child.Name != "operations") return "unexpected element in Sequence: " + child.Name;
                    foreach (var li in Elements(child))
                    {
                        if (li.Name != "li") return "unexpected element in operations: " + li.Name;
                        string e = Walk(li, true, inNomatch, confirmed, names, ref ops);
                        if (e != null) return e;
                    }
                }
                return null;
            }
            if (InnerClasses.Contains(cls))
            {
                if (!inside) return "operations must sit inside the FindMod/Sequence wrapper";
                if (inNomatch) return "operations are not allowed in a nomatch branch";
                if (!confirmed.IsSupersetOf(names)) return "operation is not gated by every involved mod";
                string xpath = Text(node, "xpath");
                var m = XPathRe.Match(xpath ?? "");
                if (!m.Success) return "xpath not allowed: " + Short(xpath);
                string defTag = m.Groups[1].Value, defName = m.Groups[2].Value, rest = m.Groups[3].Value;
                string op = cls.Substring("PatchOperation".Length);
                foreach (var child in Elements(node))
                {
                    string n = child.Name;
                    bool ok = n == "xpath" || n == "success"
                              || ((op == "Replace" || op == "Add" || op == "AttributeSet") && n == "value")
                              || (op == "AttributeSet" && n == "attribute")
                              || (op == "Add" && n == "order");
                    if (!ok) return "unexpected element in " + op + ": " + n;
                }
                if (op == "Replace" || op == "Add")
                {
                    var value = Child(node, "value");
                    if (value == null || Elements(value).Count == 0) return "Replace/Add needs a <value> with elements";
                    foreach (var v in Elements(value))
                    {
                        if (Child(v, "defName") == null) continue;
                        // def 를 통째로 바꾸는 것만 — 새 def 를 더하는 패치는 금지.
                        if (op != "Replace" || rest.Length > 0 || (Text(v, "defName") ?? "") != defName || v.Name != defTag)
                            return "adding new defs is not allowed";
                    }
                }
                if (op == "AttributeSet")
                {
                    if (!AttrRe.IsMatch(Text(node, "attribute") ?? "")) return "bad attribute name";
                }
                ops++;
                return null;
            }
            return "operation class not allowed: " + (cls.Length > 0 ? cls : node.Name);
        }

        static string Short(string s) { s = s ?? ""; return s.Length > 120 ? s.Substring(0, 120) : s; }

        static List<XmlElement> Elements(XmlNode n)
        {
            var r = new List<XmlElement>();
            foreach (XmlNode c in n.ChildNodes) if (c is XmlElement) r.Add((XmlElement)c);
            return r;
        }

        static XmlElement Child(XmlNode n, string name)
        {
            foreach (var e in Elements(n)) if (e.Name == name) return e;
            return null;
        }

        static string Text(XmlNode n, string name)
        {
            var c = Child(n, name);
            return c == null ? null : (c.InnerText ?? "").Trim();
        }

        // ---------------- 로컬 모드 폴더 ----------------

        /// 폴더 안 상대 경로가 안전한지(우리가 쓰는 세 가지 모양만).
        public static bool IsSafeRelPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            if (path.IndexOf('\\') >= 0 || path.IndexOf(':') >= 0 || path[0] == '/') return false;
            if (path.IndexOf("..", StringComparison.Ordinal) >= 0) return false;
            if (path == "About/About.xml" || path == RecordName) return true;
            return Regex.IsMatch(path, "^Patches/modlang_compat_[1-9][0-9]{0,9}\\.xml$", RegexOptions.CultureInvariant);
        }

        /// 로컬 모드의 About.xml. loadAfter 에 패치가 닿는 모든 모드를 싣는다.
        public static string AboutXml(List<CompatPatchInfo> installed)
        {
            var pids = new SortedSet<string>(StringComparer.Ordinal);
            if (installed != null) foreach (var p in installed) foreach (var pid in p.Pids) pids.Add(pid);
            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<ModMetaData>\n");
            sb.Append("  <name>modLang Compatibility Patches</name>\n");
            sb.Append("  <author>modLang Companion (local)</author>\n");
            sb.Append("  <packageId>").Append(PackageId).Append("</packageId>\n");
            sb.Append("  <supportedVersions>\n    <li>1.6</li>\n  </supportedVersions>\n");
            sb.Append("  <description>Local folder written by modLang Companion. It holds XML compatibility patches for mod pairs in your mod list; each patch only runs when all of its mods are active. modLang Companion rewrites this folder when you update the patches.\n\nmodLang Companion 이 만든 로컬 폴더입니다. 켜 둔 모드 조합용 XML 호환 패치가 들어 있으며, 각 패치는 관련 모드가 모두 켜져 있을 때만 동작합니다. 패치를 업데이트하면 modLang Companion 이 이 폴더를 다시 씁니다.</description>\n");
            if (pids.Count > 0)
            {
                sb.Append("  <loadAfter>\n");
                foreach (var pid in pids) sb.Append("    <li>").Append(XmlEsc(pid)).Append("</li>\n");
                sb.Append("  </loadAfter>\n");
            }
            sb.Append("</ModMetaData>\n");
            return sb.ToString();
        }

        static string XmlEsc(string s)
        {
            return (s ?? "").Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");
        }

        public static bool AboutIsOurs(string aboutXml)
        {
            return !string.IsNullOrEmpty(aboutXml) && aboutXml.Contains("<packageId>" + PackageId + "</packageId>");
        }

        /// 로컬 기록(modlang_compat.json) — 설치한 패치의 목록 정보. 화면의 상세와 다음 동기화 계획에 쓴다.
        public static string RecordJson(List<CompatPatchInfo> installed, string generatedAt)
        {
            var sb = new StringBuilder();
            sb.Append("{\"schema\": 1, \"generated_at\": \"").Append(MiniJson.Escape(generatedAt ?? "")).Append("\", \"patches\": [");
            for (int i = 0; i < (installed != null ? installed.Count : 0); i++)
            {
                var p = installed[i];
                if (i > 0) sb.Append(',');
                sb.Append("\n {\"id\": ").Append(p.Id.ToString(CultureInfo.InvariantCulture));
                sb.Append(", \"pids\": ").Append(JsonArr(p.Pids));
                sb.Append(", \"names\": ").Append(JsonArr(p.Names));
                sb.Append(", \"kind\": \"").Append(MiniJson.Escape(p.Kind)).Append('"');
                sb.Append(", \"experimental\": ").Append(p.Experimental ? "true" : "false");
                sb.Append(", \"summary\": \"").Append(MiniJson.Escape(p.Summary)).Append('"');
                sb.Append(", \"verified_at\": \"").Append(MiniJson.Escape(p.VerifiedAt)).Append('"');
                sb.Append(", \"sha256\": \"").Append(MiniJson.Escape(p.Sha256)).Append('"');
                sb.Append(", \"size\": ").Append(p.Size.ToString(CultureInfo.InvariantCulture)).Append('}');
            }
            sb.Append("\n]}\n");
            return sb.ToString();
        }

        static string JsonArr(List<string> xs)
        {
            var sb = new StringBuilder("[");
            for (int i = 0; i < (xs != null ? xs.Count : 0); i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append('"').Append(MiniJson.Escape(xs[i])).Append('"');
            }
            return sb.Append(']').ToString();
        }
    }

    /// 아주 작은 zip 읽기(중앙 디렉터리 기준, 저장·deflate 만). 항목 수·크기 상한을 넘거나 이상한 이름이면 예외.
    public static class MiniZip
    {
        public static Dictionary<string, byte[]> Read(byte[] zip, int maxEntries, int maxEntryBytes)
        {
            if (zip == null || zip.Length < 22) throw new InvalidDataException("too short");
            int eocd = -1;
            for (int i = zip.Length - 22; i >= Math.Max(0, zip.Length - 22 - 65535); i--)
            {
                if (U32(zip, i) == 0x06054b50) { eocd = i; break; }
            }
            if (eocd < 0) throw new InvalidDataException("no end of central directory");
            int count = U16(zip, eocd + 10);
            long cdSize = U32(zip, eocd + 12);
            long cdOff = U32(zip, eocd + 16);
            if (count > maxEntries) throw new InvalidDataException("too many entries");
            if (cdOff + cdSize > eocd) throw new InvalidDataException("bad central directory");

            var result = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            int p = (int)cdOff;
            for (int n = 0; n < count; n++)
            {
                if (p + 46 > zip.Length || U32(zip, p) != 0x02014b50) throw new InvalidDataException("bad central entry");
                int flags = U16(zip, p + 8);
                int method = U16(zip, p + 10);
                long csize = U32(zip, p + 20);
                long usize = U32(zip, p + 24);
                int nameLen = U16(zip, p + 28), extraLen = U16(zip, p + 30), commentLen = U16(zip, p + 32);
                long local = U32(zip, p + 42);
                if (p + 46 + nameLen > zip.Length) throw new InvalidDataException("bad name");
                string name = Encoding.UTF8.GetString(zip, p + 46, nameLen);
                p += 46 + nameLen + extraLen + commentLen;

                if (name.EndsWith("/", StringComparison.Ordinal)) continue; // 디렉터리 항목
                if ((flags & 1) != 0) throw new InvalidDataException("encrypted entry");
                if (usize > maxEntryBytes || csize > zip.Length) throw new InvalidDataException("entry too large: " + name);
                if (name.IndexOf('\\') >= 0 || name.IndexOf(':') >= 0 || name.StartsWith("/", StringComparison.Ordinal) || name.IndexOf("..", StringComparison.Ordinal) >= 0)
                    throw new InvalidDataException("unsafe entry name: " + name);
                if (result.ContainsKey(name)) throw new InvalidDataException("duplicate entry: " + name);

                if (local + 30 > zip.Length || U32(zip, (int)local) != 0x04034b50) throw new InvalidDataException("bad local header");
                long dataStart = local + 30 + U16(zip, (int)local + 26) + U16(zip, (int)local + 28);
                if (dataStart + csize > zip.Length) throw new InvalidDataException("entry out of range");

                byte[] data;
                if (method == 0)
                {
                    if (csize != usize) throw new InvalidDataException("stored size mismatch");
                    data = new byte[usize];
                    Buffer.BlockCopy(zip, (int)dataStart, data, 0, (int)usize);
                }
                else if (method == 8)
                {
                    using (var src = new MemoryStream(zip, (int)dataStart, (int)csize))
                    using (var inf = new DeflateStream(src, CompressionMode.Decompress))
                    using (var dst = new MemoryStream())
                    {
                        var buf = new byte[8192];
                        int r;
                        while ((r = inf.Read(buf, 0, buf.Length)) > 0)
                        {
                            dst.Write(buf, 0, r);
                            if (dst.Length > maxEntryBytes) throw new InvalidDataException("entry too large: " + name);
                        }
                        data = dst.ToArray();
                    }
                    if (data.Length != usize) throw new InvalidDataException("size mismatch: " + name);
                }
                else throw new InvalidDataException("unsupported compression " + method);
                result[name] = data;
            }
            return result;
        }

        static int U16(byte[] b, int i) { return b[i] | (b[i + 1] << 8); }
        static long U32(byte[] b, int i) { return (long)(uint)(b[i] | (b[i + 1] << 8) | (b[i + 2] << 16) | (b[i + 3] << 24)); }
    }
}
