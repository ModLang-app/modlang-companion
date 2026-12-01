using System;
using UnityEngine;
using UnityEngine.Networking;
using Verse;

namespace ModlangCompanion
{
    /// 새 판 알림(T-165, 오너 결정 2026-12-02). 직접 내려받은(창작마당 아닌) 설치본만, 이미 동의했을 때만,
    /// 한 실행에 한 번 `GET /v1/companion/latest`(본문 없음)를 묻는다 — 게임 시작 때, 또는 그때 동의 전이었으면 modLang 설정을 열 때.
    /// - 동의 전: 묻지 않고 동의 창도 띄우지 않는다(시작 때 조르지 않음 — Readiness17Client 와 같은 규칙).
    /// - 실패·404(서버가 아직 배포 전)·이상한 응답·안전하지 않은 링크: 조용히 아무것도 하지 않는다.
    /// - 알림은 modLang 설정 주요 기능 탭 상태 줄 아래 한 줄 + [내려받기 쪽 열기] — 창을 띄우지 않는다.
    [StaticConstructorOnStartup]
    public static class UpdateCheckClient
    {
        static bool checkedThisRun;

        /// 알릴 새 판(없으면 null). 설정 화면이 읽는다.
        public static UpdateInfo Notice { get; private set; }

        static UpdateCheckClient()
        {
            LongEventHandler.ExecuteWhenFinished(Start);
        }

        static bool FromWorkshop()
        {
            try
            {
                var mod = CompanionMod.Instance;
                var meta = mod != null && mod.Content != null ? mod.Content.ModMetaData : null;
                return meta != null && meta.OnSteamWorkshop;
            }
            catch (Exception)
            {
                return true; // 모르면 묻지 않는 쪽으로
            }
        }

        /// 조건이 맞으면 한 번 묻는다. 여러 번 불러도 된다.
        public static void Start()
        {
            if (checkedThisRun) return; // 설정 화면이 매 프레임 부른다 — 가장 싼 확인부터
            try
            {
                if (!UpdateCheckLogic.ShouldCheck(ModlangConsent.Granted, FromWorkshop(), checkedThisRun)) return;
                string baseUrl = ModlangRequests.BaseUrl;
                if (!TransUtil.IsSafeEndpoint(baseUrl)) return;
                checkedThisRun = true;
                ModlangRequests.Get(baseUrl + UpdateCheckLogic.Path, OnResponse, 10);
            }
            catch (Exception)
            {
                // 조용히
            }
        }

        static void OnResponse(UnityWebRequest req)
        {
            try
            {
                if (req == null || req.result != UnityWebRequest.Result.Success) return;
                var info = UpdateCheckLogic.Parse(req.downloadHandler != null ? req.downloadHandler.text : null);
                Notice = UpdateCheckLogic.NoticeFor(UpdateCheckLogic.CurrentVersion, info, ModlangRequests.BaseUrl);
                if (Notice != null) Log.Message("[modLang] newer companion version available: " + Notice.Version);
            }
            catch (Exception)
            {
                // 조용히
            }
        }

        /// 열기 직전에 링크를 다시 확인한다(설정의 서버 주소가 바뀌었을 수 있다).
        public static void OpenDownloadPage()
        {
            var n = Notice;
            if (n == null || !UpdateCheckLogic.IsSafeDownloadUrl(n.Url, ModlangRequests.BaseUrl)) return;
            try { Application.OpenURL(n.Url); }
            catch (Exception) { }
        }
    }
}
