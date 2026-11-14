using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using RimWorld;
using UnityEngine;
using Verse;

namespace ModlangCompanion
{
    /// T-132 1단계 — 「모드 목록」 창(작업 사본 편집·경고·목록 IO·적용)과 이름 입력 창.
    public class Dialog_ModlangModList : Window
    {
        Dictionary<string, MlMod> installed = new Dictionary<string, MlMod>();
        List<string> original = new List<string>();
        List<string> working = new List<string>();

        string selected;
        bool selectedInActive;
        string query = "";
        MlFilterKind filter = MlFilterKind.All;

        Vector2 leftScroll;
        Vector2 rightScroll;
        Vector2 issuesScroll;
        float lastRightViewHeight = 100f;

        List<MlIssue> issues = new List<MlIssue>();
        HashSet<string> flagged = new HashSet<string>();
        Dictionary<string, List<MlIssue>> issuesById = new Dictionary<string, List<MlIssue>>();
        Dictionary<string, CheckRow> korean = new Dictionary<string, CheckRow>();
        List<string> inactive = new List<string>();

        string manager;

        bool hasLastApply;
        float lastCacheTime = -999f;

        static readonly Color WarnColor = new Color(1f, 0.85f, 0.5f);
        static readonly Color SevereColor = new Color(1f, 0.55f, 0.5f);

        public static void Open()
        {
            Find.WindowStack.Add(new Dialog_ModlangModList());
        }

        public Dialog_ModlangModList()
        {
            doCloseX = false;
            closeOnAccept = false;
            closeOnCancel = false;
            absorbInputAroundWindow = true;
            forcePause = true;
            doCloseButton = false;

            installed = ModListManage.InstalledMods();
            original = ModListEdit.Clean(ModListBackups.CurrentActive());
            working = new List<string>(original);
            manager = ModListManage.ActiveManager();
            try { korean = ModListManage.KoreanRows(); } catch { korean = new Dictionary<string, CheckRow>(); }
            Recompute();
        }

        public override Vector2 InitialSize
        {
            get { return new Vector2(Mathf.Min(1100f, UI.screenWidth - 40f), Mathf.Min(780f, UI.screenHeight - 40f)); }
        }

        bool Dirty { get { return !working.SequenceEqual(original); } }

        string NameOf(string id)
        {
            MlMod m;
            if (!string.IsNullOrEmpty(id) && installed.TryGetValue(id, out m) && !string.IsNullOrEmpty(m.Name)) return m.Name;
            return id ?? "";
        }

        MlRowInfo Info(string id)
        {
            var info = new MlRowInfo();
            info.Id = id;
            info.Name = id;
            MlMod m;
            if (!string.IsNullOrEmpty(id) && installed.TryGetValue(id, out m))
            {
                info.Name = m.Name;
                info.Official = m.Official;
                info.Local = m.Local;
            }
            if (OwnMods.IsOfficial(id)) info.Official = true;
            info.Own = OwnMods.IsOwn(id);
            if (info.Official) info.Local = false;
            info.HasIssue = flagged != null && flagged.Contains(id);
            CheckRow row;
            if (korean != null && korean.TryGetValue(id, out row) && row != null)
            {
                if (row.Group == CheckGroup.Todo) info.KoreanGroup = "todo";
                else if (row.Group == CheckGroup.Translated || row.Group == CheckGroup.Official) info.KoreanGroup = "translated";
            }
            return info;
        }

        // ---- 재계산 ----

        void Recompute()
        {
            try { issues = ModListAnalyzer.Analyze(working, installed, ModListManage.GameVersion()); }
            catch (Exception e) { Log.Warning("[modLang] could not analyze: " + e.Message); issues = new List<MlIssue>(); }
            if (issues == null) issues = new List<MlIssue>();

            if (ModListManage.LastSort != null)
            {
                try
                {
                    var extra = ModListAnalyzer.FromServer(ModListManage.LastSort, working);
                    if (extra != null) issues.AddRange(extra);
                }
                catch (Exception e) { Log.Warning("[modLang] could not read server issues: " + e.Message); }
            }

            try { flagged = ModListAnalyzer.Flagged(issues) ?? new HashSet<string>(); }
            catch { flagged = new HashSet<string>(); }
            foreach (var it in issues)
            {
                if (it == null) continue;
                if (!string.IsNullOrEmpty(it.Id)) flagged.Add(OrderGuard.Norm(it.Id));
                if (!string.IsNullOrEmpty(it.Other) &&
                    (it.Kind == MlIssueKind.Incompatible || it.Kind == MlIssueKind.ServerIncompatible))
                    flagged.Add(OrderGuard.Norm(it.Other));
            }

            issuesById = new Dictionary<string, List<MlIssue>>();
            foreach (var it in issues)
            {
                if (it == null) continue;
                IndexIssue(it, it.Id);
                if (it.Kind == MlIssueKind.Incompatible || it.Kind == MlIssueKind.ServerIncompatible)
                    IndexIssue(it, it.Other);
            }

            RebuildInactive();

            // 작업 사본을 통째로 바꾼 뒤(정렬 제안·불러오기·되돌리기) 낡은 선택을 바로잡는다.
            if (!string.IsNullOrEmpty(selected))
            {
                if (working.Contains(selected)) selectedInActive = true;
                else if (inactive.Contains(selected)) selectedInActive = false;
                else selected = null;
            }
        }

        void IndexIssue(MlIssue it, string id)
        {
            if (string.IsNullOrEmpty(id)) return;
            string n = OrderGuard.Norm(id);
            if (n.Length == 0) return;
            List<MlIssue> lst;
            if (!issuesById.TryGetValue(n, out lst)) { lst = new List<MlIssue>(); issuesById[n] = lst; }
            lst.Add(it);
        }

        void RebuildInactive()
        {
            var set = new HashSet<string>(working);
            var list = new List<string>();
            foreach (var kv in installed)
                if (!set.Contains(kv.Key)) list.Add(kv.Key);
            list.Sort(delegate(string a, string b)
            {
                return string.Compare(NameOf(a), NameOf(b), StringComparison.OrdinalIgnoreCase);
            });
            inactive = list;
        }

        void UpdateLastApplyCache()
        {
            float now = Time.realtimeSinceStartup;
            if (now - lastCacheTime < 1f) return;
            lastCacheTime = now;
            try { hasLastApply = ModListManage.LastApplyBackup() != null; }
            catch { hasLastApply = false; }
        }

        // ---- 화면 ----

