using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using RimWorld;
using UnityEngine;
using Verse;

namespace ModlangCompanion
{
    /// 시작 감시자. 동반 모드의 Mod 생성자에서 만든다 — 게임이 로딩 중 예외로 모드 목록을 초기화하면
    /// 복구 세션에서는 동반 모드가 꺼져 있지만, 이미 올라온 이 객체는 살아 있어 초기화를 알아채고 되돌리기를 권할 수 있다.
    public class ModlangWatcher : MonoBehaviour
    {
        const string GameResetMarker = "Resetting mods config";

        static ModlangWatcher instance;
        bool done;

        /// 이번 실행의 판정(자가 시험이 읽는다).
        public static bool LastOffered;
        public static bool LastGameSaidReset;
        public static bool LastCompanionRunning;
        public static string LastBackup;

        public static void Ensure()
        {
            if (instance != null) return;
            try
            {
                var go = new GameObject("ModlangWatcher");
                DontDestroyOnLoad(go);
                instance = go.AddComponent<ModlangWatcher>();
            }
            catch (Exception e)
            {
                Log.Warning("[modLang] could not start the startup watcher: " + e.Message);
            }
        }

        void Update()
        {
            if (done) return;
            try
            {
                if (!PlayDataLoader.Loaded || LongEventHandler.AnyEventNowOrWaiting) return;
                if (Current.ProgramState != ProgramState.Entry) return;
            }
            catch
            {
                return;
            }

            done = true;
            try
            {
                StartupCheck();
            }
            catch (Exception e)
            {
                Log.Warning("[modLang] startup check failed: " + e);
            }

            try
            {
                if (SelfTest.Requested) SelfTest.Begin();
                else if (SelfTest.IncidentStage != null) SelfTest.BeginIncident();
            }
            catch (Exception e)
            {
                Log.Error("[modLang] selftest could not start: " + e);
            }
        }

        public static bool CompanionRunning()
        {
            foreach (var m in LoadedModManager.RunningModsListForReading)
                if (m != null && OrderGuard.Norm(m.PackageId) == ModListBackups.SelfId) return true;
            return false;
        }

        /// 이번 실행에서 게임이 "모드 설정 초기화" 경고를 남겼는지 — 메모리 로그와 로그 파일 둘 다 본다.
        public static bool GameSaidReset()
        {
            try
            {
                foreach (var m in Log.Messages.ToList())
                    if (m != null && m.text != null && m.text.Contains(GameResetMarker)) return true;
            }
            catch
            {
                // 아래 파일로
            }

            try
            {
                string path = Application.consoleLogPath;
                if (!string.IsNullOrEmpty(path) && File.Exists(path))
                {
                    using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (var reader = new StreamReader(fs, Encoding.UTF8))
                    {
                        string line;
                        while ((line = reader.ReadLine()) != null)
                            if (line.Contains(GameResetMarker)) return true;
                    }
                }
            }
            catch (Exception e)
            {
                Log.Warning("[modLang] could not scan the log for a reset: " + e.Message);
            }
            return false;
        }

        static void StartupCheck()
        {
            bool running = CompanionRunning();
            bool saidReset = GameSaidReset();
            bool pending = ModListBackups.HasPending();
            string bp = ModListBackups.LatestUseful();
            var backup = bp != null ? ModListBackups.Read(bp) : null;
            var cur = ModListBackups.CurrentActive();

            bool offer = ResetDetect.ShouldOffer(cur, ModListBackups.IsOfficial, backup, saidReset, pending, ModListBackups.SelfId);
            LastOffered = offer;
            LastGameSaidReset = saidReset;
            LastCompanionRunning = running;
            LastBackup = bp;

            Log.Message("[modLang] startup check: companionRunning=" + running + " gameSaidReset=" + saidReset
                        + " pending=" + pending + " active=" + cur.Count + " backup=" + (bp != null ? Path.GetFileName(bp) : "none")
                        + " offerRestore=" + offer);

            if (!offer)
            {
                // 바꾼 목록으로 정상 시작했다 — 표식을 지운다.
                if (pending && !saidReset && running) ModListBackups.ClearPending();
                return;
            }

            Log.Warning("[modLang] the game reset the mod list to official content only; a backup from "
                        + ModListBackups.Label(bp) + " (" + backup.Count + " mods) can be restored");

            if (SelfTest.Requested || SelfTest.IncidentStage != null) return; // 자가 시험은 직접 되돌린다

            string body = Str.T("ModlangResetDetected",
                "게임이 시작 중 오류로 모드 목록을 공식 콘텐츠만 남기고 초기화했습니다.\n\nmodLang Companion 이 {0}에 백업해 둔 모드 목록(모드 {1}개)으로 되돌릴 수 있습니다. 되돌린 뒤 게임을 다시 시작합니다.\n\n같은 오류가 다시 나면 마지막으로 바꾼 것(정렬·번역팩·개인 번역)이 원인일 수 있습니다.",
                "The game hit an error while loading and reset your mod list to official content only.\n\nmodLang Companion can restore the list it backed up at {0} ({1} mods). The game will restart afterwards.\n\nIf the same error happens again, the last change (sort, pack or personal translation) may be the cause.",
                ModListBackups.Label(bp), backup.Count);

            Find.WindowStack.Add(new Dialog_MessageBox(body,
                Str.T("ModlangRestoreDo", "되돌리기", "Restore"),
                delegate { ModListBackups.DoRestoreAndOfferRestart(bp); },
                Str.T("ModlangLater", "나중에", "Later"),
                null));
        }
    }
}
