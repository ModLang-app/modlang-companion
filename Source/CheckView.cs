using System;
using System.Collections.Generic;

namespace ModlangCompanion
{
    // T-123(오너 2026-11-14 맥 실게임 시험) — 점검 창 묶음·정렬 자리의 순수 논리. 게임 API 없이 컴파일된다(Tests 가 같은 파일을 쓴다).

    /// modLang 자체 모드(동반 모드·번역팩·개인 번역·호환 패치)와 공식 콘텐츠(본편·DLC) 구분, 정렬에서 우리 모드 자리.
    public static class OwnMods
    {
        public const string SelfId = "modlang.companion";
        public const string KoreanPackId = "modlang.koreanpack";
        public const string PersonalPrefix = "modlang.personal.";
        const string Core = "ludeon.rimworld";

        /// 공식 순서(본편 → DLC 출시 순). 목록에 없는 새 DLC 는 그 뒤.
        public static readonly string[] OfficialOrder =
        {
            "ludeon.rimworld", "ludeon.rimworld.royalty", "ludeon.rimworld.ideology",
            "ludeon.rimworld.biotech", "ludeon.rimworld.anomaly", "ludeon.rimworld.odyssey",
        };

        /// packageId 비교용 — 소문자, 끝의 _steam 제거(OrderGuard.Norm 과 같다).
        public static string Norm(string id)
        {
            string s = (id ?? "").Trim().ToLowerInvariant();
            if (s.EndsWith("_steam", StringComparison.Ordinal)) s = s.Substring(0, s.Length - "_steam".Length);
            return s;
        }

        /// 사용자에게 가는 modLang 모드 — 동반 모드·번역팩·호환 패치(1.6·1.7)·개인 번역(modlang.personal.*). 서버 사전에는 없다.
        /// 접두 modlang. 전체가 아니다: 자가 시험 합성 모드(modlang.synthbase 등)·verify 측정 모드는 보통 모드처럼 다뤄야
        /// 정렬 안전장치 시험이 의미가 있다(T-123 selftest 에서 확인).
        static readonly string[] OwnIds = { SelfId, KoreanPackId, "modlang.compatpatches", "modlang.compat17" };

        public static bool IsOwn(string pid)
        {
            string s = Norm(pid);
            if (s.StartsWith(PersonalPrefix, StringComparison.Ordinal)) return s.Length > PersonalPrefix.Length;
            return Array.IndexOf(OwnIds, s) >= 0;
        }

        /// 본편·공식 DLC 인지(공식 한국어가 게임에 들어 있다).
        public static bool IsOfficial(string pid)
        {
            string s = Norm(pid);
            return s == Core || s.StartsWith(Core + ".", StringComparison.Ordinal);
        }

        public static int OfficialRank(string pid)
        {
            int i = Array.IndexOf(OfficialOrder, Norm(pid));
            return i >= 0 ? i : OfficialOrder.Length;
        }

        /// 서버에 보낼 목록 — modLang 자체 모드를 뺀다(서버 사전에 없고, 보낼 필요도 없다).
        public static List<string> External(IEnumerable<string> ids)
        {
            var r = new List<string>();
            if (ids == null) return r;
            foreach (var id in ids) if (!string.IsNullOrEmpty(id) && !IsOwn(id)) r.Add(id);
            return r;
        }