        public override void DoWindowContents(Rect inRect)
        {
            Event e = Event.current;
            if (e != null && e.type == EventType.KeyDown)
            {
                string focused = null;
                try { focused = GUI.GetNameOfFocusedControl(); } catch { }
                if (focused != "mlSearch") HandleKey(e);
            }
            UpdateLastApplyCache();

            Text.Font = GameFont.Small;
            try
            {
                float x = inRect.x;
                float y = inRect.y;
                float w = inRect.width;

                // 1. 제목
                Text.Font = GameFont.Medium;
                Widgets.Label(new Rect(x, y, w, 34f), Str.T("ModlangMlTitle", "모드 목록", "Mod list"));
                Text.Font = GameFont.Small;
                y += 36f;

                // 2. 상태 줄
                int severeCount = 0;
                foreach (var it in issues) if (it != null && it.Severe) severeCount++;
                string dirtyText = Dirty
                    ? Str.T("ModlangMlDirty", "적용하지 않은 변경이 있습니다", "Unapplied changes")
                    : Str.T("ModlangMlClean", "지금 목록과 같습니다", "Same as the current list");
                GUI.color = Color.grey;
                Widgets.Label(new Rect(x, y, w, 22f), Str.T("ModlangMlStatus",
                    "켜짐 {0}개 · 꺼짐 {1}개 · 경고 {2}건(심각 {3}) · {4}",
                    "On: {0} · Off: {1} · Warnings: {2} (serious: {3}) · {4}",
                    working.Count, inactive.Count, issues.Count, severeCount, dirtyText));
                GUI.color = Color.white;
                y += 22f;

                if (manager != null)
                {
                    GUI.color = WarnColor;
                    Widgets.Label(new Rect(x, y, w, 22f), Str.T("ModlangMlManagerNote",
                        "{0} 이(가) 켜져 있어 [적용]은 목록을 직접 바꾸지 않고 {0} 목록 파일·순서 복사로 안내합니다.",
                        "{0} is active, so [Apply] will not change the list itself; it offers a {0} list file or copying the order.",
                        ModManagers.Name(manager)));
                    GUI.color = Color.white;
                    y += 22f;
                }

                string reason;
                if (!ModListManage.CanApplyNow(out reason))
                {
                    GUI.color = WarnColor;
                    Widgets.Label(new Rect(x, y, w, 22f), reason ?? "");
                    GUI.color = Color.white;
                    y += 22f;
                }

                // 3. 도구 줄
                y += 4f;
                var tb = BuildToolbarButtons();
                float totalW = 220f + 6f + 170f;
                foreach (var b in tb) totalW += Text.CalcSize(b.Label).x + 24f + 6f;
                float toolbarH = totalW <= w ? 30f : 30f * 2f + 6f;
                DrawToolbar(new Rect(x, y, w, toolbarH), tb);
                y += toolbarH + 6f;

                // 4. 아래쪽 예약
                float bottomRowsH = 32f + 6f + 32f;
                float issuesH = 120f;
                float bottomY = inRect.yMax - bottomRowsH;
                float issuesY = bottomY - issuesH - 6f;

                float middleTop = y + 4f;
                float middleH = issuesY - middleTop - 6f;
                if (middleH < 80f) middleH = 80f;

                // 5. 가운데 두 칸
                const float gap = 10f;
                float leftW = (w - gap) * 0.4f;
                float rightW = w - gap - leftW;
                DrawPanel(new Rect(x, middleTop, leftW, middleH), true);
                DrawPanel(new Rect(x + leftW + gap, middleTop, rightW, middleH), false);

                // 6. 경고 칸
                DrawIssues(new Rect(x, issuesY, w, issuesH));

                // 7. 아래 단추 두 줄
                DrawBottomRow1(new Rect(x, bottomY, w, 32f));
                DrawBottomRow2(new Rect(x, bottomY + 32f + 6f, w, 32f));
            }
            finally
            {
                Text.Anchor = TextAnchor.UpperLeft;
                Text.WordWrap = true;
                GUI.color = Color.white;
                Text.Font = GameFont.Small;
            }
        }

        // ---- 도구 줄 ----

        class TbBtn
        {
            public string Label;
            public Action Do;
            public bool Enabled;
            public TbBtn(Action d, string l, bool en) { Do = d; Label = l; Enabled = en; }
        }

        List<TbBtn> BuildToolbarButtons()
        {
            var list = new List<TbBtn>();
            string lblFetch = ModListManage.Fetching
                ? Str.T("ModlangMlFetching", "받는 중…", "Fetching…")
                : Str.T("ModlangMlFetch", "modLang 정보 받기", "Get modLang info");
            list.Add(new TbBtn(delegate { DoFetch(); }, lblFetch, !ModListManage.Fetching));

            if (ModListManage.LastSort != null)
                list.Add(new TbBtn(delegate { DoSortApply(); },
                    Str.T("ModlangMlSortApply", "정렬 제안 넣기", "Use sort suggestion"), true));

            bool hasPack = installed.ContainsKey(OrderGuard.Norm(OwnMods.KoreanPackId));
            if (hasPack)
                list.Add(new TbBtn(delegate { DoPlacePack(); },
                    Str.T("ModlangMlPackPlace", "한국어 팩 알맞은 자리에", "Place Korean pack"), true));
            else
                list.Add(new TbBtn(delegate { Close(); PackInstaller.Start(); },
                    Str.T("ModlangMlPackGet", "번역팩 받기", "Get translation pack"), true));

            return list;
        }

        void DrawToolbar(Rect r, List<TbBtn> btns)
        {
            const float rowH = 30f;
            const float gap = 6f;
            const float searchW = 220f;
            const float filterW = 170f;

            float x = r.x;
            float y = r.y;

            GUI.SetNextControlName("mlSearch");
            string newQ = Widgets.TextField(new Rect(x, y, searchW, rowH), query ?? "");
            if (newQ != query) query = newQ;
            if (string.IsNullOrEmpty(query))
            {
                GUI.color = Color.grey;
                Widgets.Label(new Rect(x + 6f, y + 5f, searchW - 8f, 22f), Str.T("ModlangMlSearch", "검색", "Search"));
                GUI.color = Color.white;
            }
            x += searchW + gap;

            if (Widgets.ButtonText(new Rect(x, y, filterW, rowH), FilterLabel(filter)))
            {
                var opts = new List<FloatMenuOption>();
                foreach (MlFilterKind k in Enum.GetValues(typeof(MlFilterKind)))
                {
                    string lbl = FilterLabel(k);
                    if ((k == MlFilterKind.NeedsKorean || k == MlFilterKind.HasKorean) &&
                        (korean == null || korean.Count == 0))
                        lbl += " " + Str.T("ModlangMlNeedInfo", "(modLang 정보 필요)", "(needs modLang info)");
                    var kk = k;
                    opts.Add(new FloatMenuOption(lbl, delegate { filter = kk; }));
                }
                Find.WindowStack.Add(new FloatMenu(opts));
            }
            x += filterW + gap;

            bool wrapped = false;
            foreach (var b in btns)
            {
                float bw = Text.CalcSize(b.Label).x + 24f;
                if (!wrapped && x + bw > r.xMax && x > r.x + searchW + filterW + 10f)
                {
                    x = r.x;
                    y += rowH + gap;
                    wrapped = true;
                }
                if (!b.Enabled) GUI.color = Color.grey;
                if (Widgets.ButtonText(new Rect(x, y, bw, rowH), b.Label) && b.Enabled) b.Do();
                GUI.color = Color.white;
                x += bw + gap;
            }
        }

