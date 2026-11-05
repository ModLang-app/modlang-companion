using System;
using UnityEngine;

namespace ModlangCompanion
{
    /// 사이트 링크 열기. 신뢰할 수 있는 호스트일 때만 시스템 브라우저로 연다.
    public static class ModlangLinks
    {
        /// BaseUrl + path를 브라우저로 연다. path는 이미 이스케이프된 값으로 간주한다.
        public static bool Open(string path)
        {
            string baseUrl = ModlangRequests.BaseUrl;
            if (string.IsNullOrEmpty(baseUrl)) return false;

            if (!baseUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                && !baseUrl.StartsWith("http://127.0.0.1", StringComparison.OrdinalIgnoreCase)
                && !baseUrl.StartsWith("http://localhost", StringComparison.OrdinalIgnoreCase))
                return false;

            try
            {
                Application.OpenURL(baseUrl + (path ?? ""));
                return true;
            }
            catch
            {
                return false;
            }
        }

        /// 모드 상세 페이지 경로. 슬러그는 여기서 이스케이프한다.
        public static string SlugPath(string slug)
        {
            return "/rimworld/mods/" + Uri.EscapeDataString(slug ?? "");
        }
    }
}