        /// 최종 순서: 서버 순서(지금 켜진 우리 것 아닌 모드만) + 서버 순서에 빠진 켜진 모드(지금 순서대로) 뒤에,
        /// 우리 모드를 지금 순서대로 하나씩 「선언한 대상(loadAfter 등) 가운데 가장 뒤 + 앞서 놓은 우리 모드」 바로 뒤에 둔다.
        /// 대상이 목록에 없으면 끝. 동반 모드는 순서 조건이 없어 지금 바로 앞 모드 뒤에 그대로. 번역팩끼리의 지금 앞뒤(어느 번역이 이기는지)는 지킨다.
        public static List<string> PlaceOwn(IList<string> serverOrder, IList<string> current, IDictionary<string, List<string>> after)
        {
            var final = new List<string>();
            if (current == null) return final;

            var active = new HashSet<string>(StringComparer.Ordinal);
            var own = new List<string>();
            foreach (var raw in current)
            {
                string id = Norm(raw);
                if (id.Length == 0 || !active.Add(id)) continue;
                if (IsOwn(id)) own.Add(id);
            }

            var added = new HashSet<string>(StringComparer.Ordinal);
            if (serverOrder != null)
                foreach (var raw in serverOrder)
                {
                    string id = Norm(raw);
                    if (!active.Contains(id) || IsOwn(id) || !added.Add(id)) continue;
                    final.Add(id);
                }
            foreach (var raw in current)
            {
                string id = Norm(raw);
                if (id.Length == 0 || IsOwn(id) || !added.Add(id)) continue;
                final.Add(id);
            }

            var afterNorm = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            if (after != null)
                foreach (var kv in after)
                {
                    var l = new List<string>();
                    if (kv.Value != null) foreach (var t in kv.Value) l.Add(Norm(t));
                    afterNorm[Norm(kv.Key)] = l;
                }

            bool selfActive = false;
            var placed = new List<string>();
            foreach (var id in own)
            {
                if (id == SelfId) { selfActive = true; continue; }
                int at = -1;
                List<string> targets;
                if (afterNorm.TryGetValue(id, out targets))
                    foreach (var t in targets)
                    {
                        if (t == id) continue;
                        int p = final.IndexOf(t);
                        if (p > at) at = p;
                    }
                int idx;
                if (at < 0) idx = final.Count;
                else
                {
                    foreach (var prev in placed)
                    {
                        int p = final.IndexOf(prev);
                        if (p > at) at = p;
                    }
                    idx = at + 1;
                }
                final.Insert(idx, id);
                placed.Add(id);
            }
            if (selfActive)
            {
                // 동반 모드는 순서 조건이 없다 — 지금 순서에서 바로 앞에 있던 (우리 것 아닌) 모드 뒤에 그대로 둔다(옮김 0).
                string anchor = null;
                foreach (var raw in current)
                {
                    string id = Norm(raw);
                    if (id == SelfId) break;
                    if (id.Length > 0 && !IsOwn(id)) anchor = id;
                }
                int idx = anchor == null ? 0 : final.IndexOf(anchor) + 1;
                final.Insert(idx, SelfId);
            }
            return final;
        }
    }

    public enum CheckGroup { Todo = 0, Translated = 1, Official = 2, Modlang = 3 }

    /// 점검 창 한 줄. Kind 는 표시 문구 키 꼬리(ModlangCheckKind_<Kind>).
    public class CheckRow
    {
        public string PackageId = "";
        public string Name = "";
        public string Status = "";
        public string Kind = "";
        public string Slug;
        public string Reason;
        public bool Adult;
        public CheckGroup Group;
        public int Rank;
    }

    public class CheckSummary
    {
        readonly List<CheckRow>[] groups = { new List<CheckRow>(), new List<CheckRow>(), new List<CheckRow>(), new List<CheckRow>() };

        public List<CheckRow> Rows(CheckGroup g) { return groups[(int)g]; }
        public int Count(CheckGroup g) { return groups[(int)g].Count; }
        public int Total { get { return groups[0].Count + groups[1].Count + groups[2].Count + groups[3].Count; } }

        /// 처음 열 탭: 확인할 것 → 번역 있음 → 본편 순으로 비지 않은 첫 묶음(모두 비면 확인할 것).
        public CheckGroup DefaultTab
        {
            get
            {
                if (Count(CheckGroup.Todo) > 0) return CheckGroup.Todo;
                if (Count(CheckGroup.Translated) > 0) return CheckGroup.Translated;
                if (Count(CheckGroup.Official) > 0) return CheckGroup.Official;
                return CheckGroup.Todo;
            }
        }
    }

    public static class CheckView
    {
        const string Harmony = "brrainz.harmony";

