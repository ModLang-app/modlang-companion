using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using RimWorld;
using Verse;

namespace ModlangCompanion
{
    /// 개발자 자가 시험. 명령줄 -modlang-selftest 로 켜고, 메인 메뉴에 닿으면 기능을 차례로 돌린 뒤
    /// &lt;세이브 데이터 폴더&gt;/modlang-selftest.json 과 로그 줄 "[modLang] selftest &lt;단계&gt; PASS/FAIL 설명" 을 남기고 끝낸다.
    /// -savedatafolder= 로 격리된 폴더에서만 돈다(실제 세이브·설정 보호). 서버에는 읽기 전용 요청(check·sort·pack.json·compatpatches)만 보낸다.
    ///
    /// -modlang-incident=stage1|stage2|stage3 : 합성 모드(modlang.synthbase / modlang.synthaddon)로 사고 재현.
    ///   stage1 정렬 보호가 잘못된 순서를 거부하는지 → 옛 동작(보호 없는 적용)을 흉내 내 잘못된 순서를 저장
    ///   stage2 게임이 로딩 중 예외로 목록을 초기화한 복구 세션에서 감시자가 알아채고 백업으로 되돌림
    ///   stage3 되돌린 목록으로 정상 로딩되는지
    public static class SelfTest
    {
        public const string SynthBase = "modlang.synthbase";
        public const string SynthAddon = "modlang.synthaddon";
        const string PublishedProbeId = "1158568885"; // 공개 번역이 있는 모드(Various Space Ship Chunk) — check/pack.json 확인용

        public static bool Requested
        {
            get { try { return GenCommandLine.CommandLineArgPassed("modlang-selftest"); } catch { return false; } }
        }

        public static string IncidentStage
        {
            get
            {
                try
                {
                    string v;
                    if (GenCommandLine.TryGetCommandLineArg("modlang-incident", out v) && !string.IsNullOrEmpty(v)) return v.Trim();
                }
                catch { }
                return null;
            }
        }

        static bool Isolated
        {
            get { try { string v; return GenCommandLine.TryGetCommandLineArg("savedatafolder", out v) && !string.IsNullOrEmpty(v); } catch { return false; } }
        }

        // ---- 결과 기록 ----

        class StepResult { public string Name; public bool Pass; public string Detail; public long Ms; }

        static readonly List<StepResult> results = new List<StepResult>();
        static string resultName = "modlang-selftest.json";

        static void Record(string name, bool pass, string detail, long ms)
        {
            results.Add(new StepResult { Name = name, Pass = pass, Detail = detail ?? "", Ms = ms });
            string line = "[modLang selftest] " + name + " " + (pass ? "PASS" : "FAIL") + " " + (detail ?? "");
            if (pass) Log.Message(line); else Log.Warning(line);
        }

        static void WriteResults()
        {
            try
            {
                var sb = new StringBuilder();
                sb.Append("{\n  \"version\": \"").Append(MiniJson.Escape(VersionControl.CurrentVersionStringWithRev)).Append("\",\n");
                sb.Append("  \"when\": \"").Append(DateTime.Now.ToString("o")).Append("\",\n");
                sb.Append("  \"stage\": \"").Append(MiniJson.Escape(IncidentStage ?? "selftest")).Append("\",\n");
                sb.Append("  \"pass\": ").Append(results.Count > 0 && results.All(r => r.Pass) ? "true" : "false").Append(",\n");
                sb.Append("  \"steps\": [\n");
                for (int i = 0; i < results.Count; i++)
                {
                    var r = results[i];
                    sb.Append("    {\"name\": \"").Append(MiniJson.Escape(r.Name)).Append("\", \"pass\": ").Append(r.Pass ? "true" : "false")
                      .Append(", \"ms\": ").Append(r.Ms).Append(", \"detail\": \"").Append(MiniJson.Escape(r.Detail)).Append("\"}")
                      .Append(i + 1 < results.Count ? ",\n" : "\n");
                }
                sb.Append("  ]\n}\n");
                string path = Path.Combine(GenFilePaths.SaveDataFolderPath, resultName);
                File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
                Log.Message("[modLang selftest] results written: " + path);
            }
            catch (Exception e)
            {
                Log.Error("[modLang selftest] could not write results: " + e);
            }
        }

        static void Quit()
        {
            WriteResults();
            Log.Message("[modLang selftest] DONE pass=" + results.All(r => r.Pass) + " steps=" + results.Count);
            ModlangPoller.After(0.5f, delegate { Root.Shutdown(); });
        }

        // ---- 단계 실행기 ----

        delegate void Step(Action<bool, string> done);

        static void RunSteps(List<KeyValuePair<string, Step>> steps, int index, Action after)
        {
            if (index >= steps.Count) { after(); return; }
            var kv = steps[index];
            var sw = Stopwatch.StartNew();
            bool finished = false;
            Action<bool, string> done = delegate (bool pass, string detail)
            {
                if (finished) return;
                finished = true;
                Record(kv.Key, pass, detail, sw.ElapsedMilliseconds);
                ModlangPoller.After(0f, delegate { RunSteps(steps, index + 1, after); });
            };
            try
            {
                kv.Value(done);
            }
            catch (Exception e)
            {
                done(false, "exception: " + e.GetType().Name + ": " + e.Message);
            }
            // 시간 제한(네트워크 단계 보호)
            ModlangPoller.After(90f, delegate { if (!finished) done(false, "timeout"); });
        }

        static string Join(IEnumerable<string> xs) { return string.Join(",", xs.ToArray()); }

