using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;
using Verse;
using RimWorld;

namespace ModlangCompanion
{
    /// 개인 번역 설정 UI. 입력 버퍼는 프로바이더가 바뀌면 초기화된다.
    internal static class PersonalSettingsUi
    {
        static readonly LlmGroup[] GroupOrder = { LlmGroup.Free, LlmGroup.Paid, LlmGroup.Local, LlmGroup.Custom };

        const int ModelListMax = 60;

        static string baseTemp;
        static string modelTemp;
        static string apiVersionTemp;
        static string bufferedProvider; // 버퍼가 어느 프로바이더 기준인지
        static bool loadingModels;

        /// 개인 번역 탭. 넓으면 두 단(왼쪽 제공자·모델, 오른쪽 키·한도·사용량), 좁으면 한 단. 그린 높이를 돌려준다.
        internal static float Draw(Rect rect, CompanionSettings s)
        {
            if (s == null) return 0f;

            if (bufferedProvider != s.llmProvider) ResetBuffers(s);

            var preset = s.Preset;
            bool azure = preset != null && preset.Adapter == LlmAdapter.Azure;

            float y = rect.y;
            Text.Font = GameFont.Small;
            string info = "ModlangPersonalInfo".Translate();
            float ih = Text.CalcHeight(info, rect.width);
            Widgets.Label(new Rect(rect.x, y, rect.width, ih), info);
            y += ih + 4f;

            int cols = SettingsLayout.CardColumns(rect.width, 2, SettingsLayout.PersonalColumnMinWidth, SettingsLayout.PersonalColumnGap);
            if (cols == 2)
            {
                float colW = SettingsLayout.ColumnWidth(rect.width, 2, SettingsLayout.PersonalColumnGap);
                float h1 = DrawBlock(new Rect(rect.x, y, colW, 100000f), l => DrawConnection(l, s, preset, azure));
                float h2 = DrawBlock(new Rect(rect.x + colW + SettingsLayout.PersonalColumnGap, y, colW, 100000f), l => DrawKeyAndUsage(l, s, preset));
                y += Mathf.Max(h1, h2);
            }
            else
            {
                y += DrawBlock(new Rect(rect.x, y, rect.width, 100000f), l =>
                {
                    DrawConnection(l, s, preset, azure);
                    DrawKeyAndUsage(l, s, preset);
                });
            }

            // 실행 버튼 — 마지막에 한 번, 넉넉한 크기로.
            y += 10f;
            float bw = Mathf.Min(rect.width, 320f);
            if (Widgets.ButtonText(new Rect(rect.x, y, bw, 36f), "ModlangPersonalMake".Translate()))
            {
                PersonalFlow.Start();
            }
            y += 36f;

            return y - rect.y;
        }

        static float DrawBlock(Rect r, Action<Listing_Standard> body)
        {
            var list = new Listing_Standard();
            list.Begin(r);
            body(list);
            float h = list.CurHeight;
            list.End();
            Text.Font = GameFont.Small;
            return h;
        }

