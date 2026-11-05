using UnityEngine;
using Verse;

namespace ModlangCompanion
{
    /// 데이터 전송 동의 창. 동의 전에는 네트워크 호출이 일어나지 않는다.
    public class Dialog_ModlangConsent : Window
    {
        public override Vector2 InitialSize => new Vector2(760f, 620f);

        public Dialog_ModlangConsent()
        {
            doCloseX = true;
            absorbInputAroundWindow = true;
            forcePause = true;
        }

        public override void DoWindowContents(Rect inRect)
        {
            Text.Font = GameFont.Small;

            float w = inRect.width;
            float y = 0f;

            Widgets.Label(new Rect(0f, y, w, 32f), "ModlangConsentTitle".Translate());
            y += 40f;

            Paragraph("ModlangConsentWhat", w, ref y);
            Paragraph("ModlangConsentLog", w, ref y);
            Paragraph("ModlangConsentPersonal", w, ref y);
            Paragraph("ModlangConsentKeep", w, ref y);
            Paragraph("ModlangConsentWithdraw", w, ref y);

            float btnW = 180f;
            float btnH = 40f;
            float baseY = inRect.height - btnH - 5f;
            var agreeRect = new Rect(inRect.width / 2f - btnW - 10f, baseY, btnW, btnH);
            var declineRect = new Rect(inRect.width / 2f + 10f, baseY, btnW, btnH);

            if (Widgets.ButtonText(agreeRect, "ModlangAgree".Translate()))
            {
                var s = CompanionMod.Settings;
                if (s != null)
                {
                    s.consented = true;
                    s.consentVersion = CompanionMod.CONSENT_VERSION;
                }
                if (CompanionMod.Instance != null) CompanionMod.Instance.WriteSettings();
                Close();
            }

            if (Widgets.ButtonText(declineRect, "ModlangDecline".Translate()))
            {
                var s = CompanionMod.Settings;
                if (s != null)
                {
                    s.consented = false;
                }
                if (CompanionMod.Instance != null) CompanionMod.Instance.WriteSettings();
                Close();
            }
        }

        /// 문단 높이를 글자 양에 맞춰 계산해서 쌓는다(고정 높이 금지).
        static void Paragraph(string key, float w, ref float y)
        {
            string text = key.Translate();
            float h = Text.CalcHeight(text, w);
            Widgets.Label(new Rect(0f, y, w, h), text);
            y += h + 12f;
        }
    }
}
