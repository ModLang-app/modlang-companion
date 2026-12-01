using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using RimWorld;
using UnityEngine.Networking;
using Verse;

namespace ModlangCompanion
{
    /// 공개된 한국어 번역을 모아 하나의 번역팩 모드로 설치한다.
    /// 서버로 보내는 것은 활성 모드의 packageId와, 요청한 slug 목록뿐이다.
    /// 팩은 모드별 zip을 내용 주소(slug+해시가 박힌 URL)로 받아 Config/modLang/packcache에 캐시한다 — 그 밖에는 보내지 않는다.
    public static class PackInstaller
    {
        public const string PackPackageId = "modlang.koreanpack";
        const string TargetFolderName = "modLang_Korean_Pack";
        const string AboutPath = PackLogic.AboutPath;

        /// 설치 흐름이 진행 중이면 추가 클릭은 아무것도 하지 않는다.
        static bool busy;

        public static void Start()
        {
            if (busy) return;
            if (!ModlangConsent.Ensure()) return;

            busy = true;
            try
            {
                ModlangRequests.Post("/v1/check" + Str.LangQuery(), ModlangRequests.ExternalPackageIdsJson(), OnCheckResponse);
            }
            catch (Exception e)
            {
                Log.Error("[modLang] could not start the pack install: " + e);
                busy = false;
                Messages.Message("ModlangPackFailed".Translate(), MessageTypeDefOf.RejectInput, false);
            }
        }

        static void OnCheckResponse(UnityWebRequest req)
        {
            List<string> slugs;
            List<Dictionary<string, string>> items;
            try
            {
                if (req.result != UnityWebRequest.Result.Success)
                {
                    busy = false;
                    Messages.Message("ModlangPackFailed".Translate(), MessageTypeDefOf.RejectInput, false);
                    return;
                }

                string text = req.downloadHandler != null ? req.downloadHandler.text : null;
                items = MiniJson.ParseItems(text);
                slugs = PublishedSlugs(items);
            }
            catch (Exception e)
            {
                Log.Error("[modLang] could not read the pack check response: " + e);
                busy = false;
                Messages.Message("ModlangPackFailed".Translate(), MessageTypeDefOf.RejectInput, false);
                return;
            }

            // 설치된 팩에 든 모드가 이제 배포 중단(라이선스·번역 금지·내림)이면 먼저 알린다(결정 0042).
            // 팩 폴더는 사용자가 [계속]을 눌러야 새 판으로 바뀐다 — 몰래 지우지 않는다.
            List<WithdrawnPack> withdrawn;
            try
            {
                withdrawn = WithdrawnInInstalledPack(items);
            }
            catch (Exception e)
            {
                Log.Warning("[modLang] could not compare the installed pack: " + e.Message);
                withdrawn = new List<WithdrawnPack>();
            }

            if (withdrawn.Count > 0)
            {
                string body = "ModlangPackWithdrawnBody".Translate(withdrawn.Count) + "\n\n" + PackLogic.WithdrawnLines(withdrawn, 10)
                    + "\n\n" + (slugs.Count > 0 ? "ModlangPackWithdrawnUpdate".Translate() : "ModlangPackWithdrawnKeep".Translate());
                if (slugs.Count == 0)
                {
                    busy = false;
                    Find.WindowStack.Add(new Dialog_MessageBox(body, title: "ModlangPackWithdrawnTitle".Translate()));
                    return;
                }
                busy = false; // 창을 닫기만 해도 다시 누를 수 있게 — [계속]이 다시 잠근다
                Find.WindowStack.Add(new Dialog_MessageBox(
                    body,
                    "ModlangPackWithdrawnContinue".Translate(),
                    delegate { if (busy) return; busy = true; RequestPack(slugs, items); },
                    "ModlangLater".Translate(),
                    null,
                    "ModlangPackWithdrawnTitle".Translate()));
                return;
            }

            if (slugs.Count == 0)
            {
                busy = false;
                Messages.Message("ModlangNoPacks".Translate(), MessageTypeDefOf.NeutralEvent, false);
                return;
            }

            RequestPack(slugs, items);
        }

