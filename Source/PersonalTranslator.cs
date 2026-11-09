using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using RimWorld;
using UnityEngine;
using UnityEngine.Networking;
using Verse;

namespace ModlangCompanion
{
    /// 개인 번역 요청 한 묶음(최대 preset.Batch 개). 실패 시 attempt=1 로 쪼개 재시도한다.
    public class PersonalBatch
    {
        public List<PersonalItem> items;
        public int attempt;
        public int retries;   // 429 재시도 횟수
    }

    /// 진행 상황 창과 콜백이 함께 보는 작업 상태.
    public class PersonalJob
    {
        public ModContentPack mod;
        public List<PersonalItem> items;                 // 전체 항목(캐시 포함)
        public List<PersonalBatch> queue = new List<PersonalBatch>(); // 남은 배치만

        public int done;      // 처리 완료(성공+실패+버림) 항목 수
        public int failed;    // 번역을 못 받은 항목 수
        public int dropped;   // 플레이스홀더 불일치로 버린 항목 수

        public Dictionary<string, string> results = new Dictionary<string, string>(); // id -> 한국어 (캐시 선반영)
        public bool cancelled;
        public bool finished;
        public List<KeyValuePair<string, string>> glossary; // 없으면 null

        public LlmPreset preset;
        public string baseUrl, model, key, apiVersion;

        public Dictionary<string, CacheEntry> cache = new Dictionary<string, CacheEntry>();
        public string cachePath;
        public string status = "";        // 진행 창 하단 상태 문구(이미 번역됨)
        public bool quotaStopped, authStopped;
        public float lastSend;

        // 자가 시험용: 출력 폴더(null 이면 Mods 폴더), 활성화 여부, 네트워크 대신 응답을 만드는 스텁, 끝났을 때 콜백.
        public string outputRoot;
        public bool activate = true;
        public Func<List<KeyValuePair<string, string>>, string> stub;
        public Action<PersonalJob, string> onFinished;
    }

    /// 사용자 본인 API 키로 모드 문자열을 한국어로 번역해 개인용 번역 모드를 만든다.
    public static class PersonalTranslator
    {
        const int RetryBatchSize = 10;
        const int MaxRateLimitRetries = 3;

        public static bool Busy { get; private set; }

        static string StableKey(string kind, string file, string key)
        {
            return (kind ?? "") + "|" + (file ?? "") + "|" + (key ?? "");
        }

        public static string CachePath(ModContentPack mod)
        {
            if (mod == null) return null;
            return Path.Combine(GenFilePaths.ConfigFolderPath, "modLang", "personal",
                PersonalCacheIo.SafeFileName(mod.PackageId));
        }

        static Dictionary<string, CacheEntry> LoadCache(string path)
        {
            try
            {
                if (File.Exists(path))
                    return PersonalCacheIo.Parse(File.ReadAllText(path, System.Text.Encoding.UTF8));
            }
            catch (Exception e)
            {
                Log.Warning("[modLang] could not read the personal cache: " + e.Message);
            }
            return new Dictionary<string, CacheEntry>();
        }

        public static int CountCached(ModContentPack mod, List<PersonalItem> items)
        {
            if (mod == null || items == null || items.Count == 0) return 0;
            Dictionary<string, CacheEntry> cache;
            try
            {
                cache = LoadCache(CachePath(mod));
            }
            catch (Exception e)
            {
                Log.Warning("[modLang] could not read the personal cache: " + e.Message);
                return 0;
            }
            if (cache == null) return 0;

            int n = 0;
            foreach (var it in items)
            {
                string ko;
                if (PersonalCacheIo.TryGetValid(cache, StableKey(it.Kind, it.File, it.Key),
                        PersonalCacheIo.Hash(it.English), out ko) && !string.IsNullOrEmpty(ko))
                    n++;
            }
            return n;
        }

