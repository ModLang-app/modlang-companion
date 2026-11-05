using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace ModlangCompanion
{
    /// 로그 분석 결과 — 로드 상태/요약과 메시지 그룹, 의심 모드 목록을 보여준다.
    public class Dialog_ModlangLogResult : Window
    {
        readonly Dictionary<string, object> data;
        Vector2 scroll;

        public Dialog_ModlangLogResult(Dictionary<string, object> data)
        {
            this.data = data;
            doCloseX = true;
            absorbInputAroundWindow = true;
            forcePause = true;
        }

        public override Vector2 InitialSize => new Vector2(860f, 680f);

        public override void DoWindowContents(Rect inRect)
        {
            const float btnH = 40f;

            float width = inRect.width;
            float y = 0f;

            Widgets.Label(new Rect(0f, y, width, 30f), "ModlangLogResultTitle".Translate());
            y += 34f;

            string summary = GetString(data, "summary") ?? "";
            float summaryH = Text.CalcHeight(summary, width);
            Widgets.Label(new Rect(0f, y, width, summaryH), summary);
            y += summaryH + 6f;

            string status = BuildStatus();
            float statusH = Text.CalcHeight(status, width);
            Widgets.Label(new Rect(0f, y, width, statusH), status);
            y += statusH + 10f;

            var outRect = new Rect(0f, y, width, Mathf.Max(inRect.height - y - btnH - 10f, 60f));
            var viewRect = new Rect(0f, 0f, width - 20f, 0f);

            float contentH = LayoutGroups(viewRect, viewRect.width, false);
            if (contentH < outRect.height) contentH = outRect.height;
            viewRect.height = contentH;

            Widgets.BeginScrollView(outRect, ref scroll, viewRect);
            LayoutGroups(viewRect, viewRect.width, true);
            Widgets.EndScrollView();

            float btnW = 220f;
            var webRect = new Rect(width / 2f - btnW / 2f, inRect.height - btnH, btnW, btnH);
            if (Widgets.ButtonText(webRect, "ModlangLogOpenWeb".Translate()))
            {
                ModlangLinks.Open("/rimworld/log");
            }
        }

        string BuildStatus()
        {
            string s = GetBool(data, "load_complete")
                ? "ModlangLogLoadComplete".Translate()
                : "ModlangLogLoadIncomplete".Translate();

            double? sec = GetDouble(data, "load_seconds");
            if (sec.HasValue)
                s += " " + "ModlangLogLoadSeconds".Translate(sec.Value.ToString("0.0"));

            return s;
        }

        /// 그룹 목록을 배치한다. draw=false면 높이만 계산하고, true면 실제로 그린다.
        float LayoutGroups(Rect viewRect, float width, bool draw)
        {
            float y = 0f;

            var groups = GetList(data, "groups");
            if (groups == null || groups.Count == 0)
            {
                const float rowH = 24f;
                if (draw) Widgets.Label(new Rect(0f, y, width, rowH), "ModlangLogNoErrors".Translate());
                return y + rowH;
            }

            for (int gi = 0; gi < groups.Count; gi++)
            {
                var g = AsDict(groups[gi]);
                if (g == null) continue;

                string message = GetString(g, "message") ?? "";
                int count = GetInt(g, "count");

                bool truncated = message.Length > 300;
                string display = truncated ? message.Substring(0, 300) + "…" : message;
                string header = display + "  " + "ModlangLogTimes".Translate(count);

                float headerH = Text.CalcHeight(header, width);
                var headerRect = new Rect(0f, y, width, headerH);

                if (draw)
                {
                    Widgets.Label(headerRect, header);
                    if (truncated) TooltipHandler.TipRegion(headerRect, message);
                }
                y += headerH + 2f;

                var suspects = GetList(g, "suspects");
                if (suspects != null)
                {
                    const float btnW = 140f;
                    const float btnH = 24f;

                    for (int si = 0; si < suspects.Count; si++)
                    {
                        var s = AsDict(suspects[si]);
                        if (s == null) continue;

                        string name = GetString(s, "name") ?? "";
                        string pid = GetString(s, "package_id") ?? "";
                        string advice = GetString(s, "advice") ?? "";
                        string slug = GetString(s, "slug");

                        string line = name;
                        if (!string.IsNullOrEmpty(pid)) line += " (" + pid + ")";
                        if (!string.IsNullOrEmpty(advice)) line += " — " + advice;

                        bool hasSlug = !string.IsNullOrEmpty(slug);
                        float textW = hasSlug ? width - btnW - 8f : width;
                        float textH = Text.CalcHeight(line, textW);
                        float rowH = Mathf.Max(textH, hasSlug ? btnH : 0f);

                        if (draw)
                        {
                            Widgets.Label(new Rect(0f, y, textW, textH), line);
                            if (hasSlug)
                            {
                                if (Widgets.ButtonText(new Rect(width - btnW, y, btnW, btnH), "ModlangLogSeeInDict".Translate()))
                                    ModlangLinks.Open(ModlangLinks.SlugPath(slug));
                            }
                        }
                        y += rowH + 2f;
                    }
                }

                y += 8f;
            }

            return y;
        }

        static Dictionary<string, object> AsDict(object o)
        {
            return o as Dictionary<string, object>;
        }

        static string GetString(Dictionary<string, object> d, string key)
        {
            if (d == null) return null;
            object v;
            if (!d.TryGetValue(key, out v) || v == null) return null;
            return v as string;
        }

        static List<object> GetList(Dictionary<string, object> d, string key)
        {
            if (d == null) return null;
            object v;
            if (!d.TryGetValue(key, out v) || v == null) return null;
            return v as List<object>;
        }

        static bool GetBool(Dictionary<string, object> d, string key)
        {
            if (d == null) return false;
            object v;
            if (!d.TryGetValue(key, out v) || v == null) return false;
            if (v is bool) return (bool)v;
            bool b;
            if (bool.TryParse(v.ToString(), out b)) return b;
            return false;
        }

        static int GetInt(Dictionary<string, object> d, string key)
        {
            if (d == null) return 0;
            object v;
            if (!d.TryGetValue(key, out v) || v == null) return 0;
            if (v is double) return (int)(double)v;
            if (v is int) return (int)v;
            if (v is long) return (int)(long)v;
            int n;
            if (int.TryParse(v.ToString(), out n)) return n;
            return 0;
        }

        static double? GetDouble(Dictionary<string, object> d, string key)
        {
            if (d == null) return null;
            object v;
            if (!d.TryGetValue(key, out v) || v == null) return null;
            if (v is double) return (double)v;
            if (v is int) return (double)(int)v;
            if (v is long) return (double)(long)v;
            double x;
            if (double.TryParse(v.ToString(), out x)) return x;
            return null;
        }
    }
}