        static void RequestPack(List<string> slugs, List<Dictionary<string, string>> items)
        {
            List<PackRef> plan = null;
            try { plan = PackFetchLogic.Plan(items); }
            catch (Exception e) { Log.Warning("[modLang] could not plan per-mod packs: " + e.Message); }

            if (plan == null) { RequestPackJson(slugs); return; }
            FetchPacks(plan, slugs);
        }

        /// 옛 경로: 서버가 만든 pack.json 한 장. 모든 실패의 대비책.
        static void RequestPackJson(List<string> slugs)
        {
            try
            {
                ModlangRequests.Post("/v1/pack.json", ModlangRequests.Json("slugs", slugs), OnPackResponse);
            }
            catch (Exception e)
            {
                Log.Error("[modLang] could not request the pack: " + e);
                busy = false;
                Messages.Message("ModlangPackFailed".Translate(), MessageTypeDefOf.RejectInput, false);
            }
        }

        static string CacheDir()
        {
            return Path.Combine(Path.Combine(GenFilePaths.ConfigFolderPath, "modLang"), "packcache");
        }

        /// 모드별 zip 을 캐시에서 꺼내고, 빠진 것만 묶음/개별 GET 으로 받은 뒤 합쳐 설치한다.
        static void FetchPacks(List<PackRef> plan, List<string> slugs)
        {
            var zips = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            var missing = new List<PackRef>();
            string dir = CacheDir();

            foreach (var r in plan)
            {
                try
                {
                    string path = Path.Combine(dir, PackFetchLogic.CacheFileName(r));
                    if (File.Exists(path))
                    {
                        byte[] bytes = File.ReadAllBytes(path);
                        if (PackFetchLogic.Verify(bytes, r)) { zips[r.Name] = bytes; continue; }
                    }
                    missing.Add(r);
                }
                catch (Exception)
                {
                    missing.Add(r);
                }
            }

            if (missing.Count == 0)
            {
                FinishFetch(plan, zips, new List<PackRef>(), slugs);
                return;
            }

            if (PackFetchLogic.UseBundle(missing.Count)) FetchBundle(plan, slugs, zips, missing);
            else FetchIndividually(plan, slugs, zips, missing);
        }

        static void Fallback(List<string> slugs, string why)
        {
            Log.Warning("[modLang] per-mod pack download failed, using pack.json: " + why);
            RequestPackJson(slugs);
        }

        static void FetchBundle(List<PackRef> plan, List<string> slugs, Dictionary<string, byte[]> zips, List<PackRef> missing)
        {
            try
            {
                ModlangRequests.Post("/v1/packs/bundle", PackFetchLogic.BundleBody(missing), delegate (UnityWebRequest req)
                {
                    try
                    {
                        if (req.result != UnityWebRequest.Result.Success)
                        {
                            // 붐빔(503·429 — 다시 묻기를 다 쓴 뒤)·너무 큼(413)·끊김: pack.json(서버가 더 비싼 경로) 대신
                            // 모드별 GET(내용 주소·가장자리 캐시)으로 받는다(T-166).
                            BundleToIndividual(plan, slugs, zips, missing, null, "bundle http " + req.responseCode + " " + req.error);
                            return;
                        }
                        var got = PackFetchLogic.SplitBundle(req.downloadHandler != null ? req.downloadHandler.data : null, missing);
                        foreach (var kv in got) zips[kv.Key] = kv.Value;
                        if (got.Count != missing.Count)
                        {
                            BundleToIndividual(plan, slugs, zips, missing, got, "bundle incomplete");
                            return;
                        }
                        FinishFetch(plan, zips, missing, slugs);
                    }
                    catch (Exception e)
                    {
                        BundleToIndividual(plan, slugs, zips, missing, null, "bundle " + e.Message);
                    }
                }, 120);
            }
            catch (Exception e)
            {
                Fallback(slugs, "bundle request " + e.Message);
            }
        }

