using System.Text;
using UnityEngine;
using Verse;

namespace ModlangCompanion
{
    /// 전송 전 미리보기 — 마스킹된 로그 앞부분과 치환 횟수를 보여주고 전송/취소를 제공한다.
    public class Dialog_ModlangLogPreview : Window
    {
        readonly string masked;
        readonly int count;
        Vector2 scroll;

        public Dialog_ModlangLogPreview(string masked, int count)
        {
            this.masked = masked ?? "";
            this.count = count;
            doCloseX = true;
            absorbInputAroundWindow = true;
            forcePause = true;
        }

        public override Vector2 InitialSize => new Vector2(760f, 600f);

        public override void DoWindowContents(Rect inRect)
        {
            const float top = 88f;
            const float btnH = 40f;

            float width = inRect.width;

            Widgets.Label(new Rect(0f, 0f, width, 30f), "ModlangLogPreviewTitle".Translate());

            int kb = Encoding.UTF8.GetByteCount(masked) / 1024;
            Widgets.Label(new Rect(0f, 32f, width, 24f), "ModlangLogSize".Translate(kb));
            Widgets.Label(new Rect(0f, 56f, width, 24f), "ModlangLogMasked".Translate(count));

            string preview = LogMask.FirstLines(masked, 40);
            float textH = Mathf.Max(Text.CalcHeight(preview, width - 20f), 0f);

            var outRect = new Rect(0f, top, width, Mathf.Max(inRect.height - top - btnH - 10f, 60f));
            float contentH = Mathf.Max(textH, outRect.height);
            var viewRect = new Rect(0f, 0f, width - 20f, contentH);

            Widgets.BeginScrollView(outRect, ref scroll, viewRect);
            Widgets.Label(new Rect(0f, 0f, viewRect.width, textH), preview);
            Widgets.EndScrollView();

            float btnW = 180f;
            float baseY = inRect.height - btnH;
            var sendRect = new Rect(width / 2f - btnW - 10f, baseY, btnW, btnH);
            var cancelRect = new Rect(width / 2f + 10f, baseY, btnW, btnH);

            if (Widgets.ButtonText(sendRect, "ModlangLogSend".Translate()))
            {
                Close();
                LogClient.Send(masked);
            }

            if (Widgets.ButtonText(cancelRect, "ModlangLogCancel".Translate()))
            {
                Close();
            }
        }
    }
}
