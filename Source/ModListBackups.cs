using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using RimWorld;
using Verse;

namespace ModlangCompanion
{
    /// 동반 모드가 ModsConfig 를 바꾸기 전에 지금 활성 목록을 설정 폴더에 백업하고, 되돌리기를 제공한다.
    /// 백업 위치: &lt;설정 폴더&gt;/modLang/backups/ModsConfig.modlang-backup-&lt;시각&gt;.xml (최근 5개 유지)
    /// 표식 파일 pending-change.txt: 바꾼 뒤 아직 정상 시작을 확인하지 못했다는 뜻(다음 시작에서 판정).
    public static class ModListBackups
    {
        public const string SelfId = "modlang.companion";
        const string PendingName = "pending-change.txt";

        /// 시험용으로 다른 폴더를 쓰게 할 수 있다(null 이면 기본 위치).
        public static string OverrideDir;

        public static string Dir
        {
            get
            {
                if (!string.IsNullOrEmpty(OverrideDir)) return OverrideDir;
                return Path.Combine(GenFilePaths.ConfigFolderPath, "modLang", "backups");
            }
        }

        static string PendingPath { get { return Path.Combine(Dir, PendingName); } }

        /// 지금 메모리상의 활성 목록(로드 순서, 소문자).
        public static List<string> CurrentActive()
        {
            return ModlangRequests.ActivePackageIds();
        }

        /// 디스크의 ModsConfig.xml 에서 knownExpansions 를 읽는다(실패하면 빈 목록).
        static List<string> KnownExpansionsOnDisk()
        {
            try
            {
                string p = GenFilePaths.ModsConfigFilePath;
                if (File.Exists(p)) return ModListBackupFormat.ParseList(File.ReadAllText(p, Encoding.UTF8), "knownExpansions");
            }
            catch (Exception e)
            {
                Log.Warning("[modLang] could not read knownExpansions: " + e.Message);
            }
            return new List<string>();
        }

        /// 지금 목록을 백업한다. 실패하면 null(호출자는 변경을 멈춘다).
        public static string Write(string reason)
        {
            return WriteList(CurrentActive(), reason);
        }

        public static string WriteList(List<string> active, string reason)
        {
            try
            {
                string dir = Dir;
                Directory.CreateDirectory(dir);
                DateTime now = DateTime.Now;
                string path = Path.Combine(dir, ModListBackupFormat.FileName(now));
                // 같은 밀리초 충돌 방지
                for (int i = 0; File.Exists(path) && i < 50; i++)
                {
                    now = now.AddMilliseconds(1);
                    path = Path.Combine(dir, ModListBackupFormat.FileName(now));
                }

                string xml = ModListBackupFormat.ToXml(VersionControl.CurrentVersionStringWithRev, active, KnownExpansionsOnDisk(), reason, now);
                string temp = path + ".tmp";
                File.WriteAllText(temp, xml, new UTF8Encoding(false));
                File.Move(temp, path);
                Prune();
                Log.Message("[modLang] mod list backup written: " + Path.GetFileName(path) + " (" + active.Count + " mods, " + reason + ")");
                return path;
            }
            catch (Exception e)
            {
                Log.Error("[modLang] could not write the mod list backup: " + e);
                return null;
            }
        }

        static void Prune()
        {
            try
            {
                var names = Directory.GetFiles(Dir).Select(Path.GetFileName).ToList();
                foreach (var n in ModListBackupFormat.ToPrune(names, ModListBackupFormat.Keep))
                {
                    try { File.Delete(Path.Combine(Dir, n)); } catch (Exception e) { Log.Warning("[modLang] could not prune backup " + n + ": " + e.Message); }
                }
            }
            catch (Exception e)
            {
                Log.Warning("[modLang] could not prune backups: " + e.Message);
            }
        }

        /// 최신순 백업 파일 경로.
        public static List<string> All()
        {
            var list = new List<string>();
            try
            {
                if (!Directory.Exists(Dir)) return list;
                foreach (var f in Directory.GetFiles(Dir))
                    if (ModListBackupFormat.IsBackupName(Path.GetFileName(f))) list.Add(f);
                list.Sort((a, b) => string.CompareOrdinal(Path.GetFileName(b), Path.GetFileName(a)));
            }
            catch (Exception e)
            {
                Log.Warning("[modLang] could not list backups: " + e.Message);
            }
            return list;
        }

        public static List<string> Read(string path)
        {
            try
            {
                return ModListBackupFormat.ParseActive(File.ReadAllText(path, Encoding.UTF8));
            }
            catch (Exception e)
            {
                Log.Warning("[modLang] could not read backup " + path + ": " + e.Message);
                return new List<string>();
            }
        }

        public static bool IsOfficial(string id)
        {
            string n = OrderGuard.Norm(id);
            if (n.StartsWith("ludeon.rimworld", StringComparison.Ordinal)) return true;
            var m = ModLister.GetModWithIdentifier(n, ignorePostfix: true);
            return m != null && m.Official;
        }

