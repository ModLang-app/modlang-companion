using System;
using System.Collections.Generic;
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

        // 호환 패치: CE(Combat Extended) 같은 실험 패치도 받을지(결정 0014 — 기본 꺼짐).
        public bool compatExperimental;

        public string llmProvider = LlmProviders.DefaultId;
        public Dictionary<string, string> llmKeys = new Dictionary<string, string>();
        public Dictionary<string, string> llmBases = new Dictionary<string, string>();
        public Dictionary<string, string> llmModels = new Dictionary<string, string>();
        public Dictionary<string, string> llmUsage = new Dictionary<string, string>();
        public Dictionary<string, string> llmObserved = new Dictionary<string, string>();
        public string azureApiVersion = LlmAdapters.DefaultAzureApiVersion;

        // v2 설정 로딩 전용. Normalize 에서 마이그레이션 후 비운다.
        public string llmEndpoint = "";
        public string llmModel = "";
        public string llmKey = "";

        public override void ExposeData()
        {
            Scribe_Values.Look(ref consented, "consented", false);
            Scribe_Values.Look(ref consentVersion, "consentVersion", "");
            Scribe_Values.Look(ref apiBase, "apiBase", CompanionMod.DefaultApiBase);
            Scribe_Values.Look(ref compatExperimental, "compatExperimental", false);

            Scribe_Values.Look(ref llmProvider, "llmProvider", LlmProviders.DefaultId);
            Scribe_Collections.Look(ref llmKeys, "llmKeys", LookMode.Value, LookMode.Value);
            Scribe_Collections.Look(ref llmBases, "llmBases", LookMode.Value, LookMode.Value);
            Scribe_Collections.Look(ref llmModels, "llmModels", LookMode.Value, LookMode.Value);
            Scribe_Collections.Look(ref llmUsage, "llmUsage", LookMode.Value, LookMode.Value);
            Scribe_Collections.Look(ref llmObserved, "llmObserved", LookMode.Value, LookMode.Value);
            Scribe_Values.Look(ref azureApiVersion, "azureApiVersion", LlmAdapters.DefaultAzureApiVersion);

            Scribe_Values.Look(ref llmEndpoint, "llmEndpoint", "");
            Scribe_Values.Look(ref llmModel, "llmModel", "");
            Scribe_Values.Look(ref llmKey, "llmKey", "");

            if (Scribe.mode == LoadSaveMode.PostLoadInit || Scribe.mode == LoadSaveMode.ResolvingCrossRefs)
            {
                Normalize();
            }
        }

        /// 예전 빌드의 잘못된 기본 서버 주소를 지금 기본값으로 바꾸고, 사전/레거시 설정을 정리한다.
        public void Normalize()
        {
            if (string.IsNullOrEmpty(apiBase) || apiBase == "https://api.modlang.invalid")
            {
                apiBase = CompanionMod.DefaultApiBase;
            }

            if (llmKeys == null) llmKeys = new Dictionary<string, string>();
            if (llmBases == null) llmBases = new Dictionary<string, string>();
            if (llmModels == null) llmModels = new Dictionary<string, string>();
            if (llmUsage == null) llmUsage = new Dictionary<string, string>();
            if (llmObserved == null) llmObserved = new Dictionary<string, string>();
            if (string.IsNullOrEmpty(llmProvider)) llmProvider = LlmProviders.DefaultId;
            if (string.IsNullOrEmpty(azureApiVersion)) azureApiVersion = LlmAdapters.DefaultAzureApiVersion;

            string providerId;
            string baseOverride;
            string modelOverride;
            string keyOverride;
            if (LlmMigration.Migrate(llmEndpoint, llmModel, llmKey, out providerId, out baseOverride, out modelOverride, out keyOverride)
                && !string.IsNullOrEmpty(providerId)
                && !llmKeys.ContainsKey(providerId))
            {
                llmProvider = providerId;
                if (!string.IsNullOrEmpty(keyOverride)) llmKeys[providerId] = keyOverride.Trim();
                if (!string.IsNullOrEmpty(baseOverride)) llmBases[providerId] = baseOverride.Trim();
                if (!string.IsNullOrEmpty(modelOverride)) llmModels[providerId] = modelOverride.Trim();

                llmEndpoint = "";
                llmModel = "";
                llmKey = "";
            }
        }

        public LlmPreset Preset
        {
            get { return LlmProviders.Resolve(llmProvider); }
        }

        // ---- 프로바이더별 키/주소/모델 ----

        public string GetKey(string id)
        {
            string v;
            if (string.IsNullOrEmpty(id) || !llmKeys.TryGetValue(id, out v)) return "";
            return (v ?? "").Trim();
        }

        public void SetKey(string id, string v)
        {
            if (string.IsNullOrEmpty(id)) return;
            string t = (v ?? "").Trim();
            if (string.IsNullOrEmpty(t)) llmKeys.Remove(id);
            else llmKeys[id] = t;
        }

        public string GetBase(string id)
        {
            var p = LlmProviders.Resolve(id);
            string v;
            if (!string.IsNullOrEmpty(id) && llmBases.TryGetValue(id, out v) && !string.IsNullOrEmpty(v)) return v;
            return p != null ? (p.BaseUrl ?? "") : "";
        }

        public void SetBase(string id, string v)
        {
            if (string.IsNullOrEmpty(id)) return;
            var p = LlmProviders.Resolve(id);
            string def = p != null ? (p.BaseUrl ?? "") : "";
            string t = (v ?? "").Trim();
            if (string.IsNullOrEmpty(t) || t == def) llmBases.Remove(id);
            else llmBases[id] = t;
        }

        public string GetModel(string id)
        {
            var p = LlmProviders.Resolve(id);
            string v;
            if (!string.IsNullOrEmpty(id) && llmModels.TryGetValue(id, out v) && !string.IsNullOrEmpty(v)) return v;
            return p != null ? (p.DefaultModel ?? "") : "";
        }

        public void SetModel(string id, string v)
        {
            if (string.IsNullOrEmpty(id)) return;
            var p = LlmProviders.Resolve(id);
            string def = p != null ? (p.DefaultModel ?? "") : "";
            string t = (v ?? "").Trim();
            if (string.IsNullOrEmpty(t) || t == def) llmModels.Remove(id);
            else llmModels[id] = t;
        }

        public string CurKey { get { return GetKey(llmProvider); } }
        public string CurBase { get { return (GetBase(llmProvider) ?? "").Trim(); } }
        public string CurModel { get { return (GetModel(llmProvider) ?? "").Trim(); } }

        /// 문제 없으면 null, 아니면 번역 키.
        public string ConfigError()
        {
            var p = Preset;
            if (p != null && p.NeedsKey && string.IsNullOrEmpty(CurKey)) return "ModlangPersonalNoKey";
            if (!LlmAdapters.IsSafeUrl(CurBase)) return "ModlangBadEndpoint";
            if (string.IsNullOrEmpty(CurModel)) return "ModlangPersonalNoModel";
            return null;
        }

        // ---- 사용량 ----

        public void AddUsage(string id, int requests, long tokens)
        {
            UsageStore.Add(llmUsage, id, DateTime.Now, requests, tokens);
        }

        public void GetUsage(string id, out int requests, out long tokens)
        {
            requests = 0;
            tokens = 0L;
            UsageStore.Get(llmUsage, id, DateTime.Now, out requests, out tokens);
        }

        public void NoteObserved(string id, int count)
        {
            UsageStore.RecordObserved(llmObserved, id, count);
        }

        public int GetObserved(string id)
        {
            return UsageStore.GetObserved(llmObserved, id);
        }
    }

    public class CompanionMod : Mod
    {
        public const string CONSENT_VERSION = "2026-11-05b";
        public const string DefaultApiBase = "https://modlang.app";

        public static CompanionSettings Settings;
        public static CompanionMod Instance;

        // 설정 창에서 편집 중인 임시 버퍼. 저장 버튼을 눌러야 반영된다.
        string apiBaseTemp;

        // 스크롤 상태. contentHeight 는 지난 프레임에 그린 내용 높이.
        Vector2 scroll;
        float contentHeight = 700f;

        public CompanionMod(ModContentPack content) : base(content)
        {
            Instance = this;
            Settings = GetSettings<CompanionSettings>();
            if (Settings != null) Settings.Normalize();

            // 로딩 중 게임이 모드 목록을 초기화해도 알아챌 수 있게, 생성자에서 감시자를 띄운다(복구 세션에선 이 모드가 꺼져 있다).
            ModlangWatcher.Ensure();
        }

        public override string SettingsCategory() => "modLang";

        public override void DoSettingsWindowContents(Rect inRect)
        {
            if (apiBaseTemp == null) apiBaseTemp = Settings.apiBase ?? "";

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
                if (TransUtil.IsSafeEndpoint(v))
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

            bool exp = Settings.compatExperimental;
            list.CheckboxLabeled("ModlangCompatExperimental".Translate(), ref exp, "ModlangCompatExperimentalTip".Translate());
            if (exp != Settings.compatExperimental)
            {
                Settings.compatExperimental = exp;
                WriteSettings();
            }

            if (list.ButtonText("ModlangSortSuggest".Translate()))
            {
                SortClient.Start();
            }

            if (list.ButtonText("ModlangRestoreButton".Translate()))
            {
                ModListBackups.RestoreInteractive();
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

            PersonalSettingsUi.Draw(list, Settings);

            contentHeight = Mathf.Max(list.CurHeight, 40f);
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
