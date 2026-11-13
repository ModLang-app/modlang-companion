using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace ModlangCompanion
{
    /// 정렬 제안 결과 창 — 바뀌는 모드 수와 문제 목록을 보여주고 적용/닫기를 제공한다.
    public class Dialog_ModlangSortPreview : Window
    {
        readonly SortResult result;
        readonly List<string> lines;
        Vector2 scroll;

        public Dialog_ModlangSortPreview(SortResult result)
        {
            this.result = result ?? new SortResult();
            doCloseX = true;
            absorbInputAroundWindow = true;
            forcePause = true;
            lines = BuildLines();
        }

        public override Vector2 InitialSize => new Vector2(720f, 620f);

        public override void DoWindowContents(Rect inRect)
        {
            const float rowH = 26f;
            const float btnH = 40f;
            const float top = 38f;

            Widgets.Label(new Rect(0f, 0f, inRect.width, 32f), "ModlangSortTitle".Translate());

            var outRect = new Rect(0f, top, inRect.width, inRect.height - top - btnH - 10f);
            float contentH = rowH * lines.Count + 4f;
            if (contentH < outRect.height) contentH = outRect.height;
            var viewRect = new Rect(0f, 0f, inRect.width - 20f, contentH);

            Widgets.BeginScrollView(outRect, ref scroll, viewRect);
            float y = 0f;
            for (int i = 0; i < lines.Count; i++)
            {
                Widgets.Label(new Rect(0f, y, viewRect.width, rowH), lines[i]);
                y += rowH;
            }
            Widgets.EndScrollView();

            float btnW = 180f;
            float baseY = inRect.height - btnH;
            var applyRect = new Rect(inRect.width / 2f - btnW - 10f, baseY, btnW, btnH);
            var closeRect = new Rect(inRect.width / 2f + 10f, baseY, btnW, btnH);

            // 모드 관리 도구가 켜져 있으면 적용 대신 옮길 순서 안내(T-096)
            string applyLabel = ModListBackups.ActiveManager() != null
                ? Str.T("ModlangManagerShowMoves", "옮길 순서 보기", "Show moves")
                : (string)"ModlangApply".Translate();
            if (Widgets.ButtonText(applyRect, applyLabel))
            {
                Close();
                SortClient.Apply(result);
            }

            if (Widgets.ButtonText(closeRect, "ModlangClose".Translate()))
            {
                Close();
            }
        }

        List<string> BuildLines()
        {
            var list = new List<string>();

            list.Add("ModlangSortChanged".Translate(ChangedCount()));
            list.Add("");

            // 적용 전 검사: 모드가 선언한 순서를 새로 깨는지(깨면 [적용] 은 거부된다).
            try
            {
                var bad = SortClient.GuardViolations(ModlangRequests.ActivePackageIds(), SortClient.PredictOrder(result));
                if (bad.Count > 0)
                {
                    list.Add(Str.T("ModlangGuardWarn", "적용 불가: 모드가 선언한 로드 순서를 {0}건 깹니다", "Cannot apply: breaks {0} declared load-order rule(s)", bad.Count));
                    foreach (var v in bad) list.Add("  " + SortClient.Describe(v));
                    list.Add("");
                }
            }
            catch (System.Exception e)
            {
                Log.Warning("[modLang] could not check the proposed order: " + e.Message);
            }

            list.Add("ModlangIncompatible".Translate() + " (" + result.incompatible.Count + ")");
            foreach (var pair in result.incompatible)
            {
                string a = pair.Count > 0 ? pair[0] : "?";
                string b = pair.Count > 1 ? pair[1] : "?";
                list.Add("  " + a + " + " + b);
            }
            list.Add("");

            list.Add("ModlangMissingDeps".Translate() + " (" + result.missingDeps.Count + ")");
            foreach (var kv in result.missingDeps)
            {
                string deps = kv.Value != null ? string.Join(", ", kv.Value.ToArray()) : "";
                list.Add("  " + kv.Key + " <- " + deps);
            }
            list.Add("");

            list.Add("ModlangUnsupported".Translate() + " (" + result.unsupported.Count + ")");
            foreach (var id in result.unsupported) list.Add("  " + id);
            list.Add("");

            // modLang 자체 모드는 「등록 안 된 모드」가 아니다(T-123) — 옛 서버 응답에 섞여 와도 뺀다.
            var unknown = OwnMods.External(result.unknown);
            list.Add("ModlangUnknown".Translate() + " (" + unknown.Count + ")");
            foreach (var id in unknown) list.Add("  " + id);

            int own = 0;
            foreach (var id in ModlangRequests.ActivePackageIds()) if (OwnMods.IsOwn(id)) own++;
            if (own > 0)
            {
                list.Add("");
                list.Add("ModlangSortOwnLine".Translate(own));
            }

            if (result.cycles.Count > 0)
            {
                list.Add("");
                list.Add("ModlangCycles".Translate() + " (" + result.cycles.Count + ")");
                foreach (var cycle in result.cycles) list.Add("  " + string.Join(" → ", cycle));
            }

            return list;
        }

        int ChangedCount()
        {
            var active = ModlangRequests.ActivePackageIds();
            var final = SortClient.PredictOrder(result);

            var finalSet = new HashSet<string>(final);
            var activeSet = new HashSet<string>(active);

            var oldList = new List<string>();
            foreach (var id in active)
            {
                if (finalSet.Contains(id)) oldList.Add(id);
            }

            var newList = new List<string>();
            foreach (var id in final)
            {
                if (activeSet.Contains(id)) newList.Add(id);
            }

            int changed = 0;
            int n = oldList.Count < newList.Count ? oldList.Count : newList.Count;
            for (int i = 0; i < n; i++)
            {
                if (oldList[i] != newList[i]) changed++;
            }
            return changed;
        }
    }
}