        string FilterLabel(MlFilterKind k)
        {
            switch (k)
            {
                case MlFilterKind.All: return Str.T("ModlangMlFilter_All", "전체", "All");
                case MlFilterKind.Issues: return Str.T("ModlangMlFilter_Issues", "경고 있는 것", "With warnings");
                case MlFilterKind.NeedsKorean: return Str.T("ModlangMlFilter_NeedsKorean", "한국어 필요", "Needs Korean");
                case MlFilterKind.HasKorean: return Str.T("ModlangMlFilter_HasKorean", "한국어 있음", "Has Korean");
                case MlFilterKind.Official: return Str.T("ModlangMlFilter_Official", "본편·DLC", "Core & DLC");
                case MlFilterKind.Modlang: return Str.T("ModlangMlFilter_Modlang", "modLang", "modLang");
                case MlFilterKind.Local: return Str.T("ModlangMlFilter_Local", "로컬 모드", "Local mods");
            }
            return k.ToString();
        }

        void DoFetch()
        {
            ModListManage.FetchInfo(new List<string>(working), delegate
            {
                try { korean = ModListManage.KoreanRows(); } catch { }
                Recompute();
            });
        }

        void DoSortApply()
        {
            if (ModListManage.LastKey != ModListManage.KeyOf(working))
            {
                Find.WindowStack.Add(new Dialog_MessageBox(Str.T("ModlangMlSortStale",
                    "목록이 정보를 받은 뒤 바뀌었습니다. 먼저 [modLang 정보 받기]를 다시 누르세요.",
                    "The list changed after the info was fetched. Press [Get modLang info] again first.")));
                return;
            }
            List<OrderViolation> refused;
            var p = ModListManage.SuggestedOrder(working, installed, out refused);
            if (p == null && refused != null && refused.Count > 0)
            {
                var sb = new StringBuilder();
                sb.Append(Str.T("ModlangMlSortRefused",
                    "이 제안은 넣지 않았습니다. 모드가 선언한 로드 순서를 {0}건 새로 깨기 때문입니다.",
                    "Not used: it would newly break {0} load-order rule(s) declared by mods.", refused.Count));
                int n = Mathf.Min(10, refused.Count);
                for (int i = 0; i < n; i++)
                {
                    sb.Append("\n- ");
                    sb.Append(NameOf(refused[i].Later));
                    sb.Append(" → ");
                    sb.Append(NameOf(refused[i].Earlier));
                }
                Find.WindowStack.Add(new Dialog_MessageBox(sb.ToString()));
                return;
            }
            if (p != null)
            {
                working = ModListEdit.Clean(p);
                Recompute();
                Messages.Message(Str.T("ModlangMlSortDone",
                    "정렬 제안을 작업 목록에 넣었습니다. [적용]을 눌러야 바뀝니다.",
                    "Sort suggestion placed in the working list. Press [Apply] to use it."),
                    MessageTypeDefOf.NeutralEvent, false);
            }
        }

        void DoPlacePack()
        {
            string pack = OrderGuard.Norm(OwnMods.KoreanPackId);
            try { ModListEdit.Place(working, pack, ModListManage.PackAfter(installed)); }
            catch (Exception e) { Log.Warning("[modLang] could not place the pack: " + e.Message); }
            selected = pack;
            selectedInActive = true;
            Recompute();
        }

        // ---- 패널 ----

        void DrawPanel(Rect r, bool isLeft)
        {
            Widgets.DrawMenuSection(r);
            const float headerH = 22f;
            const float btnH = 30f;
            Rect inner = r.ContractedBy(4f);

            string head = isLeft
                ? Str.T("ModlangMlInactive", "꺼진 모드 {0}", "Inactive mods {0}", inactive.Count)
                : Str.T("ModlangMlActive", "켜진 모드 {0} — 순서대로", "Active mods {0} — in load order", working.Count);
            Widgets.Label(new Rect(inner.x, inner.y, inner.width, headerH), head);
            if (!isLeft)
                TooltipHandler.TipRegion(new Rect(inner.x, inner.y, inner.width, headerH),
                    Str.T("ModlangMlKeysTip",
                        "↑↓ 선택 · Ctrl+↑↓ 옮기기 · Ctrl+Home/End 맨 위/아래 · Delete 끄기 · Insert 켜기",
                        "↑↓ select · Ctrl+↑↓ move · Ctrl+Home/End top/bottom · Delete disable · Insert enable"));

            float listH = inner.height - headerH - btnH - 4f;
            if (listH < 40f) listH = 40f;
            Rect listR = new Rect(inner.x, inner.y + headerH, inner.width, listH);
            if (isLeft) DrawLeftList(listR); else DrawRightList(listR);

            Rect btnR = new Rect(inner.x, listR.yMax + 4f, inner.width, btnH);
            if (isLeft) DrawLeftButtons(btnR); else DrawRightButtons(btnR);
        }

        void DrawLeftList(Rect outer)
        {
            var shown = new List<string>();
            foreach (var id in inactive)
                if (ModListFilter.Matches(Info(id), query, filter)) shown.Add(id);
            DrawIdList(outer, shown, null, ref leftScroll);
        }

        void DrawRightList(Rect outer)
        {
            var shown = new List<string>();
            var idxOf = new Dictionary<string, int>();
            for (int i = 0; i < working.Count; i++)
            {
                string id = working[i];
                if (!ModListFilter.Matches(Info(id), query, filter)) continue;
                shown.Add(id);
                if (!idxOf.ContainsKey(id)) idxOf[id] = i;
            }
            DrawIdList(outer, shown, idxOf, ref rightScroll);
        }

        void DrawIdList(Rect outer, List<string> ids, Dictionary<string, int> indexMap, ref Vector2 scroll)
        {
            const float rowH = 24f;
            bool isActive = indexMap != null;
            if (isActive) lastRightViewHeight = outer.height;
            float contentH = Mathf.Max(ids.Count * rowH + 2f, outer.height);
            Rect viewRect = new Rect(0f, 0f, outer.width - 18f, contentH);
            Widgets.BeginScrollView(outer, ref scroll, viewRect);
            int firstRow = Mathf.Max(0, Mathf.FloorToInt(scroll.y / rowH) - 1);
            int lastRow = Mathf.Min(ids.Count - 1, Mathf.CeilToInt((scroll.y + outer.height) / rowH) + 1);
            for (int i = firstRow; i <= lastRow; i++)
            {
                string id = ids[i];
                Rect row = new Rect(0f, i * rowH, viewRect.width, rowH);
                bool sel = !string.IsNullOrEmpty(selected) && selected == id && selectedInActive == isActive;
                DrawModRow(row, id, indexMap, sel, i % 2 == 1, isActive);
            }
            Widgets.EndScrollView();
        }

