using System;
using System.Collections.Generic;
using System.Globalization;

namespace ModlangCompanion
{
    /// 1.7 대체 패치 안내(pipeline T-094, 결정 0040 보완 2026-11-09). 순수 로직 — 시험 프로젝트에서도 컴파일된다.
    ///
    /// 전달은 창작마당 업로드(오너가 개인 계정으로, 결정 0012)가 주 경로다. 동반 모드는 1.7 준비도 창에서
    /// 「창작마당에서 modLang 1.7 Compatibility Patches 구독」 링크만 보여 준다 — 아무것도 내려받지 않는다.
    /// 동반 모드가 DLL 을 직접 받는 경로는 오너 재결정 전까지 만들지 않는다(DirectDownloadEnabled = false, 화면 입구 없음).
    public static class Compat17Logic
    {
        public const string PackageId = "modlang.compat17";
        public const string WorkshopName = "modLang 1.7 Compatibility Patches";

        /// 오너가 창작마당에 올린 뒤 그 번호를 적는다. 비어 있으면 창작마당 검색 페이지로 보낸다.
        public const string WorkshopFileId = "";

        /// 직접 받기(DLL) — 꺼 둔 채. 켜려면 오너 재결정 + 서명·철회 스위치 등 조건(pipeline docs/COMPAT17.md)이 먼저다.
        public const bool DirectDownloadEnabled = false;

        const string SearchUrl = "https://steamcommunity.com/workshop/browse/?appid=294100&searchtext=modLang%201.7%20Compatibility%20Patches";

        /// 창작마당 링크. 숫자 번호만 받아들인다(그 밖에는 검색 페이지).
        public static string WorkshopUrl(string fileId)
        {
            if (string.IsNullOrEmpty(fileId) || fileId.Length > 20) return SearchUrl;
            foreach (char c in fileId) if (c < '0' || c > '9') return SearchUrl;
            return "https://steamcommunity.com/sharedfiles/filedetails/?id=" + fileId;
        }

        /// 대체 패치가 있는 모드(제작자 1.7 판이 없는 것만), packageId 순.
        public static List<string> FixTargets(List<Readiness17Item> items)
        {
            var r = new List<string>();
            if (items == null) return r;
            foreach (var it in items)
            {
                if (it == null || it.Has17 || string.IsNullOrEmpty(it.Fix) || string.IsNullOrEmpty(it.PackageId)) continue;
                if (!r.Contains(it.PackageId)) r.Add(it.PackageId);
            }
            r.Sort(string.CompareOrdinal);
            return r;
        }

        /// 안내할지: 고칠 모드가 있고, 묶음 모드를 아직 켜지 않았을 때.
        public static bool ShouldOfferWorkshop(List<Readiness17Item> items, IEnumerable<string> activeIds)
        {
            if (FixTargets(items).Count == 0) return false;
            if (activeIds != null)
                foreach (var a in activeIds)
                    if (a != null && string.Equals(a.Trim(), PackageId, StringComparison.OrdinalIgnoreCase)) return false;
            return true;
        }
    }
}