        static string DiskModsConfig()
        {
            try { return File.ReadAllText(GenFilePaths.ModsConfigFilePath, Encoding.UTF8); } catch { return ""; }
        }

        static List<string> DiskActive() { return ModListBackupFormat.ParseActive(DiskModsConfig()); }

        static bool Same(IList<string> a, IList<string> b)
        {
            if (a == null || b == null || a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++) if (OrderGuard.Norm(a[i]) != OrderGuard.Norm(b[i])) return false;
            return true;
        }

        static string TempRoot(string name)
        {
            string p = Path.Combine(GenFilePaths.SaveDataFolderPath, "modlang-selftest-tmp", name);
            if (Directory.Exists(p)) Directory.Delete(p, true);
            Directory.CreateDirectory(p);
            return p;
        }

        static void PostJson(string path, string json, Action<bool, string> onText)
        {
            ModlangRequests.Post(path, json, delegate (UnityWebRequest req)
            {
                bool ok = req.result == UnityWebRequest.Result.Success && req.responseCode >= 200 && req.responseCode < 300;
                onText(ok, ok ? (req.downloadHandler != null ? req.downloadHandler.text : "") : ("http " + req.responseCode + " " + req.error));
            }, 30);
        }

        // ================= 자가 시험 =================

        public static void Begin()
        {
            Log.Message("[modLang selftest] START isolated=" + Isolated + " savedata=" + GenFilePaths.SaveDataFolderPath);
            if (!Isolated)
            {
                Record("isolation", false, "refusing to run without -savedatafolder= (would touch real config)", 0);
                Quit();
                return;
            }

            var steps = new List<KeyValuePair<string, Step>>();
            Action<string, Step> add = (n, s) => steps.Add(new KeyValuePair<string, Step>(n, s));

            add("startup_check", StepStartupCheck);
            add("backup_write_read", StepBackupWriteRead);
            add("backup_prune_keep5", StepBackupPrune);
            add("reset_detect_logic", StepResetDetectLogic);
            add("restore_roundtrip", StepRestoreRoundtrip);
            add("sort_guard_refuses", StepSortGuardRefuses);
            add("sort_apply_ok_backs_up", StepSortApplyOk);
            add("modlist_window_roundtrip", StepModListWindow);
            add("modlist_bisect_mmlist_roundtrip", StepModListBisect);
            add("api_combos", StepApiCombos);
            add("api_check", StepApiCheck);
            add("api_sort_guarded", StepApiSort);
            add("pack_install_temp", StepPackInstall);
            add("compatpatch_install_temp", StepCompatPatch);
            add("personal_stub_pipeline", StepPersonal);
            add("log_report_preview", StepLogPreview);

            RunSteps(steps, 0, Quit);
        }

        static void StepStartupCheck(Action<bool, string> done)
        {
            // 정상 시작이면 되돌리기를 권하지 않아야 한다.
            bool ok = ModlangWatcher.LastCompanionRunning && !ModlangWatcher.LastOffered && !ModlangWatcher.LastGameSaidReset;
            done(ok, "companionRunning=" + ModlangWatcher.LastCompanionRunning + " offered=" + ModlangWatcher.LastOffered + " gameSaidReset=" + ModlangWatcher.LastGameSaidReset);
        }

        static string lastBackupPath;

        static void StepBackupWriteRead(Action<bool, string> done)
        {
            var cur = ModListBackups.CurrentActive();
            string p = ModListBackups.Write("selftest");
            if (p == null) { done(false, "write returned null"); return; }
            lastBackupPath = p;
            var back = ModListBackups.Read(p);
            string xml = File.ReadAllText(p, Encoding.UTF8);
            bool hasExp = ModListBackupFormat.ParseList(xml, "knownExpansions").Count > 0;
            bool inConfigDir = p.StartsWith(GenFilePaths.ConfigFolderPath, StringComparison.Ordinal);
            done(Same(cur, back) && inConfigDir, "file=" + Path.GetFileName(p) + " mods=" + back.Count + " sameAsActive=" + Same(cur, back)
                + " knownExpansions=" + hasExp + " underConfig=" + inConfigDir);
        }

        static void StepBackupPrune(Action<bool, string> done)
        {
            for (int i = 0; i < 7; i++) ModListBackups.Write("selftest-prune-" + i);
            int n = ModListBackups.All().Count;
            done(n == ModListBackupFormat.Keep, "after 8 writes kept=" + n);
        }

        static void StepResetDetectLogic(Action<bool, string> done)
        {
            Func<string, bool> off = id => id.StartsWith("ludeon.");
            var vanilla = new List<string> { "ludeon.rimworld", "ludeon.rimworld.royalty" };
            var backup = new List<string> { "ludeon.rimworld", "modlang.companion", "modlang.synthbase", "modlang.synthaddon" };
            bool a = ResetDetect.ShouldOffer(vanilla, off, backup, true, false, "modlang.companion");              // 게임 경고 → 권함
            bool b = ResetDetect.ShouldOffer(vanilla, off, backup, false, true, "modlang.companion");              // 표식만 → 권함
            bool c = !ResetDetect.ShouldOffer(backup, off, backup, true, true, "modlang.companion");               // 공식 외 모드가 남아 있음 → 안 권함
            bool d = !ResetDetect.ShouldOffer(vanilla, off, backup, false, false, "modlang.companion");            // 신호 없음 → 안 권함(사용자가 일부러 비웠을 수 있음)
            bool e = !ResetDetect.ShouldOffer(vanilla, off, vanilla, true, true, "modlang.companion");             // 백업도 공식뿐 → 안 권함
            var withSelf = new List<string> { "ludeon.rimworld", "modlang.companion" };
            bool f = ResetDetect.ShouldOffer(withSelf, off, backup, false, true, "modlang.companion");              // 사용자가 동반 모드만 다시 켬 → 권함
            done(a && b && c && d && e && f, "warn=" + a + " marker=" + b + " notWhenModsLeft=" + c + " notWithoutSignal=" + d + " notIfBackupVanilla=" + e + " selfReenabled=" + f);
        }