        void DrawModRow(Rect r, string id, Dictionary<string, int> indexMap, bool sel, bool alt, bool isActive)
        {
            if (sel) Widgets.DrawHighlightSelected(r);
            else if (alt) Widgets.DrawLightHighlight(r);
            if (Mouse.IsOver(r)) Widgets.DrawHighlight(r);

            float cx = r.x + 4f;
            float avail = r.width - 8f;

            if (isActive)
            {
                int idx = 0;
                if (indexMap != null && indexMap.ContainsKey(id)) idx = indexMap[id];
                Widgets.Label(new Rect(cx, r.y + 3f, 36f, 20f), (idx + 1).ToString() + ".");
                cx += 36f;
                avail -= 36f;
            }

            const float koreanW = 110f;
            const float issueW = 20f;
            float nameW = avail - koreanW - issueW - 4f;
            if (nameW < 40f) nameW = 40f;

            string nm = NameOf(id);
            Text.WordWrap = false;
            Text.Anchor = TextAnchor.UpperLeft;
            Widgets.Label(new Rect(cx, r.y + 3f, nameW, 20f), Truncate(nm, nameW));
            Text.WordWrap = true;
            Rect nameR = new Rect(cx, r.y, nameW, r.height);
            TooltipHandler.TipRegion(nameR, nm + "\n" + id);
            cx += nameW;

            Rect kr = new Rect(cx, r.y + 3f, koreanW, 20f);
            CheckRow row;
            if (korean != null && korean.TryGetValue(id, out row) && row != null)
            {
                GUI.color = Color.grey;
                Widgets.Label(kr, ("ModlangCheckKind_" + row.Kind).Translate());
                GUI.color = Color.white;
            }

            Rect ir = new Rect(cx + koreanW, r.y + 2f, issueW, 20f);
            List<MlIssue> mine;
            if (issuesById != null && issuesById.TryGetValue(id, out mine) && mine != null && mine.Count > 0)
            {
                bool severe = false;
                var tt = new StringBuilder();
                foreach (var it in mine)
                {
                    if (it.Severe) severe = true;
                    if (tt.Length > 0) tt.Append('\n');
                    tt.Append(Describe(it));
                }
                GUI.color = severe ? new Color(1f, 0.45f, 0.4f) : WarnColor;
                Widgets.Label(ir, "!");
                GUI.color = Color.white;
                TooltipHandler.TipRegion(ir, tt.ToString());
            }

            if (Widgets.ButtonInvisible(r))
            {
                selected = id;
                selectedInActive = isActive;
            }
        }

        readonly Dictionary<string, string> truncCache = new Dictionary<string, string>();

        string Truncate(string s, float maxW)
        {
            if (string.IsNullOrEmpty(s)) return s ?? "";
            string ck = ((int)maxW).ToString() + "|" + s;
            string hit;
            if (truncCache.TryGetValue(ck, out hit)) return hit;
            if (truncCache.Count > 4000) truncCache.Clear();
            string res = TruncateNow(s, maxW);
            truncCache[ck] = res;
            return res;
        }

        string TruncateNow(string s, float maxW)
        {
            if (Text.CalcSize(s).x <= maxW) return s;
            var sb = new StringBuilder();
            foreach (char c in s)
            {
                if (Text.CalcSize(sb.ToString() + c + "…").x > maxW) break;
                sb.Append(c);
            }
            return sb.ToString() + "…";
        }

        void DrawLeftButtons(Rect r)
        {
            bool canEnable = !string.IsNullOrEmpty(selected) && !selectedInActive && inactive.Contains(selected);
            if (!canEnable) GUI.color = Color.grey;
            if (Widgets.ButtonText(new Rect(r.x, r.y, r.width, 30f),
                    Str.T("ModlangMlEnable", "켜기 →", "Enable →")) && canEnable)
                DoEnable();
            GUI.color = Color.white;
        }

        void DrawRightButtons(Rect r)
        {
            const float gap = 4f;
            const int n = 5;
            float bw = (r.width - gap * (n - 1)) / n;

            bool sel = !string.IsNullOrEmpty(selected) && selectedInActive && working.Contains(selected);
            if (!sel) GUI.color = Color.grey;
            float bx = r.x;

            if (Widgets.ButtonText(new Rect(bx, r.y, bw, 30f), Str.T("ModlangMlUp", "위로", "Up")) && sel) DoMove(-1);
            bx += bw + gap;
            if (Widgets.ButtonText(new Rect(bx, r.y, bw, 30f), Str.T("ModlangMlDown", "아래로", "Down")) && sel) DoMove(1);
            bx += bw + gap;
            if (Widgets.ButtonText(new Rect(bx, r.y, bw, 30f), Str.T("ModlangMlTop", "맨 위", "Top")) && sel) DoMoveToTop();
            bx += bw + gap;
            if (Widgets.ButtonText(new Rect(bx, r.y, bw, 30f), Str.T("ModlangMlBottom", "맨 아래", "Bottom")) && sel) DoMoveToBottom();
            bx += bw + gap;
            if (Widgets.ButtonText(new Rect(bx, r.y, bw, 30f), Str.T("ModlangMlDisable", "← 끄기", "← Disable")) && sel) DoDisable(selected);

            GUI.color = Color.white;
        }

        void DoEnable()
        {
            if (string.IsNullOrEmpty(selected)) return;
            MlMod m;
            if (!installed.TryGetValue(selected, out m)) return;
            var after = new List<string>();
            after.AddRange(m.LoadAfter);
            if (m.Deps != null)
                foreach (var dep in m.Deps)
                    if (dep != null && !string.IsNullOrEmpty(dep.Id)) after.Add(dep.Id);
            try { ModListEdit.Enable(working, selected, after); }
            catch (Exception e) { Log.Warning("[modLang] could not enable: " + e.Message); }
            selectedInActive = true;
            Recompute();
            EnsureSelectionVisible();
        }

        void DoDisable(string id)
        {
            if (string.IsNullOrEmpty(id)) return;
            int idx = working.IndexOf(id);
            try { ModListEdit.Disable(working, id); }
            catch (Exception e) { Log.Warning("[modLang] could not disable: " + e.Message); }
            Recompute();
            selectedInActive = true;
            if (working.Count == 0) { selected = null; return; }
            if (idx < 0) idx = 0;
            if (idx >= working.Count) idx = working.Count - 1;
            selected = working[idx];
            EnsureSelectionVisible();
        }

        void DoMove(int delta)
        {
            if (string.IsNullOrEmpty(selected)) return;
            try { ModListEdit.Move(working, selected, delta); }
            catch (Exception e) { Log.Warning("[modLang] could not move: " + e.Message); }
            Recompute();
            EnsureSelectionVisible();
        }

        void DoMoveToTop()
        {
            if (string.IsNullOrEmpty(selected)) return;
            try { ModListEdit.MoveToTop(working, selected); }
            catch (Exception e) { Log.Warning("[modLang] could not move: " + e.Message); }
            Recompute();
            EnsureSelectionVisible();
        }

        void DoMoveToBottom()
        {
            if (string.IsNullOrEmpty(selected)) return;
            try { ModListEdit.MoveToBottom(working, selected); }
            catch (Exception e) { Log.Warning("[modLang] could not move: " + e.Message); }
            Recompute();
            EnsureSelectionVisible();
        }

        void EnsureSelectionVisible()
        {
            if (string.IsNullOrEmpty(selected) || !selectedInActive) return;
            int idx = VisibleRight().IndexOf(selected); // 거른 목록에서의 자리(그려지는 행 기준)
            if (idx < 0) return;
            float rowH = 24f;
            float top = idx * rowH;
            float vh = lastRightViewHeight;
            if (vh < rowH) vh = rowH;
            if (top < rightScroll.y) rightScroll.y = top;
            else if (top + rowH > rightScroll.y + vh) rightScroll.y = top + rowH - vh;
            if (rightScroll.y < 0) rightScroll.y = 0;
        }

        // ---- 경고 칸 ----

