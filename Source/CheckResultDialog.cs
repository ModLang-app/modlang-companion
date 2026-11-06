using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace ModlangCompanion
{
    /// 서버 응답으로 받은 항목을 스크롤 리스트로 보여주는 결과 창.
    public class Dialog_ModlangCheckResult : Window
    {
        readonly List<Dictionary<string, string>> items;
        Vector2 scroll;

        public Dialog_ModlangCheckResult(List<Dictionary<string, string>> items)
        {
            this.items = items ?? new List<Dictionary<string, string>>();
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
            var outRect = new Rect(0f, top, inRect.width, inRect.height - top - 5f);
            float contentH = rowH * items.Count + 4f;
            if (contentH < outRect.height) contentH = outRect.height;
            var viewRect = new Rect(0f, 0f, inRect.width - 20f, contentH);

            Widgets.BeginScrollView(outRect, ref scroll, viewRect);
            float y = 0f;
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

                Widgets.Label(new Rect(0f, y, labelW, rowH), name + " — " + status);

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
                case "none": return "ModlangKorean_none".Translate();
                case "notext": return "ModlangKorean_notext".Translate();
                case "pending": return "ModlangKorean_pending".Translate();
                case "unchecked": return "ModlangKorean_unchecked".Translate();
                default: return "ModlangKorean_unknown".Translate();
            }
        }
    }
}
