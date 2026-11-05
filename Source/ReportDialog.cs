using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using UnityEngine.Networking;
using Verse;

namespace ModlangCompanion
{
    /// 선택 제보 — 동의 체크 후 현재 분석 결과(JSON)만 전송한다. JSON 본문은 로그에 남기지 않는다.
    public class Dialog_ModlangReport : Window
    {
        readonly string json;
        Vector2 scroll;

        // 이 다이얼로그 생성 시마다 false에서 시작하며 어디에도 저장되지 않는다(일반 동의와 별개).
        bool consent;
        bool sending;

        public Dialog_ModlangReport(Dictionary<string, object> analysis)
        {
            json = UserReport.BuildSubmission(analysis, ModlangRequests.ActivePackageIds(), VersionControl.CurrentVersionStringWithRev) ?? "";
            doCloseX = true;
            absorbInputAroundWindow = true;
            forcePause = true;
        }

        public override Vector2 InitialSize => new Vector2(800f, 680f);

        public override void DoWindowContents(Rect inRect)
        {
            var savedFont = Text.Font;
            try
            {
                const float btnH = 40f;
                float width = inRect.width;
                float y = 0f;

                Text.Font = GameFont.Medium;
                Widgets.Label(new Rect(0f, y, width, 30f), "ModlangReportTitle".Translate());
                Text.Font = GameFont.Small;
                y += 34f;

                string[] paragraphs = { "ModlangReportWhat", "ModlangReportNot", "ModlangReportKeep" };
                foreach (var key in paragraphs)
                {
                    string text = key.Translate();
                    float h = Text.CalcHeight(text, width);
                    Widgets.Label(new Rect(0f, y, width, h), text);
                    y += h + 8f;
                }

                Widgets.Label(new Rect(0f, y, width, 22f), "ModlangReportPreview".Translate());
                y += 26f;

                const float consentH = 30f;
                float listH = Mathf.Max(inRect.height - y - consentH - btnH - 30f, 60f);
                var outRect = new Rect(0f, y, width, listH);
                y += listH + 6f;

                Text.Font = GameFont.Tiny;
                float textH = Mathf.Max(Text.CalcHeight(json, width - 20f), 0f);
                float contentH = Mathf.Max(textH, outRect.height);
                var viewRect = new Rect(0f, 0f, width - 20f, contentH);

                Widgets.BeginScrollView(outRect, ref scroll, viewRect);
                Widgets.Label(new Rect(0f, 0f, viewRect.width, textH), json);
                Widgets.EndScrollView();
                Text.Font = GameFont.Small;

                Widgets.CheckboxLabeled(new Rect(0f, y, width, 28f), "ModlangReportConsentCheck".Translate(), ref consent);
                y += 32f;

                float btnW = 180f;
                float baseY = inRect.height - btnH;
                var sendRect = new Rect(width / 2f - btnW - 10f, baseY, btnW, btnH);
                var cancelRect = new Rect(width / 2f + 10f, baseY, btnW, btnH);

                bool canSend = consent && !sending;
                Color savedColor = GUI.color;
                if (!canSend) GUI.color = new Color(1f, 1f, 1f, 0.4f);
                if (Widgets.ButtonText(sendRect, "ModlangReportSend".Translate()) && canSend)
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
            }
        }

        void Send()
        {
            string err = UserReport.Validate(json);
            if (err != null)
            {
                Messages.Message("ModlangReportFailed".Translate(), MessageTypeDefOf.RejectInput, false);
                return;
            }

            sending = true;
            try
            {
                ModlangRequests.Post("/v1/reports", json, OnResponse, 30);
            }
            catch
            {
                sending = false;
                Messages.Message("ModlangReportFailed".Translate(), MessageTypeDefOf.RejectInput, false);
            }
        }

        void OnResponse(UnityWebRequest req)
        {
            if (req != null && req.result == UnityWebRequest.Result.Success)
            {
                Messages.Message("ModlangReportThanks".Translate(), MessageTypeDefOf.PositiveEvent, false);
                Close();
                return;
            }

            if (req != null && req.responseCode == 429)
                Messages.Message("ModlangReportLimit".Translate(), MessageTypeDefOf.RejectInput, false);
            else
                Messages.Message("ModlangReportFailed".Translate(), MessageTypeDefOf.RejectInput, false);

            sending = false;
        }
    }
}