        public static void Start(ModContentPack mod, List<PersonalItem> items, bool resume)
        {
            if (Busy) return;

            var s = CompanionMod.Settings;
            string cfgError = s != null ? s.ConfigError() : "ModlangPersonalNoKey";
            if (cfgError != null)
            {
                Messages.Message(cfgError.Translate(), MessageTypeDefOf.RejectInput, false);
                return;
            }
            if (mod == null || items == null || items.Count == 0)
            {
                Messages.Message("ModlangPersonalNothing".Translate(), MessageTypeDefOf.RejectInput, false);
                return;
            }

            try
            {
                Busy = true;

                var job = new PersonalJob
                {
                    mod = mod,
                    items = items,
                    preset = s.Preset,
                    baseUrl = s.CurBase,
                    model = s.CurModel,
                    key = s.CurKey,
                    apiVersion = s.azureApiVersion,
                    cachePath = CachePath(mod)
                };

                if (!resume)
                {
                    try { if (File.Exists(job.cachePath)) File.Delete(job.cachePath); }
                    catch (Exception e) { Log.Warning("[modLang] could not clear the personal cache: " + e.Message); }
                }

                try { job.cache = LoadCache(job.cachePath) ?? new Dictionary<string, CacheEntry>(); }
                catch (Exception e)
                {
                    Log.Warning("[modLang] could not read the personal cache: " + e.Message);
                    job.cache = new Dictionary<string, CacheEntry>();
                }

                // 캐시에서 유효한 항목은 결과에 미리 채우고, 나머지만 배치로 나눈다.
                var pending = new List<PersonalItem>();
                foreach (var it in items)
                {
                    string ko;
                    if (PersonalCacheIo.TryGetValid(job.cache, StableKey(it.Kind, it.File, it.Key),
                            PersonalCacheIo.Hash(it.English), out ko) && !string.IsNullOrEmpty(ko))
                        job.results[it.Id] = ko;
                    else
                        pending.Add(it);
                }

                int bs = Math.Max(1, job.preset != null ? job.preset.Batch : 1);
                for (int i = 0; i < pending.Count; i += bs)
                    job.queue.Add(new PersonalBatch { items = pending.GetRange(i, Math.Min(bs, pending.Count - i)) });

                job.done = job.results.Count + job.failed + job.dropped;

                Find.WindowStack.Add(new Dialog_ModlangPersonalProgress(job));

                if (job.queue.Count == 0)
                {
                    // 남은 게 없다 — 캐시만으로 바로 결과물을 쓴다.
                    Finish(job);
                    return;
                }

                if (!ModlangConsent.Granted || string.IsNullOrEmpty(ModlangRequests.BaseUrl))
                {
                    job.glossary = null;
                    Run(job);
                    return;
                }

                ModlangRequests.Get(ModlangRequests.BaseUrl + "/v1/glossary", delegate (UnityWebRequest req)
                {
                    try
                    {
                        if (req.result == UnityWebRequest.Result.Success)
                            job.glossary = ParseGlossary(req.downloadHandler != null ? req.downloadHandler.text : null);
                    }
                    catch (Exception e)
                    {
                        Log.Warning("[modLang] glossary parse failed: " + e.Message);
                        job.glossary = null;
                    }
                    Run(job);
                }, 15);
            }
            catch (Exception e)
            {
                Log.Error("[modLang] could not start personal translation: " + e);
                Messages.Message("ModlangPersonalFailed".Translate(), MessageTypeDefOf.RejectInput, false);
                Busy = false;
            }
        }

        /// [{en, ko}] 목록을 KeyValuePair 리스트로. 실패하면 빈 리스트.
        static List<KeyValuePair<string, string>> ParseGlossary(string json)
        {
            var list = new List<KeyValuePair<string, string>>();
            if (string.IsNullOrEmpty(json)) return list;

            var root = MiniJson.Parse(json) as Dictionary<string, object>;
            if (root == null) return list;

            object raw;
            if (!root.TryGetValue("official", out raw)) return list;
            var arr = raw as List<object>;
            if (arr == null) return list;

            foreach (var o in arr)
            {
                var pair = o as List<object>;
                if (pair == null || pair.Count < 2) continue;

                string en = pair[0] as string;
                string ko = pair[1] as string;
                if (string.IsNullOrEmpty(en) || string.IsNullOrEmpty(ko)) continue;
                list.Add(new KeyValuePair<string, string>(en, ko));
            }
            return list;
        }