        static void StepRestoreRoundtrip(Action<bool, string> done)
        {
            // 격리 폴더 안의 실제 ModsConfig 로: 백업 → 공식만 남기고 저장(초기화 흉내) → 되돌리기 → 디스크 확인.
            var original = ModListBackups.CurrentActive();
            if (!ModListBackups.BeforeChange("selftest-restore")) { done(false, "backup failed"); return; }
            string bp = ModListBackups.All().FirstOrDefault();
            var vanilla = original.Where(ModListBackups.IsOfficial).ToList();
            ModsConfig.SetActiveToList(vanilla);
            ModsConfig.Save();
            var afterReset = DiskActive();
            bool resetLooksVanilla = afterReset.All(ModListBackups.IsOfficial);

            bool offer = ResetDetect.ShouldOffer(ModListBackups.CurrentActive(), ModListBackups.IsOfficial,
                ModListBackups.Read(ModListBackups.LatestUseful()), false, ModListBackups.HasPending(), ModListBackups.SelfId);

            int n;
            bool restored = ModListBackups.Restore(ModListBackups.LatestUseful(), out n);
            var disk = DiskActive();
            bool same = Same(original, disk) && Same(original, ModListBackups.CurrentActive());
            bool markerCleared = !ModListBackups.HasPending();
            done(resetLooksVanilla && offer && restored && same && markerCleared,
                "simulatedReset=" + afterReset.Count + " mods offer=" + offer + " restored=" + restored + " (" + n + ") diskMatchesOriginal=" + same
                + " markerCleared=" + markerCleared + " backup=" + Path.GetFileName(bp ?? ""));
        }

        /// 합성 모드가 있으면 addon 을 base 앞으로, 없으면 목록을 뒤집은 순서.
        static List<string> ViolatingOrder(List<string> cur)
        {
            var bad = new List<string>(cur);
            int ib = bad.IndexOf(SynthBase), ia = bad.IndexOf(SynthAddon);
            if (ib >= 0 && ia >= 0)
            {
                bad.Remove(SynthAddon);
                bad.Insert(bad.IndexOf(SynthBase), SynthAddon);
                return bad;
            }
            bad.Reverse();
            return bad;
        }

        static void StepSortGuardRefuses(Action<bool, string> done)
        {
            var cur = ModListBackups.CurrentActive();
            var bad = ViolatingOrder(cur);
            var viol = SortClient.GuardViolations(cur, bad);
            string diskBefore = DiskModsConfig();
            int backupsBefore = ModListBackups.All().Count;
            var r = new SortResult { order = bad };
            bool applied = SortClient.Apply(r, false);
            bool unchanged = DiskModsConfig() == diskBefore && Same(cur, ModListBackups.CurrentActive());
            string first = viol.Count > 0 ? viol[0].ToString() : "none";
            done(viol.Count > 0 && !applied && unchanged,
                "proposed=" + Join(bad) + " violations=" + viol.Count + " first='" + first + "' applied=" + applied + " configUnchanged=" + unchanged
                + " backupsBefore=" + backupsBefore);
        }

        static void StepSortApplyOk(Action<bool, string> done)
        {
            // 규칙을 지키는 제안(지금 순서 그대로)은 적용되고, 적용 전에 백업과 표식이 남아야 한다.
            var cur = ModListBackups.CurrentActive();
            string newestBefore = ModListBackups.All().FirstOrDefault();
            bool applied = SortClient.Apply(new SortResult { order = new List<string>(cur) }, false);
            string newestAfter = ModListBackups.All().FirstOrDefault();
            bool backedUp = newestAfter != null && newestAfter != newestBefore && Same(cur, ModListBackups.Read(newestAfter));
            bool marker = ModListBackups.HasPending();
            bool same = Same(cur, DiskActive());
            ModListBackups.ClearPending();
            done(applied && backedUp && marker && same, "applied=" + applied + " newBackup=" + backedUp + " pendingMarker=" + marker + " diskSame=" + same);
        }

