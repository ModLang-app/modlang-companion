using RimWorld;
using System;
using System.Collections.Generic;
using Verse;

namespace ModlangCompanion
{
    /// 개인 번역 진입점 — 모드 선택 -> 문자열 추출 -> 확인 창.
    public static class PersonalFlow
    {
        public static void Start()
        {
            if (PersonalTranslator.Busy) return;

            var s = CompanionMod.Settings;
            if (s == null || string.IsNullOrEmpty(s.llmKey))
            {
                Messages.Message("ModlangPersonalNoKey".Translate(), MessageTypeDefOf.RejectInput, false);
                return;
            }

            if (!TransUtil.IsSafeEndpoint(s.llmEndpoint))
            {
                Messages.Message("ModlangBadEndpoint".Translate(), MessageTypeDefOf.RejectInput, false);
                return;
            }

            List<ModContentPack> candidates = PersonalExtract.Candidates();
            if (candidates == null || candidates.Count == 0)
            {
                Messages.Message("ModlangPersonalNoMods".Translate(), MessageTypeDefOf.RejectInput, false);
                return;
            }

            var options = new List<FloatMenuOption>();
            foreach (var mod in candidates)
            {
                var target = mod;
                string label = target.Name ?? target.PackageId ?? "?";
                if (PersonalExtract.HasKorean(target))
                {
                    label += " (" + "ModlangPersonalHasKorean".Translate() + ")";
                }
                options.Add(new FloatMenuOption(label, delegate { Pick(target); }));
            }

            Find.WindowStack.Add(new FloatMenu(options));
        }

        static void Pick(ModContentPack mod)
        {
            List<PersonalItem> items;
            try
            {
                items = PersonalExtract.Extract(mod);
            }
            catch (Exception e)
            {
                Log.Error("[modLang] personal extract failed: " + e);
                Messages.Message("ModlangPersonalFailed".Translate(), MessageTypeDefOf.NegativeEvent, false);
                return;
            }

            if (items == null || items.Count == 0)
            {
                Messages.Message("ModlangPersonalNothing".Translate(), MessageTypeDefOf.RejectInput, false);
                return;
            }

            Find.WindowStack.Add(new Dialog_ModlangPersonalConfirm(mod, items));
        }
    }
}
