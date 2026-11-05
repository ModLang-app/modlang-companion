using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using RimWorld;
using UnityEngine.Networking;
using Verse;

namespace ModlangCompanion
{
    /// 개인 번역 요청 한 묶음(최대 40개). 실패 시 attempt=1 로 쪼개 재시도한다.
    public class PersonalBatch
    {
        public List<PersonalItem> items;
        public int attempt;
    }

    /// 진행 상황 창과 콜백이 함께 보는 작업 상태.
    public class PersonalJob
    {
        public ModContentPack mod;
        public List<PersonalItem> items;
        public List<PersonalBatch> queue = new List<PersonalBatch>();

        public int done;      // 처리 완료(성공+실패+버림) 항목 수
        public int failed;    // 번역을 못 받은 항목 수
        public int dropped;   // 플레이스홀더 불일치로 버린 항목 수

        public Dictionary<string, string> results = new Dictionary<string, string>(); // id -> 한국어
        public bool cancelled;
        public bool finished;
        public List<KeyValuePair<string, string>> glossary; // 없으면 null
    }

    /// 사용자 본인 API 키로 모드 문자열을 한국어로 번역해 개인용 번역 모드를 만든다.
    public static class PersonalTranslator
    {
        const int BatchSize = 40;
        const int RetryBatchSize = 10;

        public static bool Busy { get; private set; }

        public static void Start(ModContentPack mod, List<PersonalItem> items)
        {
            if (Busy) return;

            var s = CompanionMod.Settings;
            if (s == null || string.IsNullOrEmpty(s.llmKey))
            {
                Messages.Message("ModlangPersonalNoKey".Translate(), MessageTypeDefOf.RejectInput, false);
                return;
            }
            if (!TransUtil.IsSafeEndpoint(s.llmEndpoint))
            {
                Messages.Message("ModlangBadEndpoint".Translate(), MessageTypeDefOf.RejectInput, false);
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

                var job = new PersonalJob { mod = mod, items = items };
                for (int i = 0; i < items.Count; i += BatchSize)
                    job.queue.Add(new PersonalBatch { items = items.GetRange(i, Math.Min(BatchSize, items.Count - i)) });

                Find.WindowStack.Add(new Dialog_ModlangPersonalProgress(job));

                if (!ModlangConsent.Granted || string.IsNullOrEmpty(ModlangRequests.BaseUrl))
                {
                    // 동의 없음(또는 서버 주소 없음) — 용어집 없이 바로 시작.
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
            var s = CompanionMod.Settings;
            var english = new List<string>();
            var pairs = new List<KeyValuePair<string, string>>();

            foreach (var it in batch.items)
            {
                english.Add(it.English);
                pairs.Add(new KeyValuePair<string, string>(it.Id, it.English));
            }

            var terms = TransUtil.MatchGlossary(english, job.glossary, 40);
            string body = TransUtil.BuildRequestJson(s.llmModel, TransUtil.SystemPrompt(terms), pairs);
            string url = (s.llmEndpoint ?? "").TrimEnd('/') + "/chat/completions";

            // 응답 본문이나 키는 로그에 남기지 않는다.
            ModlangRequests.PostJsonTo(url, body, s.llmKey, delegate (UnityWebRequest req)
            {
                try
                {
                    OnBatchResponse(job, batch, req);
                }
                catch (Exception e)
                {
                    Log.Error("[modLang] personal translation response failed: " + e);
                    Messages.Message("ModlangPersonalFailed".Translate(), MessageTypeDefOf.RejectInput, false);
                    Finish(job);
                }
            }, 120);
        }

        static void OnBatchResponse(PersonalJob job, PersonalBatch batch, UnityWebRequest req)
        {
            if (job.finished) return;
            if (job.cancelled)
            {
                Finish(job);
                return;
            }

            Dictionary<string, string> map = null;
            if (req.result == UnityWebRequest.Result.Success)
            {
                string text = req.downloadHandler != null ? req.downloadHandler.text : null;
                string content = TransUtil.ExtractContent(text);
                if (!string.IsNullOrEmpty(content))
                {
                    map = TransUtil.ParseIdMap(content);
                    if (map.Count == 0) map = null;
                }
            }
            else
            {
                Log.Warning("[modLang] personal translation request failed (code " + (int)req.responseCode + ")");
            }

            var missing = new List<PersonalItem>();
            foreach (var it in batch.items)
            {
                string ko;
                if (map != null && map.TryGetValue(it.Id, out ko) && !string.IsNullOrEmpty(ko))
                {
                    if (TransUtil.PlaceholdersMatch(it.English, ko)) job.results[it.Id] = ko;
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
            Run(job);
        }

        /// 결과가 있으면 개인용 모드를 쓰고 활성화한다. Busy 는 항상 여기서 풀린다.
        static void Finish(PersonalJob job)
        {
            if (job.finished) return;
            job.finished = true;

            try
            {
                if (job.results.Count == 0)
                {
                    Messages.Message("ModlangPersonalNothing".Translate(), MessageTypeDefOf.NeutralEvent, false);
                    return;
                }

                string id = WriteOutput(job);
                if (string.IsNullOrEmpty(id)) return; // 폴더 사용 중 등 — 이미 안내함

                Find.WindowStack.Add(new Dialog_MessageBox(
                    "ModlangPersonalDone".Translate(job.results.Count, job.failed + job.dropped),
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
        static string WriteOutput(PersonalJob job)
        {
            ModContentPack mod = job.mod;
            string id = TransUtil.PersonalPackageId(mod.PackageId);
            string folder = Path.Combine(GenFilePaths.ModsFolderPath, TransUtil.PersonalFolderName(mod.PackageId));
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

                WriteAll(temp, "About/About.xml", TransUtil.AboutXml(mod.Name, mod.PackageId, id), utf8);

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

            Activate(id, mod.PackageId);
            return id;
        }

        /// 개인용 모드를 켜고 원본 모드 바로 뒤에 오도록 순서를 맞춘다. 실패해도 파일은 남는다.
        static void Activate(string personalId, string originalId)
        {
            try
            {
                ModLister.RebuildModList();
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