        /// 묶음에서 못 받은 것만 모드별 GET 으로. 받은 것(got)은 이미 zips 에 있다. 저장할 목록은 missing 전체.
        static void BundleToIndividual(List<PackRef> plan, List<string> slugs, Dictionary<string, byte[]> zips, List<PackRef> missing,
            Dictionary<string, byte[]> got, string why)
        {
            Log.Warning("[modLang] pack bundle failed, downloading per mod instead: " + why);
            var rest = PackFetchLogic.NotReceived(missing, got);
            if (rest.Count == 0) { FinishFetch(plan, zips, missing, slugs); return; }
            FetchIndividually(plan, slugs, zips, rest, missing);
        }

        /// 서버가 붐벼 모드별 GET 도 거절했다 — pack.json 으로 가지 않고 나중에 다시 하라고 알린다(T-166).
        static void ServerBusy(string why)
        {
            Log.Warning("[modLang] pack download stopped, server busy: " + why);
            busy = false;
            Messages.Message("ModlangServerBusy".Translate(), MessageTypeDefOf.RejectInput, false);
        }

        // 개별 GET 의 동시 실행 상태.
        class FetchState
        {
            public List<PackRef> Missing;
            public List<PackRef> Downloaded; // 캐시에 저장할 것(묶음에서 이어 온 경우 묶음 몫까지)
            public Dictionary<string, byte[]> Zips;
            public int Next;
            public int InFlight;
            public bool Failed;
        }

        static void FetchIndividually(List<PackRef> plan, List<string> slugs, Dictionary<string, byte[]> zips, List<PackRef> missing,
            List<PackRef> downloaded = null)
        {
            var st = new FetchState { Missing = missing, Downloaded = downloaded ?? missing, Zips = zips };
            int initial = Math.Min(PackFetchLogic.Concurrency, missing.Count);
            for (int i = 0; i < initial; i++) StartOne(plan, slugs, st);
        }

        static void StartOne(List<PackRef> plan, List<string> slugs, FetchState st)
        {
            if (st.Failed || st.Next >= st.Missing.Count) return;
            var r = st.Missing[st.Next];
            st.Next++;
            st.InFlight++;
            try
            {
                ModlangRequests.Get(ModlangRequests.BaseUrl + r.Url, delegate (UnityWebRequest req)
                {
                    try
                    {
                        st.InFlight--;
                        if (st.Failed) return;
                        if (req.result != UnityWebRequest.Result.Success || !PackFetchLogic.Verify(req.downloadHandler != null ? req.downloadHandler.data : null, r))
                        {
                            st.Failed = true;
                            long code = req.responseCode;
                            if (req.result != UnityWebRequest.Result.Success && !PackFetchLogic.PackJsonAfterGetFailure(code))
                                ServerBusy("get " + r.Name + " http " + code);
                            else
                                Fallback(slugs, "get " + r.Name);
                            return;
                        }
                        st.Zips[r.Name] = req.downloadHandler.data;
                        if (st.Next < st.Missing.Count) StartOne(plan, slugs, st);
                        else if (st.InFlight == 0) FinishFetch(plan, st.Zips, st.Downloaded, slugs);
                    }
                    catch (Exception e)
                    {
                        if (!st.Failed) { st.Failed = true; Fallback(slugs, "get " + e.Message); }
                    }
                }, 60);
            }
            catch (Exception e)
            {
                st.InFlight--;
                if (!st.Failed) { st.Failed = true; Fallback(slugs, "get request " + e.Message); }
            }
        }

