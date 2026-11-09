using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using RimWorld;
using UnityEngine.Networking;
using Verse;

namespace ModlangCompanion
{
    /// 검증된 modLang 호환 패치를 로컬 모드 하나(modLang_CompatPatches, modlang.compatpatches)에 받아 넣는다.
    /// 서버로 보내는 것은 켜 둔 모드의 packageId 뿐이다(동의 뒤에만). 계약: web/docs/API.md 「호환 패치」.
    public static class CompatPatchInstaller
    {
        static bool busy;

        /// 지난 점검에서 받은 목록(점검 결과 창이 쓴다).
        public static List<CompatPatchInfo> LastOffered = new List<CompatPatchInfo>();

        static bool ExperimentalOptIn
        {
            get { var s = CompanionMod.Settings; return s != null && s.compatExperimental; }
        }

        public static string TargetFolder(string modsFolder) { return Path.Combine(modsFolder, CompatPatchLogic.FolderName); }

        // ---------------- 목록 ----------------

        /// 켜 둔 모드로 쓸 수 있는 패치 목록을 받는다. 실패하면 null 을 넘긴다.
        public static void FetchList(Action<List<CompatPatchInfo>> callback)
        {
            if (!ModlangConsent.Granted) { callback(null); return; }
            var active = ModlangRequests.ActivePackageIds();
            bool exp = ExperimentalOptIn;
            ModlangRequests.Get(ModlangRequests.BaseUrl + CompatPatchLogic.ListPath(active, exp), delegate (UnityWebRequest req)
            {
                List<CompatPatchInfo> list = null;
                try
                {
                    if (req.result == UnityWebRequest.Result.Success && req.responseCode >= 200 && req.responseCode < 300)
                        list = CompatPatchLogic.Applicable(CompatPatchLogic.ParseList(req.downloadHandler != null ? req.downloadHandler.text : null), active, exp);
                    else
                        Log.Warning("[modLang] compat patch list request failed: " + req.responseCode + " " + req.error);
                }
                catch (Exception e)
                {
                    Log.Warning("[modLang] could not read the compat patch list: " + e.Message);
                    list = null;
                }
                if (list != null) LastOffered = list;
                callback(list);
            });
        }

        /// 로컬 폴더에 지금 들어 있는 패치(기록 파일 기준, 실제 파일이 있는 것만).
        public static List<CompatPatchInfo> Installed(string modsFolder)
        {
            var r = new List<CompatPatchInfo>();
            try
            {
                string target = TargetFolder(modsFolder);
                if (!IsOurFolder(target)) return r;
                string rec = Path.Combine(target, CompatPatchLogic.RecordName);
                if (!File.Exists(rec)) return r;
                foreach (var p in CompatPatchLogic.ParseList(File.ReadAllText(rec, Encoding.UTF8)))
                {
                    if (File.Exists(Path.Combine(target, CompatPatchLogic.PatchFile(p.Id).Replace('/', Path.DirectorySeparatorChar)))) r.Add(p);
                }
            }
            catch (Exception e)
            {
                Log.Warning("[modLang] could not read installed compat patches: " + e.Message);
            }
            return r;
        }

        // ---------------- 설치·업데이트 ----------------

        /// 점검 결과 창의 [설치/업데이트]. 목록을 다시 받고 → 필요한 zip 만 받고 → 폴더를 통째로 다시 쓴 뒤 → 모드를 켠다(백업 후).
        public static void Start()
        {
            if (busy) return;
            if (!ModlangConsent.Ensure()) return;
            busy = true;
            try
            {
                FetchList(delegate (List<CompatPatchInfo> offered)
                {
                    if (offered == null) { Fail(); return; }
                    DownloadAll(offered, delegate (Dictionary<int, byte[]> zips) { Finish(offered, zips); });
                });
            }
            catch (Exception e)
            {
                Log.Error("[modLang] could not start the compat patch update: " + e);
                Fail();
            }
        }

        static void Fail()
        {
            busy = false;
            Messages.Message("ModlangCompatFailed".Translate(), MessageTypeDefOf.RejectInput, false);
        }

        /// 로컬과 sha 가 다른(또는 없는) 패치만 받는다. 실패한 것은 빠진다(Finish 가 설치하지 않음).
        public static void DownloadAll(List<CompatPatchInfo> offered, Action<Dictionary<int, byte[]>> after)
        {
            var installed = new Dictionary<int, string>();
            foreach (var p in Installed(GenFilePaths.ModsFolderPath)) installed[p.Id] = p.Sha256;
            var plan = CompatPatchLogic.Plan(installed, offered);
            var zips = new Dictionary<int, byte[]>();
            DownloadNext(plan.Download, 0, zips, after);
        }

