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

        /// 활성 모드들이 About.xml 에 선언한 순서 규칙(loadAfter·forceLoadAfter·modDependencies → 먼저, loadBefore·forceLoadBefore → 나중).
        public static List<ModOrderRule> RulesForActive()
        {
            var rules = new List<ModOrderRule>();
            foreach (var m in ModsConfig.ActiveModsInLoadOrder)
            {
                if (m == null || string.IsNullOrEmpty(m.PackageId)) continue;
                var r = new ModOrderRule { Id = m.PackageId, Name = m.Name };
                if (m.LoadAfter != null) r.After.AddRange(m.LoadAfter);
                if (m.ForceLoadAfter != null) r.After.AddRange(m.ForceLoadAfter);
                if (m.Dependencies != null)
                    foreach (var d in m.Dependencies)
                        if (d != null && !string.IsNullOrEmpty(d.packageId)) r.After.Add(d.packageId);
                if (m.LoadBefore != null) r.Before.AddRange(m.LoadBefore);
                if (m.ForceLoadBefore != null) r.Before.AddRange(m.ForceLoadBefore);
                rules.Add(r);
            }
            return rules;
        }

        /// 규칙 종류 이름(표시용).
        public static string KindOf(ModOrderRule r, string other)
        {
            var m = ModLister.GetModWithIdentifier(OrderGuard.Norm(r.Id), ignorePostfix: true);
            if (m == null) return "loadAfter";
            string o = OrderGuard.Norm(other);
            if (m.ForceLoadAfter != null && m.ForceLoadAfter.Exists(x => OrderGuard.Norm(x) == o)) return "forceLoadAfter";
            if (m.LoadAfter != null && m.LoadAfter.Exists(x => OrderGuard.Norm(x) == o)) return "loadAfter";
            if (m.ForceLoadBefore != null && m.ForceLoadBefore.Exists(x => OrderGuard.Norm(x) == o)) return "forceLoadBefore";
            if (m.LoadBefore != null && m.LoadBefore.Exists(x => OrderGuard.Norm(x) == o)) return "loadBefore";
            return "modDependencies";
        }

        /// 제안 순서가 지금 순서에서는 지켜지던 선언 규칙을 깨는지.
        public static List<OrderViolation> GuardViolations(List<string> current, List<string> proposed)
        {
            return OrderGuard.NewViolations(current, proposed, RulesForActive(), KindOf);
        }

        public static string NameOf(string id)
        {
            var m = ModLister.GetModWithIdentifier(OrderGuard.Norm(id), ignorePostfix: true);
            return m != null && !string.IsNullOrEmpty(m.Name) ? m.Name + " (" + id + ")" : id;
        }

        /// 사람이 읽을 위반 설명 한 줄.
        public static string Describe(OrderViolation v)
        {
            return Str.T("ModlangGuardLine", "{0} 은(는) {1} 보다 뒤에 와야 합니다 — {2} 의 {3}",
                "{0} must load after {1} ({3} in {2})",
                NameOf(v.Later), NameOf(v.Earlier), v.DeclaredBy, v.Kind);
        }

        /// 제안 순서를 적용한다. 선언 규칙을 새로 깨면 거부하고 false. interactive=false 면 창을 띄우지 않는다(자가 시험).
        public static bool Apply(SortResult result, bool interactive = true)
        {
            if (applying) return false;

            var list = PredictOrder(result);
            if (list.Count == 0) return false;

            var current = ModlangRequests.ActivePackageIds();
            var bad = GuardViolations(current, list);
            if (bad.Count > 0)
            {
                var sb = new System.Text.StringBuilder();
                foreach (var v in bad) sb.Append("\n  ").Append(v.ToString());
                Log.Warning("[modLang] sort order refused, it breaks " + bad.Count + " declared rule(s):" + sb);
                if (interactive)
                {
                    var lines = new System.Text.StringBuilder();
                    lines.Append(Str.T("ModlangGuardRefused",
                        "이 순서는 적용하지 않았습니다. 모드가 스스로 선언한 로드 순서를 {0}건 깨기 때문입니다. 그대로 적용하면 게임이 오류로 모드 목록을 초기화할 수 있습니다.",
                        "This order was not applied: it breaks {0} load-order rule(s) the mods declare themselves. Applying it could make the game reset your mod list.",
                        bad.Count));
                    lines.Append("\n");
                    int shown = 0;
                    foreach (var v in bad)
                    {
                        if (shown++ >= 15) { lines.Append("\n…"); break; }
                        lines.Append("\n- ").Append(Describe(v));
                    }
                    Find.WindowStack.Add(new Dialog_MessageBox(lines.ToString()));
                }
                return false;
            }

            applying = true;
            try
            {
                // 바꾸기 전에 지금 목록을 백업한다 — 백업을 못 쓰면 바꾸지 않는다.
                if (!ModListBackups.ApplyWithBackup(list, "sort"))
                {
                    if (interactive) Messages.Message("ModlangSortFailed".Translate(), MessageTypeDefOf.RejectInput, false);
                    return false;
                }
            }
            catch (Exception e)
            {
                Log.Error("[modLang] could not apply the sort order: " + e);
                if (interactive) Messages.Message("ModlangSortFailed".Translate(), MessageTypeDefOf.RejectInput, false);
                return false;
            }
            finally
            {
                applying = false;
            }

            if (interactive)
            {
                Find.WindowStack.Add(new Dialog_MessageBox(
                    "ModlangSortApplied".Translate(),
                    "ModlangRestart".Translate(),
                    delegate { GenCommandLine.Restart(); },
                    "ModlangLater".Translate(),
                    null));
            }
            return true;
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