        /// 받은 zip 을 캐시에 저장·정리하고, 합쳐서 설치한다. busy 는 여기서 지운다.
        static void FinishFetch(List<PackRef> plan, Dictionary<string, byte[]> zips, List<PackRef> downloaded, List<string> slugs)
        {
            string dir = CacheDir();
            try { Directory.CreateDirectory(dir); }
            catch (Exception) { }

            foreach (var r in downloaded)
            {
                try
                {
                    byte[] bytes;
                    if (!zips.TryGetValue(r.Name, out bytes)) continue;
                    File.WriteAllBytes(Path.Combine(dir, PackFetchLogic.CacheFileName(r)), bytes);
                }
                catch (Exception e)
                {
                    Log.Warning("[modLang] could not cache pack " + r.Name + ": " + e.Message);
                }
            }
            PruneCache(dir, plan);

            List<string> included;
            Dictionary<string, string> files;
            try
            {
                files = PackFetchLogic.Merge(plan, zips, out included);
            }
            catch (Exception e)
            {
                Log.Warning("[modLang] could not merge packs: " + e.Message);
                files = null;
                included = null;
            }

            if (files == null)
            {
                Fallback(slugs, "merge failed"); // busy 는 pack.json 경로가 지운다
                return;
            }

            int count = included != null ? included.Count : 0;
            try
            {
                InstallFiles(files, count);
            }
            catch (Exception e)
            {
                Log.Error("[modLang] pack install failed: " + e);
                Messages.Message("ModlangPackFailed".Translate(), MessageTypeDefOf.RejectInput, false);
            }
            finally
            {
                busy = false;
            }
        }

        /// 캐시 폴더에서 이번 계획에 없는 팩 파일만 지운다(다른 파일은 건드리지 않는다).
        static void PruneCache(string dir, List<PackRef> plan)
        {
            try
            {
                if (!Directory.Exists(dir)) return;
                var keep = new HashSet<string>(StringComparer.Ordinal);
                foreach (var r in plan) keep.Add(PackFetchLogic.CacheFileName(r));
                foreach (var path in Directory.GetFiles(dir))
                {
                    try
                    {
                        string name = Path.GetFileName(path);
                        if (!PackFetchLogic.IsCacheFileName(name)) continue;
                        if (keep.Contains(name)) continue;
                        File.Delete(path);
                    }
                    catch (Exception) { }
                }
            }
            catch (Exception e)
            {
                Log.Warning("[modLang] could not prune pack cache: " + e.Message);
            }
        }

        /// 점검 응답 중 지금 설치된 우리 팩(About.xml loadAfter)에 들어 있는데 배포가 멈춘 모드. 점검 창도 쓴다.
        public static List<WithdrawnPack> WithdrawnInInstalledPack(string checkJson)
        {
            string about = InstalledAboutXml(GenFilePaths.ModsFolderPath);
            if (about == null) return new List<WithdrawnPack>();
            return PackLogic.Withdrawn(PackLogic.InstalledPackageIds(about), MiniJson.ParseItems(checkJson));
        }

        public static List<WithdrawnPack> WithdrawnInInstalledPack(List<Dictionary<string, string>> items)
        {
            string about = InstalledAboutXml(GenFilePaths.ModsFolderPath);
            if (about == null) return new List<WithdrawnPack>();
            return PackLogic.Withdrawn(PackLogic.InstalledPackageIds(about), items);
        }

        /// 점검 창용(T-123): 설치된 우리 팩에 든 모드 packageId(About.xml loadAfter). 팩이 없으면 null.
        public static List<string> InstalledIncluded()
        {
            string about = InstalledAboutXml(GenFilePaths.ModsFolderPath);
            return about == null ? null : PackLogic.InstalledPackageIds(about);
        }

        static string InstalledAboutXml(string modsFolder)
        {
            try
            {
                string target = Path.Combine(modsFolder, TargetFolderName);
                if (!Directory.Exists(target) || !IsOurPack(target)) return null;
                return File.ReadAllText(Path.Combine(target, "About", "About.xml"));
            }
            catch (Exception)
            {
                return null;
            }
        }

