using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace ModlangCompanion
{
    // 「모드 목록」 2·3단계 — 준비 경고·패치 겹침·갱신·1.7 미선언·호환 패치 상태·목록 비교·반 끄기·검증된 조합.
    public static partial class ModListAnalyzer
    {
        // /v1/readiness17 경고 가운데 활성 목록에 있는 모드만 MlIssue 로.
        public static List<MlIssue> FromReadiness(List<Readiness17Item> items, IList<string> order)
        {
            var result = new List<MlIssue>();
            if (items == null) return result;

            var present = new HashSet<string>(StringComparer.Ordinal);
            if (order != null)
                foreach (var raw in order)
                {
                    string n = OrderGuard.Norm(raw);
                    if (n.Length > 0) present.Add(n);
                }

            foreach (var it in Readiness17Logic.Warnings(items))
            {
                if (it == null) continue;
                string id = OrderGuard.Norm(it.PackageId);
                if (id.Length == 0 || !present.Contains(id)) continue;
                result.Add(new MlIssue
                {
                    Kind = MlIssueKind.Ready17,
                    Id = id,
                    Other = Readiness17Logic.LineKey(it),
                    Severe = false
                });
            }
            return result;
        }

        // /v1/check 의 warnings — 패치 겹침·CE 기존 패치 안내.
        public static List<MlIssue> FromCheckJson(string checkJson, IList<string> order)
        {
            var result = new List<MlIssue>();

            var present = new HashSet<string>(StringComparer.Ordinal);
            if (order != null)
                foreach (var raw in order)
                {
                    string n = OrderGuard.Norm(raw);
                    if (n.Length > 0) present.Add(n);
                }

            var root = MiniJson.Parse(checkJson) as Dictionary<string, object>;
            if (root == null) return result;
            object wObj;
            if (!root.TryGetValue("warnings", out wObj)) return result;
            var warnings = wObj as List<object>;
            if (warnings == null) return result;

            var clobberSeen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var o in warnings)
            {
                var w = o as Dictionary<string, object>;
                if (w == null) continue;
                string kind = Str(w, "kind");

                if (kind == "patch_clobber")
                {
                    string mod = Str(w, "mod");
                    string other = Str(w, "other");
                    if (mod == null || other == null) continue;
                    string m = OrderGuard.Norm(mod);
                    string o2 = OrderGuard.Norm(other);
                    if (m.Length == 0 || o2.Length == 0) continue;
                    if (!present.Contains(m) || !present.Contains(o2)) continue;
                    string key = string.CompareOrdinal(m, o2) < 0 ? m + ">" + o2 : o2 + ">" + m;
                    if (!clobberSeen.Add(key)) continue;
                    result.Add(new MlIssue { Kind = MlIssueKind.PatchClobber, Id = m, Other = o2, Severe = false });
                }
                else if (kind == "ce_existing_patch")
                {
                    string mod = Str(w, "mod");
                    if (mod == null) continue;
                    string m = OrderGuard.Norm(mod);
                    if (m.Length == 0 || !present.Contains(m)) continue;

                    var titles = new List<string>();
                    object pObj;
                    if (w.TryGetValue("patches", out pObj))
                    {
                        var parr = pObj as List<object>;
                        if (parr != null)
                            foreach (var po in parr)
                            {
                                var pd = po as Dictionary<string, object>;
                                if (pd == null) continue;
                                string title = Str(pd, "title");
                                if (!string.IsNullOrEmpty(title)) titles.Add(title);
                            }
                    }
                    result.Add(new MlIssue { Kind = MlIssueKind.CeExistingPatch, Id = m, Other = string.Join(", ", titles), Severe = false });
                }
            }
            return result;
        }

        // 번역팩에 이미 든 모드 가운데 번역이 팩 설치 시각보다 새것 → 「받기」 가 아니라 「갱신」 안내.
        public static List<MlIssue> PackOutdated(List<Dictionary<string, string>> items, ICollection<string> packIncluded, DateTime? packInstalledUtc, IList<string> order)
        {
            var result = new List<MlIssue>();
            if (items == null || packIncluded == null || packInstalledUtc == null) return result;

            DateTime installed = packInstalledUtc.Value;
            if (installed.Kind == DateTimeKind.Local) installed = installed.ToUniversalTime();
            else if (installed.Kind != DateTimeKind.Utc) installed = DateTime.SpecifyKind(installed, DateTimeKind.Utc);

            var inPack = new HashSet<string>(StringComparer.Ordinal);
            foreach (var p in packIncluded)
            {
                string n = OrderGuard.Norm(p);
                if (n.Length > 0) inPack.Add(n);
            }
            var present = new HashSet<string>(StringComparer.Ordinal);
            if (order != null)
                foreach (var raw in order)
                {
                    string n = OrderGuard.Norm(raw);
                    if (n.Length > 0) present.Add(n);
                }

            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in items)
            {
                if (item == null) continue;
                string rawPid;
                if (!item.TryGetValue("package_id", out rawPid)) continue;
                string pid = OrderGuard.Norm(rawPid);
                if (pid.Length == 0) continue;

                string korean;
                if (!item.TryGetValue("korean", out korean) || korean == null || korean.Trim() != "published") continue;
                if (!inPack.Contains(pid) || !present.Contains(pid)) continue;

                string at;
                if (!item.TryGetValue("translated_at", out at) || at == null) continue;
                DateTime t;
                if (!DateTime.TryParse(at, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out t)) continue;
                if (t <= installed) continue;

                if (!seen.Add(pid)) continue;
                result.Add(new MlIssue { Kind = MlIssueKind.PackOutdated, Id = pid, Severe = false });
            }
            return result;
        }

        // 1.7 을 선언하지 않은 비공식 모드.
        public static bool No17(MlMod m)
        {
            if (m == null || m.Official) return false;
            if (m.Versions == null || m.Versions.Count == 0) return false;
            foreach (var v in m.Versions)
                if (v != null && v.Trim() == "1.7") return false;
            return true;
        }

        // 모드별 호환 패치 상태(설치됨 / 받을 수 있음).
        public static Dictionary<string, MlPatchState> PatchStates(IEnumerable<CompatPatchInfo> installed, IEnumerable<CompatPatchInfo> offered, IList<string> order)
        {
            var result = new Dictionary<string, MlPatchState>(StringComparer.Ordinal);
            var present = new HashSet<string>(StringComparer.Ordinal);
            if (order != null)
                foreach (var raw in order)
                {
                    string n = OrderGuard.Norm(raw);
                    if (n.Length > 0) present.Add(n);
                }

            var installedIds = new HashSet<int>();
            if (installed != null)
                foreach (var p in installed)
                {
                    if (p == null) continue;
                    installedIds.Add(p.Id);
                    var pids = Applying(p, present);
                    if (pids == null) continue;
                    foreach (var pid in pids)
                    {
                        MlPatchState s;
                        if (!result.TryGetValue(pid, out s)) { s = new MlPatchState(); result[pid] = s; }
                        s.Installed++;
                    }
                }

            if (offered != null)
                foreach (var p in offered)
                {
                    if (p == null) continue;
                    if (installedIds.Contains(p.Id)) continue;
                    var pids = Applying(p, present);
                    if (pids == null) continue;
                    foreach (var pid in pids)
                    {
                        MlPatchState s;
                        if (!result.TryGetValue(pid, out s)) { s = new MlPatchState(); result[pid] = s; }
                        s.Available++;
                    }
                }

            return result;
        }

        static List<string> Applying(CompatPatchInfo p, HashSet<string> present)
        {
            if (p.Pids == null || p.Pids.Count == 0) return null;
            var pids = new List<string>();
            foreach (var raw in p.Pids)
            {
                string n = OrderGuard.Norm(raw);
                if (n.Length == 0 || !present.Contains(n)) return null;
                pids.Add(n);
            }
            return pids;
        }

        static string Str(Dictionary<string, object> d, string key)
        {
            object v;
            if (d.TryGetValue(key, out v) && v is string) return (string)v;
            return null;
        }
    }

    public class MlPatchState
    {
        public int Installed;
        public int Available;
    }

    public class MlDiff
    {
        public List<string> OnlyA = new List<string>();
        public List<string> OnlyB = new List<string>();
        public List<string> Moved = new List<string>();
        public bool Same { get { return OnlyA.Count == 0 && OnlyB.Count == 0 && Moved.Count == 0; } }
    }

    public static class ModListDiff
    {
        public static MlDiff Compare(IList<string> a, IList<string> b)
        {
            var d = new MlDiff();
            var A = ModListEdit.Clean(a);
            var B = ModListEdit.Clean(b);
            var sa = new HashSet<string>(A, StringComparer.Ordinal);
            var sb = new HashSet<string>(B, StringComparer.Ordinal);
            foreach (var id in A) if (!sb.Contains(id)) d.OnlyA.Add(id);
            foreach (var id in B) if (!sa.Contains(id)) d.OnlyB.Add(id);
            var moves = ModManagers.Moves(A, B);
            if (moves != null)
                foreach (var m in moves) d.Moved.Add(m.Id);
            return d;
        }
    }

    // 반 끄기 도우미 — 재시작에도 이어지도록 상태를 직렬화한다.
    public class ModBisect
    {
        public List<string> Original = new List<string>();
        public List<string> Suspects = new List<string>();
        public List<string> Disabled = new List<string>();
        public int Step;
        public string BackupPath;
        public bool Confirmed;

        // 문제가 실제로 관측된 적이 있는가 — 한 번도 관측되지 않으면 culprit 를 확정하지 않는다.

        public bool AwaitingReport { get { return Disabled.Count > 0; } }
        public bool Done { get { return Suspects.Count == 0 || (Suspects.Count == 1 && Confirmed); } }
        public string Culprit { get { return Done && Suspects.Count == 1 ? Suspects[0] : null; } }

        public static ModBisect Start(IList<string> original, Func<string, bool> isCandidate, string backupPath)
        {
            var b = new ModBisect();
            b.Original = ModListEdit.Clean(original);
            if (isCandidate != null)
                foreach (var id in b.Original)
                    if (isCandidate(id)) b.Suspects.Add(id);
            b.Step = 0;
            b.BackupPath = backupPath;
            b.Confirmed = false;
            return b;
        }

        public List<string> NextOrder(Func<string, IEnumerable<string>> depsOf)
        {
            if (Suspects.Count == 0)
            {
                Disabled = new List<string>();
                return new List<string>(Original);
            }

            List<string> D;
            if (Suspects.Count == 1)
            {
                D = Closure(new List<string> { Suspects[0] }, depsOf);
            }
            else
            {
                int n = Suspects.Count;
                int mid = (n + 1) / 2;
                var first = new List<string>();
                var second = new List<string>();
                for (int i = 0; i < mid; i++) first.Add(Suspects[i]);
                for (int i = mid; i < n; i++) second.Add(Suspects[i]);

                var cFirst = Closure(first, depsOf);
                var cSecond = Closure(second, depsOf);

                if (!Covers(cFirst)) D = cFirst;
                else if (!Covers(cSecond)) D = cSecond;
                else D = Closure(new List<string> { Suspects[n - 1] }, depsOf);
            }

            var dset = new HashSet<string>(D, StringComparer.Ordinal);
            var dis = new List<string>();
            foreach (var id in Original) if (dset.Contains(id)) dis.Add(id);
            Disabled = dis;
            Step++;

            var order = new List<string>();
            foreach (var id in Original) if (!dset.Contains(id)) order.Add(id);
            return order;
        }

        bool Covers(List<string> closure)
        {
            var set = new HashSet<string>(closure, StringComparer.Ordinal);
            foreach (var s in Suspects) if (!set.Contains(s)) return false;
            return true;
        }

        List<string> Closure(List<string> seed, Func<string, IEnumerable<string>> depsOf)
        {
            var D = new HashSet<string>(seed, StringComparer.Ordinal);
            bool changed = true;
            while (changed)
            {
                changed = false;
                foreach (var id in Original)
                {
                    if (D.Contains(id)) continue;
                    var deps = depsOf != null ? depsOf(id) : null;
                    if (deps == null) continue;
                    foreach (var d in deps)
                    {
                        string n = OrderGuard.Norm(d);
                        if (n.Length > 0 && D.Contains(n)) { D.Add(id); changed = true; break; }
                    }
                }
            }
            return new List<string>(D);
        }

        public void Report(bool problemStill)
        {
            if (Disabled.Count == 0) return;

            if (Suspects.Count == 1)
            {
                if (!problemStill) Confirmed = true;
                else Suspects.Clear();
            }
            else
            {
                var dset = new HashSet<string>(Disabled, StringComparer.Ordinal);
                if (problemStill)
                {
                    var ns = new List<string>();
                    foreach (var s in Suspects) if (!dset.Contains(s)) ns.Add(s);
                    Suspects = ns;
                }
                else
                {
                    var ns = new List<string>();
                    foreach (var s in Suspects) if (dset.Contains(s)) ns.Add(s);
                    Suspects = ns;

                    // 하나만 남았고 그 모드를 끈 시험에서 문제가 사라졌으면 확정.
                    if (Suspects.Count == 1) Confirmed = true;
                }
            }

            Disabled.Clear();
        }

        public string Serialize()
        {
            var sb = new StringBuilder();
            sb.Append("v=1\n");
            sb.Append("step=").Append(Step.ToString(CultureInfo.InvariantCulture)).Append('\n');
            sb.Append("confirmed=").Append(Confirmed ? "1" : "0").Append('\n');
            sb.Append("backup=").Append(BackupPath ?? "").Append('\n');
            sb.Append("original=").Append(string.Join(",", Original)).Append('\n');
            sb.Append("suspects=").Append(string.Join(",", Suspects)).Append('\n');
            sb.Append("disabled=").Append(string.Join(",", Disabled)).Append('\n');
            return sb.ToString();
        }

        public static ModBisect Parse(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            try
            {
                var dict = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var raw in text.Split('\n'))
                {
                    string line = raw.TrimEnd('\r');
                    int eq = line.IndexOf('=');
                    if (eq < 0) continue;
                    string k = line.Substring(0, eq);
                    if (dict.ContainsKey(k)) continue;
                    dict[k] = line.Substring(eq + 1);
                }

                string ver;
                if (!dict.TryGetValue("v", out ver) || ver != "1") return null;
                string original;
                if (!dict.TryGetValue("original", out original)) return null;

                var b = new ModBisect();
                b.Original = SplitList(original);
                string tmp;
                if (dict.TryGetValue("suspects", out tmp)) b.Suspects = SplitList(tmp);
                if (dict.TryGetValue("disabled", out tmp)) b.Disabled = SplitList(tmp);
                int step;
                if (dict.TryGetValue("step", out tmp) && int.TryParse(tmp, NumberStyles.Integer, CultureInfo.InvariantCulture, out step)) b.Step = step;
                if (dict.TryGetValue("confirmed", out tmp)) b.Confirmed = tmp == "1";
                if (dict.TryGetValue("backup", out tmp)) b.BackupPath = tmp;
                return b;
            }
            catch
            {
                return null;
            }
        }

        static List<string> SplitList(string s)
        {
            var result = new List<string>();
            if (string.IsNullOrEmpty(s)) return result;
            foreach (var part in s.Split(','))
                if (part.Length > 0) result.Add(part);
            return result;
        }
    }

    public class MlCombo
    {
        public string Name;
        public List<string> Members = new List<string>();
        public bool Ok;
        public int Errors;
        public List<string> Culprits = new List<string>();
        public string CheckedAt;
    }

    public static class ComboLogic
    {
        public static List<MlCombo> Parse(string json)
        {
            var result = new List<MlCombo>();
            var root = MiniJson.Parse(json) as Dictionary<string, object>;
            if (root == null) return result;
            object cObj;
            if (!root.TryGetValue("combos", out cObj)) return result;
            var arr = cObj as List<object>;
            if (arr == null) return result;

            foreach (var o in arr)
            {
                var d = o as Dictionary<string, object>;
                if (d == null) continue;

                string name = Str(d, "name");
                if (string.IsNullOrEmpty(name)) continue;

                object mObj;
                var marr = d.TryGetValue("members", out mObj) ? mObj as List<object> : null;
                if (marr == null) continue;
                var members = new List<string>();
                bool bad = false;
                foreach (var mo in marr)
                {
                    if (mo is string) members.Add((string)mo);
                    else { bad = true; break; }
                }
                if (bad) continue;

                var cleaned = ModListEdit.Clean(members);
                if (cleaned.Count == 0) continue;

                bool ok = false;
                object okObj;
                if (d.TryGetValue("ok", out okObj) && okObj is bool) ok = (bool)okObj;

                int errors = 0;
                object eObj;
                if (d.TryGetValue("errors", out eObj) && eObj is double) errors = (int)(double)eObj;

                var culprits = new List<string>();
                object cuObj;
                var cuarr = d.TryGetValue("culprits", out cuObj) ? cuObj as List<object> : null;
                if (cuarr != null)
                {
                    var raw = new List<string>();
                    foreach (var co in cuarr)
                        if (co is string) raw.Add((string)co);
                    culprits = ModListEdit.Clean(raw);
                }

                string checkedAt = null;
                object caObj;
                if (d.TryGetValue("checked_at", out caObj) && caObj is string) checkedAt = (string)caObj;

                result.Add(new MlCombo
                {
                    Name = name,
                    Members = cleaned,
                    Ok = ok,
                    Errors = errors,
                    Culprits = culprits,
                    CheckedAt = checkedAt
                });
            }
            return result;
        }

        static string Str(Dictionary<string, object> d, string key)
        {
            object v;
            if (d.TryGetValue(key, out v) && v is string) return (string)v;
            return null;
        }
    }
}