        /// 자가 시험 진입점 — 설정·동의·창·네트워크 없이 같은 배치/응답/검증/쓰기 경로를 돈다.
        public static void StartSelftest(ModContentPack mod, List<PersonalItem> items, LlmPreset preset, string outputRoot, string cachePath,
            Func<List<KeyValuePair<string, string>>, string> stub, Action<PersonalJob, string> onFinished)
        {
            var job = new PersonalJob
            {
                mod = mod,
                items = items,
                preset = preset,
                baseUrl = preset != null ? preset.BaseUrl : "",
                model = "selftest",
                key = "",
                apiVersion = "",
                cachePath = cachePath,
                outputRoot = outputRoot,
                activate = false,
                stub = stub,
                onFinished = onFinished,
                cache = new Dictionary<string, CacheEntry>()
            };
            int bs = Math.Max(1, preset != null ? preset.Batch : 1);
            for (int i = 0; i < items.Count; i += bs)
                job.queue.Add(new PersonalBatch { items = items.GetRange(i, Math.Min(bs, items.Count - i)) });
            Run(job);
        }

        /// 큐의 머리부터 차례로 보낸다(스레드 없음 — ModlangPoller 가 콜백을 돌린다).
        static void Run(PersonalJob job)
        {
            try
            {
                if (job.finished) return;
                if (job.cancelled || job.queue.Count == 0)
                {
                    Finish(job);
                    return;
                }
                SendBatch(job, job.queue[0]);
            }
            catch (Exception e)
            {
                Log.Error("[modLang] personal translation loop failed: " + e);
                Messages.Message("ModlangPersonalFailed".Translate(), MessageTypeDefOf.RejectInput, false);
                Finish(job);
            }
        }

        static void SendBatch(PersonalJob job, PersonalBatch batch)
        {
            if (job.finished) return;
            if (job.cancelled) { Finish(job); return; }

            // 최소 간격 페이싱.
            var preset = job.preset;
            if (preset != null && preset.MinIntervalSec > 0f)
            {
                float elapsed = (float)(Time.realtimeSinceStartup - job.lastSend);
                if (elapsed < preset.MinIntervalSec)
                {
                    float remaining = (float)(preset.MinIntervalSec - elapsed);
                    job.status = "ModlangPersonalWaiting".Translate();
                    ModlangPoller.After(remaining, delegate
                    {
                        if (job.finished || job.cancelled) return;
                        SendBatch(job, batch);
                    });
                    return;
                }
            }

            var english = new List<string>();
            var pairs = new List<KeyValuePair<string, string>>();
            foreach (var it in batch.items)
            {
                english.Add(it.English);
                pairs.Add(new KeyValuePair<string, string>(it.Id, it.English));
            }

            var terms = TransUtil.MatchGlossary(english, job.glossary, 40);
            LlmHttpRequest request = LlmAdapters.BuildChat(
                job.preset, job.baseUrl, job.model, job.key, job.apiVersion,
                TransUtil.SystemPrompt(terms), pairs);

            // 응답 본문이나 키는 로그에 남기지 않는다.
            job.lastSend = Time.realtimeSinceStartup;
            job.status = "";

            if (job.stub != null)
            {
                // 자가 시험: 네트워크 없이 스텁이 만든 응답 본문을 같은 처리 경로로 넘긴다.
                string body = job.stub(pairs);
                ModlangPoller.After(0f, delegate
                {
                    try { HandleResponse(job, batch, body != null, body != null ? 200 : 500, body, null); }
                    catch (Exception e)
                    {
                        Log.Error("[modLang] personal translation (stub) response failed: " + e);
                        Finish(job);
                    }
                });
                return;
            }

            ModlangRequests.Send(request, delegate (UnityWebRequest w)
            {
                try
                {
                    OnBatchResponse(job, batch, request, w);
                }
                catch (Exception e)
                {
                    Log.Error("[modLang] personal translation response failed: " + e);
                    Messages.Message("ModlangPersonalFailed".Translate(), MessageTypeDefOf.RejectInput, false);
                    Finish(job);
                }
            }, 120);
        }

        static void OnBatchResponse(PersonalJob job, PersonalBatch batch, LlmHttpRequest request, UnityWebRequest response)
        {
            int code = (int)response.responseCode;
            bool ok = response.result == UnityWebRequest.Result.Success && code >= 200 && code <= 299;
            string text = response.downloadHandler != null ? response.downloadHandler.text : null;
            HandleResponse(job, batch, ok, code, text, response.GetResponseHeader("Retry-After"));
        }