        void DrawIssues(Rect r)
        {
            Widgets.DrawMenuSection(r);
            Rect inner = r.ContractedBy(6f);
            Widgets.Label(new Rect(inner.x, inner.y, inner.width, 20f),
                Str.T("ModlangMlIssues", "경고 {0}건", "{0} warning(s)", issues.Count));

            if (issues.Count == 0)
            {
                GUI.color = Color.grey;
                Widgets.Label(new Rect(inner.x, inner.y + 22f, inner.width, 20f),
                    Str.T("ModlangMlNoIssues", "경고가 없습니다", "No warnings"));
                GUI.color = Color.white;
                return;
            }

            var sorted = issues.Where(x => x != null).ToList();
            sorted.Sort(delegate(MlIssue a, MlIssue b)
            {
                int sa = a != null && a.Severe ? 1 : 0;
                int sb = b != null && b.Severe ? 1 : 0;
                return sb.CompareTo(sa);
            });

            const float rowH = 20f;
            float listY = inner.y + 22f;
            float listH = inner.height - 22f;
            if (listH < rowH) listH = rowH;
            Rect listR = new Rect(inner.x, listY, inner.width, listH);
            float contentH = Mathf.Max(sorted.Count * rowH, listH);
            Rect viewRect = new Rect(0f, 0f, inner.width - 18f, contentH);
            Widgets.BeginScrollView(listR, ref issuesScroll, viewRect);
            for (int i = 0; i < sorted.Count; i++)
            {
                var it = sorted[i];
                Rect row = new Rect(0f, i * rowH, viewRect.width, rowH);
                GUI.color = it.Severe ? SevereColor : new Color(0.8f, 0.8f, 0.8f);
                Widgets.Label(row, Describe(it));
                GUI.color = Color.white;
                if (Widgets.ButtonInvisible(row))
                {
                    selected = OrderGuard.Norm(it.Id);
                    selectedInActive = working.Contains(selected);
                }
            }
            Widgets.EndScrollView();
        }

        string Describe(MlIssue i)
        {
            if (i == null) return "";
            string n0 = NameOf(i.Id);
            string n1 = NameOf(i.Other);
            switch (i.Kind)
            {
                case MlIssueKind.NotInstalled:
                    return Str.T("ModlangMlIssue_NotInstalled",
                        "「{0}」은(는) 설치되어 있지 않습니다(적용하면 게임이 뺍니다).",
                        "\"{0}\" is not installed (the game drops it).", n0);
                case MlIssueKind.Duplicate:
                    return Str.T("ModlangMlIssue_Duplicate",
                        "「{0}」이(가) 두 번 들어 있습니다.",
                        "\"{0}\" is listed twice.", n0);
                case MlIssueKind.MissingDependency:
                    return Str.T("ModlangMlIssue_MissingDependency",
                        "「{0}」에 필요한 「{1}」이(가) 켜져 있지 않습니다.",
                        "\"{0}\" needs \"{1}\", which is not enabled.", n0, n1);
                case MlIssueKind.Incompatible:
                    return Str.T("ModlangMlIssue_Incompatible",
                        "「{0}」와(과) 「{1}」은(는) 함께 쓸 수 없다고 선언돼 있습니다.",
                        "\"{0}\" and \"{1}\" declare they are incompatible.", n0, n1);
                case MlIssueKind.OrderBroken:
                    return Str.T("ModlangMlIssue_OrderBroken",
                        "「{0}」은(는) 「{1}」보다 뒤에 와야 합니다(About.xml).",
                        "\"{0}\" must load after \"{1}\" (About.xml).", n0, n1);
                case MlIssueKind.VersionUnsupported:
                    return Str.T("ModlangMlIssue_VersionUnsupported",
                        "「{0}」은(는) 지금 게임 버전({1})을 지원한다고 선언하지 않았습니다.",
                        "\"{0}\" does not declare support for this game version ({1}).",
                        n0, ModListManage.GameVersion());
                case MlIssueKind.ServerIncompatible:
                    return Str.T("ModlangMlIssue_ServerIncompatible",
                        "[modLang] 「{0}」와(과) 「{1}」은(는) 호환 장부에 비호환으로 기록돼 있습니다.",
                        "[modLang] \"{0}\" and \"{1}\" are recorded as incompatible in the compatibility ledger.", n0, n1);
                case MlIssueKind.ServerMissingDependency:
                    return Str.T("ModlangMlIssue_ServerMissingDependency",
                        "[modLang] 「{0}」은(는) 「{1}」이(가) 필요합니다.",
                        "[modLang] \"{0}\" requires \"{1}\".", n0, n1);
                case MlIssueKind.ServerUnsupported:
                    return Str.T("ModlangMlIssue_ServerUnsupported",
                        "[modLang] 「{0}」은(는) 1.6 지원이 확인되지 않았습니다.",
                        "[modLang] \"{0}\" is not confirmed for 1.6.", n0);
                case MlIssueKind.ServerCycle:
                    return Str.T("ModlangMlIssue_ServerCycle",
                        "[modLang] 「{0}」은(는) 순환 순서 규칙에 걸려 있습니다(→ 「{1}」).",
                        "[modLang] \"{0}\" is in a load-order cycle (→ \"{1}\").", n0, n1);
            }
            return "";
        }

        // ---- 아래 단추 ----

        void DrawBottomRow1(Rect r)
        {
            const float h = 32f;
            float x = r.x;

            string lblLists = Str.T("ModlangMlLists", "목록...", "Lists...");
            float w1 = Text.CalcSize(lblLists).x + 24f;
            if (Widgets.ButtonText(new Rect(x, r.y, w1, h), lblLists)) ShowListsMenu();
            x += w1 + 6f;

            string lblExp = Str.T("ModlangMlExport", "내보내기...", "Export...");
            float w2 = Text.CalcSize(lblExp).x + 24f;
            if (Widgets.ButtonText(new Rect(x, r.y, w2, h), lblExp)) ShowExportMenu();
            x += w2 + 6f;

            string lblMl = Str.T("ModlangMlModlang", "modLang...", "modLang...");
            float w3 = Text.CalcSize(lblMl).x + 24f;
            if (Widgets.ButtonText(new Rect(x, r.y, w3, h), lblMl)) ShowModlangMenu();
        }

        void DrawBottomRow2(Rect r)
        {
            const float h = 32f;
            float rightX = r.xMax;

            const float applyW = 140f;
            if (Widgets.ButtonText(new Rect(rightX - applyW, r.y, applyW, h),
                    Str.T("ModlangMlApply", "적용", "Apply")))
                DoApply();
            rightX -= applyW + 6f;

            string lblClose = Str.T("ModlangClose", "닫기", "Close");
            float closeW = Text.CalcSize(lblClose).x + 24f;
            if (Widgets.ButtonText(new Rect(rightX - closeW, r.y, closeW, h), lblClose)) TryClose();
            rightX -= closeW + 6f;

            string undoWhy;
            if (manager == null && hasLastApply && ModListManage.CanApplyNow(out undoWhy))
            {
                string lblU = Str.T("ModlangMlUndo", "마지막 적용 되돌리기", "Undo last apply");
                float uw = Text.CalcSize(lblU).x + 24f;
                if (Widgets.ButtonText(new Rect(rightX - uw, r.y, uw, h), lblU)) DoUndoLast();
                rightX -= uw + 6f;
            }

            if (Dirty)
            {
                string lblR = Str.T("ModlangMlRevert", "편집 되돌리기", "Revert edits");
                float rw = Text.CalcSize(lblR).x + 24f;
                if (Widgets.ButtonText(new Rect(rightX - rw, r.y, rw, h), lblR))
                {
                    working = new List<string>(original);
                    Recompute();
                }
                rightX -= rw + 6f;
            }
        }

