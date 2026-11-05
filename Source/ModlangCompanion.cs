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
        public static CompanionSettings Settings;

        public CompanionMod(ModContentPack content) : base(content)
        {
            Settings = GetSettings<CompanionSettings>();
        }

        public override string SettingsCategory() => "modLang";

        public override void DoSettingsWindowContents(Rect inRect)
        {
            var list = new Listing_Standard();
            list.Begin(inRect);
            list.Label("ModlangConsentState".Translate(Settings.consented ? "ModlangYes".Translate() : "ModlangNo".Translate()));
            list.Label("ModlangApiBase".Translate() + ": " + Settings.apiBase);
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