        /// T-132 모드 목록 창: 설치 모드 읽기·로컬 경고·창 생성·이름 목록 저장/읽기/지우기·내보내기·적용(백업)·마지막 적용 되돌리기.
        static void StepModListWindow(Action<bool, string> done)
        {
            var cur = ModListBackups.CurrentActive();
            var installed = ModListManage.InstalledMods();
            bool synth = cur.Contains(SynthBase) && cur.Contains(SynthAddon);
            var bad = ViolatingOrder(cur);
            var issues = ModListAnalyzer.Analyze(bad, installed, ModListManage.GameVersion());
            bool orderWarn = !synth || issues.Any(i => i.Kind == MlIssueKind.OrderBroken && i.Id == SynthAddon);
            bool cleanNow = !ModListAnalyzer.Analyze(cur, installed, ModListManage.GameVersion()).Any(i => i.Severe);

            bool windowOk;
            try { new Dialog_ModlangModList(); windowOk = true; }
            catch (Exception e) { Log.Warning("[modLang selftest] window ctor: " + e); windowOk = false; }

            string saved = ModListManage.SaveNamed("selftest 목록", cur);
            bool listed = saved != null && ModListManage.Sources().Any(x => x.Kind == "mine" && x.Path == saved);
            var parsed = saved != null ? ModListManage.Read(saved) : new MlParsedList();
            bool readBack = parsed.Format == "modlang" && Same(cur, parsed.Ids);
            bool deleted = saved != null && ModListManage.DeleteNamed(saved) && !File.Exists(saved);

            string exp = ModListManage.ExportModsConfig("selftest-export", cur);
            var ep = exp != null ? ModListManage.Read(exp) : new MlParsedList();
            bool exported = ep.Format == "modsconfig" && Same(cur, ep.Ids);

            // 적용: 합성 addon 을 뺀 목록 → 디스크 확인 → 되돌리기 → 원래 목록.
            var subset = cur.Where(id => id != SynthAddon).ToList();
            if (!synth && subset.Count > 1) subset.RemoveAt(subset.Count - 1);
            string err;
            bool applied = ModListManage.Apply(subset, out err);
            bool diskSubset = Same(subset, DiskActive());
            bool hasUndo = ModListManage.LastApplyBackup() != null;
            int n;
            bool undone = ModListManage.UndoLastApply(out n);
            bool diskBack = Same(cur, DiskActive()) && Same(cur, ModListBackups.CurrentActive());
            bool undoCleared = ModListManage.LastApplyBackup() == null;
            ModListBackups.ClearPending();

            done(orderWarn && cleanNow && windowOk && listed && readBack && deleted && exported && applied && diskSubset && hasUndo && undone && diskBack && undoCleared,
                "synth=" + synth + " orderWarn=" + orderWarn + " cleanNow=" + cleanNow + " window=" + windowOk + " saved/listed/read/deleted=" + (saved != null) + "/" + listed + "/" + readBack + "/" + deleted
                + " exported=" + exported + " applied=" + applied + "(" + err + ") diskSubset=" + diskSubset + " undoRecorded=" + hasUndo + " undone=" + undone + "(" + n + ") diskBack=" + diskBack + " undoCleared=" + undoCleared);
        }

        /// T-134: 반씩 끄기 한 단계(상태 저장·읽기·적용·되돌리기, 디스크 확인) + Mod Manager 목록 쓰기→읽기 왕복 + 공개 표본 경고 읽기.
        static void StepModListBisect(Action<bool, string> done)
        {
            var cur = ModListBackups.CurrentActive();
            var installed = ModListManage.InstalledMods();
            var b = ModBisect.Start(cur, ModListManage.IsBisectCandidate, ModListBackups.Write("selftest-bisect-start"));
            bool candidatesOk = b.Suspects.Count > 0 && b.Suspects.All(ModListManage.IsBisectCandidate) && !b.Suspects.Contains(ModListBackups.SelfId);
            var order = b.NextOrder(ModListManage.DepsOf(installed));
            bool saved = ModListManage.SaveBisect(b);
            var back = ModListManage.LoadBisect();
            bool persisted = back != null && Same(back.Original, b.Original) && Same(back.Disabled, b.Disabled) && back.Step == 1 && back.AwaitingReport;
            // 꺼 둔 모드에 기대는 켜진 모드가 없어야 한다(빠진 의존으로 게임이 목록을 초기화하지 않게).
            var after = ModListAnalyzer.Analyze(order, installed, ModListManage.GameVersion());
            bool noMissingDeps = !after.Any(i => i.Kind == MlIssueKind.MissingDependency);
            string err1, err2;
            bool applied = ModListManage.ApplyRaw(order, "selftest-bisect", out err1);
            bool diskStep = Same(order, DiskActive());
            bool restored = ModListManage.ApplyRaw(b.Original, "selftest-bisect-end", out err2);
            bool diskBack = Same(cur, DiskActive());
            ModListManage.ClearBisect();
            bool cleared = ModListManage.LoadBisect() == null;
            ModListBackups.ClearPending();

            // Mod Manager 목록 파일: 기존 작성기로 쓰고 우리 읽기로 다시 읽는다(임시 폴더 — 진짜 ModLists 는 건드리지 않음).
            string tmp = Path.Combine(GenFilePaths.ConfigFolderPath, "modLang", "selftest-mmlists");
            List<string> skipped;
            string mmErr;
            string mmPath = ModManagerLists.Save(tmp, "list", cur, delegate (string id)
            {
                var m = ModLister.GetModWithIdentifier(OrderGuard.Norm(id), ignorePostfix: true);
                return m == null ? null : new MmListMod { Id = m.PackageId, Name = m.Name, SteamId = "0" };
            }, DateTime.Now, ModManagerLists.Keep, out skipped, out mmErr);
            var mp = mmPath != null ? ModListManage.Read(mmPath) : new MlParsedList();
            bool mmRound = mp.Format == "modmanager" && Same(cur, mp.Ids) && Path.GetFileName(mmPath ?? "").StartsWith("modLang-list-", StringComparison.Ordinal);
            try { Directory.Delete(tmp, true); } catch (Exception) { }

            done(candidatesOk && saved && persisted && noMissingDeps && applied && diskStep && restored && diskBack && cleared && mmRound,
                "suspects=" + Join(b.Suspects) + " disabled=" + Join(b.Disabled) + " candidatesOk=" + candidatesOk + " saved/persisted=" + saved + "/" + persisted
                + " noMissingDeps=" + noMissingDeps + " applied=" + applied + "(" + err1 + ") diskStep=" + diskStep + " restored=" + restored + "(" + err2 + ") diskBack=" + diskBack
                + " stateCleared=" + cleared + " mmList=" + Path.GetFileName(mmPath ?? "null") + " mmRoundtrip=" + mmRound + (mmErr != null ? " mmErr=" + mmErr : ""));
        }