        static void DownloadNext(List<int> ids, int index, Dictionary<int, byte[]> zips, Action<Dictionary<int, byte[]>> after)
        {
            if (index >= ids.Count) { after(zips); return; }
            int id = ids[index];
            ModlangRequests.Get(ModlangRequests.BaseUrl + "/v1/compatpatches/" + id + ".zip", delegate (UnityWebRequest req)
            {
                try
                {
                    if (req.result == UnityWebRequest.Result.Success && req.responseCode == 200 && req.downloadHandler != null)
                        zips[id] = req.downloadHandler.data;
                    else
                        Log.Warning("[modLang] compat patch " + id + " download failed: " + req.responseCode + " " + req.error);
                }
                catch (Exception e)
                {
                    Log.Warning("[modLang] compat patch " + id + " download failed: " + e.Message);
                }
                DownloadNext(ids, index + 1, zips, after);
            }, 30);
        }

        static void Finish(List<CompatPatchInfo> offered, Dictionary<int, byte[]> zips)
        {
            try
            {
                string target;
                CompatWriteReport rep;
                string err = WriteFolder(GenFilePaths.ModsFolderPath, offered, zips, out target, out rep);
                if (err != null)
                {
                    Messages.Message((err == "busy" ? "ModlangCompatFolderBusy" : "ModlangCompatFailed").Translate(), MessageTypeDefOf.RejectInput, false);
                    return;
                }

                bool needRestart = rep.Changed;
                if (rep.Installed.Count > 0)
                {
                    ModLister.RebuildModList();
                    if (!ModsConfig.IsActive(CompatPatchLogic.PackageId) && ModListBackups.ManagerBlocks(CompatPatchLogic.PackageId, "modLang Compat Patches"))
                    {
                        return; // 모드 관리 도구가 목록을 맡는다 — 안내만(T-096)
                    }
                    if (!ModsConfig.IsActive(CompatPatchLogic.PackageId))
                    {
                        // 목록을 바꾸기 전에 백업 — 못 쓰면 켜지 않는다(파일은 남는다).
                        if (!ModListBackups.BeforeChange("compatpatch"))
                        {
                            Messages.Message("ModlangCompatFailed".Translate(), MessageTypeDefOf.RejectInput, false);
                            return;
                        }
                        ModsConfig.SetActive(CompatPatchLogic.PackageId, true);
                        ModsConfig.Save();
                        needRestart = true;
                    }
                }

                string summary = "ModlangCompatInstalled".Translate(rep.Installed.Count, rep.Downloaded, rep.Removed.Count, rep.Failed.Count);
                if (rep.Failed.Count > 0) Log.Warning("[modLang] compat patches skipped: " + string.Join("; ", rep.Failed.ToArray()));
                if (needRestart)
                {
                    Find.WindowStack.Add(new Dialog_MessageBox(summary, "ModlangRestart".Translate(), delegate { GenCommandLine.Restart(); },
                        "ModlangLater".Translate(), null));
                }
                else
                {
                    Messages.Message(summary, MessageTypeDefOf.NeutralEvent, false);
                }
            }
            catch (Exception e)
            {
                Log.Error("[modLang] compat patch install failed: " + e);
                Messages.Message("ModlangCompatFailed".Translate(), MessageTypeDefOf.RejectInput, false);
            }
            finally
            {
                busy = false;
            }
        }

        // ---------------- 폴더 쓰기(모드 목록은 건드리지 않음 — 자가 시험은 임시 폴더를 넘긴다) ----------------

        public class CompatWriteReport
        {
            public List<CompatPatchInfo> Installed = new List<CompatPatchInfo>();
            public List<int> Removed = new List<int>();
            public List<string> Failed = new List<string>();
            public int Downloaded;
            public bool Changed;
        }

