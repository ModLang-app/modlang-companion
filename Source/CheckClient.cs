using RimWorld;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using Verse;

namespace ModlangCompanion
{
    /// 동의 이후에만 동작한다. 전송 데이터는 활성 모드의 패키지 ID뿐이다.
    public static class CheckClient
    {
        public static void Start()
        {
            if (CompanionMod.Settings == null || !CompanionMod.Settings.consented) return;

            var sb = new StringBuilder();
            sb.Append("{\"package_ids\":[");
            bool first = true;
            var mods = ModsConfig.ActiveModsInLoadOrder;
            if (mods != null)
            {
                foreach (var m in mods)
                {
                    if (m == null) continue;
                    string id = m.PackageId;
                    if (string.IsNullOrEmpty(id)) continue;
                    id = id.ToLowerInvariant();
                    if (!first) sb.Append(',');
                    first = false;
                    sb.Append('"').Append(MiniJson.Escape(id)).Append('"');
                }
            }
            sb.Append("]}");

            byte[] body = Encoding.UTF8.GetBytes(sb.ToString());
            string url = (CompanionMod.Settings.apiBase ?? "").TrimEnd('/') + "/v1/check";

            var req = new UnityWebRequest(url, "POST");
            req.uploadHandler = new UploadHandlerRaw(body);
            req.downloadHandler = new DownloadHandlerBuffer();
            req.SetRequestHeader("Content-Type", "application/json");
            req.timeout = 20;

            var op = req.SendWebRequest();

            var poller = ModlangPoller.GetOrCreate();
            poller.Replace(req, op);
        }
    }

    /// UnityWebRequest 완료 여부를 매 프레임 확인하고 결과를 처리하는 폴러.
    public class ModlangPoller : MonoBehaviour
    {
        public UnityWebRequest Pending;
        public UnityWebRequestAsyncOperation Operation;

        static ModlangPoller instance;

        public static ModlangPoller GetOrCreate()
        {
            if (instance != null) return instance;

            var go = new GameObject("ModlangPoller");
            UnityEngine.Object.DontDestroyOnLoad(go);
            instance = go.AddComponent<ModlangPoller>();
            return instance;
        }

        public void Replace(UnityWebRequest req, UnityWebRequestAsyncOperation op)
        {
            if (Pending != null)
            {
                try { Pending.Dispose(); } catch { }
            }
            Pending = req;
            Operation = op;
        }

        void Update()
        {
            if (Pending == null) return;
            if (Operation != null && !Operation.isDone) return;

            var req = Pending;
            Pending = null;
            Operation = null;
            try
            {
                if (req.result == UnityWebRequest.Result.Success)
                {
                    var items = MiniJson.ParseItems(req.downloadHandler != null ? req.downloadHandler.text : null);
                    Find.WindowStack.Add(new Dialog_ModlangCheckResult(items));
                }
                else
                {
                    Messages.Message("ModlangCheckFailed".Translate(), MessageTypeDefOf.RejectInput, false);
                }
            }
            finally
            {
                try { req.Dispose(); } catch { }
            }
        }
    }
}
