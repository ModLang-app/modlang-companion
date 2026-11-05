using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine.Networking;
using Verse;

namespace ModlangCompanion
{
    /// 활성 모드 목록을 보내 서버가 제안하는 로드 순서를 받아 적용한다.
    public static class SortClient
    {
        /// 정렬 요청이 진행 중이면 추가 클릭은 아무것도 하지 않는다.
        static bool sorting;

        /// 제안 순서 적용이 진행 중이면 추가 클릭은 아무것도 하지 않는다.
        static bool applying;

        public static void Start()
        {
            if (sorting) return;
            if (!ModlangConsent.Ensure()) return;

            sorting = true;
            try
            {
                ModlangRequests.Post("/v1/sort", ModlangRequests.PackageIdsJson(), OnResponse);
            }
            catch (Exception e)
            {
                Log.Error("[modLang] could not start the sort request: " + e);
                sorting = false;
                Messages.Message("ModlangSortFailed".Translate(), MessageTypeDefOf.RejectInput, false);
            }
        }

        static void OnResponse(UnityWebRequest req)
        {
            try
            {
                if (req.result != UnityWebRequest.Result.Success)
                {
                    Messages.Message("ModlangSortFailed".Translate(), MessageTypeDefOf.RejectInput, false);
                    return;
                }

                var result = SortResult.Parse(req.downloadHandler != null ? req.downloadHandler.text : null);
                Find.WindowStack.Add(new Dialog_ModlangSortPreview(result));
            }
            catch (Exception e)
            {
                Log.Error("[modLang] could not read the sort response: " + e);
                Messages.Message("ModlangSortFailed".Translate(), MessageTypeDefOf.RejectInput, false);
            }
            finally
            {
                sorting = false;
            }
        }

        /// 제안 순서 중 지금 활성인 것만 남기고, 빠진 활성 모드는 뒤에 붙인 최종 목록.
        public static List<string> PredictOrder(SortResult result)
        {
            var active = ModlangRequests.ActivePackageIds();
            var added = new HashSet<string>();
            var final = new List<string>();

            if (result != null)
            {
                foreach (var raw in result.order)
                {
                    if (string.IsNullOrEmpty(raw)) continue;
                    string id = raw.Trim().ToLowerInvariant();
                    if (added.Contains(id)) continue;
                    if (!ModsConfig.IsActive(id)) continue;
                    added.Add(id);
                    final.Add(id);
                }
            }

            foreach (var id in active)
            {
                if (added.Contains(id)) continue;
                added.Add(id);
                final.Add(id);
            }
            return final;
        }

        public static void Apply(SortResult result)
        {
            if (applying) return;

            var list = PredictOrder(result);
            if (list.Count == 0) return;

            applying = true;
            try
            {
                // 활성 목록을 한 번에 제안 순서로 교체한다 — 활성 목록이 곧 로드 순서다.
                ModsConfig.SetActiveToList(list);
                ModsConfig.Save();
            }
            catch (Exception e)
            {
                Log.Error("[modLang] could not apply the sort order: " + e);
                Messages.Message("ModlangSortFailed".Translate(), MessageTypeDefOf.RejectInput, false);
                return;
            }
            finally
            {
                applying = false;
            }

            Find.WindowStack.Add(new Dialog_MessageBox(
                "ModlangSortApplied".Translate(),
                "ModlangRestart".Translate(),
                delegate { GenCommandLine.Restart(); },
                "ModlangLater".Translate(),
                null));
        }
    }

    /// /v1/sort 응답.
    public class SortResult
    {
        public List<string> order = new List<string>();
        public List<string> unknown = new List<string>();
        public List<List<string>> incompatible = new List<List<string>>();
        public Dictionary<string, List<string>> missingDeps = new Dictionary<string, List<string>>();
        public List<string> cycles = new List<string>();
        public List<string> unsupported = new List<string>();

        public static SortResult Parse(string json)
        {
            var r = new SortResult();
            if (string.IsNullOrEmpty(json)) return r;

            r.order = MiniJson.ParseStringArray(json, "order");
            r.unknown = MiniJson.ParseStringArray(json, "unknown");
            r.incompatible = MiniJson.ParseNestedStringArray(json, "incompatible");
            r.missingDeps = MiniJson.ParseStringListMap(json, "missing_deps");
            r.cycles = MiniJson.ParseStringArray(json, "cycles");
            r.unsupported = MiniJson.ParseStringArray(json, "unsupported");
            return r;
        }
    }
}
