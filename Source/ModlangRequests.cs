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

        /// 점검·정렬용(T-123): modLang 자체 모드(modlang.*)를 뺀 목록 — 서버 사전에 없는 우리 모드는 보내지 않는다.
        public static string ExternalPackageIdsJson()
        {
            return Json("package_ids", OwnMods.External(ActivePackageIds()));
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

        public static void Post(string path, string json, Action<UnityWebRequest> callback, int timeoutSeconds = 20)
        {
            var req = new UnityWebRequest(BaseUrl + path, "POST");
            req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json ?? "{}"));
            req.downloadHandler = new DownloadHandlerBuffer();
            req.SetRequestHeader("Content-Type", "application/json");
            req.timeout = timeoutSeconds;

            var op = req.SendWebRequest();
            ModlangPoller.Enqueue(req, op, callback);
        }

        /// 완성된 절대 URL로 GET. 호출자가 URL을 구성한다.
        public static void Get(string url, Action<UnityWebRequest> callback, int timeoutSeconds = 20)
        {
            var req = UnityWebRequest.Get(url);
            req.timeout = timeoutSeconds;

            var op = req.SendWebRequest();
            ModlangPoller.Enqueue(req, op, callback);
        }

        /// 절대 URL로 JSON POST. bearerKey가 비어 있지 않으면 Authorization 헤더를 붙인다.
        public static void PostJsonTo(string url, string json, string bearerKey, Action<UnityWebRequest> callback, int timeoutSeconds = 120)
        {
            var req = new UnityWebRequest(url, "POST");
            req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json ?? "{}"));
            req.downloadHandler = new DownloadHandlerBuffer();
            req.SetRequestHeader("Content-Type", "application/json");
            if (!string.IsNullOrEmpty(bearerKey))
                req.SetRequestHeader("Authorization", "Bearer " + bearerKey);
            req.timeout = timeoutSeconds;

            var op = req.SendWebRequest();
            ModlangPoller.Enqueue(req, op, callback);
        }

        /// LlmHttpRequest 를 그대로 보낸다. GET 은 본문 없이, POST 는 UTF-8 본문으로.
        public static void Send(LlmHttpRequest r, Action<UnityWebRequest> callback, int timeoutSeconds = 120)
        {
            if (r == null) return;

            bool isGet = string.Equals(r.Method, "GET", StringComparison.OrdinalIgnoreCase);
            var req = isGet ? UnityWebRequest.Get(r.Url) : new UnityWebRequest(r.Url, "POST");
            if (!isGet)
            {
                req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(r.Body ?? "{}"));
                req.downloadHandler = new DownloadHandlerBuffer();
            }

            if (r.Headers != null)
            {
                foreach (var h in r.Headers)
                {
                    if (string.IsNullOrEmpty(h.Key)) continue;
                    req.SetRequestHeader(h.Key, h.Value ?? "");
                }
            }
            req.timeout = timeoutSeconds;

            var op = req.SendWebRequest();
            ModlangPoller.Enqueue(req, op, callback);
        }
    }
}