        /// T-134: GET /v1/combos(web 배포 전이면 404 — 그때는 동반 모드가 「받지 못함」으로 넘어가는지만 본다).
        static void StepApiCombos(Action<bool, string> done)
        {
            ModlangRequests.Get(ModlangRequests.BaseUrl + "/v1/combos", delegate (UnityWebRequest req)
            {
                string text = req.downloadHandler != null ? req.downloadHandler.text : "";
                if (req.result == UnityWebRequest.Result.Success && req.responseCode == 200)
                {
                    var list = ComboLogic.Parse(text);
                    bool shape = text.Contains("\"combos\"");
                    done(shape, "deployed=True combos=" + list.Count + (list.Count > 0 ? " first='" + list[0].Name + "' members=" + list[0].Members.Count + " ok=" + list[0].Ok : ""));
                }
                else
                {
                    var list = ComboLogic.Parse(text);
                    done(req.responseCode == 404 && list.Count == 0, "deployed=False http=" + req.responseCode + " parsedAsEmpty=" + (list.Count == 0));
                }
            });
        }

        static string apiPublishedSlug;

        static void StepApiCheck(Action<bool, string> done)
        {
            PostJson("/v1/check", ModlangRequests.Json("package_ids", new List<string> { PublishedProbeId }), delegate (bool ok, string text)
            {
                if (!ok) { done(false, "base=" + ModlangRequests.BaseUrl + " " + text); return; }
                var slugs = PackInstaller.PublishedSlugsOf(text);
                apiPublishedSlug = slugs.FirstOrDefault();
                done(apiPublishedSlug != null, "base=" + ModlangRequests.BaseUrl + " publishedSlugs=" + Join(slugs));
            });
        }

        static void StepApiSort(Action<bool, string> done)
        {
            var cur = ModListBackups.CurrentActive();
            // 서버에 일부러 틀린 순서를 보낸다 — 서버가 모르는 모드는 순서를 그대로 돌려줄 수 있으므로, 결과는 반드시 보호 장치를 거친다.
            var bad = ViolatingOrder(cur);
            PostJson("/v1/sort", ModlangRequests.Json("package_ids", bad), delegate (bool ok, string text)
            {
                if (!ok) { done(false, text); return; }
                var r = SortResult.Parse(text);
                var predicted = SortClient.PredictOrder(r);
                var viol = SortClient.GuardViolations(cur, predicted);
                string diskBefore = DiskModsConfig();
                bool applied = viol.Count > 0 ? SortClient.Apply(r, false) : false; // 위반이 있으면 반드시 거부되어야 한다
                bool unchanged = DiskModsConfig() == diskBefore;
                bool pass = r.order.Count > 0 && (viol.Count == 0 || (!applied && unchanged));
                done(pass, "serverOrder=" + Join(r.order) + " unknown=" + r.unknown.Count + " violationsAfterGuard=" + viol.Count
                    + " applied=" + applied + " configUnchanged=" + unchanged);
            });
        }

        static void StepPackInstall(Action<bool, string> done)
        {
            if (apiPublishedSlug == null) { done(false, "no published slug from api_check"); return; }
            string diskBefore = DiskModsConfig();
            PostJson("/v1/pack.json", ModlangRequests.Json("slugs", new List<string> { apiPublishedSlug }), delegate (bool ok, string text)
            {
                if (!ok) { done(false, text); return; }
                string root = TempRoot("Mods");
                string target;
                int included;
                string err = PackInstaller.WritePack(text, root, out target, out included);
                bool about = target != null && File.Exists(Path.Combine(target, "About", "About.xml"));
                int langFiles = target != null && Directory.Exists(Path.Combine(target, "Languages"))
                    ? Directory.GetFiles(Path.Combine(target, "Languages"), "*.xml", SearchOption.AllDirectories).Length : 0;
                bool noTemp = Directory.GetDirectories(root).All(d => !Path.GetFileName(d).Contains(".tmp-"));

                // 위험한 경로가 든 팩은 디스크를 건드리기 전에 거부해야 한다.
                string evil = "{\"included\":[\"x\"],\"files\":{\"About/About.xml\":\"<packageId>modlang.koreanpack</packageId>\",\"../escape.xml\":\"x\"}}";
                string root2 = TempRoot("Mods-evil");
                string t2; int i2;
                string err2 = PackInstaller.WritePack(evil, root2, out t2, out i2);
                bool evilRefused = err2 == "unsafe" && !File.Exists(Path.Combine(root2, "..", "escape.xml")) && Directory.GetFileSystemEntries(root2).Length == 0;

                try { Directory.Delete(Path.Combine(GenFilePaths.SaveDataFolderPath, "modlang-selftest-tmp"), true); } catch { }
                bool cleaned = !Directory.Exists(root);
                bool configUnchanged = DiskModsConfig() == diskBefore;
                done(err == null && about && langFiles > 0 && noTemp && evilRefused && cleaned && configUnchanged,
                    "slug=" + apiPublishedSlug + " err=" + (err ?? "none") + " included=" + included + " about=" + about + " langFiles=" + langFiles
                    + " unsafeRefused=" + evilRefused + " cleaned=" + cleaned + " configUnchanged=" + configUnchanged);
            });
        }

