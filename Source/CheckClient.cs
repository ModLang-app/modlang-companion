using RimWorld;
using UnityEngine.Networking;
using Verse;

namespace ModlangCompanion
{
    /// 동의 이후에만 동작한다. 전송 데이터는 활성 모드의 패키지 ID뿐이다.
    public static class CheckClient
    {
        public static void Start()
        {
            if (!ModlangConsent.Ensure()) return;
            ModlangRequests.Post("/v1/check", ModlangRequests.PackageIdsJson(), OnResponse);
        }

        static void OnResponse(UnityWebRequest req)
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
    }
}