        static List<string> PublishedSlugs(List<Dictionary<string, string>> items)
        {
            var slugs = new List<string>();
            var seen = new HashSet<string>();

            foreach (var it in items)
            {
                string slug;
                string korean;
                if (!it.TryGetValue("slug", out slug) || string.IsNullOrEmpty(slug)) continue;
                if (!it.TryGetValue("korean", out korean) || korean != "published") continue;
                if (!seen.Add(slug)) continue;
                slugs.Add(slug);
            }
            return slugs;
        }

        static void OnPackResponse(UnityWebRequest req)
        {
            try
            {
                Install(req);
            }
            catch (Exception e)
            {
                Log.Error("[modLang] pack install failed: " + e);
                Messages.Message("ModlangPackFailed".Translate(), MessageTypeDefOf.RejectInput, false);
            }
            finally
            {
                busy = false;
            }
        }

        static void Install(UnityWebRequest req)
        {
            if (req.result != UnityWebRequest.Result.Success)
            {
                Messages.Message("ModlangPackFailed".Translate(), MessageTypeDefOf.RejectInput, false);
                return;
            }

            string json = req.downloadHandler != null ? req.downloadHandler.text : null;
            var files = MiniJson.ParseStringMap(json, "files");
            var included = MiniJson.ParseStringArray(json, "included");
            InstallFiles(files, included != null ? included.Count : 0);
        }

        /// 이미 파싱한 (files, includedCount) 로 검증·저장·활성화까지. WriteFiles 오류 코드는 그대로 안내로 바뀐다.
        static void InstallFiles(Dictionary<string, string> files, int includedCount)
        {
            string target;
            string err = WriteFiles(files, includedCount, GenFilePaths.ModsFolderPath, out target);
            if (err != null)
            {
                Messages.Message((err == "busy" ? "ModlangPackFolderBusy" : "ModlangPackFailed").Translate(), MessageTypeDefOf.RejectInput, false);
                return;
            }

            try
            {
                ModLister.RebuildModList();
                if (!ModsConfig.IsActive(PackPackageId) && ModListBackups.ManagerBlocks(PackPackageId, "modLang Korean Pack", true, "pack"))
                {
                    return; // 모드 관리 도구가 목록을 맡는다 — 안내만(T-096)
                }
                if (!ModsConfig.IsActive(PackPackageId))
                {
                    // 목록을 바꾸기 전에 백업 — 못 쓰면 켜지 않는다(파일은 남는다).
                    if (!ModListBackups.BeforeChange("pack"))
                    {
                        Messages.Message("ModlangPackFailed".Translate(), MessageTypeDefOf.RejectInput, false);
                        return;
                    }
                    ModsConfig.SetActive(PackPackageId, true);
                    ModsConfig.Save();
                }
            }
            catch (Exception e)
            {
                Log.Error("[modLang] could not activate the pack mod: " + e);
                Messages.Message("ModlangPackFailed".Translate(), MessageTypeDefOf.RejectInput, false);
                return;
            }

            Find.WindowStack.Add(new Dialog_MessageBox(
                "ModlangPackInstalled".Translate(includedCount),
                "ModlangRestart".Translate(),
                delegate { GenCommandLine.Restart(); },
                "ModlangLater".Translate(),
                null));
        }

        /// pack.json 응답을 검증하고 modsFolder/modLang_Korean_Pack 에 쓴다. 성공하면 null, 아니면 오류 코드("invalid"·"unsafe"·"busy"·"io").
        /// 모드 목록은 건드리지 않는다(자가 시험은 임시 폴더를 넘긴다).
        public static string WritePack(string json, string modsFolder, out string target, out int includedCount)
        {
            var files = MiniJson.ParseStringMap(json, "files");
            var included = MiniJson.ParseStringArray(json, "included");
            includedCount = included != null ? included.Count : 0;
            return WriteFiles(files, includedCount, modsFolder, out target);
        }