        /// 공식 외 모드(동반 모드 제외)가 든 가장 최근 백업. 없으면 null.
        public static string LatestUseful()
        {
            foreach (var p in All())
            {
                foreach (var id in Read(p))
                {
                    string n = OrderGuard.Norm(id);
                    if (n != SelfId && !IsOfficial(n)) return p;
                }
            }
            return null;
        }

        // ---- 변경 표식 ----

        public static void MarkPending(string backupPath, string reason)
        {
            try
            {
                Directory.CreateDirectory(Dir);
                File.WriteAllText(PendingPath,
                    DateTime.Now.ToString("o") + "\n" + Path.GetFileName(backupPath ?? "") + "\n" + (reason ?? "") + "\n",
                    new UTF8Encoding(false));
            }
            catch (Exception e)
            {
                Log.Warning("[modLang] could not write the pending-change marker: " + e.Message);
            }
        }

        public static bool HasPending()
        {
            try { return File.Exists(PendingPath); } catch { return false; }
        }

        public static void ClearPending()
        {
            try { if (File.Exists(PendingPath)) File.Delete(PendingPath); }
            catch (Exception e) { Log.Warning("[modLang] could not clear the pending-change marker: " + e.Message); }
        }

        // ---- 모드 관리 도구 공존(T-096) ----

        /// 지금 켜진 인게임 모드 관리 도구(Mod Manager (Continued) 등)의 ID — 없으면 null.
        public static string ActiveManager()
        {
            try { return ModManagers.Detect(CurrentActive()); }
            catch (Exception e)
            {
                Log.Warning("[modLang] could not check for a mod manager: " + e.Message);
                return null;
            }
        }

        /// 모드 관리 도구가 켜져 있으면 목록을 쓰지 않고 「그 도구에서 켜 주세요」 안내만 띄운다. 막았으면 true.
        /// 관리 도구는 자기 창에서 목록 사본을 들고 있다가 다시 쓰므로(공개 소스 Page_BetterModConfig.PostClose·
        /// ModButtonManager.Notify_ModListChanged), 동반 모드가 따로 쓰면 서로 덮어쓸 수 있다.
        public static bool ManagerBlocks(string enableId, string enableName, bool interactive = true, string saveKind = null)
        {
            string mgr = ActiveManager();
            if (mgr == null) return false;
            string name = ModManagers.Name(mgr);
            Log.Message("[modLang] " + name + " is active; not changing the mod list (" + (enableId ?? "") + ")");
            if (!interactive) return true;
            string body = Str.T("ModlangManagerEnable",
                "{0} 이(가) 켜져 있어 modLang Companion 은 모드 목록을 직접 바꾸지 않았습니다. 파일은 설치했습니다.\n\n{0} 의 모드 화면에서 「{1}」을(를) 켠 뒤 게임을 다시 시작하세요.",
                "{0} is active, so modLang Companion did not change your mod list itself. The files are installed.\n\nEnable \"{1}\" in {0}'s mod screen, then restart the game.",
                name, string.IsNullOrEmpty(enableName) ? enableId : enableName);
            // 람다가 늦게 돌므로 값은 지역 변수로 잡아 둔다.
            string mgrId = mgr;
            string enId = enableId;
            string kind = saveKind;
            LongEventHandler.ExecuteWhenFinished(delegate
            {
                if (kind != null && ModManagerLists.Supports(mgrId))
                {
                    Find.WindowStack.Add(new Dialog_MessageBox(body,
                        ModManagerListWriter.ButtonLabel(),
                        delegate { ModManagerListWriter.SaveAndTell(mgrId, kind, ModManagerLists.OrderWithEnabled(CurrentActive(), enId, AfterOf(enId))); },
                        Str.T("ModlangClose", "닫기", "Close"), null));
                }
                else
                {
                    Find.WindowStack.Add(new Dialog_MessageBox(body));
                }
            });
            return true;
        }

        /// 켜려는 모드가 About.xml 에 선언한 「이 모드 뒤에」 대상(loadAfter·forceLoadAfter·modDependencies).
        static List<string> AfterOf(string id)
        {
            var after = new List<string>();
            var m = ModLister.GetModWithIdentifier(OrderGuard.Norm(id), ignorePostfix: true);
            if (m == null) return after;
            if (m.LoadAfter != null) after.AddRange(m.LoadAfter);
            if (m.ForceLoadAfter != null) after.AddRange(m.ForceLoadAfter);
            if (m.Dependencies != null)
                foreach (var d in m.Dependencies)
                    if (d != null && !string.IsNullOrEmpty(d.packageId)) after.Add(d.packageId);
            return after;
        }

        // ---- 안전한 변경 ----