        /// 제공자·주소·모델(+Azure API 버전)·저장.
        static void DrawConnection(Listing_Standard list, CompanionSettings s, LlmPreset preset, bool azure)
        {
            CompanionMod.Section(list, "ModlangPersonalSecConnection");

            // 프로바이더 선택 — 무료 → 유료 → 로컬 → 직접 입력 순.
            if (list.ButtonText("ModlangLlmProviderLabel".Translate(preset != null ? preset.Name : s.llmProvider)))
            {
                Find.WindowStack.Add(new FloatMenu(BuildProviderOptions(s)));
            }

            // Vertex/Bedrock 안내 — 작은 회색 글씨.
            var prevColor = GUI.color;
            GUI.color = new Color(0.7f, 0.7f, 0.7f);
            Text.Font = GameFont.Tiny;
            list.Label("ModlangLlmVertexHelp".Translate());
            Text.Font = GameFont.Small;
            GUI.color = prevColor;

            list.Label("ModlangLlmBaseUrl".Translate());
            baseTemp = Widgets.TextField(list.GetRect(30f), baseTemp ?? "");

            list.Label((azure ? "ModlangLlmDeployment" : "ModlangLlmModelLabel").Translate());
            modelTemp = Widgets.TextField(list.GetRect(30f), modelTemp ?? "");

            if (loadingModels)
            {
                list.Label("ModlangLlmModelListLoading".Translate());
            }
            else if (list.ButtonText("ModlangLlmModelList".Translate()))
            {
                StartModelList(s, preset);
            }

            if (azure)
            {
                list.Label("ModlangLlmApiVersion".Translate());
                apiVersionTemp = Widgets.TextField(list.GetRect(30f), apiVersionTemp ?? "");
            }

            if (list.ButtonText("ModlangPersonalSave".Translate()))
            {
                string b = (baseTemp ?? "").Trim();
                if (!LlmAdapters.IsSafeUrl(b))
                {
                    Messages.Message("ModlangBadEndpoint".Translate(), MessageTypeDefOf.RejectInput, false);
                }
                else
                {
                    s.SetBase(s.llmProvider, b);
                    s.SetModel(s.llmProvider, (modelTemp ?? "").Trim());
                    if (azure)
                    {
                        string av = (apiVersionTemp ?? "").Trim();
                        s.azureApiVersion = string.IsNullOrEmpty(av) ? LlmAdapters.DefaultAzureApiVersion : av;
                    }
                    WriteSettings();
                }
            }
        }

        /// 키·한도·개인정보·사용량.
        static void DrawKeyAndUsage(Listing_Standard list, CompanionSettings s, LlmPreset preset)
        {
            CompanionMod.Section(list, "ModlangPersonalSecKey");

            // ---- 키 ----
            if (preset == null || preset.NeedsKey)
            {
                string cur = s.GetKey(s.llmProvider);
                string shown = string.IsNullOrEmpty(cur) ? "ModlangKeyNone".Translate() : TransUtil.MaskKey(cur);
                list.Label("ModlangKeyState".Translate(shown));

                if (list.ButtonText("ModlangKeySet".Translate()))
                {
                    Find.WindowStack.Add(new Dialog_ModlangKey());
                }

                if (list.ButtonText("ModlangKeyClear".Translate()))
                {
                    s.SetKey(s.llmProvider, "");
                    WriteSettings();
                }
            }
            else
            {
                list.Label("ModlangLlmKeyNotNeeded".Translate());
            }

            if (preset != null && !string.IsNullOrEmpty(preset.SignupUrl))
            {
                if (list.ButtonText("ModlangLlmGetKey".Translate()))
                {
                    Application.OpenURL(preset.SignupUrl);
                }
            }

            // ---- 한도/개인정보 ----
            if (preset != null && !string.IsNullOrEmpty(preset.QuotaNote))
            {
                string q = preset.QuotaNote;
                if (q.IndexOf("기준") < 0) q = q + " (" + LlmProviders.AsOfNote + ")";
                list.Label(q);
            }

            if (preset != null && !string.IsNullOrEmpty(preset.Privacy))
            {
                list.Label(preset.Privacy);
            }

            var prevColor = GUI.color;
            GUI.color = new Color(1f, 0.6f, 0.6f);
            list.Label("ModlangKeyWarning".Translate());
            GUI.color = prevColor;

            // ---- 사용량 ----
            int requests;
            long tokens;
            s.GetUsage(s.llmProvider, out requests, out tokens);

            if (preset != null && preset.Rpd.HasValue)
            {
                list.Label("ModlangLlmUsageToday".Translate(requests, preset.Rpd.Value));
            }
            else
            {
                list.Label("ModlangLlmUsageTodayUnknown".Translate(requests));
            }

            int observed = s.GetObserved(s.llmProvider);
            if (observed > 0)
            {
                list.Label("ModlangLlmObserved".Translate(observed));
            }
        }