        // 호환 패치(T-058): 게시된 패치가 있는 모드 조합(#1 vfesecurity+vwe, #3 vfe.pirates+vwel)으로 목록·zip 을 받아
        // 임시 Mods 폴더에 설치 → 서버가 하나를 뺀 상황으로 다시 써서 지워지는지 → 변조 zip 거부 → 남의 폴더 보호를 본다.
        static readonly List<string> CompatProbePids = new List<string>
        {
            "vanillaexpanded.vfesecurity", "vanillaexpanded.vwe", "oskarpotocki.vfe.pirates", "vanillaexpanded.vwel"
        };

        static void StepCompatPatch(Action<bool, string> done)
        {
            string diskBefore = DiskModsConfig();
            string url = ModlangRequests.BaseUrl + CompatPatchLogic.ListPath(CompatProbePids, false);
            ModlangRequests.Get(url, delegate (UnityWebRequest req)
            {
                if (req.result != UnityWebRequest.Result.Success || req.responseCode != 200) { done(false, "list http " + req.responseCode + " " + req.error); return; }
                var offered = CompatPatchLogic.Applicable(CompatPatchLogic.ParseList(req.downloadHandler.text), CompatProbePids, false);
                if (offered.Count == 0) { done(false, "no published compat patch for the probe pids"); return; }
                var zips = new Dictionary<int, byte[]>();
                DownloadZips(offered, 0, zips, delegate
                {
                    try { done.Invoke(CompatCheck(offered, zips, diskBefore, out string detail), detail); }
                    catch (Exception e) { done(false, "exception: " + e.GetType().Name + ": " + e.Message); }
                });
            }, 30);
        }

        static void DownloadZips(List<CompatPatchInfo> list, int i, Dictionary<int, byte[]> zips, Action after)
        {
            if (i >= list.Count) { after(); return; }
            int id = list[i].Id;
            ModlangRequests.Get(ModlangRequests.BaseUrl + "/v1/compatpatches/" + id + ".zip", delegate (UnityWebRequest req)
            {
                if (req.result == UnityWebRequest.Result.Success && req.responseCode == 200) zips[id] = req.downloadHandler.data;
                DownloadZips(list, i + 1, zips, after);
            }, 30);
        }

        static bool CompatCheck(List<CompatPatchInfo> offered, Dictionary<int, byte[]> zips, string diskBefore, out string detail)
        {
            string root = TempRoot("CompatMods");
            string target;
            CompatPatchInstaller.CompatWriteReport rep;
            string err = CompatPatchInstaller.WriteFolder(root, offered, zips, out target, out rep);
            string about = File.Exists(Path.Combine(target, "About", "About.xml")) ? File.ReadAllText(Path.Combine(target, "About", "About.xml")) : "";
            bool loadAfter = offered.All(p => p.Pids.All(pid => about.Contains("<li>" + pid + "</li>")));
            bool shaOk = offered.All(p =>
            {
                string f = Path.Combine(target, CompatPatchLogic.PatchFile(p.Id).Replace('/', Path.DirectorySeparatorChar));
                return File.Exists(f) && CompatPatchLogic.Sha256Hex(File.ReadAllBytes(f)) == p.Sha256;
            });
            bool first = err == null && rep.Installed.Count == offered.Count && rep.Failed.Count == 0 && CompatPatchLogic.AboutIsOurs(about) && loadAfter && shaOk;
            string ids = Join(offered.Select(p => p.Id.ToString()));

            // 서버가 첫 패치를 내렸다 → 다음 업데이트에서 지워지고, 나머지는 다시 받지 않고 유지
            bool removal = true;
            string removalInfo = "skipped(1 patch)";
            if (offered.Count >= 2)
            {
                var rest = offered.Skip(1).ToList();
                CompatPatchInstaller.CompatWriteReport rep2;
                string err2 = CompatPatchInstaller.WriteFolder(root, rest, new Dictionary<int, byte[]>(), out target, out rep2);
                bool gone = !File.Exists(Path.Combine(target, CompatPatchLogic.PatchFile(offered[0].Id).Replace('/', Path.DirectorySeparatorChar)));
                removal = err2 == null && gone && rep2.Removed.Contains(offered[0].Id) && rep2.Installed.Count == rest.Count && rep2.Downloaded == 0
                          && CompatPatchInstaller.Installed(root).Count == rest.Count;
                removalInfo = "removed=" + Join(rep2.Removed.Select(x => x.ToString())) + " kept=" + rep2.Installed.Count + " redownloaded=" + rep2.Downloaded;
            }

            // 목록 sha 와 다른 zip 은 설치하지 않는다
            var bad = new CompatPatchInfo
            {
                Id = offered[0].Id, Pids = offered[0].Pids, Names = offered[0].Names, Kind = offered[0].Kind,
                Experimental = offered[0].Experimental, Sha256 = new string('0', 64)
            };
            string root3 = TempRoot("CompatMods-tamper");
            CompatPatchInstaller.CompatWriteReport rep3;
            string t3;
            string err3 = CompatPatchInstaller.WriteFolder(root3, new List<CompatPatchInfo> { bad }, zips, out t3, out rep3);
            bool tamperRefused = err3 == null && rep3.Installed.Count == 0 && rep3.Failed.Count == 1
                                 && !Directory.Exists(Path.Combine(t3, "Patches"));

            // 같은 이름의 남의 폴더는 건드리지 않는다
            string root4 = TempRoot("CompatMods-busy");
            string foreign = Path.Combine(root4, CompatPatchLogic.FolderName, "About");
            Directory.CreateDirectory(foreign);
            File.WriteAllText(Path.Combine(foreign, "About.xml"), "<ModMetaData><packageId>someone.else</packageId></ModMetaData>");
            CompatPatchInstaller.CompatWriteReport rep4;
            string t4;
            string err4 = CompatPatchInstaller.WriteFolder(root4, offered, zips, out t4, out rep4);
            bool busyKept = err4 == "busy" && File.ReadAllText(Path.Combine(foreign, "About.xml")).Contains("someone.else");

            bool noTemp = new[] { root, root3, root4 }.All(r => Directory.GetDirectories(r).All(d => !Path.GetFileName(d).Contains(".tmp-")));
            try { Directory.Delete(Path.Combine(GenFilePaths.SaveDataFolderPath, "modlang-selftest-tmp"), true); } catch { }
            bool cleaned = !Directory.Exists(root);
            bool configUnchanged = DiskModsConfig() == diskBefore;
            detail = "ids=" + ids + " err=" + (err ?? "none") + " installed=" + rep.Installed.Count + " failed=" + rep.Failed.Count
                     + " loadAfter=" + loadAfter + " sha=" + shaOk + " " + removalInfo + " tamperRefused=" + tamperRefused
                     + " busyKept=" + busyKept + " noTemp=" + noTemp + " cleaned=" + cleaned + " configUnchanged=" + configUnchanged
                     + (rep.Failed.Count > 0 ? " why=" + string.Join("; ", rep.Failed.ToArray()) : "");
            return first && removal && tamperRefused && busyKept && noTemp && cleaned && configUnchanged;
        }