        // ---- 목록 메뉴 ----

        void ShowListsMenu()
        {
            var opts = new List<FloatMenuOption>();

            opts.Add(new FloatMenuOption(
                Str.T("ModlangMlSave", "현재 작업 목록 저장…", "Save working list…"),
                delegate
                {
                    Find.WindowStack.Add(new Dialog_ModlangListName(delegate(string name)
                    {
                        string path = ModListManage.SaveNamed(name, new List<string>(working));
                        if (path != null)
                            Messages.Message(Str.T("ModlangMlSaved",
                                "목록 「{0}」을(를) 저장했습니다.", "Saved the list \"{0}\".", name),
                                MessageTypeDefOf.NeutralEvent, false);
                        else
                            Messages.Message(Str.T("ModlangMlSaveFailed",
                                "목록을 저장하지 못했습니다.", "Could not save the list."),
                                MessageTypeDefOf.RejectInput, false);
                    }, ""));
                }));

            opts.Add(new FloatMenuOption(
                Str.T("ModlangMlLoadReplace", "불러오기 — 바꾸기...", "Load — replace..."),
                delegate { ShowSourcesMenu(false); }));
            opts.Add(new FloatMenuOption(
                Str.T("ModlangMlLoadMerge", "불러오기 — 합치기...", "Load — merge..."),
                delegate { ShowSourcesMenu(true); }));
            opts.Add(new FloatMenuOption(
                Str.T("ModlangMlFromClipboard", "클립보드에서 — 바꾸기", "From clipboard — replace"),
                delegate { DoFromClipboard(false); }));
            opts.Add(new FloatMenuOption(
                Str.T("ModlangMlFromClipboardMerge", "클립보드에서 — 합치기", "From clipboard — merge"),
                delegate { DoFromClipboard(true); }));
            opts.Add(new FloatMenuOption(
                Str.T("ModlangMlDeleteList", "내 목록 지우기...", "Delete my list..."),
                delegate { ShowDeleteMenu(); }));

            Find.WindowStack.Add(new FloatMenu(opts));
        }

        void ShowSourcesMenu(bool merge)
        {
            List<MlSource> srcs = null;
            try { srcs = ModListManage.Sources(); }
            catch (Exception e) { Log.Warning("[modLang] could not list sources: " + e.Message); }

            var opts = new List<FloatMenuOption>();
            if (srcs == null || srcs.Count == 0)
            {
                opts.Add(new FloatMenuOption(
                    Str.T("ModlangMlNoSources", "불러올 목록이 없습니다", "No lists found"), null));
            }
            else
            {
                foreach (var s in srcs)
                {
                    var ss = s;
                    string lbl = "[" + SrcLabel(ss.Kind) + "] " + ss.Label;
                    opts.Add(new FloatMenuOption(lbl, delegate
                    {
                        var p = ModListManage.Read(ss.Path);
                        ApplyParsed(p, merge);
                    }));
                }
            }
            Find.WindowStack.Add(new FloatMenu(opts));
        }

        void ShowDeleteMenu()
        {
            List<MlSource> srcs = null;
            try { srcs = ModListManage.Sources(); } catch { }
            var opts = new List<FloatMenuOption>();
            if (srcs != null)
            {
                foreach (var s in srcs)
                {
                    if (s.Kind != "mine") continue;
                    var ss = s;
                    opts.Add(new FloatMenuOption(ss.Label, delegate
                    {
                        Find.WindowStack.Add(new Dialog_MessageBox(
                            Str.T("ModlangMlDeleteConfirm",
                                "목록 「{0}」을(를) 지울까요? 모드 파일은 지우지 않습니다.",
                                "Delete the list \"{0}\"? Mod files are not deleted.", ss.Label),
                            Str.T("ModlangMlDeleteDo", "지우기", "Delete"),
                            delegate
                            {
                                if (!ModListManage.DeleteNamed(ss.Path))
                                    Messages.Message(Str.T("ModlangMlDeleteFailed", "목록을 지우지 못했습니다(modLang 이 만든 목록만 지웁니다).", "Could not delete the list (only lists made by modLang are deleted)."),
                                        MessageTypeDefOf.RejectInput, false);
                            },
                            Str.T("ModlangClose", "닫기", "Close"), null));
                    }));
                }
            }
            if (opts.Count == 0)
                opts.Add(new FloatMenuOption(
                    Str.T("ModlangMlNoSources", "불러올 목록이 없습니다", "No lists found"), null));
            Find.WindowStack.Add(new FloatMenu(opts));
        }

        string SrcLabel(string kind)
        {
            switch (kind)
            {
                case "mine": return Str.T("ModlangMlSrc_mine", "내 목록", "My list");
                case "modmanager": return Str.T("ModlangMlSrc_modmanager", "Mod Manager", "Mod Manager");
                case "rml": return Str.T("ModlangMlSrc_rml", "게임 저장 목록", "Game saved list");
                case "backup": return Str.T("ModlangMlSrc_backup", "백업", "Backup");
                case "export": return Str.T("ModlangMlSrc_export", "내보내기 폴더", "Exports folder");
            }
            return kind ?? "";
        }

        void DoFromClipboard(bool merge)
        {
            string text = null;
            try { text = GUIUtility.systemCopyBuffer; } catch { }
            var p = NamedModLists.ParseAny(text ?? "");
            ApplyParsed(p, merge);
        }

        void ApplyParsed(MlParsedList p, bool merge)
        {
            if (p == null || p.Format == null || p.Ids == null || p.Ids.Count == 0)
            {
                Messages.Message(Str.T("ModlangMlReadFailed",
                    "목록을 읽지 못했습니다(알아볼 수 없는 형식).",
                    "Could not read the list (unrecognized format)."),
                    MessageTypeDefOf.RejectInput, false);
                return;
            }

            int missing = 0;
            if (merge)
            {
                var allowed = new List<string>();
                foreach (var raw in p.Ids)
                {
                    string n = OrderGuard.Norm(raw);
                    if (n.Length == 0) continue;
                    if (installed.ContainsKey(n)) allowed.Add(n);
                    else missing++;
                }
                working = ModListEdit.Merge(working, allowed);
                working = ModListEdit.Clean(working);
            }
            else
            {
                List<string> missingIds;
                working = ModListEdit.Replace(p.Ids,
                    delegate(string id) { return installed.ContainsKey(OrderGuard.Norm(id)); },
                    out missingIds);
                missing = missingIds.Count;
                working = ModListEdit.Clean(working);
            }

            Messages.Message(Str.T("ModlangMlLoaded",
                "목록을 작업 목록에 넣었습니다. 설치되지 않은 모드 {0}개는 뺐습니다. [적용]을 눌러야 바뀝니다.",
                "Loaded into the working list. {0} mod(s) not installed were left out. Press [Apply] to use it.",
                missing),
                MessageTypeDefOf.NeutralEvent, false);
            Recompute();
        }

