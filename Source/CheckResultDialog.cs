using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace ModlangCompanion
{
    /// 점검 결과 창 — 요약 카드 4장 + 탭(확인할 것·번역 있음·본편·modLang). 묶음·순서는 순수 CheckView(T-123).
    public class Dialog_ModlangCheckResult : Window
    {
        const int TabTodo = 0, TabTranslated = 1, TabOther = 2;

        readonly CheckSummary view;
        readonly List<CompatPatchInfo> patches;      // null = 목록을 받지 못함
        readonly List<CompatPatchInfo> installedPatches;
        readonly int withdrawnCount;  // 설치된 번역팩에 들었는데 배포가 멈춘 모드 수(결정 0042)
        int tab;
        bool showPatches;
        Vector2 scroll;

        public Dialog_ModlangCheckResult(List<Dictionary<string, string>> items, List<CompatPatchInfo> patches = null)
        {
            items = items ?? new List<Dictionary<string, string>>();
            this.patches = patches;
            installedPatches = CompatPatchInstaller.Installed(GenFilePaths.ModsFolderPath);
            try { withdrawnCount = PackInstaller.WithdrawnInInstalledPack(items).Count; }
            catch (System.Exception) { withdrawnCount = 0; }

            List<string> packIncluded = null;
            try { packIncluded = PackInstaller.InstalledIncluded(); }
            catch (System.Exception) { packIncluded = null; }
            var personalTargets = new List<string>();
            var own = new List<KeyValuePair<string, string>>();
            CollectOwn(packIncluded, personalTargets, own);

            view = CheckView.Build(items, packIncluded, personalTargets, own);
            var d = view.DefaultTab;
            tab = d == CheckGroup.Todo ? TabTodo : d == CheckGroup.Translated ? TabTranslated : TabOther;

            doCloseX = true;
            absorbInputAroundWindow = true;
            forcePause = true;
        }

        /// 켜진 modLang 모드 — 이름(버전·팩 크기)과 개인 번역 대상(About.xml loadAfter).
        void CollectOwn(List<string> packIncluded, List<string> personalTargets, List<KeyValuePair<string, string>> own)
        {
            var mods = ModsConfig.ActiveModsInLoadOrder;
            if (mods == null) return;
            foreach (var m in mods)
            {
                if (m == null || !OwnMods.IsOwn(m.PackageId)) continue;
                string pid = OwnMods.Norm(m.PackageId);
                string name = string.IsNullOrEmpty(m.Name) ? pid : m.Name;
                string ver = null;
                try { ver = m.ModVersion; } catch (System.Exception) { ver = null; }
                if (!string.IsNullOrEmpty(ver)) name += " " + ver;
                if (pid == OwnMods.KoreanPackId)
                {
                    var at = PackInstaller.InstalledAt(GenFilePaths.ModsFolderPath);
                    string date = at.HasValue ? at.Value.ToString("yyyy-MM-dd") : "?";
                    name += " — " + "ModlangCheckPackInfo".Translate(packIncluded != null ? packIncluded.Count : 0, date);
                }
                else if (pid == CompatPatchLogic.PackageId)
                {
                    name += " — " + "ModlangCompatInstalledNow".Translate(installedPatches.Count);
                }
                else if (pid.StartsWith(OwnMods.PersonalPrefix, System.StringComparison.Ordinal))
                {
                    if (m.LoadAfter != null) personalTargets.AddRange(m.LoadAfter);
                }
                own.Add(new KeyValuePair<string, string>(pid, name));
            }
        }

        public override Vector2 InitialSize => new Vector2(760f, 640f);

        public override void DoWindowContents(Rect inRect)
        {
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(0f, 0f, inRect.width, 34f), "ModlangCheckResultTitle".Translate());
            Text.Font = GameFont.Small;
            float top = 38f;

            // --- 배포를 멈춘 번역(설치된 팩 안) — 파일은 그대로, 다음 [번역 받기] 때 빠진다 ---
            if (withdrawnCount > 0)
            {
                GUI.color = new Color(1f, 0.85f, 0.5f);
                Widgets.Label(new Rect(0f, top, inRect.width, 44f), "ModlangPackWithdrawnInCheck".Translate(withdrawnCount));
                GUI.color = Color.white;
                top += 46f;
            }

            // --- 요약 카드: 누르면 그 탭으로 ---
            top = DrawSummaryCards(new Rect(0f, top, inRect.width, 58f)) + 8f;

            // --- 호환 패치 ---
            bool patchBar = patches != null && (patches.Count > 0 || installedPatches.Count > 0);
            if (patchBar)
            {
                const float btnW = 130f;
                string label = "ModlangCompatAvailable".Translate(patches.Count);
                if (installedPatches.Count > 0) label += "  " + "ModlangCompatInstalledNow".Translate(installedPatches.Count);
                Widgets.Label(new Rect(0f, top, inRect.width - btnW * 2 - 12f, 28f), label);
                if (patches.Count > 0 && Widgets.ButtonText(new Rect(inRect.width - btnW * 2 - 6f, top, btnW, 26f),
                        (showPatches ? "ModlangCompatHide" : "ModlangCompatShow").Translate()))
                    showPatches = !showPatches;
                if (Widgets.ButtonText(new Rect(inRect.width - btnW, top, btnW, 26f), "ModlangCompatInstall".Translate()))
                    CompatPatchInstaller.Start();
                top += 32f;
            }
            else if (patches == null)
            {
                GUI.color = Color.gray;
                Widgets.Label(new Rect(0f, top, inRect.width, 24f), "ModlangCompatListFailed".Translate());
                GUI.color = Color.white;
                top += 26f;
            }

            // --- 탭 ---
            var body = new Rect(0f, top + TabDrawer.TabHeight, inRect.width, inRect.height - top - TabDrawer.TabHeight);
            int other = view.Count(CheckGroup.Official) + view.Count(CheckGroup.Modlang);
            var tabs = new List<TabRecord>
            {
                new TabRecord("ModlangCheckTabTodo".Translate(view.Count(CheckGroup.Todo)), delegate { Select(TabTodo); }, tab == TabTodo),
                new TabRecord("ModlangCheckTabTranslated".Translate(view.Count(CheckGroup.Translated)), delegate { Select(TabTranslated); }, tab == TabTranslated),
                new TabRecord("ModlangCheckTabOther".Translate(other), delegate { Select(TabOther); }, tab == TabOther),
            };
            Widgets.DrawMenuSection(body);
            TabDrawer.DrawTabs(body, tabs);
            DrawList(body.ContractedBy(8f));

            Text.Anchor = TextAnchor.UpperLeft;
            GUI.color = Color.white;
        }

        void Select(int t)
        {
            if (tab != t) scroll = Vector2.zero;
            tab = t;
        }

        float DrawSummaryCards(Rect r)
        {
            const float gap = 8f;
            var counts = new[] { view.Count(CheckGroup.Todo), view.Count(CheckGroup.Translated), view.Count(CheckGroup.Official), view.Count(CheckGroup.Modlang) };
            var keys = new[] { "ModlangCheckSumTodo", "ModlangCheckSumTranslated", "ModlangCheckSumOfficial", "ModlangCheckSumModlang" };
            var targets = new[] { TabTodo, TabTranslated, TabOther, TabOther };
            float w = (r.width - gap * 3f) / 4f;
            for (int i = 0; i < 4; i++)
            {
                var card = new Rect(r.x + i * (w + gap), r.y, w, r.height);
                Widgets.DrawBoxSolid(card, new Color(1f, 1f, 1f, tab == targets[i] ? 0.10f : 0.04f));
                Widgets.DrawBox(card);
                Widgets.DrawHighlightIfMouseover(card);
                var inner = card.ContractedBy(6f);
                Text.Font = GameFont.Medium;
                if (i == 0 && counts[0] > 0) GUI.color = new Color(1f, 0.85f, 0.5f);
                Widgets.Label(new Rect(inner.x, inner.y, inner.width, 28f), counts[i].ToString());
                GUI.color = new Color(0.8f, 0.8f, 0.8f);
                Text.Font = GameFont.Small;
                Widgets.Label(new Rect(inner.x, inner.y + 26f, inner.width, 22f), keys[i].Translate());
                GUI.color = Color.white;
                if (Widgets.ButtonInvisible(card)) Select(targets[i]);
            }
            return r.yMax;
        }

        void DrawList(Rect outer)
        {
            const float rowH = 28f;
            const float headH = 30f;

            // 이 탭에 그릴 줄 — 머리줄(null 행 + 제목)과 행
            var lines = new List<KeyValuePair<string, CheckRow>>();
            if (tab == TabTodo)
            {
                foreach (var row in view.Rows(CheckGroup.Todo)) lines.Add(new KeyValuePair<string, CheckRow>(null, row));
            }
            else if (tab == TabTranslated)
            {
                foreach (var row in view.Rows(CheckGroup.Translated)) lines.Add(new KeyValuePair<string, CheckRow>(null, row));
            }
            else
            {
                lines.Add(new KeyValuePair<string, CheckRow>("ModlangCheckHeadOfficial".Translate(view.Count(CheckGroup.Official)), null));
                foreach (var row in view.Rows(CheckGroup.Official)) lines.Add(new KeyValuePair<string, CheckRow>(null, row));
                lines.Add(new KeyValuePair<string, CheckRow>("ModlangCheckHeadModlang".Translate(view.Count(CheckGroup.Modlang)), null));
                foreach (var row in view.Rows(CheckGroup.Modlang)) lines.Add(new KeyValuePair<string, CheckRow>(null, row));
            }

            // 확인할 것 탭 위: 받을 수 있는 번역이 있으면 [번역 받기], 없으면 빈 안내
            float y0 = 0f;
            int getCount = 0;
            if (tab == TabTodo) foreach (var row in view.Rows(CheckGroup.Todo)) if (row.Kind == "get") getCount++;
            int patchRows = showPatches && patches != null ? patches.Count : 0;

            float contentH = (tab == TabTodo ? 34f : 0f) + patchRows * rowH * 2;
            foreach (var l in lines) contentH += l.Value == null ? headH : rowH;
            var viewRect = new Rect(0f, 0f, outer.width - 16f, Mathf.Max(contentH + 4f, outer.height));

            Widgets.BeginScrollView(outer, ref scroll, viewRect);
            float y = y0;

            if (tab == TabTodo)
            {
                GUI.color = new Color(0.8f, 0.8f, 0.8f);
                string hint = view.Count(CheckGroup.Todo) == 0 ? "ModlangCheckTodoEmpty".Translate().ToString() : "ModlangCheckTodoHint".Translate().ToString();
                Widgets.Label(new Rect(0f, y + 4f, viewRect.width - (getCount > 0 ? 170f : 0f), 28f), hint);
                GUI.color = Color.white;
                if (getCount > 0 && Widgets.ButtonText(new Rect(viewRect.width - 164f, y, 164f, 28f), "ModlangCheckGetButton".Translate(getCount)))
                {
                    Close();
                    PackInstaller.Start();
                }
                y += 34f;
            }

            for (int i = 0; i < patchRows; i++)
            {
                var p = patches[i];
                string pair = string.Join(" + ", (p.Names.Count > 0 ? p.Names : p.Pids).ToArray());
                if (p.Experimental) pair += "  [" + "ModlangCompatExperimentalTag".Translate() + "]";
                string date = p.VerifiedAt != null && p.VerifiedAt.Length >= 10 ? p.VerifiedAt.Substring(0, 10) : (p.VerifiedAt ?? "");
                Widgets.Label(new Rect(0f, y, viewRect.width, rowH), pair);
                y += rowH;
                var r2 = new Rect(16f, y, viewRect.width - 16f, rowH);
                GUI.color = new Color(0.8f, 0.8f, 0.8f);
                Widgets.Label(r2, KindText(p.Kind) + " · " + "ModlangCompatVerified".Translate(date));
                GUI.color = Color.white;
                TooltipHandler.TipRegion(r2, p.Summary ?? "");
                y += rowH;
            }

            bool alt = false;
            foreach (var l in lines)
            {
                if (l.Value == null)
                {
                    GUI.color = new Color(0.85f, 0.85f, 0.6f);
                    Widgets.Label(new Rect(0f, y + 6f, viewRect.width, headH - 6f), l.Key);
                    GUI.color = Color.white;
                    y += headH;
                    alt = false;
                    continue;
                }
                DrawRow(new Rect(0f, y, viewRect.width, rowH), l.Value, alt);
                alt = !alt;
                y += rowH;
            }
            Widgets.EndScrollView();
        }

        static void DrawRow(Rect r, CheckRow row, bool alt)
        {
            const float detailsW = 80f;
            if (alt) Widgets.DrawBoxSolid(r, new Color(1f, 1f, 1f, 0.03f));
            // adult 모드는 웹사이트에 페이지가 없어 [자세히] 버튼을 숨긴다(결정 0010).
            bool hasSlug = !string.IsNullOrEmpty(row.Slug) && !row.Adult && row.Group != CheckGroup.Modlang;
            float labelW = hasSlug ? r.width - detailsW - 6f : r.width;
            const float kindW = 230f;

            var nameRect = new Rect(r.x + 4f, r.y + 3f, labelW - kindW - 8f, r.height - 3f);
            Text.WordWrap = false;
            Widgets.Label(nameRect, row.Name);
            if (Text.CalcSize(row.Name).x > nameRect.width) TooltipHandler.TipRegion(nameRect, row.Name + " (" + row.PackageId + ")");
            else TooltipHandler.TipRegion(nameRect, row.PackageId);

            var kindRect = new Rect(r.x + labelW - kindW, r.y + 3f, kindW, r.height - 3f);
            GUI.color = KindColor(row);
            Widgets.Label(kindRect, ("ModlangCheckKind_" + row.Kind).Translate());
            GUI.color = Color.white;
            Text.WordWrap = true;
            // 배포를 막은 이유(라이선스·번역 금지 — 서버가 요청 언어로 준 문장)
            if (!string.IsNullOrEmpty(row.Reason)) TooltipHandler.TipRegion(kindRect, row.Reason);

            if (hasSlug)
            {
                var btnRect = new Rect(r.xMax - detailsW, r.y + 1f, detailsW, r.height - 4f);
                if (Widgets.ButtonText(btnRect, "ModlangDetails".Translate()))
                    ModlangLinks.Open(ModlangLinks.SlugPath(row.Slug));
            }
        }

        static Color KindColor(CheckRow row)
        {
            switch (row.Group)
            {
                case CheckGroup.Todo: return row.Kind == "get" ? new Color(0.6f, 0.9f, 1f) : new Color(1f, 0.85f, 0.5f);
                case CheckGroup.Translated: return new Color(0.6f, 0.95f, 0.6f);
                default: return new Color(0.8f, 0.8f, 0.8f);
            }
        }

        static string KindText(string kind)
        {
            switch (kind)
            {
                case "override": return "ModlangCompatKind_override".Translate();
                case "missing_parent": return "ModlangCompatKind_missing_parent".Translate();
                case "missing_type": return "ModlangCompatKind_missing_type".Translate();
                case "ce_support": return "ModlangCompatKind_ce_support".Translate();
                default: return "ModlangCompatKind_other".Translate();
            }
        }
    }
}
