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

        List<string> packIncluded = new List<string>();
        DateTime? packInstalledUtc;
        List<CompatPatchInfo> installedPatches = new List<CompatPatchInfo>();
        Dictionary<string, MlPatchState> patchStates = new Dictionary<string, MlPatchState>();
        ModBisect bisect;
        MlModInfo infoCache;
        string infoCacheId;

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
            try { packIncluded = PackInstaller.InstalledIncluded() ?? new List<string>(); } catch { packIncluded = new List<string>(); }
            packInstalledUtc = ModListManage.PackInstalledUtc();
            installedPatches = ModListManage.InstalledPatches();
            try { bisect = ModListManage.LoadBisect(); } catch { bisect = null; }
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

            if (!string.IsNullOrEmpty(id) && installed.TryGetValue(id, out m))
            {
                try { info.No17 = ModListAnalyzer.No17(m); } catch { info.No17 = false; }
            }

            string nid = OrderGuard.Norm(id);
            if (issues != null)
                foreach (var it in issues)
                {
                    if (it == null || it.Kind != MlIssueKind.PackOutdated) continue;
                    if (OrderGuard.Norm(it.Id) == nid) { info.NeedsUpdate = true; break; }
                }

            int pi, pa;
            if (TryPatchCounts(id, out pi, out pa)) info.PatchCount = pi + pa;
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

            if (ModListManage.LastReadiness != null)
            {
                try
                {
                    var extra = ModListAnalyzer.FromReadiness(ModListManage.LastReadiness, working);
                    if (extra != null) issues.AddRange(extra);
                }
                catch (Exception e) { Log.Warning("[modLang] could not read readiness issues: " + e.Message); }
            }

            if (ModListManage.LastCheckJson != null)
            {
                try
                {
                    var extra = ModListAnalyzer.FromCheckJson(ModListManage.LastCheckJson, working);
                    if (extra != null) issues.AddRange(extra);
                }
                catch (Exception e) { Log.Warning("[modLang] could not read check issues: " + e.Message); }
            }

            if (ModListManage.LastItems != null)
            {
                try
                {
                    var extra = ModListAnalyzer.PackOutdated(ModListManage.LastItems, packIncluded, packInstalledUtc, working);
                    if (extra != null) issues.AddRange(extra);
                }
                catch (Exception e) { Log.Warning("[modLang] could not read pack issues: " + e.Message); }
            }

            try { patchStates = ModListAnalyzer.PatchStates(installedPatches, ModListManage.LastPatches, working) ?? new Dictionary<string, MlPatchState>(); }
            catch (Exception e) { Log.Warning("[modLang] could not read patch states: " + e.Message); patchStates = new Dictionary<string, MlPatchState>(); }

            try { flagged = ModListAnalyzer.Flagged(issues) ?? new HashSet<string>(); }
            catch { flagged = new HashSet<string>(); }
            foreach (var it in issues)
            {
                if (it == null) continue;
                if (!string.IsNullOrEmpty(it.Id)) flagged.Add(OrderGuard.Norm(it.Id));
                if (!string.IsNullOrEmpty(it.Other) &&
                    (it.Kind == MlIssueKind.Incompatible || it.Kind == MlIssueKind.ServerIncompatible ||
                     it.Kind == MlIssueKind.PatchClobber))
                    flagged.Add(OrderGuard.Norm(it.Other));
            }

            issuesById = new Dictionary<string, List<MlIssue>>();
            foreach (var it in issues)
            {
                if (it == null) continue;
                IndexIssue(it, it.Id);
                if (it.Kind == MlIssueKind.Incompatible || it.Kind == MlIssueKind.ServerIncompatible ||
                    it.Kind == MlIssueKind.PatchClobber)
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

        int PatchCountOf(string id)
        {
            int pi, pa;
            return TryPatchCounts(id, out pi, out pa) ? pi + pa : 0;
        }

        bool TryPatchCounts(string id, out int installedCount, out int availableCount)
        {
            installedCount = 0;
            availableCount = 0;
            try
            {
                if (patchStates == null) return false;
                MlPatchState ps;
                if (!patchStates.TryGetValue(id, out ps)) return false;
                installedCount = ps.Installed;
                availableCount = ps.Available;
                return installedCount + availableCount > 0;
            }
            catch { return false; }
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

                if (bisect != null)
                {
                    float bh = bisect.AwaitingReport ? 62f : 30f;
                    DrawBisectBanner(new Rect(x, y, w, bh));
                    y += bh + 4f;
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
                float issuesH = 150f;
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

                // 6. 경고·정보 칸
                DrawBottomArea(new Rect(x, issuesY, w, issuesH));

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

            bool packOutdated = false;
            foreach (var it in issues)
                if (it != null && it.Kind == MlIssueKind.PackOutdated) { packOutdated = true; break; }
            if (packOutdated)
                list.Add(new TbBtn(delegate { Close(); PackInstaller.Start(); },
                    Str.T("ModlangMlPackUpdate", "번역팩 갱신", "Update translation pack"), true));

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
                    if (k == MlFilterKind.NeedsUpdate && ModListManage.LastItems == null)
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
                case MlFilterKind.NeedsUpdate: return Str.T("ModlangMlFilter_NeedsUpdate", "번역팩 갱신 필요", "Pack update available");
                case MlFilterKind.No17: return Str.T("ModlangMlFilter_No17", "1.7 지원 선언 없음", "No 1.7 support declared");
                case MlFilterKind.HasPatch: return Str.T("ModlangMlFilter_HasPatch", "호환 패치 있음", "Has compat patches");
            }
            return k.ToString();
        }

        void DoFetch()
        {
            ModListManage.FetchInfo(new List<string>(working), delegate
            {
                try { korean = ModListManage.KoreanRows(); } catch { }
                try { packIncluded = PackInstaller.InstalledIncluded() ?? new List<string>(); } catch { packIncluded = new List<string>(); }
                packInstalledUtc = ModListManage.PackInstalledUtc();
                installedPatches = ModListManage.InstalledPatches();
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
            const float patchW = 60f;
            const float issueW = 20f;
            float nameW = avail - koreanW - patchW - issueW - 4f;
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

            Rect pr = new Rect(cx + koreanW, r.y + 3f, patchW, 20f);
            int pi, pa;
            if (TryPatchCounts(id, out pi, out pa))
            {
                GUI.color = Color.grey;
                Widgets.Label(pr, Str.T("ModlangMlPatchTag", "패치 {0}", "Patch {0}", pi + pa));
                GUI.color = Color.white;
                TooltipHandler.TipRegion(pr, Str.T("ModlangMlPatchTip",
                    "설치됨 {0} · 받을 수 있음 {1}",
                    "Installed {0} · available {1}", pi, pa));
            }

            Rect ir = new Rect(cx + koreanW + patchW, r.y + 2f, issueW, 20f);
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

        void DrawBottomArea(Rect r)
        {
            const float gap = 8f;
            float leftW = (r.width - gap) * 0.58f;
            float rightW = r.width - gap - leftW;
            DrawIssues(new Rect(r.x, r.y, leftW, r.height));
            DrawInfoPanel(new Rect(r.x + leftW + gap, r.y, rightW, r.height));
        }

        void DrawInfoPanel(Rect r)
        {
            Widgets.DrawMenuSection(r);
            Rect inner = r.ContractedBy(6f);

            if (string.IsNullOrEmpty(selected))
            {
                GUI.color = Color.grey;
                Widgets.Label(new Rect(inner.x, inner.y, inner.width, 22f),
                    Str.T("ModlangMlInfoNone",
                        "모드를 고르면 정보가 여기 나옵니다",
                        "Select a mod to see its details"));
                GUI.color = Color.white;
                return;
            }

            if (infoCacheId != selected)
            {
                infoCacheId = selected;
                infoCache = null;
                try { infoCache = ModListManage.Info(selected); } catch { infoCache = null; }
            }

            float y = inner.y;
            const float prevW = 96f;
            const float prevH = 54f;
            bool hasPreview = false;
            if (infoCache != null && infoCache.Preview != null)
            {
                try
                {
                    GUI.DrawTexture(new Rect(inner.x, y, prevW, prevH), infoCache.Preview, ScaleMode.ScaleToFit);
                    hasPreview = true;
                }
                catch { hasPreview = false; }
            }

            float tx = hasPreview ? inner.x + prevW + 8f : inner.x;
            float tw = inner.xMax - tx;
            float ty = y;

            string nm = infoCache != null ? infoCache.Name : NameOf(selected);
            Text.WordWrap = false;
            Widgets.Label(new Rect(tx, ty, tw, 22f), Truncate(nm ?? "", tw));
            Text.WordWrap = true;
            ty += 20f;

            GUI.color = Color.grey;
            Widgets.Label(new Rect(tx, ty, tw, 18f), infoCache != null ? (infoCache.Id ?? "") : (selected ?? ""));
            GUI.color = Color.white;
            ty += 18f;

            if (infoCache != null && !string.IsNullOrEmpty(infoCache.Authors))
            {
                Widgets.Label(new Rect(tx, ty, tw, 18f),
                    Str.T("ModlangMlInfoAuthors", "만든 이: {0}", "By: {0}", infoCache.Authors));
                ty += 18f;
            }

            string versions = (infoCache != null && infoCache.Versions != null && infoCache.Versions.Count > 0)
                ? string.Join(", ", infoCache.Versions.ToArray()) : null;
            Widgets.Label(new Rect(tx, ty, tw, 18f), string.IsNullOrEmpty(versions)
                ? Str.T("ModlangMlInfoNoVersions", "선언 없음", "not declared")
                : Str.T("ModlangMlInfoVersions", "지원 버전: {0}", "Supported: {0}", versions));
            ty += 18f;

            CheckRow row = null;
            bool hasKoreanRow = korean != null && korean.TryGetValue(selected, out row) && row != null;
            if (hasKoreanRow)
            {
                string ktxt = ("ModlangCheckKind_" + row.Kind).Translate().ToString();
                if (!string.IsNullOrEmpty(row.Reason)) ktxt += " — " + row.Reason;
                Widgets.Label(new Rect(tx, ty, tw, 18f),
                    Str.T("ModlangMlInfoKorean", "한국어: {0}", "Korean: {0}", ktxt));
                ty += 18f;
            }

            int pi, pa;
            if (TryPatchCounts(selected, out pi, out pa))
            {
                Widgets.Label(new Rect(tx, ty, tw, 18f),
                    Str.T("ModlangMlPatchTip", "설치됨 {0} · 받을 수 있음 {1}", "Installed {0} · available {1}", pi, pa));
                ty += 18f;
            }

            if (hasPreview && ty < y + prevH) ty = y + prevH;
            ty += 2f;

            const float bh = 24f;
            const float bw = 110f;
            float by = inner.yMax - bh;
            float bx = inner.xMax;
            if (hasKoreanRow && !string.IsNullOrEmpty(row.Slug) && !row.Adult)
            {
                bx -= bw;
                if (Widgets.ButtonText(new Rect(bx, by, bw, bh), Str.T("ModlangMlInfoSite", "modLang 사이트", "modLang site")))
                {
                    try { ModlangLinks.Open(ModlangLinks.SlugPath(row.Slug)); } catch { }
                }
                bx -= 6f;
            }
            if (infoCache != null && !string.IsNullOrEmpty(infoCache.WorkshopId))
            {
                bx -= bw;
                if (Widgets.ButtonText(new Rect(bx, by, bw, bh), Str.T("ModlangMlInfoWorkshop", "창작마당", "Workshop")))
                {
                    try { Application.OpenURL("https://steamcommunity.com/sharedfiles/filedetails/?id=" + infoCache.WorkshopId); } catch { }
                }
                bx -= 6f;
            }

            if (infoCache != null && !string.IsNullOrEmpty(infoCache.Description))
            {
                float dh = by - 4f - ty;
                if (dh > 20f)
                {
                    string desc = infoCache.Description;
                    if (desc.Length > 300) desc = desc.Substring(0, 300) + "…";
                    GUI.color = Color.grey;
                    Text.WordWrap = true;
                    Widgets.Label(new Rect(inner.x, ty, inner.width, dh), desc);
                    GUI.color = Color.white;
                }
            }
        }

        void DrawBisectBanner(Rect r)
        {
            if (bisect == null) return;
            Widgets.DrawMenuSection(r);
            Rect inner = r.ContractedBy(4f);

            if (bisect.AwaitingReport)
            {
                GUI.color = WarnColor;
                Widgets.Label(new Rect(inner.x, inner.y, inner.width, 22f), Str.T("ModlangMlBisectBanner",
                    "반씩 끄기 {0}단계 — 후보 {1}개 중 {2}개를 꺼 둔 상태입니다. 다시 시작한 게임에서 문제가 그대로였나요?",
                    "Halving step {0} — {2} of {1} candidates are off. Was the problem still there after the restart?",
                    bisect.Step, bisect.Suspects != null ? bisect.Suspects.Count : 0,
                    bisect.Disabled != null ? bisect.Disabled.Count : 0));
                GUI.color = Color.white;

                float by = inner.y + 26f;
                const float bh = 26f;
                float bx = inner.x;
                if (Widgets.ButtonText(new Rect(bx, by, 150f, bh), Str.T("ModlangMlBisectStill", "그대로 있음", "Still there")))
                    OnBisectReport(true);
                bx += 156f;
                if (Widgets.ButtonText(new Rect(bx, by, 150f, bh), Str.T("ModlangMlBisectGone", "사라짐", "Gone")))
                    OnBisectReport(false);
                bx += 156f;
                if (Widgets.ButtonText(new Rect(bx, by, 220f, bh), Str.T("ModlangMlBisectStop", "그만두고 원래 목록으로", "Stop and restore")))
                    FinishBisect(true, null);
            }
            else if (bisect.Done)
            {
                Widgets.Label(new Rect(inner.x, inner.y, inner.width - 130f, 22f),
                    Str.T("ModlangMlBisectDone", "문제 모드 찾기가 끝났습니다.", "The problem-mod search is done."));
                if (Widgets.ButtonText(new Rect(inner.xMax - 120f, inner.y, 120f, 22f),
                        Str.T("ModlangMlBisectShow", "결과 보기", "Show result")))
                    ShowBisectResult();
            }
        }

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
                case MlIssueKind.Ready17:
                    {
                        string r17;
                        try { r17 = i.Other != null ? i.Other.Translate(NameOf(i.Id)).ToString() : n0; }
                        catch { r17 = i.Other ?? n0; }
                        return Str.T("ModlangMlIssue_Ready17",
                            "[modLang] 1.7: 「{0}」 — {1}",
                            "[modLang] 1.7: \"{0}\" — {1}", n0, r17);
                    }
                case MlIssueKind.PatchClobber:
                    return Str.T("ModlangMlIssue_PatchClobber",
                        "[modLang] 「{0}」와(과) 「{1}」의 XML 패치가 같은 곳을 고칩니다(나중에 실린 쪽이 이김 — 참고).",
                        "[modLang] \"{0}\" and \"{1}\" patch the same XML (the later one wins — for reference).", n0, n1);
                case MlIssueKind.CeExistingPatch:
                    return Str.T("ModlangMlIssue_CeExistingPatch",
                        "[modLang] 「{0}」용 CE 호환 패치가 창작마당에 있습니다: {1}",
                        "[modLang] A CE compatibility patch for \"{0}\" exists on the Workshop: {1}", n0, i.Other);
                case MlIssueKind.PackOutdated:
                    return Str.T("ModlangMlIssue_PackOutdated",
                        "[modLang] 「{0}」의 번역이 설치된 번역팩보다 새로워졌습니다([번역팩 갱신]으로 받기).",
                        "[modLang] \"{0}\" has a newer translation than your installed pack (use Update translation pack).", n0);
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
                    Find.WindowStack.Add(new Dialog_ModlangListName(delegate(string name, string note)
                    {
                        string path = ModListManage.SaveNamed(name, new List<string>(working), note);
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
            opts.Add(new FloatMenuOption(
                Str.T("ModlangMlCompare", "비교...", "Compare..."),
                delegate { ShowCompareSources(); }));

            Find.WindowStack.Add(new FloatMenu(opts));
        }

        void ShowCompareSources()
        {
            List<MlSource> srcs = null;
            try { srcs = ModListManage.Sources(); } catch { }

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
                    opts.Add(new FloatMenuOption(lbl, delegate { DoCompare(ss); }));
                }
            }
            Find.WindowStack.Add(new FloatMenu(opts));
        }

        void DoCompare(MlSource s)
        {
            var p = ModListManage.Read(s.Path);
            if (p == null || p.Format == null)
            {
                Messages.Message(Str.T("ModlangMlReadFailed",
                    "목록을 읽지 못했습니다(알아볼 수 없는 형식).",
                    "Could not read the list (unrecognized format)."),
                    MessageTypeDefOf.RejectInput, false);
                return;
            }

            MlDiff d;
            try { d = ModListDiff.Compare(working, p.Ids); }
            catch (Exception e) { Log.Warning("[modLang] could not compare lists: " + e.Message); return; }
            if (d == null) return;

            if (d.Same)
            {
                Find.WindowStack.Add(new Dialog_MessageBox(Str.T("ModlangMlDiffSame",
                    "작업 목록과 같습니다.", "Same as the working list.")));
                return;
            }

            var sb = new StringBuilder();
            sb.Append(Str.T("ModlangMlDiffHead", "작업 목록 ↔ 「{0}」", "Working list ↔ \"{0}\"", s.Label));
            AppendDiffLine(sb, "ModlangMlDiffOnlyA", "작업 목록에만 {0}개: {1}", "Only in working list ({0}): {1}", d.OnlyA);
            AppendDiffLine(sb, "ModlangMlDiffOnlyB", "그 목록에만 {0}개: {1}", "Only in that list ({0}): {1}", d.OnlyB);
            AppendDiffLine(sb, "ModlangMlDiffMoved", "자리가 다른 모드 {0}개: {1}", "Different position ({0}): {1}", d.Moved);
            Find.WindowStack.Add(new Dialog_MessageBox(sb.ToString()));
        }

        void AppendDiffLine(StringBuilder sb, string key, string ko, string en, List<string> ids)
        {
            if (ids == null || ids.Count == 0) return;
            var names = new List<string>();
            int n = Mathf.Min(15, ids.Count);
            for (int i = 0; i < n; i++) names.Add(NameOf(ids[i]));
            string joined = string.Join(", ", names.ToArray());
            if (ids.Count > 15) joined += " …";
            sb.Append("\n");
            sb.Append(Str.T(key, ko, en, ids.Count, joined));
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

            string noteSuffix = string.IsNullOrEmpty(p.Note)
                ? ""
                : "\n" + Str.T("ModlangMlNoteShown", "메모: {0}", "Note: {0}", p.Note);
            Messages.Message(Str.T("ModlangMlLoaded",
                "목록을 작업 목록에 넣었습니다. 설치되지 않은 모드 {0}개는 뺐습니다. [적용]을 눌러야 바뀝니다.",
                "Loaded into the working list. {0} mod(s) not installed were left out. Press [Apply] to use it.",
                missing) + noteSuffix,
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
            opts.Add(new FloatMenuOption(Str.T("ModlangMlCombos", "검증된 조합 불러오기...", "Load a verified combination..."),
                delegate { ShowCombos(); }));
            opts.Add(new FloatMenuOption(Str.T("ModlangMlBisect", "문제 모드 찾기(반씩 끄기)...", "Find a problem mod (halving)..."),
                delegate { StartBisect(); }));
            Find.WindowStack.Add(new FloatMenu(opts));
        }

        void ShowCombos()
        {
            ModListManage.FetchCombos(delegate
            {
                var list = ModListManage.LastCombos;
                if (list == null || list.Count == 0)
                {
                    var none = new List<FloatMenuOption>();
                    none.Add(new FloatMenuOption(
                        Str.T("ModlangMlCombosNone", "공개된 검증 조합이 없습니다", "No verified combinations published"), null));
                    Find.WindowStack.Add(new FloatMenu(none));
                    return;
                }

                var opts = new List<FloatMenuOption>();
                foreach (var c in list)
                {
                    if (c == null) continue;
                    var cc = c;
                    string lbl = (cc.Name ?? "") + " — " +
                        (cc.Ok
                            ? Str.T("ModlangMlComboOk", "오류 0건", "0 errors")
                            : Str.T("ModlangMlComboBad", "문제 {0}건", "{0} problem(s)", cc.Errors));
                    if (cc.CheckedAt != null && cc.CheckedAt.Length >= 10)
                        lbl += " · " + cc.CheckedAt.Substring(0, 10);
                    opts.Add(new FloatMenuOption(lbl, delegate { ApplyCombo(cc); }));
                }
                Find.WindowStack.Add(new FloatMenu(opts));
            });
        }

        void ApplyCombo(MlCombo c)
        {
            if (c == null || c.Members == null) return;

            var installedMembers = new List<string>();
            var missing = new List<string>();
            foreach (var id in c.Members)
            {
                string n = OrderGuard.Norm(id);
                if (string.IsNullOrEmpty(n)) continue;
                if (installed.ContainsKey(n)) installedMembers.Add(n);
                else missing.Add(id);
            }

            try
            {
                working = ModListEdit.Merge(working, installedMembers);
                working = ModListEdit.Clean(working);
            }
            catch (Exception e) { Log.Warning("[modLang] could not merge the combo: " + e.Message); }
            Recompute();

            var names = new List<string>();
            int n2 = Mathf.Min(10, missing.Count);
            for (int i = 0; i < n2; i++) names.Add(NameOf(missing[i]));
            Messages.Message(Str.T("ModlangMlComboMerged",
                "「{0}」 조합을 작업 목록에 합쳤습니다. 설치되지 않은 모드 {1}개: {2}",
                "Merged \"{0}\" into the working list. Not installed ({1}): {2}",
                c.Name ?? "", missing.Count, string.Join(", ", names.ToArray())),
                MessageTypeDefOf.NeutralEvent, false);
        }

        // ---- 반씩 끄기 ----

        void StartBisect()
        {
            if (bisect != null)
            {
                Messages.Message(Str.T("ModlangMlBisectBusy",
                    "반씩 끄기가 진행 중입니다. 끝내거나 그만둔 뒤에 쓰세요.",
                    "A halving search is in progress. Finish or stop it first."),
                    MessageTypeDefOf.RejectInput, false);
                return;
            }
            if (manager != null)
            {
                Messages.Message(Str.T("ModlangMlBisectManager",
                    "다른 모드 관리 도구가 켜져 있어 쓸 수 없습니다.",
                    "Not available while another mod manager is active."),
                    MessageTypeDefOf.RejectInput, false);
                return;
            }
            string why;
            if (!ModListManage.CanApplyNow(out why))
            {
                Messages.Message(why ?? "", MessageTypeDefOf.RejectInput, false);
                return;
            }
            if (Dirty)
            {
                Messages.Message(Str.T("ModlangMlBisectDirty",
                    "먼저 편집을 적용하거나 되돌리세요.",
                    "Apply or revert your edits first."),
                    MessageTypeDefOf.RejectInput, false);
                return;
            }

            int cand = 0;
            foreach (var id in original)
                if (ModListManage.IsBisectCandidate(id)) cand++;
            int steps = (int)Math.Ceiling(Math.Log(Math.Max(cand, 1), 2)) + 1;

            Find.WindowStack.Add(new Dialog_MessageBox(
                Str.T("ModlangMlBisectIntro",
                    "문제를 일으키는 모드를 반씩 꺼 가며 찾습니다. 단계마다 목록을 바꾸고(매번 백업) 게임을 다시 시작합니다. 다시 시작한 뒤 문제가 그대로인지 확인하고 이 창에서 알려 주세요. 본편·DLC·Harmony·modLang 모드는 끄지 않습니다. 후보 {0}개, 약 {1}단계.",
                    "Finds the problem mod by turning mods off in halves. Each step changes the list (backed up every time) and restarts the game. After the restart, check whether the problem is still there and tell this window. Core, DLC, Harmony and modLang mods stay on. {0} candidates, about {1} steps.",
                    cand, steps),
                Str.T("ModlangMlBisectStart", "시작", "Start"),
                delegate
                {
                    ModBisect b = null;
                    try
                    {
                        b = ModBisect.Start(original, ModListManage.IsBisectCandidate,
                            ModListBackups.Write("bisect-start"));
                    }
                    catch (Exception e) { Log.Warning("[modLang] could not start bisect: " + e.Message); }

                    if (b == null || b.Done)
                    {
                        Messages.Message(Str.T("ModlangMlBisectNoCandidates",
                            "끌 수 있는 후보 모드가 없습니다.",
                            "No candidate mods to turn off."),
                            MessageTypeDefOf.RejectInput, false);
                        return;
                    }
                    DoBisectStep(b);
                },
                Str.T("ModlangClose", "닫기", "Close"), null));
        }

        void DoBisectStep(ModBisect b)
        {
            if (b == null) return;

            List<string> order = null;
            try { order = b.NextOrder(ModListManage.DepsOf(installed)); }
            catch (Exception e) { Log.Warning("[modLang] could not compute the bisect order: " + e.Message); }
            if (order == null) { ModListManage.ClearBisect(); bisect = null; return; }

            bisect = b;
            ModListManage.SaveBisect(b);

            string err;
            bool ok;
            try { ok = ModListManage.ApplyRaw(order, "bisect", out err); }
            catch (Exception e) { Log.Warning("[modLang] could not apply the bisect order: " + e.Message); ok = false; err = "exception"; }

            if (ok)
            {
                Close(false);
                Dialog_ModlangRestart.Show(Str.T("ModlangMlBisectApplied",
                    "{0}단계: 모드 {1}개를 껐습니다. 게임을 다시 시작해 문제가 그대로인지 확인한 뒤 이 창(모드 목록)에서 결과를 알려 주세요.",
                    "Step {0}: turned off {1} mod(s). Restart the game, check whether the problem is still there, then report it in this window (Mod list).",
                    b.Step, b.Disabled != null ? b.Disabled.Count : 0));
            }
            else
            {
                ModListManage.ClearBisect();
                bisect = null;
                Messages.Message(Str.T("ModlangMlApplyFailed",
                    "적용하지 못했습니다({0}). 목록은 바뀌지 않았습니다.",
                    "Could not apply ({0}). The list was not changed.", err ?? ""),
                    MessageTypeDefOf.RejectInput, false);
            }
        }

        void OnBisectReport(bool problemStill)
        {
            if (bisect == null) return;
            try { bisect.Report(problemStill); }
            catch (Exception e) { Log.Warning("[modLang] could not report bisect: " + e.Message); }
            ModListManage.SaveBisect(bisect);
            if (bisect.Done) ShowBisectResult();
            else DoBisectStep(bisect);
        }

        void ShowBisectResult()
        {
            if (bisect == null) return;
            string c = bisect.Culprit;
            string text = c != null
                ? Str.T("ModlangMlBisectFound",
                    "원인으로 보이는 모드: 「{0}」 ({1}). 원래 목록으로 되돌린 뒤 이 모드를 끄거나 [오류 로그 분석]으로 확인하세요.",
                    "Likely cause: \"{0}\" ({1}). Restore the original list, then turn this mod off or check it with Analyze error log.",
                    NameOf(c), c)
                : Str.T("ModlangMlBisectNotFound",
                    "후보 모드를 다 꺼도 문제가 남았습니다. 원인은 본편·DLC·Harmony·modLang 모드나 설정 쪽일 수 있습니다.",
                    "The problem remained with all candidates off. The cause may be Core, DLC, Harmony, a modLang mod or settings.");

            if (c != null)
            {
                Find.WindowStack.Add(new Dialog_MessageBox(text,
                    Str.T("ModlangMlBisectRestore", "원래 목록으로 되돌리기", "Restore original list"),
                    delegate { FinishBisect(true, null); },
                    Str.T("ModlangMlBisectRestoreWithout", "이 모드만 빼고 되돌리기", "Restore without this mod"),
                    delegate { FinishBisect(true, c); },
                    null, false));
            }
            else
            {
                Find.WindowStack.Add(new Dialog_MessageBox(text,
                    Str.T("ModlangMlBisectRestore", "원래 목록으로 되돌리기", "Restore original list"),
                    delegate { FinishBisect(true, null); },
                    Str.T("ModlangMlBisectEndKeep", "끝내기(지금 목록 그대로)", "End (keep current list)"),
                    delegate { FinishBisect(false, null); }));
            }
        }

        void FinishBisect(bool restore, string without)
        {
            if (bisect == null) return;
            var order = new List<string>(bisect.Original != null ? bisect.Original : new List<string>());
            if (without != null) order.Remove(without);

            if (!restore)
            {
                ModListManage.ClearBisect();
                bisect = null;
                return;
            }

            string err;
            bool ok;
            try { ok = ModListManage.ApplyRaw(order, "bisect-end", out err); }
            catch (Exception e) { Log.Warning("[modLang] could not restore the bisect order: " + e.Message); ok = false; err = "exception"; }

            if (ok)
            {
                // 되돌리기에 성공한 뒤에만 상태를 지운다(실패하면 다시 시도할 수 있게 남긴다).
                ModListManage.ClearBisect();
                bisect = null;
                Close(false);
                Dialog_ModlangRestart.Show(Str.T("ModlangMlBisectRestored",
                    "반씩 끄기를 끝내고 목록을 되돌렸습니다(모드 {0}개). 게임을 다시 시작해야 적용됩니다.",
                    "Finished the halving search and restored the list ({0} mods). Restart the game to apply it.",
                    order.Count));
            }
            else
            {
                Messages.Message(Str.T("ModlangMlApplyFailed",
                    "적용하지 못했습니다({0}). 목록은 바뀌지 않았습니다.",
                    "Could not apply ({0}). The list was not changed.", err ?? ""),
                    MessageTypeDefOf.RejectInput, false);
            }
        }

        // ---- 의심 모드 끄기 (로그 분석 결과에서) ----

        public static void OpenDisabling(IEnumerable<string> ids)
        {
            if (ids == null) return;

            var w = new Dialog_ModlangModList();
            var off = new List<string>();
            try
            {
                off = ModListEdit.DisableMany(w.working, ids, delegate(string id)
                {
                    return OwnMods.IsOwn(id) || OwnMods.IsOfficial(id) || OrderGuard.Norm(id) == "brrainz.harmony";
                });
            }
            catch (Exception e) { Log.Warning("[modLang] could not disable the suspects: " + e.Message); }
            w.Recompute();
            Find.WindowStack.Add(w);

            if (off == null || off.Count == 0)
            {
                Messages.Message(Str.T("ModlangMlLogNothing",
                    "끌 의심 모드가 목록에 없습니다.",
                    "None of the suspected mods are in the list."),
                    MessageTypeDefOf.NeutralEvent, false);
                return;
            }

            var names = new List<string>();
            int n = Mathf.Min(10, off.Count);
            for (int i = 0; i < n; i++) names.Add(w.NameOf(off[i]));
            Messages.Message(Str.T("ModlangMlLogDisabled",
                "의심 모드 {0}개를 작업 목록에서 껐습니다(아직 적용 안 함): {1}",
                "Turned off {0} suspected mod(s) in the working list (not applied yet): {1}",
                off.Count, string.Join(", ", names.ToArray())),
                MessageTypeDefOf.NeutralEvent, false);
        }

        // ---- 적용 / 닫기 ----

        void DoApply()
        {
            if (bisect != null)
            {
                Messages.Message(Str.T("ModlangMlBisectBusy",
                    "반씩 끄기가 진행 중입니다. 끝내거나 그만둔 뒤에 쓰세요.",
                    "A halving search is in progress. Finish or stop it first."),
                    MessageTypeDefOf.RejectInput, false);
                return;
            }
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
            if (bisect != null)
            {
                Messages.Message(Str.T("ModlangMlBisectBusy",
                    "반씩 끄기가 진행 중입니다. 끝내거나 그만둔 뒤에 쓰세요.",
                    "A halving search is in progress. Finish or stop it first."),
                    MessageTypeDefOf.RejectInput, false);
                return;
            }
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
        readonly Action<string, string> onSave;
        string text;
        string note;
        bool focused;

        public Dialog_ModlangListName(Action<string, string> onSave, string initial)
        {
            this.onSave = onSave;
            text = initial ?? "";
            note = "";
            closeOnAccept = false;
            closeOnCancel = true;
            doCloseX = true;
            absorbInputAroundWindow = true;
            forcePause = true;
        }

        public override Vector2 InitialSize { get { return new Vector2(460f, 290f); } }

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

                Widgets.Label(new Rect(0f, 62f, inRect.width, 22f),
                    Str.T("ModlangMlNotePrompt", "메모(선택)", "Note (optional)"));
                string newNote = Widgets.TextArea(new Rect(0f, 88f, inRect.width, 60f), note ?? "");
                if (newNote != note) note = newNote;

                string safe = null;
                try { safe = NamedModLists.SafeName(text); } catch { }
                if (string.IsNullOrEmpty(safe))
                {
                    GUI.color = Color.grey;
                    Widgets.Label(new Rect(0f, 150f, inRect.width, 22f),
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
            if (onSave != null) onSave(text, note);
            Close();
        }
    }

    /// 게임 시작 후 반씩 끄기가 진행 중이면 한 번 알린다.
    [StaticConstructorOnStartup]
    public static class ModlangBisectNotice
    {
        static ModlangBisectNotice()
        {
            LongEventHandler.ExecuteWhenFinished(delegate
            {
                try
                {
                    if (ModListManage.LoadBisect() != null)
                        Messages.Message(Str.T("ModlangMlBisectReminder",
                            "modLang: 문제 모드 찾기(반씩 끄기)가 진행 중입니다. 설정 → modLang → 모드 목록에서 결과를 알려 주세요.",
                            "modLang: a problem-mod search (halving) is in progress. Report the result in Settings → modLang → Mod list."),
                            MessageTypeDefOf.CautionInput, false);
                }
                catch { }
            });
        }
    }
}