        void ShowExportMenu()
        {
            var opts = new List<FloatMenuOption>();

            opts.Add(new FloatMenuOption(
                Str.T("ModlangMlExportXml", "ModsConfig 형식 XML 파일", "ModsConfig-format XML file"),
                delegate
                {
                    string path = ModListManage.ExportModsConfig(null, new List<string>(working));
                    if (path == null)
                    {
                        Messages.Message(Str.T("ModlangMlExportFailed",
                            "내보내지 못했습니다. 로그를 확인하세요.",
                            "Export failed. See the log."), MessageTypeDefOf.RejectInput, false);
                        return;
                    }
                    try { GUIUtility.systemCopyBuffer = path; } catch { }
                    Find.WindowStack.Add(new Dialog_MessageBox(Str.T("ModlangMlExported",
                        "내보냈습니다(경로를 클립보드에 복사함):\n{0}",
                        "Exported (path copied to the clipboard):\n{0}", path)));
                }));

            opts.Add(new FloatMenuOption(
                Str.T("ModlangMlExportClipboard", "packageId 목록을 클립보드로", "packageIds to the clipboard"),
                delegate
                {
                    try { GUIUtility.systemCopyBuffer = string.Join("\n", working.ToArray()); } catch { }
                    Messages.Message(Str.T("ModlangMlCopied",
                        "클립보드에 복사했습니다.", "Copied to the clipboard."),
                        MessageTypeDefOf.NeutralEvent, false);
                }));

            if (manager != null && ModManagerLists.Supports(manager))
            {
                opts.Add(new FloatMenuOption(
                    Str.T("ModlangMlExportMm", "Mod Manager 목록으로 저장", "Save as Mod Manager list"),
                    delegate
                    {
                        try { ModManagerListWriter.SaveAndTell(manager, "list", new List<string>(working)); }
                        catch (Exception e) { Log.Warning("[modLang] could not write the Mod Manager list: " + e.Message); }
                    }));
            }

            Find.WindowStack.Add(new FloatMenu(opts));
        }

        void ShowModlangMenu()
        {
            var opts = new List<FloatMenuOption>();
            opts.Add(new FloatMenuOption(Str.T("ModlangMlOpenCheck", "점검 창", "Check window"),
                delegate { CheckClient.Start(); }));
            opts.Add(new FloatMenuOption(Str.T("ModlangMlOpenLog", "오류 로그 분석", "Analyze error log"),
                delegate { LogClient.Start(); }));
            opts.Add(new FloatMenuOption(Str.T("ModlangMlOpenCompat", "호환 패치 받기", "Get compatibility patches"),
                delegate { CompatPatchInstaller.Start(); }));
            Find.WindowStack.Add(new FloatMenu(opts));
        }

        // ---- 적용 / 닫기 ----

        void DoApply()
        {
            if (manager != null)
            {
                string txt = Str.T("ModlangMlApplyManager",
                    "{0} 이(가) 켜져 있어 modLang Companion 은 모드 목록(ModsConfig.xml)을 직접 바꾸지 않습니다. {0} 목록 파일로 저장하거나 순서를 복사해 {0} 에서 적용하세요.",
                    "{0} is active, so modLang Companion does not change the mod list (ModsConfig.xml) itself. Save a {0} list file or copy the order and apply it in {0}.",
                    ModManagers.Name(manager));

                bool supports = false;
                try { supports = ModManagerLists.Supports(manager); } catch { }

                Action onA;
                string lblA;
                if (supports)
                {
                    onA = delegate
                    {
                        try { ModManagerListWriter.SaveAndTell(manager, "list", new List<string>(working)); }
                        catch (Exception e) { Log.Warning("[modLang] could not write the Mod Manager list: " + e.Message); }
                    };
                    lblA = ModManagerListWriter.ButtonLabel();
                }
                else
                {
                    onA = delegate { try { GUIUtility.systemCopyBuffer = string.Join("\n", working.ToArray()); } catch { } };
                    lblA = Str.T("ModlangMlExportClipboard", "packageId 목록을 클립보드로", "packageIds to the clipboard");
                }
                Find.WindowStack.Add(new Dialog_MessageBox(txt, lblA, onA,
                    Str.T("ModlangClose", "닫기", "Close"), null));
                return;
            }

            string reason;
            if (!ModListManage.CanApplyNow(out reason))
            {
                Messages.Message(reason, MessageTypeDefOf.RejectInput, false);
                return;
            }
            if (!Dirty)
            {
                Messages.Message(Str.T("ModlangMlNothing", "바뀐 것이 없습니다.", "Nothing changed."),
                    MessageTypeDefOf.NeutralEvent, false);
                return;
            }

            int severe = 0;
            foreach (var it in issues) if (it != null && it.Severe) severe++;

            List<OrderViolation> nv;
            try { nv = OrderGuard.NewViolations(original, working, ModListManage.RulesFor(working, installed)); }
            catch (Exception e) { Log.Warning("[modLang] could not check rules: " + e.Message); nv = new List<OrderViolation>(); }
            if (nv == null) nv = new List<OrderViolation>();

            if (severe > 0 || nv.Count > 0)
            {
                Find.WindowStack.Add(new Dialog_MessageBox(
                    Str.T("ModlangMlApplyWarn",
                        "심각한 경고 {0}건, 새로 깨지는 순서 규칙 {1}건이 있습니다. 그대로 적용하면 게임이 오류를 내거나 모드 목록을 초기화할 수 있습니다. 그래도 적용할까요?",
                        "There are {0} serious warning(s) and {1} newly broken load-order rule(s). Applying as is may cause errors or make the game reset the mod list. Apply anyway?",
                        severe, nv.Count),
                    Str.T("ModlangMlApplyAnyway", "그래도 적용", "Apply anyway"),
                    delegate { ReallyApply(); },
                    Str.T("ModlangMlKeepEditing", "계속 편집", "Keep editing"),
                    null, null, true));
                return;
            }
            ReallyApply();
        }

        void ReallyApply()
        {
            string err;
            bool ok;
            try { ok = ModListManage.Apply(new List<string>(working), out err); }
            catch (Exception e) { Log.Warning("[modLang] could not apply: " + e.Message); ok = false; err = "exception"; }
            if (ok)
            {
                original = new List<string>(working);
                Close(false);
                Dialog_ModlangRestart.Show(Str.T("ModlangMlApplied",
                    "모드 목록을 적용했습니다(모드 {0}개). 바꾸기 전 목록은 백업했고 [마지막 적용 되돌리기]로 되돌릴 수 있습니다. 게임을 다시 시작해야 적용됩니다.",
                    "Applied the mod list ({0} mods). The previous list was backed up and [Undo last apply] can restore it. Restart the game to apply it.",
                    working.Count));
            }
            else
            {
                Messages.Message(Str.T("ModlangMlApplyFailed",
                    "적용하지 못했습니다({0}). 목록은 바뀌지 않았습니다.",
                    "Could not apply ({0}). The list was not changed.", err ?? ""),
                    MessageTypeDefOf.RejectInput, false);
            }
        }

