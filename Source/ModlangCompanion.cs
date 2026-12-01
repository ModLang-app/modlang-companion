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

        // 고른 탭은 이 실행 동안만 기억한다(저장하지 않음, 기본 주요 기능).
        static int selectedTab = SettingsLayout.TabMain;

        // 탭마다 스크롤 위치와 지난 프레임에 그린 내용 높이.
        readonly Vector2[] scrolls = new Vector2[SettingsLayout.TabCount];
        readonly float[] contentHeights = new float[SettingsLayout.TabCount];

        // 상태 줄(로컬 사실만): 몇 초마다 다시 읽는다 — 매 프레임 파일을 읽지 않으려고.
        string statusLine;
        float statusReadAt = -999f;
        const float StatusRefreshSeconds = 3f;

        const float CardPad = 10f;
        const float SmallButtonHeight = 30f;
        const float SmallButtonGap = 10f;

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
            selectedTab = SettingsLayout.ClampTab(selectedTab);

            // 탭은 baseRect 위쪽에 붙어 그려진다.
            var body = new Rect(inRect.x, inRect.y + TabDrawer.TabHeight, inRect.width, inRect.height - TabDrawer.TabHeight);
            var tabs = new List<TabRecord>
            {
                new TabRecord("ModlangTabMain".Translate(), delegate { selectedTab = SettingsLayout.TabMain; }, selectedTab == SettingsLayout.TabMain),
                new TabRecord("ModlangTabPersonal".Translate(), delegate { selectedTab = SettingsLayout.TabPersonal; }, selectedTab == SettingsLayout.TabPersonal),
                new TabRecord("ModlangTabSettings".Translate(), delegate { selectedTab = SettingsLayout.TabSettings; }, selectedTab == SettingsLayout.TabSettings),
            };
            Widgets.DrawMenuSection(body);
            TabDrawer.DrawTabs(body, tabs);

            var inner = body.ContractedBy(10f);
            int tab = selectedTab;
            DrawScrollable(inner, tab);

            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
            Text.WordWrap = true;
            GUI.color = Color.white;
        }

        /// 내용이 inner 보다 길 때만 스크롤 뷰로 감싼다. 높이는 지난 프레임에 잰 값.
        void DrawScrollable(Rect inner, int tab)
        {
            if (!SettingsLayout.NeedsScroll(contentHeights[tab], inner.height))
            {
                scrolls[tab] = Vector2.zero;
                contentHeights[tab] = DrawTab(tab, inner);
                return;
            }

            var view = new Rect(0f, 0f, inner.width - 16f, contentHeights[tab]);
            Widgets.BeginScrollView(inner, ref scrolls[tab], view);
            contentHeights[tab] = DrawTab(tab, new Rect(0f, 0f, view.width, 100000f));
            Widgets.EndScrollView();
        }

        /// 그린 내용의 높이를 돌려준다.
        float DrawTab(int tab, Rect rect)
        {
            Text.Font = GameFont.Small;
            Text.WordWrap = true;
            switch (tab)
            {
                case SettingsLayout.TabPersonal: return PersonalSettingsUi.Draw(rect, Settings);
                case SettingsLayout.TabSettings: return DrawSettingsTab(rect);
                default: return DrawMainTab(rect);
            }
        }

        // ---------------- 주요 기능 ----------------

        float DrawMainTab(Rect rect)
        {
            float y = rect.y;

            // 상태 줄 — 회색 한 줄(좁으면 줄 바꿈).
            string status = StatusLine();
            var prev = GUI.color;
            GUI.color = new Color(0.75f, 0.75f, 0.75f);
            float sh = Text.CalcHeight(status, rect.width);
            Widgets.Label(new Rect(rect.x, y, rect.width, sh), status);
            GUI.color = prev;
            y += sh + 10f;

            // 새 판 알림(T-165): 시작 때 동의 전이라 못 물었으면 여기서 한 번. 결과가 있으면 한 줄 + 단추(창 없음).
            UpdateCheckClient.Start();
            var upd = UpdateCheckClient.Notice;
            if (upd != null)
            {
                string msg = "ModlangUpdateAvailable".Translate(upd.Version, UpdateCheckLogic.CurrentVersion).ToString();
                string openLabel = "ModlangUpdateOpen".Translate().ToString();
                float bw = Mathf.Min(rect.width, Mathf.Max(140f, Text.CalcSize(openLabel).x + 30f));
                float mh = Text.CalcHeight(msg, rect.width);
                GUI.color = new Color(1f, 0.85f, 0.45f);
                Widgets.Label(new Rect(rect.x, y, rect.width, mh), msg);
                GUI.color = prev;
                y += mh + 4f;
                if (Widgets.ButtonText(new Rect(rect.x, y, bw, SmallButtonHeight), openLabel)) UpdateCheckClient.OpenDownloadPage();
                y += SmallButtonHeight + 10f;
            }

            // 큰 카드 3장: 나란히, 좁으면 세로로.
            // 네 번째 카드: 「모드 목록」 관리 창(T-132, 결정 0048) — 동의 없이도 열린다(로컬 기능).
            var titles = new[] { "ModlangCheckList".Translate().ToString(), "ModlangGetPacks".Translate().ToString(), "ModlangSortSuggest".Translate().ToString(), "ModlangMlCardTitle".Translate().ToString() };
            var descs = new[] { "ModlangCardCheckDesc".Translate().ToString(), "ModlangCardPacksDesc".Translate().ToString(), "ModlangCardSortDesc".Translate().ToString(), "ModlangMlCardDesc".Translate().ToString() };
            var actions = new Action[] { CheckClient.Start, PackInstaller.Start, SortClient.Start, Dialog_ModlangModList.Open };

            int cols = SettingsLayout.CardColumns(rect.width, titles.Length);
            float cardW = SettingsLayout.ColumnWidth(rect.width, cols);
            float textW = Mathf.Max(10f, cardW - CardPad * 2f);

            var heights = new List<float>();
            for (int i = 0; i < titles.Length; i++)
            {
                Text.Font = GameFont.Medium;
                float th = Text.CalcHeight(titles[i], textW);
                Text.Font = GameFont.Small;
                float dh = Text.CalcHeight(descs[i], textW);
                heights.Add(CardPad + th + 4f + dh + CardPad);
            }
            var rows = SettingsLayout.RowHeights(heights, cols);

            for (int i = 0; i < titles.Length; i++)
            {
                int col, row;
                SettingsLayout.Slot(i, cols, out col, out row);
                float cy = y;
                for (int r = 0; r < row; r++) cy += rows[r] + SettingsLayout.CardGap;
                var card = new Rect(rect.x + col * (cardW + SettingsLayout.CardGap), cy, cardW, rows[row]);
                if (DrawCard(card, titles[i], descs[i])) actions[i]();
            }
            y += SettingsLayout.StackHeight(rows) + 16f;

            // 도구 — 작은 버튼 한 줄(좁으면 줄 바꿈).
            y = SectionHeader(rect.x, y, rect.width, "ModlangSecTools");
            var labels = new[] { "ModlangLogAnalyze".Translate().ToString(), "ModlangRestoreButton".Translate().ToString(), "ModlangTrReportButton".Translate().ToString() };
            var tools = new Action[] { LogClient.Start, ModListBackups.RestoreInteractive, TrReportFlow.Open };
            y = DrawButtonFlow(rect.x, y, rect.width, labels, tools);
            y += 8f;

            // 실험 옵트인 — 뜻·툴팁 그대로.
            var ls = new Listing_Standard();
            ls.Begin(new Rect(rect.x, y, rect.width, 1000f));
            bool exp = Settings.compatExperimental;
            ls.CheckboxLabeled("ModlangCompatExperimental".Translate(), ref exp, "ModlangCompatExperimentalTip".Translate());
            if (exp != Settings.compatExperimental)
            {
                Settings.compatExperimental = exp;
                WriteSettings();
            }
            float lh = ls.CurHeight;
            ls.End();
            y += lh;

            return y - rect.y;
        }

        /// 카드 한 장. 전체가 버튼 — 눌리면 true.
        static bool DrawCard(Rect r, string title, string desc)
        {
            Widgets.DrawBoxSolid(r, new Color(1f, 1f, 1f, 0.04f));
            Widgets.DrawBox(r);
            Widgets.DrawHighlightIfMouseover(r);

            var inner = r.ContractedBy(CardPad);
            Text.WordWrap = true;
            Text.Font = GameFont.Medium;
            float th = Text.CalcHeight(title, inner.width);
            Widgets.Label(new Rect(inner.x, inner.y, inner.width, th), title);
            Text.Font = GameFont.Small;
            var prev = GUI.color;
            GUI.color = new Color(0.8f, 0.8f, 0.8f);
            float dh = Text.CalcHeight(desc, inner.width);
            Widgets.Label(new Rect(inner.x, inner.y + th + 4f, inner.width, dh), desc);
            GUI.color = prev;

            return Widgets.ButtonInvisible(r);
        }

        /// 버튼들을 글자 폭에 맞춰 한 줄에, 넘치면 다음 줄로. 다음 y 를 돌려준다.
        static float DrawButtonFlow(float x0, float y, float width, string[] labels, Action[] actions)
        {
            Text.Font = GameFont.Small;
            var widths = new List<float>();
            for (int i = 0; i < labels.Length; i++)
            {
                widths.Add(Mathf.Min(width, Mathf.Max(140f, Text.CalcSize(labels[i]).x + 30f)));
            }
            int[] rowOf = SettingsLayout.FlowRows(widths, width, SmallButtonGap);

            float x = x0;
            int row = 0;
            for (int i = 0; i < labels.Length; i++)
            {
                if (rowOf[i] != row)
                {
                    row = rowOf[i];
                    x = x0;
                    y += SmallButtonHeight + 6f;
                }
                if (Widgets.ButtonText(new Rect(x, y, widths[i], SmallButtonHeight), labels[i])) actions[i]();
                x += widths[i] + SmallButtonGap;
            }
            return labels.Length > 0 ? y + SmallButtonHeight : y;
        }

        /// 상태 줄: 우리가 이 PC 에서 아는 사실만(서버 연결 여부는 묻지 않으므로 쓰지 않는다). 모르면 "—".
        string StatusLine()
        {
            if (statusLine != null && Time.realtimeSinceStartup - statusReadAt < StatusRefreshSeconds) return statusLine;
            statusReadAt = Time.realtimeSinceStartup;

            string consent;
            if (ModlangConsent.Granted) consent = "ModlangStatusConsented".Translate(TransUtil.EndpointHost(Settings.apiBase ?? "")).ToString();
            else if (Settings.consented) consent = "ModlangStatusConsentOld".Translate().ToString();
            else consent = "ModlangStatusNoConsent".Translate().ToString();

            string pack;
            string compat;
            try
            {
                string mods = GenFilePaths.ModsFolderPath;
                DateTime? at = PackInstaller.InstalledAt(mods);
                pack = at.HasValue ? "ModlangStatusPack".Translate(at.Value.ToString("MM-dd")).ToString() : "ModlangStatusPack".Translate("—").ToString();
                compat = "ModlangStatusCompat".Translate(CompatPatchInstaller.Installed(mods).Count).ToString();
            }
            catch (Exception)
            {
                pack = "ModlangStatusPack".Translate("—").ToString();
                compat = "ModlangStatusCompat".Translate("—").ToString();
            }

            statusLine = consent + " · " + pack + " · " + compat;
            return statusLine;
        }

        // ---------------- 설정·정보 ----------------

        float DrawSettingsTab(Rect rect)
        {
            var list = new Listing_Standard();
            list.Begin(new Rect(rect.x, rect.y, rect.width, 100000f));

            // --- 동의 ---
            Section(list, "ModlangSecServer");
            list.Label("ModlangConsentState".Translate(Settings.consented ? "ModlangYes".Translate() : "ModlangNo".Translate()));

            var pair = ButtonPair(list);
            if (Widgets.ButtonText(pair[0], "ModlangReviewConsent".Translate()))
            {
                Find.WindowStack.Add(new Dialog_ModlangConsent());
            }
            if (Widgets.ButtonText(pair[1], "ModlangWithdraw".Translate()))
            {
                Settings.consented = false;
                WriteSettings();
                statusLine = null;
            }

            // --- 서버 주소: 입력 칸 + 저장(같은 줄, 좁으면 아래로) ---
            list.Gap(6f);
            list.Label("ModlangApiBase".Translate());
            Text.Font = GameFont.Small;
            string saveLabel = "ModlangSaveServer".Translate();
            float saveW = Mathf.Max(120f, Text.CalcSize(saveLabel).x + 30f);
            Rect fieldRect;
            Rect saveRect;
            if (list.ColumnWidth >= saveW + 200f)
            {
                var row = list.GetRect(30f);
                fieldRect = new Rect(row.x, row.y, row.width - saveW - SmallButtonGap, row.height);
                saveRect = new Rect(row.xMax - saveW, row.y, saveW, row.height);
            }
            else
            {
                fieldRect = list.GetRect(30f);
                list.Gap(4f);
                var row = list.GetRect(30f);
                saveRect = new Rect(row.x, row.y, Mathf.Min(saveW, row.width), row.height);
            }
            apiBaseTemp = Widgets.TextField(fieldRect, apiBaseTemp ?? "");
            if (Widgets.ButtonText(saveRect, saveLabel))
            {
                string v = apiBaseTemp ?? "";
                if (TransUtil.IsSafeEndpoint(v))
                {
                    Settings.apiBase = v;
                    WriteSettings();
                    statusLine = null;
                }
                else
                {
                    Messages.Message("ModlangBadServer".Translate(), MessageTypeDefOf.RejectInput, false);
                }
            }

            // --- 제작자 ---
            Section(list, "ModlangSecAuthor");
            list.Label("ModlangAuthorInfo".Translate());
            pair = ButtonPair(list);
            if (Widgets.ButtonText(pair[0], "ModlangAuthorPortal".Translate()))
            {
                ModlangLinks.Open("/author");
            }
            if (Widgets.ButtonText(pair[1], "ModlangTakedownInfo".Translate()))
            {
                ModlangLinks.Open("/takedown");
            }

            float h = list.CurHeight;
            list.End();
            return h;
        }

        /// 버튼 두 개를 한 줄에(좁으면 두 줄로) 놓을 칸.
        static Rect[] ButtonPair(Listing_Standard list)
        {
            int cols = SettingsLayout.CardColumns(list.ColumnWidth, 2, 160f, SmallButtonGap);
            if (cols == 2)
            {
                var row = list.GetRect(SmallButtonHeight);
                float w = SettingsLayout.ColumnWidth(row.width, 2, SmallButtonGap);
                return new[] { new Rect(row.x, row.y, w, row.height), new Rect(row.x + w + SmallButtonGap, row.y, w, row.height) };
            }
            var a = list.GetRect(SmallButtonHeight);
            list.Gap(4f);
            var b = list.GetRect(SmallButtonHeight);
            return new[] { a, b };
        }

        /// 작은 회색 섹션 제목 + 구분선.
        internal static void Section(Listing_Standard list, string key)
        {
            list.Gap(8f);
            var prev = GUI.color;
            GUI.color = new Color(0.75f, 0.75f, 0.75f);
            Text.Font = GameFont.Small;
            list.Label(key.Translate());
            GUI.color = prev;
            list.GapLine();
        }

        /// Listing 없이 쓰는 섹션 제목(회색 글씨 + 가는 선). 다음 y 를 돌려준다.
        internal static float SectionHeader(float x, float y, float width, string key)
        {
            var prev = GUI.color;
            GUI.color = new Color(0.75f, 0.75f, 0.75f);
            Text.Font = GameFont.Small;
            string label = key.Translate();
            float h = Text.CalcHeight(label, width);
            Widgets.Label(new Rect(x, y, width, h), label);
            GUI.color = new Color(1f, 1f, 1f, 0.2f);
            Widgets.DrawLineHorizontal(x, y + h + 2f, width);
            GUI.color = prev;
            return y + h + 8f;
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
