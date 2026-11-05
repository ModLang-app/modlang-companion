using RimWorld;
using UnityEngine;
using Verse;

namespace ModlangCompanion
{
    /// 모드 설정 — 동의 여부, 서버 주소, 개인 번역용 LLM 설정. 동의 전에는 어떤 네트워크 호출도 하지 않는다.
    public class CompanionSettings : ModSettings
    {
        public bool consented;
        public string consentVersion = "";
        public string apiBase = CompanionMod.DefaultApiBase;
        public string llmEndpoint = CompanionMod.DefaultLlmEndpoint;
        public string llmModel = CompanionMod.DefaultLlmModel;
        public string llmKey = "";

        public override void ExposeData()
        {
            Scribe_Values.Look(ref consented, "consented", false);
            Scribe_Values.Look(ref consentVersion, "consentVersion", "");
            Scribe_Values.Look(ref apiBase, "apiBase", CompanionMod.DefaultApiBase);
            Scribe_Values.Look(ref llmEndpoint, "llmEndpoint", CompanionMod.DefaultLlmEndpoint);
            Scribe_Values.Look(ref llmModel, "llmModel", CompanionMod.DefaultLlmModel);
            Scribe_Values.Look(ref llmKey, "llmKey", "");

            if (Scribe.mode == LoadSaveMode.PostLoadInit || Scribe.mode == LoadSaveMode.ResolvingCrossRefs)
            {
                Normalize();
            }
        }

        /// 예전 빌드의 잘못된 기본 서버 주소를 지금 기본값으로 바꾼다.
        public void Normalize()
        {
            if (string.IsNullOrEmpty(apiBase) || apiBase == "https://api.modlang.invalid")
            {
                apiBase = CompanionMod.DefaultApiBase;
            }
        }
    }

    public class CompanionMod : Mod
    {
        public const string CONSENT_VERSION = "2026-11-05b";
        public const string DefaultApiBase = "https://modlang.app";
        public const string DefaultLlmEndpoint = "https://api.deepseek.com/v1";
        public const string DefaultLlmModel = "deepseek-chat";

        public static CompanionSettings Settings;
        public static CompanionMod Instance;

        // 설정 창에서 편집 중인 임시 버퍼. 저장 버튼을 눌러야 반영된다.
        string apiBaseTemp;
        string llmEndpointTemp;
        string llmModelTemp;

        // 스크롤 상태. contentHeight 는 지난 프레임에 그린 내용 높이.
        Vector2 scroll;
        float contentHeight = 700f;

        public CompanionMod(ModContentPack content) : base(content)
        {
            Instance = this;
            Settings = GetSettings<CompanionSettings>();
            if (Settings != null) Settings.Normalize();
        }

        public override string SettingsCategory() => "modLang";

        public override void DoSettingsWindowContents(Rect inRect)
        {
            if (apiBaseTemp == null) apiBaseTemp = Settings.apiBase ?? "";
            if (llmEndpointTemp == null) llmEndpointTemp = Settings.llmEndpoint ?? "";
            if (llmModelTemp == null) llmModelTemp = Settings.llmModel ?? "";

            var viewRect = new Rect(0f, 0f, inRect.width - 20f, contentHeight);
            Widgets.BeginScrollView(inRect, ref scroll, viewRect);

            var list = new Listing_Standard();
            list.Begin(new Rect(0f, 0f, viewRect.width, 10000f));

            // --- 서버 ---
            Section(list, "ModlangSecServer");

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

            // --- 모드 ---
            Section(list, "ModlangSecMods");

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

            // --- 로그 ---
            Section(list, "ModlangSecLog");

            if (list.ButtonText("ModlangLogAnalyze".Translate()))
            {
                LogClient.Start();
            }

            // --- 제작자 ---
            Section(list, "ModlangSecAuthor");

            list.Label("ModlangAuthorInfo".Translate());

            if (list.ButtonText("ModlangAuthorPortal".Translate()))
            {
                ModlangLinks.Open("/author");
            }

            if (list.ButtonText("ModlangTakedownInfo".Translate()))
            {
                ModlangLinks.Open("/takedown");
            }

            // --- 개인 번역 ---
            Section(list, "ModlangSecPersonal");

            list.Label("ModlangPersonalInfo".Translate());

            list.Label("ModlangLlmEndpoint".Translate());
            llmEndpointTemp = Widgets.TextField(list.GetRect(30f), llmEndpointTemp ?? "");

            list.Label("ModlangLlmModel".Translate());
            llmModelTemp = Widgets.TextField(list.GetRect(30f), llmModelTemp ?? "");

            if (list.ButtonText("ModlangPersonalSave".Translate()))
            {
                string v = (llmEndpointTemp ?? "").Trim();
                if (!TransUtil.IsSafeEndpoint(v))
                {
                    Messages.Message("ModlangBadEndpoint".Translate(), MessageTypeDefOf.RejectInput, false);
                }
                else
                {
                    Settings.llmEndpoint = v;
                    string m = (llmModelTemp ?? "").Trim();
                    Settings.llmModel = string.IsNullOrEmpty(m) ? DefaultLlmModel : m;
                    WriteSettings();
                }
            }

            string keyShown = string.IsNullOrEmpty(Settings.llmKey)
                ? "ModlangKeyNone".Translate()
                : TransUtil.MaskKey(Settings.llmKey);
            list.Label("ModlangKeyState".Translate(keyShown));

            if (list.ButtonText("ModlangKeySet".Translate()))
            {
                Find.WindowStack.Add(new Dialog_ModlangKey());
            }

            if (list.ButtonText("ModlangKeyClear".Translate()))
            {
                Settings.llmKey = "";
                WriteSettings();
            }

            var prevColor = GUI.color;
            GUI.color = new Color(1f, 0.6f, 0.6f);
            list.Label("ModlangKeyWarning".Translate());
            GUI.color = prevColor;

            if (list.ButtonText("ModlangPersonalMake".Translate()))
            {
                PersonalFlow.Start();
            }

            contentHeight = Mathf.Max(list.CurHeight, contentHeight > 0f ? 40f : 40f);
            list.End();

            Widgets.EndScrollView();
        }

        /// 작은 회색 섹션 제목 + 구분선.
        static void Section(Listing_Standard list, string key)
        {
            list.Gap(8f);
            var prev = GUI.color;
            GUI.color = new Color(0.75f, 0.75f, 0.75f);
            Text.Font = GameFont.Small;
            list.Label(key.Translate());
            GUI.color = prev;
            list.GapLine();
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
