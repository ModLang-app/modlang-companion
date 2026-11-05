using RimWorld;
using UnityEngine;
using Verse;

namespace ModlangCompanion
{
    /// 모드 설정 — 동의 여부와 서버 주소. 동의 전에는 어떤 네트워크 호출도 하지 않는다.
    public class CompanionSettings : ModSettings
    {
        public bool consented;
        public string consentVersion = "";
        public string apiBase = "https://api.modlang.invalid";

        public override void ExposeData()
        {
            Scribe_Values.Look(ref consented, "consented", false);
            Scribe_Values.Look(ref consentVersion, "consentVersion", "");
            Scribe_Values.Look(ref apiBase, "apiBase", "https://api.modlang.invalid");
        }
    }

    public class CompanionMod : Mod
    {
        public const string CONSENT_VERSION = "2026-11-05";
        public static CompanionSettings Settings;
        public static CompanionMod Instance;

        // 설정 창에서 편집 중인 서버 주소 임시 버퍼. 저장 버튼을 눌러야 반영된다.
        string apiBaseTemp;

        public CompanionMod(ModContentPack content) : base(content)
        {
            Instance = this;
            Settings = GetSettings<CompanionSettings>();
        }

        public override string SettingsCategory() => "modLang";

        public override void DoSettingsWindowContents(Rect inRect)
        {
            if (apiBaseTemp == null)
            {
                apiBaseTemp = Settings.apiBase ?? "";
            }

            var list = new Listing_Standard();
            list.Begin(inRect);

            list.Label("ModlangConsentState".Translate(Settings.consented ? "ModlangYes".Translate() : "ModlangNo".Translate()));

            if (list.ButtonText("ModlangReviewConsent".Translate()))
            {
                Find.WindowStack.Add(new Dialog_ModlangConsent());
            }

            if (list.ButtonText("ModlangWithdraw".Translate()))
            {
                Settings.consented = false;
                WriteSettings();
            }

            list.Label("ModlangApiBase".Translate());
            apiBaseTemp = Widgets.TextField(list.GetRect(30f), apiBaseTemp ?? "");

            if (list.ButtonText("ModlangSaveServer".Translate()))
            {
                string v = apiBaseTemp ?? "";
                if (v.StartsWith("https://") || v.StartsWith("http://127.0.0.1") || v.StartsWith("http://localhost"))
                {
                    Settings.apiBase = v;
                    WriteSettings();
                }
                else
                {
                    Messages.Message("ModlangBadServer".Translate(), MessageTypeDefOf.RejectInput, false);
                }
            }

            if (list.ButtonText("ModlangCheckList".Translate()))
            {
                CheckClient.Start();
            }

            if (list.ButtonText("ModlangGetPacks".Translate()))
            {
                PackInstaller.Start();
            }

            if (list.ButtonText("ModlangSortSuggest".Translate()))
            {
                SortClient.Start();
            }

            list.End();
        }
    }

    [StaticConstructorOnStartup]
    public static class CompanionStartup
    {
        static CompanionStartup()
        {
            Log.Message("[modLang] ready");
        }
    }
}