        /// (files, includedCount) 를 검증해 modsFolder/modLang_Korean_Pack 에 쓴다. 성공하면 null, 아니면 오류 코드("invalid"·"unsafe"·"busy"·"io").
        /// 모드 목록은 건드리지 않는다(자가 시험은 임시 폴더를 넘긴다).
        public static string WriteFiles(Dictionary<string, string> files, int includedCountIn, string modsFolder, out string target)
        {
            target = Path.Combine(modsFolder, TargetFolderName);

            // 디스크를 건드리기 전에 내용과 모든 경로를 검증한다.
            if (files == null || files.Count == 0 || !HasPackIdentity(files))
            {
                Log.Warning("[modLang] pack has no modlang About.xml, aborting");
                return "invalid";
            }

            foreach (var path in files.Keys)
            {
                if (IsSafePackPath(path)) continue;
                Log.Warning("[modLang] pack contains an unsafe path, aborting: " + path);
                return "unsafe";
            }

            string temp = Path.Combine(modsFolder, TargetFolderName + ".tmp-" + DateTime.UtcNow.Ticks);

            if (Directory.Exists(target) && !IsOurPack(target)) return "busy";

            // 임시 폴더에 전부 쓴 뒤에만 기존 팩 폴더를 교체한다.
            try
            {
                if (Directory.Exists(temp)) Directory.Delete(temp, true);
                Directory.CreateDirectory(temp);

                var utf8 = new UTF8Encoding(false);
                foreach (var kv in files)
                {
                    string full = Path.Combine(temp, kv.Key.Replace('/', Path.DirectorySeparatorChar));
                    string dir = Path.GetDirectoryName(full);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                    File.WriteAllText(full, kv.Value ?? "", utf8);
                }

                if (!IsOurPack(temp)) throw new InvalidOperationException("written pack is missing its modlang packageId");

                if (Directory.Exists(target))
                {
                    if (!IsOurPack(target)) throw new InvalidOperationException("target folder is not the modlang pack");
                    Directory.Delete(target, true);
                }

                Directory.Move(temp, target);
            }
            catch (Exception e)
            {
                Log.Error("[modLang] could not write the pack files: " + e);
                try
                {
                    if (Directory.Exists(temp)) Directory.Delete(temp, true);
                }
                catch (Exception cleanup)
                {
                    Log.Warning("[modLang] could not clean up the temp pack folder: " + cleanup.Message);
                }
                return "io";
            }
            return null;
        }

        /// 확인 응답에서 공개된 번역의 slug 목록(자가 시험도 쓴다).
        public static List<string> PublishedSlugsOf(string json) { return PublishedSlugs(MiniJson.ParseItems(json)); }

        /// About/About.xml이 우리 팩의 packageId를 담고 있는지.
        static bool HasPackIdentity(Dictionary<string, string> files)
        {
            string about;
            if (!files.TryGetValue(AboutPath, out about) || string.IsNullOrEmpty(about)) return false;
            return about.Contains("<packageId>" + PackPackageId + "</packageId>");
        }

        /// 경로 규칙은 PackLogic(순수, 시험 있음): About/About.xml·Languages/ 이하·LICENSE_ATTRIBUTION/<이름>.txt 만.
        static bool IsSafePackPath(string path) { return PackLogic.IsSafePackPath(path); }

        /// 설정 창 상태 줄용: 설치된 우리 팩의 About.xml 수정 시각(= 설치·갱신 시각). 없거나 우리 팩이 아니면 null.
        public static DateTime? InstalledAt(string modsFolder)
        {
            try
            {
                string target = Path.Combine(modsFolder, TargetFolderName);
                if (!Directory.Exists(target) || !IsOurPack(target)) return null;
                return File.GetLastWriteTime(Path.Combine(target, "About", "About.xml"));
            }
            catch (Exception)
            {
                return null;
            }
        }

        static bool IsOurPack(string folder)
        {
            try
            {
                string about = Path.Combine(folder, "About", "About.xml");
                if (!File.Exists(about)) return false;
                return File.ReadAllText(about).Contains("<packageId>" + PackPackageId + "</packageId>");
            }
            catch (Exception e)
            {
                Log.Warning("[modLang] could not read existing pack folder: " + e.Message);
                return false;
            }
        }
    }
}
