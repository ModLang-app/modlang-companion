using UnityEngine;
using Verse;

namespace ModlangCompanion
{
    /// 모드 목록을 바꾼 뒤 보여주는 안내 창. Enter 로는 재시작하지 않는다(실수 방지).
    public class Dialog_ModlangRestart : Window
    {
        readonly string text;

        public Dialog_ModlangRestart(string text)
        {
            this.text = text ?? "";
            doCloseX = false;
            closeOnAccept = false;
            closeOnCancel = true;
            absorbInputAroundWindow = true;
            forcePause = true;
        }

        public override Vector2 InitialSize { get { return new Vector2(560f, 240f); } }

        public override void OnAcceptKeyPressed() { }
        public override void OnCancelKeyPressed() { Close(); }

        public override void DoWindowContents(Rect inRect)
        {
            Text.Font = GameFont.Small;

            var body = new Rect(0f, 0f, inRect.width, inRect.height - 70f);
            Widgets.Label(body, text);

            GUI.color = Color.gray;
            Widgets.Label(new Rect(0f, inRect.height - 66f, inRect.width, 22f),
                Str.T("ModlangMlRestartHint",
                    "Enter·Esc 로는 재시작하지 않습니다.",
                    "Enter/Esc never restart the game."));
            GUI.color = Color.white;

            float y = inRect.height - 38f;
            if (Widgets.ButtonText(new Rect(0f, y, 200f, 36f),
                    Str.T("ModlangMlRestartNow", "지금 재시작", "Restart now")))
                GenCommandLine.Restart();
            if (Widgets.ButtonText(new Rect(inRect.width - 200f, y, 200f, 36f),
                    Str.T("ModlangLater", "나중에", "Later")))
                Close();

            GUI.color = Color.white;
        }

        public static void Show(string text)
        {
            Find.WindowStack.Add(new Dialog_ModlangRestart(text));
        }
    }
}
