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
        readonly int cached;
        readonly int pending;
        readonly int requests;
        readonly long totalChars;
        readonly int usedReq;
        readonly long usedTok;
        readonly QuotaEstimate est;

        public override Vector2 InitialSize => new Vector2(600f, 560f);

        public Dialog_ModlangPersonalConfirm(ModContentPack mod, List<PersonalItem> items)
        {
            this.mod = mod;
            this.items = items ?? new List<PersonalItem>();

            var s = CompanionMod.Settings;
            var preset = s != null ? s.Preset : LlmProviders.Resolve(LlmProviders.DefaultId);

            // 캐시/잔여는 생성 시 한 번만 계산한다.
            cached = PersonalTranslator.CountCached(mod, this.items);
            if (cached < 0) cached = 0;
            if (cached > this.items.Count) cached = this.items.Count;
            pending = this.items.Count - cached;
            requests = PersonalQuota.RequestsNeeded(pending, preset.Batch);

            long allChars = 0L;
            for (int i = 0; i < this.items.Count; i++)
            {
                var it = this.items[i];
                if (it != null && !string.IsNullOrEmpty(it.English)) allChars += it.English.Length;
            }
            totalChars = this.items.Count > 0
                ? (long)((double)allChars * pending / this.items.Count)
                : 0L;

            usedReq = 0;
            usedTok = 0L;
            if (s != null) s.GetUsage(preset.Id, out usedReq, out usedTok);

            est = PersonalQuota.Estimate(pending, preset.Batch, totalChars, preset.Rpd, preset.Tpd, usedReq, usedTok);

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
            var preset = s != null ? s.Preset : LlmProviders.Resolve(LlmProviders.DefaultId);
            string host = s != null ? TransUtil.EndpointHost(s.CurBase) : "";
            string model = s != null ? s.CurModel : "";

            y = Line("ModlangPersonalCount", items.Count.ToString(), w, y);
            y = Line("ModlangPersonalProvider", preset.Name, w, y);
            y = Line("ModlangPersonalHost", host, w, y);
            y = Line("ModlangPersonalModel", model, w, y);
            if (cached > 0) y = Line("ModlangPersonalCached", cached.ToString(), w, y);
            y = Line("ModlangPersonalRequests", requests.ToString(), w, y);
            if (est.RemainingRequestsToday.HasValue)
            {
                y = Line("ModlangPersonalRemainingToday", est.RemainingRequestsToday.Value.ToString(), w, y);
            }

            string estimate;
            if (!est.Known) estimate = "ModlangPersonalLimitUnknown".Translate();
            else if (est.FitsToday) estimate = "ModlangPersonalFitsToday".Translate();
            else estimate = "ModlangPersonalPartialToday".Translate(est.PercentToday.ToString());
            y = Label(estimate, w, y);

            y += 8f;
            y = Label("ModlangPersonalNotice".Translate(), w, y);
            if (preset.Free && !string.IsNullOrEmpty(preset.Privacy))
            {
                y = Label(preset.Privacy, w, y);
            }

            float btnW = 160f;
            float btnH = 40f;
            const float gap = 10f;
            float baseY = inRect.height - btnH - 5f;

            if (cached > 0)
            {
                float total = btnW * 3f + gap * 2f;
                float x = (inRect.width - total) / 2f;

                if (Widgets.ButtonText(new Rect(x, baseY, btnW, btnH), "ModlangPersonalResume".Translate()))
                {
                    Close();
                    PersonalTranslator.Start(mod, items, true);
                }
                x += btnW + gap;

                if (Widgets.ButtonText(new Rect(x, baseY, btnW, btnH), "ModlangPersonalFromStart".Translate()))
                {
                    Close();
                    PersonalTranslator.Start(mod, items, false);
                }
                x += btnW + gap;

                if (Widgets.ButtonText(new Rect(x, baseY, btnW, btnH), "ModlangCancel".Translate()))
                {
                    Close();
                }
            }
            else
            {
                float total = btnW * 2f + gap;
                float x = (inRect.width - total) / 2f;

                if (Widgets.ButtonText(new Rect(x, baseY, btnW, btnH), "ModlangStart".Translate()))
                {
                    Close();
                    PersonalTranslator.Start(mod, items, false);
                }
                x += btnW + gap;

                if (Widgets.ButtonText(new Rect(x, baseY, btnW, btnH), "ModlangCancel".Translate()))
                {
                    Close();
                }
            }
        }

        static float Label(string text, float w, float y)
        {
            float h = Text.CalcHeight(text, w);
            Widgets.Label(new Rect(0f, y, w, h), text);
            return y + h + 6f;
        }

        static float Line(string key, string value, float w, float y)
        {
            return Label(key.Translate(value), w, y);
        }

        static float Line(string key, string a, string b, float w, float y)
        {
            return Label(key.Translate(a, b), w, y);
        }
    }
}