        /// items = /v1/check 항목, packIncluded = 설치된 번역팩 About.xml loadAfter(null = 팩 없음),
        /// personalTargets = 켜진 개인 번역의 대상 packageId, own = 켜진 modLang 모드(packageId, 표시 이름 — 로컬에서 만든 것).
        public static CheckSummary Build(List<Dictionary<string, string>> items, ICollection<string> packIncluded,
            ICollection<string> personalTargets, IList<KeyValuePair<string, string>> own)
        {
            var s = new CheckSummary();
            var pack = NormSet(packIncluded);
            var personal = NormSet(personalTargets) ?? new HashSet<string>(StringComparer.Ordinal);
            var seen = new HashSet<string>(StringComparer.Ordinal);

            if (items != null)
                foreach (var it in items)
                {
                    if (it == null) continue;
                    string pidRaw = Get(it, "package_id");
                    string pid = OwnMods.Norm(pidRaw);
                    if (pid.Length > 0 && !seen.Add(pid)) continue;
                    if (OwnMods.IsOwn(pid)) continue; // 우리 모드는 아래 own 으로(옛 판 응답에 섞여 와도)

                    var row = new CheckRow { PackageId = pid.Length > 0 ? pid : "?" };
                    string name = Get(it, "name");
                    row.Name = !string.IsNullOrEmpty(name) ? name : (!string.IsNullOrEmpty(pidRaw) ? pidRaw : "?");
                    row.Status = Status(it);
                    row.Slug = Get(it, "slug");
                    row.Reason = Get(it, "withheld_reason");
                    row.Adult = Get(it, "adult") == "true";
                    Classify(row, pack, personal);
                    s.Rows(row.Group).Add(row);
                }

            if (own != null)
                foreach (var kv in own)
                {
                    string pid = OwnMods.Norm(kv.Key);
                    if (pid.Length == 0 || !seen.Add("own:" + pid)) continue;
                    var row = new CheckRow { PackageId = pid, Name = string.IsNullOrEmpty(kv.Value) ? pid : kv.Value, Group = CheckGroup.Modlang };
                    if (pid == OwnMods.SelfId) { row.Kind = "self"; row.Rank = 0; }
                    else if (pid == OwnMods.KoreanPackId) { row.Kind = "koreanpack"; row.Rank = 1; }
                    else if (pid.StartsWith(OwnMods.PersonalPrefix, StringComparison.Ordinal)) { row.Kind = "personal"; row.Rank = 3; }
                    else { row.Kind = "other"; row.Rank = 2; }
                    s.Rows(CheckGroup.Modlang).Add(row);
                }

            for (int g = 0; g < 4; g++) s.Rows((CheckGroup)g).Sort(Compare);
            return s;
        }

        static void Classify(CheckRow r, HashSet<string> pack, HashSet<string> personal)
        {
            if (OwnMods.IsOfficial(r.PackageId))
            {
                r.Group = CheckGroup.Official; r.Kind = "official"; r.Rank = OwnMods.OfficialRank(r.PackageId);
                return;
            }
            string st = r.Status;
            if (st == "builtin") { Tr(r, "builtin", 2); return; }
            if (st == "published" && pack != null && pack.Contains(r.PackageId)) { Tr(r, "pack", 0); return; }
            if (personal.Contains(r.PackageId)) { Tr(r, "personal_on", 1); return; }
            switch (st)
            {
                case "published": Todo(r, "get", 0); return;
                case "external": Tr(r, "external", 3); return;
                case "notext": Tr(r, "notext", 4); return;
                case "forbidden":
                case "personal": Todo(r, "personal_only", 1); return;
                case "notice": Todo(r, "notice", 2); return;
                case "pending": Todo(r, "pending", 3); return;
                case "none":
                case "unchecked": Todo(r, "unchecked", 4); return;
            }
            // 하모니는 글이 없는 라이브러리라 사전에 없어도 번역할 것이 없다.
            if (r.PackageId == Harmony) { Tr(r, "notext", 4); return; }
            Todo(r, "unknown", 5);
        }

        static void Tr(CheckRow r, string kind, int rank) { r.Group = CheckGroup.Translated; r.Kind = kind; r.Rank = rank; }
        static void Todo(CheckRow r, string kind, int rank) { r.Group = CheckGroup.Todo; r.Kind = kind; r.Rank = rank; }

        static int Compare(CheckRow a, CheckRow b)
        {
            int c = a.Rank.CompareTo(b.Rank);
            if (c != 0) return c;
            c = string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            if (c != 0) return c;
            return string.CompareOrdinal(a.PackageId, b.PackageId);
        }

        static string Status(Dictionary<string, string> it)
        {
            string v = Get(it, "status");
            if (!string.IsNullOrEmpty(v)) return v;
            v = Get(it, "korean");
            if (!string.IsNullOrEmpty(v)) return v;
            v = Get(it, "korean_status");
            return string.IsNullOrEmpty(v) ? "unknown" : v;
        }

        static string Get(Dictionary<string, string> it, string k)
        {
            string v;
            return it.TryGetValue(k, out v) ? v : null;
        }

        static HashSet<string> NormSet(ICollection<string> ids)
        {
            if (ids == null) return null;
            var h = new HashSet<string>(StringComparer.Ordinal);
            foreach (var id in ids) h.Add(OwnMods.Norm(id));
            return h;
        }
    }
}