        static void HandleResponse(PersonalJob job, PersonalBatch batch, bool ok, int code, string text, string retryAfterHeader)
        {
            if (job.finished) return;
            if (job.cancelled) { Finish(job); return; }

            if (!ok)
            {
                LlmErrorKind kind = code == 0
                    ? LlmErrorKind.Other
                    : LlmAdapters.ClassifyError(code, string.IsNullOrEmpty(text) ? null : text);

                Log.Warning("[modLang] personal translation request failed (code " + code + ", kind " + kind + ")");

                if (kind == LlmErrorKind.RateLimit)
                {
                    if (batch.retries < MaxRateLimitRetries)
                    {
                        double retryAfter = LlmAdapters.RetryAfterSeconds(retryAfterHeader);
                        double delay = LlmAdapters.BackoffSeconds(batch.retries, retryAfter);
                        batch.retries++;
                        job.status = "ModlangPersonalRetrying".Translate((int)Math.Ceiling(delay), batch.retries);
                        ModlangPoller.After((float)delay, delegate { Run(job); });
                        return; // 배치는 큐 머리에 그대로 둔다
                    }
                    // 재시도를 다 썼으면 일일 한도로 취급.
                    kind = LlmErrorKind.DailyQuota;
                }

                if (kind == LlmErrorKind.DailyQuota)
                {
                    job.quotaStopped = true;
                    var s = CompanionMod.Settings;
                    int requestsToday;
                    long tokensToday;
                    s.GetUsage(job.preset.Id, out requestsToday, out tokensToday);
                    s.NoteObserved(job.preset.Id, requestsToday);
                    CompanionMod.Instance.WriteSettings();
                    Finish(job);
                    return;
                }

                if (kind == LlmErrorKind.Auth)
                {
                    job.authStopped = true;
                    Finish(job);
                    return;
                }
                // Other → 아래의 누락 처리 경로로.
            }

            Dictionary<string, string> map = null;
            if (ok)
            {
                string content = LlmAdapters.ParseContent(job.preset.Adapter, text);
                if (!string.IsNullOrEmpty(content))
                {
                    map = TransUtil.ParseIdMap(content);
                    if (map != null && map.Count == 0) map = null;
                }

                long tokens = LlmAdapters.ParseTotalTokens(job.preset.Adapter, text);
                if (tokens < 0)
                {
                    int chars = 0;
                    foreach (var it in batch.items) chars += (it.English ?? "").Length;
                    if (!string.IsNullOrEmpty(text)) chars += text.Length;
                    tokens = PersonalQuota.ApproxTokens(chars);
                }
                if (job.stub == null) CompanionMod.Settings.AddUsage(job.preset.Id, 1, tokens);
            }

            var missing = new List<PersonalItem>();
            foreach (var it in batch.items)
            {
                string ko;
                if (map != null && map.TryGetValue(it.Id, out ko) && !string.IsNullOrEmpty(ko))
                {
                    if (TransUtil.PlaceholdersMatch(it.English, ko))
                    {
                        job.results[it.Id] = ko;
                        job.cache[StableKey(it.Kind, it.File, it.Key)] =
                            new CacheEntry { Hash = PersonalCacheIo.Hash(it.English), Text = ko };
                    }
                    else job.dropped++;
                }
                else
                {
                    missing.Add(it);
                }
            }

            job.queue.Remove(batch);

            if (missing.Count > 0)
            {
                if (batch.attempt == 0 && batch.items.Count > 1)
                {
                    // 1회만, 작은 배치로 쪼개 앞쪽에 다시 넣는다.
                    var splits = new List<PersonalBatch>();
                    for (int i = 0; i < missing.Count; i += RetryBatchSize)
                    {
                        var part = missing.GetRange(i, Math.Min(RetryBatchSize, missing.Count - i));
                        splits.Add(new PersonalBatch { items = part, attempt = 1 });
                    }
                    job.queue.InsertRange(0, splits);
                }
                else
                {
                    job.failed += missing.Count;
                }
            }

            job.done = job.results.Count + job.failed + job.dropped;

            if (ok)
            {
                SaveCache(job);
                if (job.stub == null) CompanionMod.Instance.WriteSettings();
            }

            Run(job);
        }