        /// 백업 → 표식 → 목록 교체 → 저장. 백업을 못 쓰면 바꾸지 않고 false.
        public static bool ApplyWithBackup(List<string> newOrder, string reason)
        {
            if (!BeforeChange(reason)) return false;
            ModsConfig.SetActiveToList(newOrder);
            ModsConfig.Save();
            return true;
        }

        /// 목록을 바꾸기 직전에 부른다 — 백업과 표식을 남긴다. 백업을 못 쓰면 false(바꾸지 말 것).
        public static bool BeforeChange(string reason)
        {
            string backup = Write(reason);
            if (backup == null) return false;
            MarkPending(backup, reason);
            return true;
        }

        /// 백업 목록으로 되돌린다(설치되지 않은 모드는 게임이 알아서 뺀다). 지금 목록에 공식 외 모드가 있으면 그것도 백업한다.
        public static bool Restore(string backupPath, out int restoredCount)
        {
            restoredCount = 0;
            var list = Read(backupPath);
            if (list.Count == 0) return false;

            var cur = CurrentActive();
            bool curHasExtra = cur.Any(id => OrderGuard.Norm(id) != SelfId && !IsOfficial(id));
            if (curHasExtra && Write("before-restore") == null) return false;

            ModsConfig.SetActiveToList(list);
            ModsConfig.Save();
            restoredCount = CurrentActive().Count;
            ClearPending();
            Log.Message("[modLang] mod list restored from " + Path.GetFileName(backupPath) + " (" + restoredCount + " mods)");
            return true;
        }

        public static string Label(string backupPath)
        {
            DateTime t;
            string name = Path.GetFileName(backupPath ?? "");
            string when = ModListBackupFormat.TryParseTime(name, out t) ? t.ToString("yyyy-MM-dd HH:mm") : name;
            return when;
        }

        /// 설정 창의 [이전 모드 목록으로 되돌리기].
        public static void RestoreInteractive()
        {
            string p = LatestUseful();
            if (p == null)
            {
                Messages.Message(Str.T("ModlangRestoreNone", "되돌릴 백업이 없습니다.", "There is no backup to restore."),
                    MessageTypeDefOf.RejectInput, false);
                return;
            }

            var mods = Read(p);
            string body = Str.T("ModlangRestoreConfirm",
                "{0}에 백업한 모드 목록(모드 {1}개)으로 되돌리시겠습니까? 되돌린 뒤 게임을 다시 시작해야 적용됩니다.",
                "Restore the mod list backed up at {0} ({1} mods)? The game must restart to apply it.", Label(p), mods.Count);
            Find.WindowStack.Add(new Dialog_MessageBox(body,
                Str.T("ModlangRestoreDo", "되돌리기", "Restore"),
                delegate { DoRestoreAndOfferRestart(p); },
                Str.T("ModlangClose", "닫기", "Close"), null));
        }

        public static void DoRestoreAndOfferRestart(string path)
        {
            int n;
            bool ok;
            try { ok = Restore(path, out n); }
            catch (Exception e)
            {
                Log.Error("[modLang] restore failed: " + e);
                ok = false;
                n = 0;
            }

            if (!ok)
            {
                Messages.Message(Str.T("ModlangRestoreFailed", "모드 목록을 되돌리지 못했습니다.", "Could not restore the mod list."),
                    MessageTypeDefOf.RejectInput, false);
                return;
            }

            Find.WindowStack.Add(new Dialog_MessageBox(
                Str.T("ModlangRestoreDone", "모드 목록을 되돌렸습니다(모드 {0}개). 게임을 다시 시작하면 적용됩니다.",
                    "Mod list restored ({0} mods). Restart the game to apply it.", n),
                Str.T("ModlangRestart", "재시작", "Restart"),
                delegate { GenCommandLine.Restart(); },
                Str.T("ModlangLater", "나중에", "Later"), null));
        }
    }

    /// 번역 키가 있으면 그것을, 없으면(동반 모드가 꺼진 채 도는 복구 세션 등) 내장 문구를 쓴다.
    public static class Str
    {
        public static string T(string key, string ko, string en, params object[] args)
        {
            string s;
            try
            {
                if (key.CanTranslate())
                {
                    var named = new NamedArgument[args.Length];
                    for (int i = 0; i < args.Length; i++) named[i] = new NamedArgument(args[i], i.ToString());
                    return key.Translate(named).Resolve();
                }
            }
            catch
            {
                // 아래 내장 문구로
            }
            s = IsKorean() ? ko : en;
            try { return args.Length > 0 ? string.Format(s, args) : s; }
            catch { return s; }
        }

        /// 서버 문장(예: /v1/check 의 배포 중단 이유)을 게임 언어로 받기 위한 질의 문자열.
        public static string LangQuery() { return IsKorean() ? "?lang=ko" : "?lang=en"; }

        static bool IsKorean()
        {
            try
            {
                var lang = LanguageDatabase.activeLanguage;
                string f = lang != null ? (lang.folderName ?? "") : "";
                return f.StartsWith("Korean", StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }
    }
}
