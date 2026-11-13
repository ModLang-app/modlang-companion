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
            ModlangRequests.Post("/v1/check" + Str.LangQuery(), ModlangRequests.ExternalPackageIdsJson(), OnResponse);
        }

        static void OnResponse(UnityWebRequest req)
        {
            if (req.result == UnityWebRequest.Result.Success)
            {
                var items = MiniJson.ParseItems(req.downloadHandler != null ? req.downloadHandler.text : null);
                // 호환 패치 목록도 같이 본다(같은 packageId 목록만 보낸다). 실패해도 점검 결과는 보여 준다.
                CompatPatchInstaller.FetchList(delegate (System.Collections.Generic.List<CompatPatchInfo> patches)
                {
                    Find.WindowStack.Add(new Dialog_ModlangCheckResult(items, patches));
                });
            }
            else
            {
                Messages.Message("ModlangCheckFailed".Translate(), MessageTypeDefOf.RejectInput, false);
            }
        }
    }
}
