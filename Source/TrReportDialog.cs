using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using UnityEngine.Networking;
using Verse;

namespace ModlangCompanion
{
    /// 「이 문장 신고」 창 열기 — 동의 게이트를 먼저 거친다.
    public static class TrReportFlow
    {
        public static void Open()
        {
            if (!ModlangConsent.Ensure()) return;
            Find.WindowStack.Add(new Dialog_ModlangTrReport());
        }
    }

    /// 번역팩 문장 하나를 골라 신고한다. 찾기는 이 PC 안에서만, 전송 본문은 로그에 남기지 않는다.
    public class Dialog_ModlangTrReport : Window
    {
        const string QueryControl = "ModlangTrQuery";
        const float RowH = 58f;
        const float BtnH = 40f;
        const float BtnW = 180f;

        string query = "";
        List<TrEntry> entries;                       // 첫 찾기 때 한 번만 모은다.
        List<TrMatch> results = new List<TrMatch>();
        string statusKey;
        int statusCount;
        TrEntry selected;
        string kind = "";
        string suggestion = "";
        string note = "";

        // 창을 열 때마다 false에서 시작하며 어디에도 저장되지 않는다(일반 동의와 별개).
        bool consent;
        bool sending;

        Vector2 scroll;

        public Dialog_ModlangTrReport()
        {
            doCloseX = true;
            absorbInputAroundWindow = true;
            forcePause = true;
        }

        public override Vector2 InitialSize => new Vector2(860f, 720f);

        public override void DoWindowContents(Rect inRect)
        {
            var savedFont = Text.Font;
            Color savedColor = GUI.color;
            try
            {
                float width = inRect.width;
                float y = 0f;

                Text.Font = GameFont.Medium;
                Widgets.Label(new Rect(0f, y, width, 30f), "ModlangTrTitle".Translate());
                Text.Font = GameFont.Small;
                y += 34f;

                string intro = "ModlangTrIntro".Translate();
                float introH = Text.CalcHeight(intro, width);
                Widgets.Label(new Rect(0f, y, width, introH), intro);
                y += introH + 8f;

                // 찾기 줄
                GUI.SetNextControlName(QueryControl);
                string typed = Widgets.TextField(new Rect(0f, y, width - 120f, 30f), query ?? "");
                if (typed != null && typed.Length > 300) typed = typed.Substring(0, 300);
                query = typed ?? "";

                if (Widgets.ButtonText(new Rect(width - 110f, y, 110f, 30f), "ModlangTrSearch".Translate()))
                {
                    DoSearch();
                }
                y += 34f;

                Event ev = Event.current;
                // 찾기 칸에 글자 입력 중일 때만 Enter 로 찾는다(덧붙일 말 칸의 줄바꿈은 그대로).
                if (ev != null && ev.type == EventType.KeyDown && GUI.GetNameOfFocusedControl() == QueryControl &&
                    (ev.keyCode == KeyCode.Return || ev.keyCode == KeyCode.KeypadEnter))
                {
                    ev.Use();
                    DoSearch();
                }

                // 상태 줄
                if (statusKey == "ModlangTrResults")
                    Widgets.Label(new Rect(0f, y, width, 22f), "ModlangTrResults".Translate(statusCount));
                else if (statusKey != null)
                    Widgets.Label(new Rect(0f, y, width, 22f), statusKey.Translate());
                y += 26f;

                // 결과 목록
                float listH = selected == null ? inRect.height - y - BtnH - 20f : 170f;
                listH = Mathf.Max(listH, 80f);
                var outRect = new Rect(0f, y, width, listH);
                y += listH + 6f;

                var viewRect = new Rect(0f, 0f, width - 20f, Mathf.Max(results.Count * RowH, outRect.height));
                Widgets.BeginScrollView(outRect, ref scroll, viewRect);

                float ry = 0f;
                for (int i = 0; i < results.Count; i++)
                {
                    TrMatch m = results[i];
                    if (m == null || m.Entry == null) continue;
                    TrEntry entry = m.Entry;

                    var row = new Rect(0f, ry, viewRect.width, RowH);
                    if (entry == selected) Widgets.DrawHighlight(row);
                    else Widgets.DrawHighlightIfMouseover(row);

                    Text.Font = GameFont.Tiny;
                    Widgets.Label(new Rect(row.x + 4f, row.y + 2f, row.width - 8f, 18f),
                        (entry.ModName ?? "") + " · " + (entry.Key ?? ""));

                    Text.Font = GameFont.Small;
                    Widgets.Label(new Rect(row.x + 4f, row.y + 20f, row.width - 8f, 22f), entry.Korean ?? "");

                    if (!string.IsNullOrEmpty(entry.English))
                    {
                        Text.Font = GameFont.Tiny;
                        GUI.color = new Color(0.7f, 0.7f, 0.7f, savedColor.a);
                        Widgets.Label(new Rect(row.x + 4f, row.y + 40f, row.width - 8f, 18f),
                            "ModlangTrEnglish".Translate(entry.English));
                        GUI.color = savedColor;
                    }
                    Text.Font = GameFont.Small;

                    if (Widgets.ButtonInvisible(row)) selected = entry;
                    ry += RowH;
                }

                Widgets.EndScrollView();

                // 고른 문장 상세
                if (selected != null)
                {
                    Widgets.Label(new Rect(0f, y, width, 22f),
                        "ModlangTrSelected".Translate(selected.ModName ?? "", selected.Key ?? ""));
                    y += 26f;

                    Widgets.Label(new Rect(0f, y, width - 240f, 24f), "ModlangTrKindLabel".Translate());
                    string kindLabel = string.IsNullOrEmpty(kind)
                        ? "ModlangTrKindChoose".Translate()
                        : TrReportLogic.KindLabelKey(kind).Translate();
                    if (Widgets.ButtonText(new Rect(width - 220f, y, 220f, 24f), kindLabel))
                    {
                        OpenKindMenu();
                    }
                    y += 30f;

                    Widgets.Label(new Rect(0f, y, width, 22f), "ModlangTrSuggest".Translate());
                    y += 24f;
                    string sug = Widgets.TextArea(new Rect(0f, y, width, 48f), suggestion ?? "");
                    if (sug != null && sug.Length > TrReportLogic.MaxSuggest) sug = sug.Substring(0, TrReportLogic.MaxSuggest);
                    suggestion = sug ?? "";
                    y += 52f;

                    Widgets.Label(new Rect(0f, y, width, 22f), "ModlangTrNote".Translate());
                    y += 24f;
                    string nt = Widgets.TextArea(new Rect(0f, y, width, 60f), note ?? "");
                    if (nt != null && nt.Length > TrReportLogic.MaxNote) nt = nt.Substring(0, TrReportLogic.MaxNote);
                    note = nt ?? "";
                    y += 64f;

                    Text.Font = GameFont.Tiny;
                    string what = "ModlangTrWhat".Translate();
                    float whatH = Text.CalcHeight(what, width);
                    Widgets.Label(new Rect(0f, y, width, whatH), what);
                    Text.Font = GameFont.Small;
                    y += whatH + 6f;

                    Widgets.CheckboxLabeled(new Rect(0f, y, width, 28f), "ModlangReportConsentCheck".Translate(), ref consent);
                }

                // 아래 단추
                float baseY = inRect.height - BtnH;
                var sendRect = new Rect(width / 2f - BtnW - 10f, baseY, BtnW, BtnH);
                var cancelRect = new Rect(width / 2f + 10f, baseY, BtnW, BtnH);

                bool canSend = selected != null && consent && !sending && !string.IsNullOrEmpty(kind);
                if (!canSend) GUI.color = new Color(1f, 1f, 1f, 0.4f);
                if (Widgets.ButtonText(sendRect, "ModlangTrSend".Translate()) && canSend)
                {
                    Send();
                }
                GUI.color = savedColor;

                if (Widgets.ButtonText(cancelRect, "ModlangLogCancel".Translate()))
                {
                    Close();
                }
            }
            finally
            {
                Text.Font = savedFont;
                GUI.color = savedColor;
            }
        }

