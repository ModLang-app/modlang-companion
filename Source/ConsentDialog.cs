using UnityEngine;
using Verse;

namespace ModlangCompanion
{
    /// 데이터 전송 동의 창. 동의 전에는 네트워크 호출이 일어나지 않는다.
    public class Dialog_ModlangConsent : Window
    {
        public override Vector2 InitialSize => new Vector2(620f, 480f);

        public Dialog_ModlangConsent()
        {
            doCloseX = true;
            absorbInputAroundWindow = true;
            forcePause = true;
        }

        public override void DoWindowContents(Rect inRect)
        {
            float y = 0f;
            float w = inRect.width;

            Widgets.Label(new Rect(0f, y, w, 32f), "ModlangConsentTitle".Translate());
            y += 36f;

            const float paraH = 60f;
            const float step = 62f;

            Widgets.Label(new Rect(0f, y, w, paraH), "ModlangConsentWhat".Translate()); y += step;
            Widgets.Label(new Rect(0f, y, w, paraH), "ModlangConsentWhy".Translate()); y += step;
            Widgets.Label(new Rect(0f, y, w, paraH), "ModlangConsentKeep".Translate()); y += step;
            Widgets.Label(new Rect(0f, y, w, paraH), "ModlangConsentWithdraw".Translate());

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
    }
}