        void DoUndoLast()
        {
            Find.WindowStack.Add(new Dialog_MessageBox(
                Str.T("ModlangMlUndoConfirm",
                    "이 창에서 마지막으로 적용하기 전 목록으로 되돌릴까요?",
                    "Restore the list from before the last apply in this window?"),
                Str.T("ModlangMlUndoDo", "되돌리기", "Restore"),
                delegate
                {
                    int n;
                    bool ok;
                    try { ok = ModListManage.UndoLastApply(out n); }
                    catch (Exception e) { Log.Warning("[modLang] could not undo: " + e.Message); ok = false; n = 0; }
                    if (ok)
                    {
                        Close(false);
                        Dialog_ModlangRestart.Show(Str.T("ModlangMlUndone",
                            "모드 목록을 되돌렸습니다(모드 {0}개). 게임을 다시 시작해야 적용됩니다.",
                            "Mod list restored ({0} mods). Restart the game to apply it.", n));
                    }
                    else
                    {
                        Messages.Message(Str.T("ModlangMlUndoFailed",
                            "되돌리지 못했습니다.", "Could not restore."),
                            MessageTypeDefOf.RejectInput, false);
                    }
                },
                Str.T("ModlangClose", "닫기", "Close"), null));
        }

        void TryClose()
        {
            if (Dirty)
            {
                Find.WindowStack.Add(new Dialog_MessageBox(
                    Str.T("ModlangMlDiscard", "적용하지 않은 변경을 버리고 닫을까요?", "Discard unapplied changes and close?"),
                    Str.T("ModlangMlDiscardDo", "버리고 닫기", "Discard and close"),
                    delegate { Close(); },
                    Str.T("ModlangMlKeepEditing", "계속 편집", "Keep editing"),
                    null, null, true));
                return;
            }
            Close();
        }

        public override void OnCancelKeyPressed() { TryClose(); }
        public override void OnAcceptKeyPressed() { }

        // ---- 키보드 ----

        void HandleKey(Event e)
        {
            bool ctrl = e.control || e.command;
            switch (e.keyCode)
            {
                case KeyCode.UpArrow:
                    if (ctrl)
                    {
                        if (selectedInActive && !string.IsNullOrEmpty(selected)) { DoMove(-1); e.Use(); }
                    }
                    else { MoveSelection(-1); e.Use(); }
                    break;
                case KeyCode.DownArrow:
                    if (ctrl)
                    {
                        if (selectedInActive && !string.IsNullOrEmpty(selected)) { DoMove(1); e.Use(); }
                    }
                    else { MoveSelection(1); e.Use(); }
                    break;
                case KeyCode.Home:
                    if (ctrl && selectedInActive && !string.IsNullOrEmpty(selected)) { DoMoveToTop(); e.Use(); }
                    break;
                case KeyCode.End:
                    if (ctrl && selectedInActive && !string.IsNullOrEmpty(selected)) { DoMoveToBottom(); e.Use(); }
                    break;
                case KeyCode.Delete:
                    if (selectedInActive && !string.IsNullOrEmpty(selected)) { DoDisable(selected); e.Use(); }
                    break;
                case KeyCode.Insert:
                    if (!selectedInActive && !string.IsNullOrEmpty(selected) && inactive.Contains(selected))
                    {
                        DoEnable();
                        e.Use();
                    }
                    break;
            }
        }

        void MoveSelection(int dir)
        {
            if (string.IsNullOrEmpty(selected))
            {
                var first = VisibleRight();
                if (first.Count > 0) { selected = first[0]; selectedInActive = true; }
                return;
            }
            var shown = selectedInActive ? VisibleRight() : VisibleLeft();
            if (shown.Count == 0) return;
            int idx = shown.IndexOf(selected);
            if (idx < 0) { selected = shown[0]; return; }
            idx += dir;
            if (idx < 0) idx = 0;
            if (idx >= shown.Count) idx = shown.Count - 1;
            selected = shown[idx];
            if (selectedInActive) EnsureSelectionVisible();
        }

        List<string> VisibleRight()
        {
            var list = new List<string>();
            foreach (var id in working)
                if (ModListFilter.Matches(Info(id), query, filter)) list.Add(id);
            return list;
        }

        List<string> VisibleLeft()
        {
            var list = new List<string>();
            foreach (var id in inactive)
                if (ModListFilter.Matches(Info(id), query, filter)) list.Add(id);
            return list;
        }
    }

    /// 이름 붙인 목록 저장 창. Enter 로도 저장(파일 쓰기 자체는 위험하지 않음).
    public class Dialog_ModlangListName : Window
    {
        readonly Action<string> onSave;
        string text;
        bool focused;

        public Dialog_ModlangListName(Action<string> onSave, string initial)
        {
            this.onSave = onSave;
            text = initial ?? "";
            closeOnAccept = false;
            closeOnCancel = true;
            doCloseX = true;
            absorbInputAroundWindow = true;
            forcePause = true;
        }

        public override Vector2 InitialSize { get { return new Vector2(460f, 190f); } }

        public override void OnAcceptKeyPressed() { DoSave(); }

        public override void DoWindowContents(Rect inRect)
        {
            Text.Font = GameFont.Small;
            try
            {
                Widgets.Label(new Rect(0f, 0f, inRect.width, 22f),
                    Str.T("ModlangMlNamePrompt", "목록 이름", "List name"));

                GUI.SetNextControlName("mlName");
                if (!focused) { focused = true; GUI.FocusControl("mlName"); }
                string newText = Widgets.TextField(new Rect(0f, 26f, inRect.width, 30f), text ?? "");
                if (newText != text) text = newText;

                string safe = null;
                try { safe = NamedModLists.SafeName(text); } catch { }
                if (string.IsNullOrEmpty(safe))
                {
                    GUI.color = Color.grey;
                    Widgets.Label(new Rect(0f, 60f, inRect.width, 22f),
                        Str.T("ModlangMlNameInvalid", "이름을 입력하세요", "Enter a name"));
                    GUI.color = Color.white;
                }

                float y = inRect.height - 36f;
                if (Widgets.ButtonText(new Rect(0f, y, 120f, 32f),
                        Str.T("ModlangMlSaveDo", "저장", "Save")))
                    DoSave();
                if (Widgets.ButtonText(new Rect(inRect.width - 120f, y, 120f, 32f),
                        Str.T("ModlangClose", "닫기", "Close")))
                    Close();
            }
            finally
            {
                Text.Anchor = TextAnchor.UpperLeft;
                GUI.color = Color.white;
                Text.Font = GameFont.Small;
            }
        }

        void DoSave()
        {
            string safe = null;
            try { safe = NamedModLists.SafeName(text); } catch { }
            if (string.IsNullOrEmpty(safe)) return;

            string path = null;
            try { path = ModListManage.NamedPath(safe); } catch { }
            bool exists = false;
            try { exists = path != null && System.IO.File.Exists(path); } catch { }

            if (exists)
            {
                Find.WindowStack.Add(new Dialog_MessageBox(
                    Str.T("ModlangMlOverwrite",
                        "같은 이름의 목록 「{0}」이(가) 있습니다. 덮어쓸까요?",
                        "A list named \"{0}\" exists. Overwrite?", safe),
                    Str.T("ModlangMlOverwriteDo", "덮어쓰기", "Overwrite"),
                    delegate { DoSaveNow(); },
                    Str.T("ModlangClose", "닫기", "Close"), null));
                return;
            }
            DoSaveNow();
        }

        void DoSaveNow()
        {
            if (onSave != null) onSave(text);
            Close();
        }
    }
}
