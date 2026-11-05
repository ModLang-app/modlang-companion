using System;
using System.Collections.Generic;
using System.Text;
using RimWorld;
using UnityEngine.Networking;
using Verse;

namespace ModlangCompanion
{
    /// 네트워크 요청 공통부. 전송 데이터는 활성 모드의 packageId뿐이다.
    public static class ModlangRequests
    {
        public static string BaseUrl
        {
            get
            {
                var s = CompanionMod.Settings;
                return (s != null && s.apiBase != null ? s.apiBase : "").TrimEnd('/');
            }
        }

        /// 현재 로드 순서대로의 활성 모드 packageId(소문자).
        public static List<string> ActivePackageIds()
        {
            var ids = new List<string>();
            var seen = new HashSet<string>();
            var mods = ModsConfig.ActiveModsInLoadOrder;
            if (mods == null) return ids;

            foreach (var m in mods)
            {
                if (m == null) continue;
                string id = m.PackageId;
                if (string.IsNullOrEmpty(id)) continue;
                id = id.ToLowerInvariant();
                if (!seen.Add(id)) continue;
                ids.Add(id);
            }
            return ids;
        }

        public static string PackageIdsJson()
        {
            return Json("package_ids", ActivePackageIds());
        }

        /// {"key":["a","b"]} 형태의 최소 본문.
        public static string Json(string key, List<string> values)
        {
            var sb = new StringBuilder();
            sb.Append("{\"").Append(MiniJson.Escape(key)).Append("\":[");
            if (values != null)
            {
                for (int i = 0; i < values.Count; i++)
                {
                    if (i > 0) sb.Append(',');
                    sb.Append('"').Append(MiniJson.Escape(values[i])).Append('"');
                }
            }
            sb.Append("]}");
            return sb.ToString();
        }

        public static void Post(string path, string json, Action<UnityWebRequest> callback)
        {
            var req = new UnityWebRequest(BaseUrl + path, "POST");
            req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json ?? "{}"));
            req.downloadHandler = new DownloadHandlerBuffer();
            req.SetRequestHeader("Content-Type", "application/json");
            req.timeout = 20;

            var op = req.SendWebRequest();
            ModlangPoller.Enqueue(req, op, callback);
        }
    }
}