        static void StepPersonal(Action<bool, string> done)
        {
            var mod = LoadedModManager.RunningModsListForReading.FirstOrDefault(m => m != null && OrderGuard.Norm(m.PackageId) == SynthAddon);
            if (mod == null) { done(false, "synthetic addon " + SynthAddon + " is not running (selftest needs it for a known string set)"); return; }
            var items = PersonalExtract.Extract(mod);
            if (items == null || items.Count == 0) { done(false, "extract returned nothing"); return; }

            string root = TempRoot("Personal");
            string cache = Path.Combine(root, "cache.json");
            string diskBefore = DiskModsConfig();
            int requests = 0;

            // 오프라인 스텁 — 요청(id → 영어)마다 OpenAI 형식 응답을 만든다. 'Drop' 이 든 항목은 일부러 {0} 을 빼서 버려지는지 본다.
            // (접두어에 [] 를 쓰면 자리표시자로 세므로 "KO: " 를 쓴다)
            Func<List<KeyValuePair<string, string>>, string> stub = pairs =>
            {
                requests++;
                var content = new StringBuilder("{");
                for (int i = 0; i < pairs.Count; i++)
                {
                    string en = pairs[i].Value ?? "";
                    string ko = en.Contains("Drop") ? "KO: 자리표시자 없음" : "KO: " + en;
                    if (i > 0) content.Append(',');
                    content.Append('"').Append(MiniJson.Escape(pairs[i].Key)).Append("\":\"").Append(MiniJson.Escape(ko)).Append('"');
                }
                content.Append('}');
                return "{\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":\"" + MiniJson.Escape(content.ToString())
                       + "\"}}],\"usage\":{\"total_tokens\":42}}";
            };

            PersonalTranslator.StartSelftest(mod, items, LlmProviders.Find("openai"), root, cache, stub, delegate (PersonalJob job, string id)
            {
                string folder = Path.Combine(root, TransUtil.PersonalFolderName(mod.PackageId));
                bool about = File.Exists(Path.Combine(folder, "About", "About.xml"));
                var xmls = Directory.Exists(Path.Combine(folder, "Languages"))
                    ? Directory.GetFiles(Path.Combine(folder, "Languages"), "*.xml", SearchOption.AllDirectories) : new string[0];
                string all = string.Join("\n", xmls.Select(f => File.ReadAllText(f, Encoding.UTF8)).ToArray());
                bool hasKo = all.Contains("KO: ");
                bool placeholderKept = all.Contains("{0}");
                bool configUnchanged = DiskModsConfig() == diskBefore;
                bool notActive = !ModsConfig.IsActive(TransUtil.PersonalPackageId(mod.PackageId));
                try { Directory.Delete(Path.Combine(GenFilePaths.SaveDataFolderPath, "modlang-selftest-tmp"), true); } catch { }
                done(id != null && about && hasKo && placeholderKept && job.dropped >= 1 && configUnchanged && notActive,
                    "items=" + items.Count + " requests=" + requests + " translated=" + job.results.Count + " dropped(placeholder)=" + job.dropped
                    + " failed=" + job.failed + " files=" + xmls.Length + " about=" + about + " placeholderKept=" + placeholderKept
                    + " notActivated=" + notActive + " configUnchanged=" + configUnchanged);
            });
        }

        static void StepLogPreview(Action<bool, string> done)
        {
            string path = Application.consoleLogPath;
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) { done(false, "no log file at '" + path + "'"); return; }
            string raw;
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var reader = new StreamReader(fs, Encoding.UTF8)) raw = reader.ReadToEnd();

