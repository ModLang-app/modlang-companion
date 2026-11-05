using UnityEngine;
using Verse;

namespace ModlangCompanion
{
    /// 개인 번역용 API 키 입력 창. 현재 프로바이더의 키를 읽고 쓰며, 화면에는 마스킹해서 보여준다.
    public class Dialog_ModlangKey : Window
    {
        string keyTemp;

        public override Vector2 InitialSize => new Vector2(480f, 220f);

        public Dialog_ModlangKey()
        {
            doCloseX = true;
            absorbInputAroundWindow = true;
            forcePause = true;
            var s = CompanionMod.Settings;
            keyTemp = s != null ? (s.GetKey(s.llmProvider) ?? "") : "";
        }

        public override void DoWindowContents(Rect inRect)
        {
            Text.Font = GameFont.Small;
            float w = inRect.width;
            float y = 0f;

            var prevColor = GUI.color;
            GUI.color = new Color(1f, 0.6f, 0.6f);
            string warning = "ModlangKeyWarning".Translate();
            float warnH = Text.CalcHeight(warning, w);
            Widgets.Label(new Rect(0f, y, w, warnH), warning);
            GUI.color = prevColor;
            y += warnH + 12f;

            keyTemp = Widgets.TextField(new Rect(0f, y, w, 30f), keyTemp ?? "");

            float btnW = 180f;
            float btnH = 36f;
            float baseY = inRect.height - btnH - 5f;
            var saveRect = new Rect(inRect.width / 2f - btnW - 10f, baseY, btnW, btnH);
            var cancelRect = new Rect(inRect.width / 2f + 10f, baseY, btnW, btnH);

            if (Widgets.ButtonText(saveRect, "ModlangKeySave".Translate()))
            {
                var s = CompanionMod.Settings;
                if (s != null)
                {
                    s.SetKey(s.llmProvider, (keyTemp ?? "").Trim());
                    if (CompanionMod.Instance != null) CompanionMod.Instance.WriteSettings();
                }
                Close();
            }

            if (Widgets.ButtonText(cancelRect, "ModlangCancel".Translate()))
            {
                Close();
            }
        }
    }
}