        /// 캐시를 임시 파일에 쓰고 교체한다. 실패해도 본 작업은 계속한다.
        static void SaveCache(PersonalJob job)
        {
            try
            {
                if (string.IsNullOrEmpty(job.cachePath)) return;
                string dir = Path.GetDirectoryName(job.cachePath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

                string json = PersonalCacheIo.Serialize(job.cache);
                string temp = job.cachePath + ".tmp";
                var utf8 = new UTF8Encoding(false);
                File.WriteAllText(temp, json ?? "", utf8);
                File.Copy(temp, job.cachePath, true);
                try { File.Delete(temp); } catch { }
            }
            catch (Exception e)
            {
                Log.Warning("[modLang] could not write the personal cache: " + e.Message);
            }
        }

        /// 결과가 있으면 개인용 모드를 쓰고 활성화한다. Busy 는 항상 여기서 풀린다.
        static void Finish(PersonalJob job)
        {
            if (job.finished) return;
            job.finished = true;

            try
            {
                bool partial = job.results.Count < job.items.Count;

                if (job.onFinished != null)
                {
                    // 자가 시험: 창 없이 결과물만 쓰고 콜백.
                    string written = job.results.Count > 0 ? WriteOutput(job, partial) : null;
                    job.onFinished(job, written);
                    return;
                }

                if (job.results.Count == 0)
                {
                    if (job.quotaStopped)
                        Find.WindowStack.Add(new Dialog_MessageBox("ModlangPersonalQuotaStop".Translate()));
                    else if (job.authStopped)
                        Find.WindowStack.Add(new Dialog_MessageBox("ModlangPersonalAuthStop".Translate()));
                    else
                        Messages.Message("ModlangPersonalNothing".Translate(), MessageTypeDefOf.NeutralEvent, false);
                    return;
                }

                string id = WriteOutput(job, partial);
                if (string.IsNullOrEmpty(id)) return; // 폴더 사용 중 등 — 이미 안내함

                if (!partial)
                {
                    try { if (File.Exists(job.cachePath)) File.Delete(job.cachePath); }
                    catch (Exception e) { Log.Warning("[modLang] could not delete the personal cache: " + e.Message); }
                }

                int remaining = job.items.Count - job.results.Count;
                string body;
                if (job.quotaStopped)
                    body = "ModlangPersonalQuotaStop".Translate() + "\n\n"
                        + "ModlangPersonalPartialDone".Translate(job.results.Count, remaining);
                else if (job.authStopped)
                    body = "ModlangPersonalAuthStop".Translate() + "\n\n"
                        + "ModlangPersonalPartialDone".Translate(job.results.Count, remaining);
                else if (partial)
                    body = "ModlangPersonalPartialDone".Translate(job.results.Count, remaining);
                else
                    body = "ModlangPersonalDone".Translate(job.results.Count, job.failed + job.dropped);

                Find.WindowStack.Add(new Dialog_MessageBox(
                    body,
                    "ModlangRestart".Translate(),
                    delegate { GenCommandLine.Restart(); },
                    "ModlangLater".Translate(),
                    null));
            }
            catch (Exception e)
            {
                Log.Error("[modLang] could not write the personal translation mod: " + e);
                Messages.Message("ModlangPersonalFailed".Translate(), MessageTypeDefOf.RejectInput, false);
            }
            finally
            {
                Busy = false;
            }
        }

        /// 임시 폴더에 전부 쓴 뒤에만 기존 폴더를 교체한다. 실패 시 예외.
        static string WriteOutput(PersonalJob job, bool partial)
        {
            ModContentPack mod = job.mod;
            string id = TransUtil.PersonalPackageId(mod.PackageId);
            string folder = Path.Combine(job.outputRoot ?? GenFilePaths.ModsFolderPath, TransUtil.PersonalFolderName(mod.PackageId));
            string temp = folder + ".tmp-" + DateTime.UtcNow.Ticks;
            string korean = TransUtil.KoreanFolder;
            var utf8 = new UTF8Encoding(false);

            // 파일별로 묶는다(순서 유지).
            var keyedFiles = new Dictionary<string, List<KeyValuePair<string, string>>>(StringComparer.Ordinal);
            var keyedOrder = new List<string>();
            var defFiles = new Dictionary<string, List<KeyValuePair<string, string>>>(StringComparer.Ordinal);
            var defOrder = new List<string>();

            foreach (var it in job.items)
            {
                string ko;
                if (!job.results.TryGetValue(it.Id, out ko) || string.IsNullOrEmpty(ko)) continue;
                if (!SafeRelPath(it.File)) continue; // 경로 탈출 방지

                Dictionary<string, List<KeyValuePair<string, string>>> target =
                    it.Kind == "Keyed" ? keyedFiles : defFiles;
                List<string> order = it.Kind == "Keyed" ? keyedOrder : defOrder;

                List<KeyValuePair<string, string>> list;
                if (!target.TryGetValue(it.File, out list))
                {
                    list = new List<KeyValuePair<string, string>>();
                    target[it.File] = list;
                    order.Add(it.File);
                }
                list.Add(new KeyValuePair<string, string>(it.Key, ko));
            }

            try
            {
                if (Directory.Exists(temp)) Directory.Delete(temp, true);
                Directory.CreateDirectory(temp);

                WriteAll(temp, "About/About.xml",
                    TransUtil.AboutXml(mod.Name, mod.PackageId, id, partial), utf8);

                foreach (string file in keyedOrder)
                {
                    WriteAll(temp, "Languages/" + korean + "/Keyed/" + file,
                        TransUtil.LanguageDataXml(keyedFiles[file]), utf8);
                }

                foreach (string type in defOrder)
                {
                    WriteAll(temp, "Languages/" + korean + "/DefInjected/" + type + "/" + type + ".xml",
                        TransUtil.LanguageDataXml(defFiles[type]), utf8);
                }

                if (Directory.Exists(folder))
                {
                    if (!IsOurFolder(folder, id))
                    {
                        Messages.Message("ModlangPackFolderBusy".Translate(), MessageTypeDefOf.RejectInput, false);
                        try { Directory.Delete(temp, true); } catch { }
                        return null;
                    }
                    Directory.Delete(folder, true);
                }

                Directory.Move(temp, folder);
            }
            catch
            {
                try
                {
                    if (Directory.Exists(temp)) Directory.Delete(temp, true);
                }
                catch (Exception cleanup)
                {
                    Log.Warning("[modLang] could not clean up the temp personal folder: " + cleanup.Message);
                }
                throw;
            }

            if (job.activate) Activate(id, mod.PackageId);
            return id;
        }

        /// 개인용 모드를 켜고 원본 모드 바로 뒤에 오도록 순서를 맞춘다. 실패해도 파일은 남는다.
        static void Activate(string personalId, string originalId)
        {
            try
            {
                ModLister.RebuildModList();

                // 모드 관리 도구가 켜져 있으면 목록을 쓰지 않고 안내만(T-096).
                if (ModListBackups.ManagerBlocks(personalId, personalId)) return;

                // 목록을 바꾸기 전에 백업 — 못 쓰면 켜지 않는다(파일은 남는다).
                if (!ModListBackups.BeforeChange("personal"))
                {
                    Log.Warning("[modLang] personal translation mod written but not activated (no backup)");
                    return;
                }
                ModsConfig.SetActive(personalId, true);

                string original = (originalId ?? "").ToLowerInvariant();
                var order = new List<string>();
                foreach (var m in ModsConfig.ActiveModsInLoadOrder)
                {
                    if (m == null || string.IsNullOrEmpty(m.PackageId)) continue;
                    string pid = m.PackageId.ToLowerInvariant();
                    if (pid == personalId) continue;
                    order.Add(pid);
                }

                int at = order.IndexOf(original);
                order.Insert(at >= 0 ? at + 1 : order.Count, personalId);

                ModsConfig.SetActiveToList(order);
                ModsConfig.Save();
            }
            catch (Exception e)
            {
                Log.Error("[modLang] could not activate the personal translation mod: " + e);
            }
        }

        static void WriteAll(string root, string rel, string content, Encoding enc)
        {
            string full = Path.Combine(root, rel.Replace('/', Path.DirectorySeparatorChar));
            string dir = Path.GetDirectoryName(full);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(full, content ?? "", enc);
        }

        /// 상대 경로만: 백슬래시/콜론/'..'/선두 슬래시 금지.
        static bool SafeRelPath(string p)
        {
            if (string.IsNullOrEmpty(p)) return false;
            if (p.IndexOf('\\') >= 0) return false;
            if (p.IndexOf(':') >= 0) return false;
            if (p.IndexOf("..", StringComparison.Ordinal) >= 0) return false;
            if (p[0] == '/') return false;
            return true;
        }

        static bool IsOurFolder(string folder, string packageId)
        {
            try
            {
                string about = Path.Combine(folder, "About", "About.xml");
                if (!File.Exists(about)) return false;
                return File.ReadAllText(about).Contains("<packageId>" + packageId + "</packageId>");
            }
            catch (Exception e)
            {
                Log.Warning("[modLang] could not read existing personal folder: " + e.Message);
                return false;
            }
        }
    }
}