        static void ResetBuffers(CompanionSettings s)
        {
            bufferedProvider = s.llmProvider;
            baseTemp = s.GetBase(bufferedProvider) ?? "";
            modelTemp = s.GetModel(bufferedProvider) ?? "";
            apiVersionTemp = string.IsNullOrEmpty(s.azureApiVersion) ? LlmAdapters.DefaultAzureApiVersion : s.azureApiVersion;
            loadingModels = false;
        }

        static List<FloatMenuOption> BuildProviderOptions(CompanionSettings s)
        {
            var opts = new List<FloatMenuOption>();
            for (int gi = 0; gi < GroupOrder.Length; gi++)
            {
                LlmGroup g = GroupOrder[gi];
                bool headerDone = false;
                for (int i = 0; i < LlmProviders.All.Count; i++)
                {
                    var p = LlmProviders.All[i];
                    if (p.Group != g) continue;

                    if (!headerDone)
                    {
                        // null 액션이면 비활성 항목 = 그룹 머리글.
                        opts.Add(new FloatMenuOption(GroupKey(g).Translate(), null));
                        headerDone = true;
                    }

                    var picked = p;
                    opts.Add(new FloatMenuOption(picked.Name, delegate
                    {
                        s.llmProvider = picked.Id;
                        ResetBuffers(s);
                        WriteSettings();
                    }));
                }
            }
            return opts;
        }

        static string GroupKey(LlmGroup g)
        {
            switch (g)
            {
                case LlmGroup.Free: return "ModlangLlmGroupFree";
                case LlmGroup.Paid: return "ModlangLlmGroupPaid";
                case LlmGroup.Local: return "ModlangLlmGroupLocal";
                default: return "ModlangLlmGroupCustom";
            }
        }

        static void StartModelList(CompanionSettings s, LlmPreset preset)
        {
            if (loadingModels || preset == null) return;

            string b = (baseTemp ?? "").Trim();
            if (!LlmAdapters.IsSafeUrl(b))
            {
                Messages.Message("ModlangBadEndpoint".Translate(), MessageTypeDefOf.RejectInput, false);
                return;
            }

            string apiVersion = (apiVersionTemp ?? "").Trim();
            LlmHttpRequest req = LlmAdapters.BuildModelList(preset, b, s.GetKey(preset.Id), apiVersion);
            if (req == null) return;

            loadingModels = true;
            var presetCopy = preset;

            ModlangRequests.Send(req, delegate(UnityWebRequest resp)
            {
                loadingModels = false;
                OnModelList(s, presetCopy, resp);
            }, 30);
        }

        static void OnModelList(CompanionSettings s, LlmPreset preset, UnityWebRequest resp)
        {
            if (s == null || preset == null) return;

            string body = null;
            if (resp != null && resp.result == UnityWebRequest.Result.Success && resp.downloadHandler != null)
            {
                body = resp.downloadHandler.text;
            }

            List<string> models = body == null ? null : LlmAdapters.ParseModelList(preset.Adapter, body);
            if (models == null || models.Count == 0)
            {
                if (body == null)
                {
                    Messages.Message("ModlangLlmModelListFail".Translate(), MessageTypeDefOf.NeutralEvent, false);
                }
                else
                {
                    Messages.Message("ModlangLlmModelListEmpty".Translate(), MessageTypeDefOf.NeutralEvent, false);
                }
                return;
            }

            s.NoteObserved(preset.Id, models.Count);

            var opts = new List<FloatMenuOption>();
            int n = 0;
            for (int i = 0; i < models.Count && n < ModelListMax; i++, n++)
            {
                string name = models[i];
                if (string.IsNullOrEmpty(name)) continue;
                string picked = name;
                opts.Add(new FloatMenuOption(picked, delegate { modelTemp = picked; }));
            }

            if (opts.Count > 0) Find.WindowStack.Add(new FloatMenu(opts));
        }

        static void WriteSettings()
        {
            if (CompanionMod.Instance != null) CompanionMod.Instance.WriteSettings();
        }
    }
}
