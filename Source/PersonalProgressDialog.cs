using UnityEngine;
using Verse;

namespace ModlangCompanion
{
    /// 개인 번역 진행 창. 일시정지 없이 진행 상황만 보여준다.
    public class Dialog_ModlangPersonalProgress : Window
    {
        readonly PersonalJob job;

        public Dialog_ModlangPersonalProgress(PersonalJob job)
        {
            this.job = job;

            draggable = true;
            forcePause = false;
            absorbInputAroundWindow = true;
            closeOnCancel = false;
            closeOnClickedOutside = false;
            doCloseX = false;
        }

        public override Vector2 InitialSize
        {
            get { return new Vector2(460f, 240f); }
        }

        public override void DoWindowContents(Rect inRect)
        {
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(0f, 0f, inRect.width, 32f), "ModlangPersonalTitle".Translate());
            Text.Font = GameFont.Small;

            int total = job.items != null ? job.items.Count : 0;
            int done = Mathf.Clamp(job.done, 0, total);

            float y = 42f;
            Widgets.Label(new Rect(0f, y, inRect.width, 24f), "ModlangPersonalProgress".Translate(done, total));
            y += 24f;
            Widgets.Label(new Rect(0f, y, inRect.width, 24f), "ModlangPersonalStats".Translate(job.failed, job.dropped));
            y += 24f;

            if (!string.IsNullOrEmpty(job.status))
            {
                Widgets.Label(new Rect(0f, y, inRect.width, 24f), job.status);
                y += 24f;
            }

            y += 10f;

            if (job.finished)
            {
                Widgets.Label(new Rect(0f, y, inRect.width, 48f),
                    "ModlangPersonalResult".Translate(job.done, job.failed + job.dropped));

                if (Widgets.ButtonText(new Rect(inRect.width - 120f, inRect.height - 36f, 120f, 32f),
                        "ModlangClose".Translate()))
                {
                    Close();
                }
            }
            else
            {
                if (Widgets.ButtonText(new Rect(inRect.width - 120f, inRect.height - 36f, 120f, 32f),
                        "ModlangStop".Translate()))
                {
                    job.cancelled = true;
                }
            }
        }
    }
}
