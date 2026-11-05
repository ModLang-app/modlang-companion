using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace ModlangCompanion
{
    /// 개인 번역 직전 확인 창. 전송 대상과 예상 요청 수를 보여준다. 동의는 필요 없다.
    public class Dialog_ModlangPersonalConfirm : Window
    {
        readonly ModContentPack mod;
        readonly List<PersonalItem> items;

        public override Vector2 InitialSize => new Vector2(560f, 420f);

        public Dialog_ModlangPersonalConfirm(ModContentPack mod, List<PersonalItem> items)
        {
            this.mod = mod;
            this.items = items ?? new List<PersonalItem>();
            doCloseX = true;
            absorbInputAroundWindow = true;
            forcePause = true;
        }

        public override void DoWindowContents(Rect inRect)
        {
            Text.Font = GameFont.Small;
            float w = inRect.width;
            float y = 0f;

            string name = mod != null ? (mod.Name ?? mod.PackageId ?? "?") : "?";
            Widgets.Label(new Rect(0f, y, w, 32f), name);
            y += 36f;

            var s = CompanionMod.Settings;
            string endpoint = s != null ? (s.llmEndpoint ?? "") : "";
            string model = s != null ? (s.llmModel ?? "") : "";
            int requests = Mathf.CeilToInt(items.Count / 40f);

            y = Line("ModlangPersonalCount", items.Count.ToString(), w, y);
            y = Line("ModlangPersonalHost", TransUtil.EndpointHost(endpoint), w, y);
            y = Line("ModlangPersonalModel", model, w, y);
            y = Line("ModlangPersonalRequests", requests.ToString(), w, y);

            y += 8f;

            string notice = "ModlangPersonalNotice".Translate();
            float noticeH = Text.CalcHeight(notice, w);
            Widgets.Label(new Rect(0f, y, w, noticeH), notice);

            float btnW = 180f;
            float btnH = 40f;
            float baseY = inRect.height - btnH - 5f;
            var startRect = new Rect(inRect.width / 2f - btnW - 10f, baseY, btnW, btnH);
            var cancelRect = new Rect(inRect.width / 2f + 10f, baseY, btnW, btnH);

            if (Widgets.ButtonText(startRect, "ModlangStart".Translate()))
            {
                Close();
                PersonalTranslator.Start(mod, items);
            }

            if (Widgets.ButtonText(cancelRect, "ModlangCancel".Translate()))
            {
                Close();
            }
        }

        static float Line(string key, string value, float w, float y)
        {
            string text = key.Translate(value);
            float h = Text.CalcHeight(text, w);
            Widgets.Label(new Rect(0f, y, w, h), text);
            return y + h + 6f;
        }
    }
}
