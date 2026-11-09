using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace ModlangCompanion
{
    /// 서버 응답으로 받은 항목을 스크롤 리스트로 보여주는 결과 창.
    public class Dialog_ModlangCheckResult : Window
    {
        readonly List<Dictionary<string, string>> items;
        readonly List<CompatPatchInfo> patches;      // null = 목록을 받지 못함
        readonly List<CompatPatchInfo> installedPatches;
        readonly int withdrawnCount;  // 설치된 번역팩에 들었는데 배포가 멈춘 모드 수(결정 0042)
        bool showPatches;
        Vector2 scroll;

        public Dialog_ModlangCheckResult(List<Dictionary<string, string>> items, List<CompatPatchInfo> patches = null)
        {
            this.items = items ?? new List<Dictionary<string, string>>();
            this.patches = patches;
            installedPatches = CompatPatchInstaller.Installed(GenFilePaths.ModsFolderPath);
            try { withdrawnCount = PackInstaller.WithdrawnInInstalledPack(this.items).Count; }
            catch (System.Exception) { withdrawnCount = 0; }
            doCloseX = true;
            absorbInputAroundWindow = true;
            forcePause = true;
        }

        public override Vector2 InitialSize => new Vector2(700f, 600f);

        public override void DoWindowContents(Rect inRect)
        {
            var counts = new Dictionary<string, int>();
            for (int i = 0; i < items.Count; i++)
            {
                string s = GetStatus(items[i]);
                int c;
                counts.TryGetValue(s, out c);
                counts[s] = c + 1;
            }

            Widgets.Label(new Rect(0f, 0f, inRect.width, 32f), "ModlangCheckResultTitle".Translate());

            string header = "";
            foreach (var kv in counts)
            {
                if (header.Length > 0) header += "  ·  ";
                header += TranslateStatus(kv.Key) + ": " + kv.Value;
            }
            Widgets.Label(new Rect(0f, 36f, inRect.width, 28f), header);

            const float rowH = 28f;
            const float detailsW = 80f;
            float top = 70f;

            // --- 배포를 멈춘 번역(설치된 팩 안) — 파일은 그대로, 다음 [번역 받기] 때 빠진다 ---
            if (withdrawnCount > 0)
            {
                GUI.color = new Color(1f, 0.85f, 0.5f);
                Widgets.Label(new Rect(0f, top, inRect.width, 44f), "ModlangPackWithdrawnInCheck".Translate(withdrawnCount));
                GUI.color = Color.white;
                top += 46f;
            }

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
            int patchRows = showPatches && patches != null ? patches.Count : 0;

            var outRect = new Rect(0f, top, inRect.width, inRect.height - top - 5f);
            float contentH = rowH * (items.Count + patchRows * 2) + 4f;
            if (contentH < outRect.height) contentH = outRect.height;
            var viewRect = new Rect(0f, 0f, inRect.width - 20f, contentH);

            Widgets.BeginScrollView(outRect, ref scroll, viewRect);
            float y = 0f;
            for (int i = 0; i < patchRows; i++)
            {
                var p = patches[i];
                string pair = string.Join(" + ", (p.Names.Count > 0 ? p.Names : p.Pids).ToArray());
                if (p.Experimental) pair += "  [" + "ModlangCompatExperimentalTag".Translate() + "]";
                string date = p.VerifiedAt != null && p.VerifiedAt.Length >= 10 ? p.VerifiedAt.Substring(0, 10) : (p.VerifiedAt ?? "");
                var r1 = new Rect(0f, y, viewRect.width, rowH);
                Widgets.Label(r1, pair);
                y += rowH;
                var r2 = new Rect(16f, y, viewRect.width - 16f, rowH);
                GUI.color = new Color(0.8f, 0.8f, 0.8f);
                Widgets.Label(r2, KindText(p.Kind) + " · " + "ModlangCompatVerified".Translate(date));
                GUI.color = Color.white;
                TooltipHandler.TipRegion(r2, p.Summary ?? "");
                y += rowH;
            }
            for (int i = 0; i < items.Count; i++)
            {
                var it = items[i];
                string name;
                if (!it.TryGetValue("name", out name) || string.IsNullOrEmpty(name))
                {
                    if (!it.TryGetValue("package_id", out name) || name == null) name = "?";
                }
                string status = TranslateStatus(GetStatus(it));

                string slug;
                // adult 모드는 웹사이트에 페이지가 없어 [자세히] 버튼을 숨긴다. slug는 PackInstaller 다운로드에 계속 쓰인다.
                string adult;
                bool hasSlug = it.TryGetValue("slug", out slug) && !string.IsNullOrEmpty(slug)
                               && !(it.TryGetValue("adult", out adult) && adult == "true");
                float labelW = hasSlug ? viewRect.width - detailsW - 6f : viewRect.width;

                var rowRect = new Rect(0f, y, labelW, rowH);
                Widgets.Label(rowRect, name + " — " + status);
                // 배포를 막은 이유(라이선스·번역 금지 — 서버가 요청 언어로 준 문장)
                string why;
                if (it.TryGetValue("withheld_reason", out why) && !string.IsNullOrEmpty(why))
                    TooltipHandler.TipRegion(rowRect, why);

                if (hasSlug)
                {
                    var btnRect = new Rect(viewRect.width - detailsW, y, detailsW, rowH - 4f);
                    if (Widgets.ButtonText(btnRect, "ModlangDetails".Translate()))
                    {
                        ModlangLinks.Open(ModlangLinks.SlugPath(slug));
                    }
                }

                y += rowH;
            }
            Widgets.EndScrollView();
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

        static string GetStatus(Dictionary<string, string> it)
        {
            string v;
            if (it.TryGetValue("status", out v) && v != null) return v;
            if (it.TryGetValue("korean", out v) && v != null) return v;
            if (it.TryGetValue("korean_status", out v) && v != null) return v;
            return "unknown";
        }

        static string TranslateStatus(string s)
        {
            switch (s)
            {
                case "builtin": return "ModlangKorean_builtin".Translate();
                case "published": return "ModlangKorean_published".Translate();
                case "notice": return "ModlangKorean_notice".Translate();
                case "personal": return "ModlangKorean_personal".Translate();
                case "forbidden": return "ModlangKorean_forbidden".Translate();
                case "external": return "ModlangKorean_external".Translate();
                case "none": return "ModlangKorean_none".Translate();
                case "notext": return "ModlangKorean_notext".Translate();
                case "pending": return "ModlangKorean_pending".Translate();
                case "unchecked": return "ModlangKorean_unchecked".Translate();
                default: return "ModlangKorean_unknown".Translate();
            }
        }
    }
}