        void OpenKindMenu()
        {
            var options = new List<FloatMenuOption>();
            foreach (string k in TrReportLogic.Kinds)
            {
                string chosen = k;
                options.Add(new FloatMenuOption(TrReportLogic.KindLabelKey(k).Translate(), delegate { kind = chosen; }));
            }
            Find.WindowStack.Add(new FloatMenu(options));
        }

        void DoSearch()
        {
            if (entries == null) entries = TrReportCollect.Collect();

            selected = null;
            scroll = Vector2.zero;

            if (entries.Count == 0)
            {
                results.Clear();
                statusKey = "ModlangTrNoPack";
                return;
            }

            if (TrReportLogic.NormalizeForSearch(query).Length < TrReportLogic.MinQuery)
            {
                results.Clear();
                statusKey = "ModlangTrTooShort";
                return;
            }

            results = TrReportLogic.Search(entries, query);
            statusKey = results.Count == 0 ? "ModlangTrNoMatch" : "ModlangTrResults";
            statusCount = results.Count;
        }

        void Send()
        {
            if (!ModlangConsent.Ensure()) return;

            string err = TrReportLogic.Validate(kind, suggestion, note);
            if (err != null)
            {
                Messages.Message(err.Translate(), MessageTypeDefOf.RejectInput, false);
                return;
            }

            string payload = TrReportLogic.BuildPayload(selected, kind, suggestion, note, VersionControl.CurrentVersionStringWithRev);
            if (payload == null)
            {
                Messages.Message("ModlangTrFailed".Translate(), MessageTypeDefOf.RejectInput, false);
                return;
            }

            sending = true;
            try
            {
                ModlangRequests.Post(TrReportLogic.Path, payload, OnResponse, 30);
            }
            catch
            {
                sending = false;
                Messages.Message("ModlangTrFailed".Translate(), MessageTypeDefOf.RejectInput, false);
            }
        }

        void OnResponse(UnityWebRequest req)
        {
            long code = req == null
                ? 0
                : (req.result == UnityWebRequest.Result.Success ? 200 : req.responseCode);

            string key = TrReportLogic.ResponseMessageKey(code);
            if (key == "ModlangTrThanks")
            {
                Messages.Message(key.Translate(), MessageTypeDefOf.PositiveEvent, false);
                Close();
                return;
            }

            Messages.Message(key.Translate(), MessageTypeDefOf.RejectInput, false);
            sending = false;
        }
    }
}