        /// offered 를 기준으로 폴더를 통째로 다시 쓴다: 같은 sha 의 기존 파일은 다시 검증해 옮기고, zips 의 새 파일은 zip·manifest·sha256·XML 을
        /// 검증해 넣고, offered 에 없는 기존 패치는 빠진다. 임시 폴더에 다 쓴 뒤에만 교체한다. 성공하면 null, 아니면 "busy"·"io".
        public static string WriteFolder(string modsFolder, List<CompatPatchInfo> offered, Dictionary<int, byte[]> zips, out string target, out CompatWriteReport report)
        {
            report = new CompatWriteReport();
            target = TargetFolder(modsFolder);
            if (Directory.Exists(target) && !IsOurFolder(target)) return "busy";

            var installedNow = Installed(modsFolder);
            var installedSha = new Dictionary<int, string>();
            foreach (var p in installedNow) installedSha[p.Id] = p.Sha256;
            var plan = CompatPatchLogic.Plan(installedSha, offered ?? new List<CompatPatchInfo>());
            report.Removed.AddRange(plan.Remove);

            // 디스크를 건드리기 전에 넣을 파일을 모두 검증해 메모리에 모은다.
            var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            foreach (var p in offered ?? new List<CompatPatchInfo>())
            {
                string rel = CompatPatchLogic.PatchFile(p.Id);
                if (!CompatPatchLogic.IsSafeRelPath(rel)) { report.Failed.Add(p.Id + ": unsafe path"); continue; }
                byte[] xml = null;
                string why = null;
                if (plan.Keep.Contains(p.Id))
                {
                    try
                    {
                        xml = File.ReadAllBytes(Path.Combine(target, rel.Replace('/', Path.DirectorySeparatorChar)));
                        if (CompatPatchLogic.Sha256Hex(xml) != p.Sha256) why = "local file changed";
                        else why = CompatPatchLogic.ValidatePatchXml(xml, p);
                    }
                    catch (Exception e) { why = "local read failed: " + e.Message; }
                    // 로컬 파일이 손상됐는데 새로 받은 zip 이 있으면(자가 시험) 그것으로
                    byte[] z;
                    if (why != null && zips != null && zips.TryGetValue(p.Id, out z)) { xml = CompatPatchLogic.VerifyZip(z, p, out why); if (why == null) report.Downloaded++; }
                }
                else
                {
                    byte[] z;
                    if (zips == null || !zips.TryGetValue(p.Id, out z)) why = "not downloaded";
                    else
                    {
                        xml = CompatPatchLogic.VerifyZip(z, p, out why);
                        if (why == null) report.Downloaded++;
                    }
                }
                if (why != null || xml == null) { report.Failed.Add(p.Id + ": " + (why ?? "invalid")); continue; }
                files[rel] = xml;
                report.Installed.Add(p);
            }

            var utf8 = new UTF8Encoding(false);
            files["About/About.xml"] = utf8.GetBytes(CompatPatchLogic.AboutXml(report.Installed));
            files[CompatPatchLogic.RecordName] = utf8.GetBytes(CompatPatchLogic.RecordJson(report.Installed, DateTime.UtcNow.ToString("o")));
            foreach (var rel in files.Keys)
            {
                if (!CompatPatchLogic.IsSafeRelPath(rel)) { Log.Warning("[modLang] unsafe compat path, aborting: " + rel); return "io"; }
            }

            var before = new HashSet<string>(installedNow.Select(p => p.Id + ":" + p.Sha256));
            var after = new HashSet<string>(report.Installed.Select(p => p.Id + ":" + p.Sha256));
            report.Changed = !before.SetEquals(after);

            string temp = Path.Combine(modsFolder, CompatPatchLogic.FolderName + ".tmp-" + DateTime.UtcNow.Ticks);
            try
            {
                if (Directory.Exists(temp)) Directory.Delete(temp, true);
                Directory.CreateDirectory(temp);
                foreach (var kv in files)
                {
                    string full = Path.Combine(temp, kv.Key.Replace('/', Path.DirectorySeparatorChar));
                    string dir = Path.GetDirectoryName(full);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                    File.WriteAllBytes(full, kv.Value);
                }
                if (!IsOurFolder(temp)) throw new InvalidOperationException("written folder is missing its modlang packageId");

                if (Directory.Exists(target))
                {
                    if (!IsOurFolder(target)) throw new InvalidOperationException("target folder is not the modlang compat patch mod");
                    Directory.Delete(target, true);
                }
                Directory.Move(temp, target);
            }
            catch (Exception e)
            {
                Log.Error("[modLang] could not write the compat patch folder: " + e);
                try { if (Directory.Exists(temp)) Directory.Delete(temp, true); }
                catch (Exception cleanup) { Log.Warning("[modLang] could not clean up the temp compat folder: " + cleanup.Message); }
                return "io";
            }
            Log.Message("[modLang] compat patches: installed=" + report.Installed.Count + " downloaded=" + report.Downloaded
                        + " removed=" + report.Removed.Count + " failed=" + report.Failed.Count);
            return null;
        }

        static bool IsOurFolder(string folder)
        {
            try
            {
                string about = Path.Combine(folder, "About", "About.xml");
                return File.Exists(about) && CompatPatchLogic.AboutIsOurs(File.ReadAllText(about));
            }
            catch (Exception e)
            {
                Log.Warning("[modLang] could not read the compat patch folder: " + e.Message);
                return false;
            }
        }
    }
}
