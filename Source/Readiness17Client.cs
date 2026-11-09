using System.Collections.Generic;
using System.Text;
using RimWorld;
using UnityEngine;
using UnityEngine.Networking;
using Verse;

namespace ModlangCompanion
{
    /// 1.7 대비 경고(pipeline T-090, 오너 결정 2026-11-09). 게임 버전이 1.7 이상이고 이미 동의했을 때만,
    /// 시작 때 한 번 활성 모드 packageId 를 /v1/readiness17 로 보내 경고할 모드가 있으면 창 하나를 띄운다.
    /// - 1.6: 요청하지 않는다(완전 비활성).
    /// - 동의 전: 요청하지 않고 동의 창도 띄우지 않는다(시작 때 조르지 않음).
    /// - 서버 플래그가 꺼져 있으면(결정 0019, 기본) 404 → 아무것도 띄우지 않는다.
    [StaticConstructorOnStartup]
    public static class Readiness17Client
    {
        static bool queried;

        static Readiness17Client()
        {
            LongEventHandler.ExecuteWhenFinished(Start);
        }

        public static void Start()
        {
            string version = VersionControl.CurrentVersionStringWithRev;
            if (!Readiness17Logic.ShouldQuery(version, ModlangConsent.Granted, queried)) return;
            queried = true;
            ModlangRequests.Post(Readiness17Logic.Path, ModlangRequests.PackageIdsJson(), OnResponse);
        }

        static void OnResponse(UnityWebRequest req)
        {
            if (req.result != UnityWebRequest.Result.Success) return; // 404(꺼짐)·네트워크 실패는 조용히
            var warn = Readiness17Logic.Warnings(Readiness17Logic.Parse(req.downloadHandler != null ? req.downloadHandler.text : null));
            if (warn.Count == 0) return;
            var names = new Dictionary<string, string>();
            foreach (var m in ModsConfig.ActiveModsInLoadOrder)
                if (m != null && !string.IsNullOrEmpty(m.PackageId)) names[m.PackageId.ToLowerInvariant()] = m.Name;
            var sb = new StringBuilder();
            sb.AppendLine("ModlangR17Intro".Translate().ToString());
            sb.AppendLine();
            int shown = 0;
            foreach (var it in warn)
            {
                if (++shown > 30) { sb.AppendLine("ModlangR17More".Translate(warn.Count - 30).ToString()); break; }
                string name;
                if (!names.TryGetValue(it.PackageId, out name)) name = it.PackageId;
                sb.Append("- ").AppendLine(Readiness17Logic.LineKey(it).Translate(name).ToString());
                if (it.Fix.Length > 0 && !it.Has17) sb.Append("  ").AppendLine("ModlangC17Fix".Translate().ToString());
            }
            sb.AppendLine();
            sb.Append("ModlangR17Footer".Translate().ToString());
            // T-094: 대체 패치는 창작마당 모드로만 — 링크만 보여 준다(내려받기 없음).
            var active = new List<string>();
            foreach (var m in ModsConfig.ActiveModsInLoadOrder) if (m != null && !string.IsNullOrEmpty(m.PackageId)) active.Add(m.PackageId);
            if (Compat17Logic.ShouldOfferWorkshop(warn, active))
            {
                sb.AppendLine().AppendLine();
                sb.Append("ModlangC17Hint".Translate().ToString());
                string url = Compat17Logic.WorkshopUrl(Compat17Logic.WorkshopFileId);
                Find.WindowStack.Add(new Dialog_MessageBox(sb.ToString(), "ModlangC17Subscribe".Translate(), delegate { Application.OpenURL(url); },
                    "ModlangC17Close".Translate(), null, "ModlangR17Title".Translate()));
                return;
            }
            Find.WindowStack.Add(new Dialog_MessageBox(sb.ToString(), title: "ModlangR17Title".Translate()));
        }
    }
}
