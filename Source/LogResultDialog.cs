using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace ModlangCompanion
{
    /// 로그 분석 결과 — 판정/요약, 해야 할 일, 메시지 그룹(심각도별), 의심 모드 목록을 보여준다.
    public class Dialog_ModlangLogResult : Window
    {
        readonly Dictionary<string, object> data;
        readonly List<string> suspectIds;
        Vector2 scroll;
        bool showIgnored;

        static readonly Color VerdictFailColor = new Color(0.85f, 0.25f, 0.25f);
        static readonly Color VerdictWarnColor = new Color(0.9f, 0.75f, 0.2f);
        static readonly Color VerdictOkColor = new Color(0.35f, 0.75f, 0.35f);
        static readonly Color MutedColor = new Color(0.7f, 0.7f, 0.7f);

        static readonly string[] SectionSeverities = { "fatal", "check", "ignore" };
        static readonly string[] SectionHeadings = { "ModlangLogSecFatal", "ModlangLogSecCheck", "ModlangLogSecIgnore" };

        public Dialog_ModlangLogResult(Dictionary<string, object> data)
        {
            this.data = data;
            doCloseX = true;
            absorbInputAroundWindow = true;
            forcePause = true;
            suspectIds = CollectSuspectIds();
        }

        List<string> CollectSuspectIds()
        {
            var result = new List<string>();
            try
            {
                var groups = GetList(data, "groups");
                if (groups == null) return result;
                foreach (var gObj in groups)
                {
                    var g = AsDict(gObj);
                    if (g == null) continue;
                    string sev = GetString(g, "severity");
                    if (sev == "ignore") continue;

                    var suspects = GetList(g, "suspects");
                    if (suspects == null) continue;
                    foreach (var sObj in suspects)
                    {
                        var s = AsDict(sObj);
                        if (s == null) continue;
                        string pid = GetString(s, "package_id");
                        if (string.IsNullOrEmpty(pid)) continue;
                        // 「patch」 근거는 그 경로에 패치를 건 모드일 뿐 원인이라는 뜻이 아니다(API.md) — 끄기 후보에서 뺀다.
                        if (GetString(s, "evidence") == "patch") continue;
                        pid = pid.ToLowerInvariant();
                        if (!result.Contains(pid)) result.Add(pid);
                    }
                }
            }
            catch { }
            return result;
        }

        public override Vector2 InitialSize => new Vector2(860f, 680f);

        public override void DoWindowContents(Rect inRect)
        {
            const float btnH = 40f;

            GameFont savedFont = Text.Font;
            Text.Font = GameFont.Small;

            try
            {
                float width = inRect.width;
                float y = 0f;

                Widgets.Label(new Rect(0f, y, width, 30f), "ModlangLogResultTitle".Translate());
                y += 34f;

                string verdict = GetString(data, "verdict");
                if (verdict != null) verdict = verdict.Trim().ToLower();
                bool hasVerdict = !string.IsNullOrEmpty(verdict);

                string summary = GetString(data, "summary");
                string evidence = GetString(data, "evidence");

                // 판정 줄 — verdict가 없으면 예전처럼 로드 상태 줄로 대체한다.
                string mainLine = hasVerdict ? (summary ?? "") : BuildStatus();
                Color? mainColor = null;
                if (hasVerdict)
                {
                    if (verdict == "fail") mainColor = VerdictFailColor;
                    else if (verdict == "warn") mainColor = VerdictWarnColor;
                    else if (verdict == "ok") mainColor = VerdictOkColor;
                }

                if (!string.IsNullOrEmpty(mainLine))
                {
                    float mainH = Text.CalcHeight(mainLine, width);
                    if (mainColor.HasValue)
                    {
                        Color oldColor = GUI.color;
                        GUI.color = mainColor.Value;
                        Widgets.Label(new Rect(0f, y, width, mainH), mainLine);
                        GUI.color = oldColor;
                    }
                    else
                    {
                        Widgets.Label(new Rect(0f, y, width, mainH), mainLine);
                    }
                    y += mainH + 4f;
                }

                // 근거 줄 — 없으면 예전 로드 상태 줄(단, 위에 이미 상태 줄을 띄운 경우엔 생략).
                string subLine = hasVerdict
                    ? (!string.IsNullOrEmpty(evidence) ? evidence : BuildStatus())
                    : evidence;

                if (!string.IsNullOrEmpty(subLine))
                {
                    float subH = Text.CalcHeight(subLine, width);
                    Color oldColor = GUI.color;
                    GUI.color = MutedColor;
                    Widgets.Label(new Rect(0f, y, width, subH), subLine);
                    GUI.color = oldColor;
                    y += subH + 6f;
                }

                var outRect = new Rect(0f, y, width, Mathf.Max(inRect.height - y - btnH - 10f, 60f));
                var viewRect = new Rect(0f, 0f, width - 20f, 0f);

                float contentH = LayoutBody(viewRect.width, false);
                if (contentH < outRect.height) contentH = outRect.height;
                viewRect.height = contentH;

                Widgets.BeginScrollView(outRect, ref scroll, viewRect);
                LayoutBody(viewRect.width, true);
                Widgets.EndScrollView();

                float btnW = 220f;

                if (suspectIds != null && suspectIds.Count > 0)
                {
                    var dis = new Rect(0f, inRect.height - btnH, 170f, btnH);
                    if (Widgets.ButtonText(dis, Str.T("ModlangMlLogDisableBtn",
                            "의심 모드 끄기(모드 목록)", "Turn off suspects (Mod list)")))
                    {
                        Dialog_ModlangModList.OpenDisabling(suspectIds);
                    }
                }

                if (UserReport.HasReportable(data))
                {
                    var reportRect = new Rect(width / 2f - btnW - 10f, inRect.height - btnH, btnW, btnH);
                    if (Widgets.ButtonText(reportRect, "ModlangLogReportButton".Translate()))
                    {
                        Find.WindowStack.Add(new Dialog_ModlangReport(data));
                    }

                    var webRect = new Rect(width / 2f + 10f, inRect.height - btnH, btnW, btnH);
                    if (Widgets.ButtonText(webRect, "ModlangLogOpenWeb".Translate()))
                    {
                        ModlangLinks.Open("/rimworld/log");
                    }
                }
                else
                {
                    var webRect = new Rect(width / 2f - btnW / 2f, inRect.height - btnH, btnW, btnH);
                    if (Widgets.ButtonText(webRect, "ModlangLogOpenWeb".Translate()))
                    {
                        ModlangLinks.Open("/rimworld/log");
                    }
                }
            }
            finally
            {
                Text.Font = savedFont;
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

        /// 스크롤 본문을 배치한다. draw=false면 높이만 계산하고, true면 실제로 그린다.
        float LayoutBody(float width, bool draw)
        {
            GameFont savedFont = Text.Font;
            float y = 0f;

            try
            {
                Text.Font = GameFont.Small;

                // ── 해야 할 일 ───────────────────────────────────────────
                var steps = GetList(data, "steps");
                int validSteps = 0;
                if (steps != null)
                {
                    for (int i = 0; i < steps.Count; i++)
                    {
                        string st = steps[i] as string;
                        if (!string.IsNullOrEmpty(st)) validSteps++;
                    }
                }

                if (validSteps > 0)
                {
                    y = DrawHeading(y, width, "ModlangLogSteps".Translate(), draw);

                    int n = 0;
                    for (int i = 0; i < steps.Count; i++)
                    {
                        string st = steps[i] as string;
                        if (string.IsNullOrEmpty(st)) continue;
                        n++;

                        string line = n + ". " + st;
                        Text.Font = GameFont.Small;
                        float h = Text.CalcHeight(line, width);
                        if (draw) Widgets.Label(new Rect(0f, y, width, h), line);
                        y += h + 2f;
                    }
                    y += 8f;
                }

                // ── 그룹 ────────────────────────────────────────────────
                var groups = GetList(data, "groups");
                int totalGroups = 0;
                if (groups != null)
                {
                    for (int i = 0; i < groups.Count; i++)
                        if (AsDict(groups[i]) != null) totalGroups++;
                }

                if (totalGroups == 0)
                {
                    if (validSteps == 0)
                    {
                        const float rowH = 24f;
                        Text.Font = GameFont.Small;
                        if (draw) Widgets.Label(new Rect(0f, y, width, rowH), "ModlangLogNoErrors".Translate());
                        y += rowH;
                    }
                    return y;
                }

                bool toggleIgnored = false;

                for (int si = 0; si < SectionSeverities.Length; si++)
                {
                    string sev = SectionSeverities[si];

                    int sectionCount = 0;
                    for (int i = 0; i < groups.Count; i++)
                    {
                        var g = AsDict(groups[i]);
                        if (g == null) continue;
                        if (SeverityOf(g) == sev) sectionCount++;
                    }
                    if (sectionCount == 0) continue;

                    string head = SectionHeadings[si].Translate();
                    head += " (" + sectionCount + ")";
                    y = DrawHeading(y, width, head, draw);

                    bool isIgnore = sev == "ignore";
                    if (isIgnore)
                    {
                        const float toggleW = 320f;
                        const float toggleH = 24f;

                        string label = showIgnored
                            ? "ModlangLogHideIgnored".Translate(sectionCount)
                            : "ModlangLogShowIgnored".Translate(sectionCount);

                        Text.Font = GameFont.Small;
                        if (draw)
                        {
                            if (Widgets.ButtonText(new Rect(0f, y, toggleW, toggleH), label))
                                toggleIgnored = true;
                        }
                        y += toggleH + 6f;

                        if (!showIgnored) continue;
                    }

                    for (int i = 0; i < groups.Count; i++)
                    {
                        var g = AsDict(groups[i]);
                        if (g == null) continue;
                        if (SeverityOf(g) != sev) continue;
                        y = DrawGroup(y, width, g, draw);
                    }
                    y += 8f;
                }

                if (toggleIgnored) showIgnored = !showIgnored;

                return y;
            }
            finally
            {
                Text.Font = savedFont;
            }
        }

        float DrawHeading(float y, float width, string text, bool draw)
        {
            Text.Font = GameFont.Small;
            float h = Mathf.Max(Text.CalcHeight(text, width), 22f);
            if (draw) Widgets.Label(new Rect(0f, y, width, h), text);
            return y + h + 4f;
        }

        float DrawGroup(float y, float width, Dictionary<string, object> g, bool draw)
        {
            string message = GetString(g, "message") ?? "";
            string explain = GetString(g, "explain_ko");
            int count = GetInt(g, "count");

            bool hasExplain = !string.IsNullOrEmpty(explain);

            string main = hasExplain ? explain : message;
            main = main + "  " + "ModlangLogTimes".Translate(count);

            Text.Font = GameFont.Small;
            float mainH = Text.CalcHeight(main, width);
            if (draw) Widgets.Label(new Rect(0f, y, width, mainH), main);
            y += mainH + 2f;

            if (hasExplain && !string.IsNullOrEmpty(message))
            {
                bool truncated = message.Length > 160;
                string display = truncated ? message.Substring(0, 160) + "…" : message;

                Text.Font = GameFont.Tiny;
                float msgH = Text.CalcHeight(display, width);
                if (draw)
                {
                    var msgRect = new Rect(0f, y, width, msgH);
                    Color oldColor = GUI.color;
                    GUI.color = MutedColor;
                    Widgets.Label(msgRect, display);
                    GUI.color = oldColor;
                    TooltipHandler.TipRegion(msgRect, message);
                }
                Text.Font = GameFont.Small;
                y += msgH + 2f;
            }

            var suspects = GetList(g, "suspects");
            if (suspects != null && suspects.Count > 0)
            {
                const float btnW = 140f;
                const float btnH = 24f;

                for (int si = 0; si < suspects.Count; si++)
                {
                    var s = AsDict(suspects[si]);
                    if (s == null) continue;

                    string name = GetString(s, "name") ?? "";
                    string pid = GetString(s, "package_id") ?? "";
                    string slug = GetString(s, "slug");
                    string reason = GetString(s, "reason") ?? "";
                    string advice = GetAdvice(s);
                    bool framework = GetBool(s, "framework");

                    string line = framework
                        ? "ModlangLogFramework".Translate().ToString() + " " + name
                        : name;
                    if (!string.IsNullOrEmpty(pid)) line += " (" + pid + ")";
                    if (!string.IsNullOrEmpty(reason)) line += " — " + reason;
                    if (!string.IsNullOrEmpty(advice)) line += " — " + advice;

                    bool hasSlug = !string.IsNullOrEmpty(slug);
                    float textW = hasSlug ? width - btnW - 8f : width;

                    Text.Font = GameFont.Small;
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
            return y;
        }

        static string SeverityOf(Dictionary<string, object> g)
        {
            string s = GetString(g, "severity");
            if (string.IsNullOrEmpty(s)) return "check";
            s = s.Trim().ToLower();
            if (s == "fatal" || s == "ignore") return s;
            return "check";
        }

        static string GetAdvice(Dictionary<string, object> s)
        {
            if (s == null) return "";
            object v;
            if (!s.TryGetValue("advice", out v) || v == null) return "";

            string str = v as string;
            if (str != null) return str;

            var list = v as List<object>;
            if (list != null)
            {
                var parts = new List<string>();
                for (int i = 0; i < list.Count; i++)
                {
                    string p = list[i] as string;
                    if (!string.IsNullOrEmpty(p)) parts.Add(p);
                }
                return string.Join(" / ", parts.ToArray());
            }

            return v.ToString();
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