            string text = LogMask.Truncate(raw);
            int count;
            string masked = LogMask.Mask(text, out count);
            // 원문에 있던 사용자 이름 경로(/home/이름/, C:\Users\이름\, /Users/이름/)가 미리보기에 남지 않아야 한다.
            var userPath = new System.Text.RegularExpressions.Regex(@"(/home/|[A-Za-z]:[\\/]Users[\\/]|/Users/)(?!<user>)[^\\/\r\n""'<>|:*?]+[\\/]");
            int rawUserPaths = userPath.Matches(raw).Count;
            int leftUserPaths = userPath.Matches(masked).Count;
            bool homeHidden = rawUserPaths > 0 && leftUserPaths == 0;
            var dlg = new Dialog_ModlangLogPreview(masked, count);

            // 제보 JSON 은 만들기·검사만 한다(서버로 보내지 않음).
            var analysis = new Dictionary<string, object> { { "verdict", "warn" }, { "groups", new List<object>() } };
            string json = UserReport.BuildSubmission(analysis, ModlangRequests.ActivePackageIds(), VersionControl.CurrentVersionStringWithRev);
            string verr = UserReport.Validate(json);
            done(dlg != null && masked.Length > 0 && count > 0 && homeHidden && verr == null,
                "rawChars=" + raw.Length + " previewChars=" + masked.Length + " masked=" + count + " userPathsInRaw=" + rawUserPaths + " userPathsLeft=" + leftUserPaths
                + " reportValid=" + (verr ?? "ok"));
        }

        // ================= 사고 재현 =================

        public static void BeginIncident()
        {
            string stage = IncidentStage;
            resultName = "modlang-incident-" + stage + ".json";
            Log.Message("[modLang selftest] INCIDENT " + stage + " isolated=" + Isolated);
            if (!Isolated)
            {
                Record("isolation", false, "refusing to run without -savedatafolder=", 0);
                Quit();
                return;
            }

            var cur = ModListBackups.CurrentActive();
            if (stage == "stage1")
            {
                // 1) 지금(올바른) 순서로 정상 시작했는지
                bool good = cur.IndexOf(SynthBase) >= 0 && cur.IndexOf(SynthAddon) > cur.IndexOf(SynthBase);
                Record("stage1_loaded_good_order", good && !ModlangWatcher.LastGameSaidReset, "active=" + Join(cur), 0);

                // 2) 새 보호 장치: addon 을 base 앞에 두는 제안은 거부되어야 한다
                var bad = ViolatingOrder(cur);
                string diskBefore = DiskModsConfig();
                bool applied = SortClient.Apply(new SortResult { order = bad }, false);
                var viol = SortClient.GuardViolations(cur, bad);
                Record("stage1_guard_refuses", !applied && DiskModsConfig() == diskBefore,
                    "proposed=" + Join(bad) + " applied=" + applied + " violations=" + string.Join(" | ", viol.Select(v => v.ToString()).ToArray()), 0);

                // 3) 옛 동작 흉내: 보호 없이 그대로 저장(옛 SortClient.Apply 와 같은 SetActiveToList+Save). 백업은 새 코드처럼 남긴다.
                bool backed = ModListBackups.BeforeChange("incident-legacy-apply");
                ModsConfig.SetActiveToList(bad);
                ModsConfig.Save();
                var disk = DiskActive();
                Record("stage1_legacy_apply_saved_bad_order", backed && Same(disk, bad), "backup=" + backed + " disk=" + Join(disk), 0);
                Quit();
                return;
            }

            if (stage == "stage2")
            {
                // 게임이 예외로 목록을 초기화한 복구 세션 — 동반 모드는 꺼진 상태여야 하고, 감시자는 살아 있어야 한다.
                bool running = ModlangWatcher.LastCompanionRunning;
                bool said = ModlangWatcher.LastGameSaidReset;
                bool vanilla = cur.All(ModListBackups.IsOfficial);
                Record("stage2_game_reset_list", said && vanilla && !running,
                    "gameSaidReset=" + said + " activeNow=" + Join(cur) + " companionRunning=" + running, 0);
                Record("stage2_watcher_offered_restore", ModlangWatcher.LastOffered,
                    "offered=" + ModlangWatcher.LastOffered + " backup=" + Path.GetFileName(ModlangWatcher.LastBackup ?? ""), 0);

                int n = 0;
                bool restored = ModlangWatcher.LastBackup != null && ModListBackups.Restore(ModlangWatcher.LastBackup, out n);
                var disk = DiskActive();
                bool good = disk.IndexOf(SynthBase) >= 0 && disk.IndexOf(SynthAddon) > disk.IndexOf(SynthBase) && disk.Contains(ModListBackups.SelfId);
                Record("stage2_restore_wrote_backup_list", restored && good, "restored=" + restored + " disk=" + Join(disk), 0);
                Quit();
                return;
            }

            if (stage == "stage3")
            {
                bool running = ModlangWatcher.LastCompanionRunning;
                bool synthLoaded = LoadedModManager.RunningModsListForReading.Any(m => OrderGuard.Norm(m.PackageId) == SynthAddon)
                                   && LoadedModManager.RunningModsListForReading.Any(m => OrderGuard.Norm(m.PackageId) == SynthBase);
                Record("stage3_restored_list_loads", running && synthLoaded && !ModlangWatcher.LastGameSaidReset,
                    "companionRunning=" + running + " synthModsRunning=" + synthLoaded + " gameSaidReset=" + ModlangWatcher.LastGameSaidReset + " active=" + Join(cur), 0);
                Quit();
                return;
            }

            Record("incident_stage", false, "unknown stage '" + stage + "'", 0);
            Quit();
        }
    }
}
