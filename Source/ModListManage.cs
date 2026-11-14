using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using RimWorld;
using UnityEngine;
using UnityEngine.Networking;
using Verse;

namespace ModlangCompanion
{
    /// T-132 — 모드 목록 관리 창의 게임 쪽 로직: 설치 모드 정보, 저장 목록 IO, 적용·되돌리기, info 요청.
    public static class ModListManage
    {
        public const string ReasonApply = "modlist";

        public static string ListsDir { get { return Path.Combine(GenFilePaths.ConfigFolderPath, "modLang", "lists"); } }
        public static string ExportsDir { get { return Path.Combine(GenFilePaths.ConfigFolderPath, "modLang", "exports"); } }
        public static string LastApplyPath { get { return Path.Combine(ListsDir, "last-apply.txt"); } }
        public static string ModManagerListsDir { get { return Path.Combine(GenFilePaths.SaveDataFolderPath, "ModLists"); } }

        // ---- 설치 모드 정보 ----

        public static Dictionary<string, MlMod> InstalledMods()
        {
            var result = new Dictionary<string, MlMod>();
            try
            {
                foreach (ModMetaData m in ModLister.AllInstalledMods)
                {
                    if (m == null) continue;
                    try
                    {
                        string key = OrderGuard.Norm(m.PackageId);
                        if (string.IsNullOrEmpty(key)) continue;
                        if (result.ContainsKey(key)) continue;

                        var mm = new MlMod
                        {
                            Id = m.PackageId,
                            Name = m.Name,
                            Official = m.Official,
                            Local = m.Source == ContentSource.ModsFolder,
                        };

                        if (m.SupportedVersionsReadOnly != null)
                            foreach (var v in m.SupportedVersionsReadOnly)
                                if (v != null) mm.Versions.Add(v.Major + "." + v.Minor);

                        if (m.Dependencies != null)
                            foreach (var dep in m.Dependencies)
                            {
                                if (dep == null) continue;
                                var md = new MlDep { Id = OrderGuard.Norm(dep.packageId), Name = dep.displayName };
                                if (dep.alternativePackageIds != null)
                                    foreach (var alt in dep.alternativePackageIds)
                                        md.Alternatives.Add(OrderGuard.Norm(alt));
                                mm.Deps.Add(md);
                            }

                        if (m.IncompatibleWith != null)
                            foreach (var s in m.IncompatibleWith)
                                mm.Incompatible.Add(OrderGuard.Norm(s));

                        if (m.LoadAfter != null)
                            foreach (var s in m.LoadAfter) mm.LoadAfter.Add(OrderGuard.Norm(s));
                        if (m.ForceLoadAfter != null)
                            foreach (var s in m.ForceLoadAfter) mm.LoadAfter.Add(OrderGuard.Norm(s));
                        if (m.LoadBefore != null)
                            foreach (var s in m.LoadBefore) mm.LoadBefore.Add(OrderGuard.Norm(s));
                        if (m.ForceLoadBefore != null)
                            foreach (var s in m.ForceLoadBefore) mm.LoadBefore.Add(OrderGuard.Norm(s));

                        result[key] = mm;
                    }
                    catch (Exception e)
                    {
                        Log.Warning("[modLang] installed mod info failed: " + e.Message);
                    }
                }
            }
            catch (Exception e)
            {
                Log.Warning("[modLang] could not list installed mods: " + e.Message);
            }
            return result;
        }

        public static string GameVersion()
        {
            return VersionControl.CurrentMajor + "." + VersionControl.CurrentMinor;
        }

        // ---- 지금 적용 가능 여부 ----

        public static bool CanApplyNow(out string reason)
        {
            if (Current.ProgramState != ProgramState.Entry)
            {
                reason = Str.T("ModlangMlNotInMenu",
                    "게임 진행 중에는 적용할 수 없습니다. 메인 메뉴에서 여세요.",
                    "Cannot apply during a game. Open this from the main menu.");
                return false;
            }
            reason = null;
            return true;
        }

        public static string ActiveManager()
        {
            try { return ModManagers.Detect(ModListBackups.CurrentActive()); }
            catch (Exception e)
            {
                Log.Warning("[modLang] could not detect a mod manager: " + e.Message);
                return null;
            }
        }

        // ---- 정렬 안전장치용 규칙 ----

        public static List<ModOrderRule> RulesFor(IEnumerable<string> ids, Dictionary<string, MlMod> installed)
        {
            var rules = new List<ModOrderRule>();
            if (ids == null || installed == null) return rules;
            foreach (var id in ids)
            {
                string k = OrderGuard.Norm(id);
                if (string.IsNullOrEmpty(k)) continue;
                MlMod m;
                if (!installed.TryGetValue(k, out m)) continue;
                var r = new ModOrderRule { Id = id, Name = m.Name };
                foreach (var a in m.LoadAfter) r.After.Add(OrderGuard.Norm(a));
                foreach (var dep in m.Deps)
                    if (dep != null && !string.IsNullOrEmpty(dep.Id)) r.After.Add(dep.Id);
                foreach (var b in m.LoadBefore) r.Before.Add(OrderGuard.Norm(b));
                rules.Add(r);
            }
            return rules;
        }

        // ---- 소스 목록 (창 왼쪽 목록) ----

        public static List<MlSource> Sources()
        {
            var list = new List<MlSource>();
            AddDir(list, ListsDir, "*.xml", "mine", true);
            AddDir(list, ModManagerListsDir, "*.xml", "modmanager", true);
            AddDir(list, ModManagerListsDir, "*.rml", "rml", true);

            try
            {
                foreach (var p in ModListBackups.All())
                {
                    DateTime t = DateTime.MinValue;
                    try { t = File.GetLastWriteTime(p); } catch { /* 무시 */ }
                    list.Add(new MlSource { Kind = "backup", Label = ModListBackups.Label(p), Path = p, Time = t });
                }
            }
            catch (Exception e)
            {
                Log.Warning("[modLang] could not list backups: " + e.Message);
            }

            AddDirExports(list);

            if (list.Count > 300) list = list.Take(300).ToList();
            return list;
        }

        static void AddDir(List<MlSource> outList, string dir, string pattern, string kind, bool stripExt)
        {
            try
            {
                if (!Directory.Exists(dir)) return;
                var local = new List<MlSource>();
                foreach (var f in Directory.GetFiles(dir, pattern))
                {
                    DateTime t = DateTime.MinValue;
                    try { t = File.GetLastWriteTime(f); } catch { }
                    local.Add(new MlSource
                    {
                        Kind = kind,
                        Label = stripExt ? Path.GetFileNameWithoutExtension(f) : Path.GetFileName(f),
                        Path = f,
                        Time = t,
                    });
                }
                local.Sort((a, b) => b.Time.CompareTo(a.Time));
                outList.AddRange(local);
            }
            catch (Exception e)
            {
                Log.Warning("[modLang] could not list " + kind + ": " + e.Message);
            }
        }

        static void AddDirExports(List<MlSource> outList)
        {
            try
            {
                if (!Directory.Exists(ExportsDir)) return;
                var local = new List<MlSource>();
                foreach (var pat in new[] { "*.xml", "*.txt" })
                    foreach (var f in Directory.GetFiles(ExportsDir, pat))
                    {
                        DateTime t = DateTime.MinValue;
                        try { t = File.GetLastWriteTime(f); } catch { }
                        local.Add(new MlSource { Kind = "export", Label = Path.GetFileName(f), Path = f, Time = t });
                    }
                local.Sort((a, b) => b.Time.CompareTo(a.Time));
                outList.AddRange(local);
            }
            catch (Exception e)
            {
                Log.Warning("[modLang] could not list exports: " + e.Message);
            }
        }

        // ---- 읽기 / 저장 ----

        public static MlParsedList Read(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return new MlParsedList();
                var fi = new FileInfo(path);
                if (fi.Length > 2 * 1024 * 1024) return new MlParsedList();
                return NamedModLists.ParseAny(File.ReadAllText(path, Encoding.UTF8));
            }
            catch (Exception e)
            {
                Log.Warning("[modLang] could not read " + path + ": " + e.Message);
                return new MlParsedList();
            }
        }

        public static string NamedPath(string safeName)
        {
            return Path.Combine(ListsDir, safeName + NamedModLists.Extension);
        }

        public static string SaveNamed(string name, List<string> ids, string note = null)
        {
            string safe = NamedModLists.SafeName(name);
            if (string.IsNullOrEmpty(safe)) return null;
            try
            {
                Directory.CreateDirectory(ListsDir);
                var installed = InstalledMods();
                Func<string, string> nameOf = delegate(string id)
                {
                    MlMod m;
                    return (id != null && installed.TryGetValue(OrderGuard.Norm(id), out m)) ? m.Name : null;
                };
                string xml = NamedModLists.ToXml(name.Trim(), ids, nameOf, DateTime.Now, note);
                string path = NamedPath(safe);
                string tmp = path + ".tmp";
                File.WriteAllText(tmp, xml, new UTF8Encoding(false));
                if (File.Exists(path)) File.Replace(tmp, path, null); // 새 파일이 생긴 뒤에만 옛 파일을 바꾼다
                else File.Move(tmp, path);
                return path;
            }
            catch (Exception e)
            {
                Log.Warning("[modLang] could not save the named list: " + e.Message);
                return null;
            }
        }

        public static bool DeleteNamed(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path)) return false;
                if (!path.EndsWith(".xml", StringComparison.Ordinal)) return false;
                string dir = Path.GetFullPath(Path.GetDirectoryName(path)).TrimEnd('/', '\\');
                string lists = Path.GetFullPath(ListsDir).TrimEnd('/', '\\');
                if (!string.Equals(dir, lists, StringComparison.Ordinal)) return false;
                if (!File.Exists(path)) return false;
                string content = File.ReadAllText(path, Encoding.UTF8);
                if (content.IndexOf(NamedModLists.Marker, StringComparison.Ordinal) < 0) return false;
                File.Delete(path);
                return true;
            }
            catch (Exception e)
            {
                Log.Warning("[modLang] could not delete the named list: " + e.Message);
                return false;
            }
        }

        public static string ExportModsConfig(string name, List<string> ids)
        {
            try
            {
                string safe = NamedModLists.SafeName(name);
                if (string.IsNullOrEmpty(safe)) safe = "modlist-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                Directory.CreateDirectory(ExportsDir);
                string path = Path.Combine(ExportsDir, safe + ".xml");
                if (File.Exists(path))
                {
                    bool picked = false;
                    for (int i = 2; i <= 9; i++)
                    {
                        string cand = Path.Combine(ExportsDir, safe + "-" + i + ".xml");
                        if (!File.Exists(cand)) { path = cand; picked = true; break; }
                    }
                    if (!picked) return null;
                }

                var expansions = new List<string>();
                if (ids != null)
                    foreach (var id in ids)
                        if (id != null && id.StartsWith("ludeon.rimworld.", StringComparison.Ordinal))
                            expansions.Add(id);

                string xml = ModListBackupFormat.ToXml(
                    VersionControl.CurrentVersionStringWithRev, ids, expansions, "export", DateTime.Now);
                byte[] bytes = new UTF8Encoding(false).GetBytes(xml);
                using (var fs = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
                    fs.Write(bytes, 0, bytes.Length);
                return path;
            }
            catch (Exception e)
            {
                Log.Warning("[modLang] could not export the ModsConfig: " + e.Message);
                return null;
            }
        }

        // ---- 적용 / 되돌리기 ----

        // 적용 공통부 — Apply 는 여기에 last-apply.txt 기록을 더한다.
        static bool ApplyCore(List<string> order, string reason, out string error, out string backupPath)
        {
            error = null;
            backupPath = null;
            string why;
            if (!CanApplyNow(out why)) { error = "menu"; return false; }
            if (ActiveManager() != null) { error = "manager"; return false; }

            try
            {
                string backup = ModListBackups.Write(reason);
                if (backup == null) { error = "backup"; return false; }

                ModListBackups.MarkPending(backup, reason);
                ModsConfig.SetActiveToList(order);
                ModsConfig.Save();

                backupPath = backup;
                return true;
            }
            catch (Exception e)
            {
                Log.Warning("[modLang] could not apply the mod list: " + e);
                error = "io";
                return false;
            }
        }

        public static bool Apply(List<string> order, out string error)
        {
            string backup;
            if (!ApplyCore(order, ReasonApply, out error, out backup)) return false;

            try
            {
                Directory.CreateDirectory(ListsDir);
                File.WriteAllText(LastApplyPath, backup, new UTF8Encoding(false));

                Log.Message("[modLang] mod list window applied " + (order != null ? order.Count : 0) +
                    " mods (backup " + Path.GetFileName(backup) + ")");
                return true;
            }
            catch (Exception e)
            {
                Log.Warning("[modLang] could not apply the mod list: " + e);
                error = "io";
                return false;
            }
        }

        // last-apply.txt 를 쓰지 않는 적용 — 반씩 끄기용.
        public static bool ApplyRaw(List<string> order, string reason, out string error)
        {
            string backup;
            return ApplyCore(order, reason, out error, out backup);
        }

        public static string LastApplyBackup()
        {
            try
            {
                if (!File.Exists(LastApplyPath)) return null;
                string p = File.ReadAllText(LastApplyPath, Encoding.UTF8).Trim();
                if (!string.IsNullOrEmpty(p) && File.Exists(p)) return p;
                return null;
            }
            catch (Exception e)
            {
                Log.Warning("[modLang] could not read last-apply: " + e.Message);
                return null;
            }
        }

        public static bool UndoLastApply(out int restored)
        {
            restored = 0;
            // 적용과 같은 관문: 메인 메뉴에서만, 다른 관리 도구가 꺼져 있을 때만.
            string why;
            if (!CanApplyNow(out why)) return false;
            if (ActiveManager() != null) return false;
            string p = LastApplyBackup();
            if (p == null) return false;

            bool ok;
            try { ok = ModListBackups.Restore(p, out restored); }
            catch (Exception e)
            {
                Log.Warning("[modLang] could not restore the last apply: " + e.Message);
                return false;
            }

            if (ok)
            {
                try { if (File.Exists(LastApplyPath)) File.Delete(LastApplyPath); }
                catch (Exception e) { Log.Warning("[modLang] could not delete last-apply: " + e.Message); }
            }
            return ok;
        }

        // ---- 번역팩 설치 시각 / 호환 패치 ----

        public static DateTime? PackInstalledUtc()
        {
            try
            {
                DateTime? t = PackInstaller.InstalledAt(GenFilePaths.ModsFolderPath);
                if (t.HasValue) return t.Value.ToUniversalTime();
                return null;
            }
            catch (Exception e)
            {
                Log.Warning("[modLang] could not read the pack install time: " + e.Message);
                return null;
            }
        }

        public static List<CompatPatchInfo> InstalledPatches()
        {
            try { return CompatPatchInstaller.Installed(GenFilePaths.ModsFolderPath) ?? new List<CompatPatchInfo>(); }
            catch (Exception e)
            {
                Log.Warning("[modLang] could not list installed patches: " + e.Message);
                return new List<CompatPatchInfo>();
            }
        }

        // ---- 검증된 조합 ----

        public static List<MlCombo> LastCombos;

        public static void FetchCombos(Action done)
        {
            if (!ModlangConsent.Ensure()) return;
            try
            {
                ModlangRequests.Get(ModlangRequests.BaseUrl + "/v1/combos", delegate(UnityWebRequest req)
                {
                    try
                    {
                        string text = req.downloadHandler != null ? req.downloadHandler.text : null;
                        if (req.result == UnityWebRequest.Result.Success)
                        {
                            LastCombos = ComboLogic.Parse(text) ?? new List<MlCombo>();
                        }
                        else
                        {
                            LastCombos = new List<MlCombo>();
                            Messages.Message(Str.T("ModlangMlCombosFailed",
                                "검증된 조합 목록을 받지 못했습니다.",
                                "Could not get the verified combinations."),
                                MessageTypeDefOf.RejectInput, false);
                        }
                    }
                    catch (Exception e)
                    {
                        Log.Warning("[modLang] could not parse combos: " + e.Message);
                        LastCombos = new List<MlCombo>();
                        Messages.Message(Str.T("ModlangMlCombosFailed",
                            "검증된 조합 목록을 받지 못했습니다.",
                            "Could not get the verified combinations."),
                            MessageTypeDefOf.RejectInput, false);
                    }
                    finally { if (done != null) done(); }
                });
            }
            catch (Exception e)
            {
                Log.Warning("[modLang] could not start the combos request: " + e.Message);
                LastCombos = new List<MlCombo>();
                if (done != null) done();
            }
        }

        // ---- 반씩 끄기 상태 ----

        public static string BisectPath { get { return Path.Combine(ListsDir, "bisect.txt"); } }

        public static ModBisect LoadBisect()
        {
            try
            {
                if (!File.Exists(BisectPath)) return null;
                string text = File.ReadAllText(BisectPath, Encoding.UTF8);
                return ModBisect.Parse(text);
            }
            catch (Exception e)
            {
                Log.Warning("[modLang] could not read the bisect state: " + e.Message);
                return null;
            }
        }

        public static bool SaveBisect(ModBisect b)
        {
            try
            {
                if (b == null) return false;
                Directory.CreateDirectory(ListsDir);
                File.WriteAllText(BisectPath, b.Serialize(), new UTF8Encoding(false));
                return true;
            }
            catch (Exception e)
            {
                Log.Warning("[modLang] could not save the bisect state: " + e.Message);
                return false;
            }
        }

        public static void ClearBisect()
        {
            try { if (File.Exists(BisectPath)) File.Delete(BisectPath); }
            catch (Exception e) { Log.Warning("[modLang] could not clear the bisect state: " + e.Message); }
        }

        public static bool IsBisectCandidate(string id)
        {
            if (string.IsNullOrEmpty(id)) return false;
            string n = OrderGuard.Norm(id);
            if (string.IsNullOrEmpty(n)) return false;
            if (OwnMods.IsOwn(id) || OwnMods.IsOfficial(id)) return false;
            if (n == "brrainz.harmony") return false;
            return true;
        }

        public static Func<string, IEnumerable<string>> DepsOf(Dictionary<string, MlMod> installed)
        {
            var map = installed;
            return delegate(string id)
            {
                var result = new List<string>();
                if (map == null || id == null) return result;
                MlMod m;
                if (map.TryGetValue(OrderGuard.Norm(id), out m) && m != null)
                    foreach (var dep in m.Deps)
                        if (dep != null && !string.IsNullOrEmpty(dep.Id)) result.Add(dep.Id);
                return result;
            };
        }

        // ---- info 요청 캐시 (게임 실행 1회) ----

        public static List<Dictionary<string, string>> LastItems;
        public static string LastCheckJson;
        public static List<Readiness17Item> LastReadiness;
        public static List<CompatPatchInfo> LastPatches;
        public static SortResult LastSort;
        public static string LastKey;
        public static bool Fetching;

        public static string KeyOf(IList<string> order)
        {
            return order == null ? "" : string.Join("\n", order.ToArray());
        }

        public static void FetchInfo(List<string> order, Action done)
        {
            if (Fetching) return;
            if (!ModlangConsent.Ensure()) return;

            Fetching = true;
            string key = KeyOf(order);
            string body;
            try
            {
                body = ModlangRequests.Json("package_ids", OwnMods.External(order));
            }
            catch (Exception e)
            {
                Log.Warning("[modLang] could not build the info request: " + e.Message);
                Fetching = false;
                if (done != null) done();
                return;
            }

            bool failed = false;
            bool finished = false;

            Action finish = delegate
            {
                if (finished) return;
                finished = true;
                LastKey = key;
                Fetching = false;
                if (failed)
                    Messages.Message(
                        Str.T("ModlangMlFetchFailed",
                            "modLang 정보를 일부 받지 못했습니다.",
                            "Could not get some modLang info."),
                        MessageTypeDefOf.RejectInput, false);
                if (done != null) done();
            };

            // (b) 호환 패치 목록 — 실패(null)해도 실패로 치지 않는다.
            Action postPatches = null;
            postPatches = delegate
            {
                try
                {
                    CompatPatchInstaller.FetchList(delegate(List<CompatPatchInfo> l)
                    {
                        LastPatches = l;
                        finish();
                    });
                }
                catch (Exception e)
                {
                    Log.Warning("[modLang] could not start the patch list request: " + e.Message);
                    finish();
                }
            };

            // (a) 1.7 준비 상태 — 404(서버 기능 꺼짐)는 조용히 null.
            Action postReadiness = null;
            postReadiness = delegate
            {
                try
                {
                    ModlangRequests.Post(Readiness17Logic.Path, body, delegate(UnityWebRequest req)
                    {
                        try
                        {
                            string text = req.downloadHandler != null ? req.downloadHandler.text : null;
                            if (req.result == UnityWebRequest.Result.Success)
                                LastReadiness = Readiness17Logic.Parse(text);
                            else
                                LastReadiness = null;
                        }
                        catch (Exception e)
                        {
                            Log.Warning("[modLang] could not parse readiness: " + e.Message);
                            LastReadiness = null;
                        }
                        try { postPatches(); }
                        catch (Exception e) { Log.Warning("[modLang] patch chain failed: " + e.Message); finish(); }
                    });
                }
                catch (Exception e)
                {
                    Log.Warning("[modLang] could not start readiness request: " + e.Message);
                    try { postPatches(); }
                    catch (Exception e2) { Log.Warning("[modLang] patch chain failed: " + e2.Message); finish(); }
                }
            };

            Action postSort = null;
            postSort = delegate
            {
                try
                {
                    ModlangRequests.Post("/v1/sort", body, delegate(UnityWebRequest req)
                    {
                        try
                        {
                            string text = req.downloadHandler != null ? req.downloadHandler.text : null;
                            if (req.result == UnityWebRequest.Result.Success) LastSort = SortResult.Parse(text);
                            else failed = true;
                        }
                        catch (Exception e)
                        {
                            Log.Warning("[modLang] could not parse the sort response: " + e.Message);
                            failed = true;
                        }
                        try { postReadiness(); }
                        catch (Exception e) { Log.Warning("[modLang] readiness chain failed: " + e.Message); finish(); }
                    });
                }
                catch (Exception e)
                {
                    Log.Warning("[modLang] could not start the sort request: " + e.Message);
                    failed = true;
                    try { postReadiness(); }
                    catch (Exception e2) { Log.Warning("[modLang] readiness chain failed: " + e2.Message); finish(); }
                }
            };

            Action<UnityWebRequest> onCheck = delegate(UnityWebRequest req)
            {
                try
                {
                    string text = req.downloadHandler != null ? req.downloadHandler.text : null;
                    if (req.result == UnityWebRequest.Result.Success)
                    {
                        LastCheckJson = text;
                        LastItems = MiniJson.ParseItems(text);
                    }
                    else failed = true;
                }
                catch (Exception e)
                {
                    Log.Warning("[modLang] could not parse the check response: " + e.Message);
                    failed = true;
                }
                try { postSort(); }
                catch (Exception e)
                {
                    Log.Warning("[modLang] sort chain failed: " + e.Message);
                    finish();
                }
            };

            try
            {
                ModlangRequests.Post("/v1/check" + Str.LangQuery(), body, onCheck);
            }
            catch (Exception e)
            {
                Log.Warning("[modLang] could not start the check request: " + e.Message);
                Fetching = false;
                if (done != null) done();
            }
        }

        // ---- 점검 결과 → 한국어 상태 행 ----

        public static Dictionary<string, CheckRow> KoreanRows()
        {
            var result = new Dictionary<string, CheckRow>();
            if (LastItems == null) return result;

            List<string> packIncluded = null;
            try { packIncluded = PackInstaller.InstalledIncluded(); }
            catch (Exception e) { Log.Warning("[modLang] could not read the installed pack ids: " + e.Message); }

            CheckSummary summary;
            try
            {
                summary = CheckView.Build(LastItems, packIncluded, new List<string>(),
                    new List<KeyValuePair<string, string>>());
            }
            catch (Exception e)
            {
                Log.Warning("[modLang] could not build the check view: " + e.Message);
                return result;
            }
            if (summary == null) return result;

            foreach (var g in new[] { CheckGroup.Todo, CheckGroup.Translated, CheckGroup.Official })
            {
                List<CheckRow> rows = null;
                try { rows = summary.Rows(g); }
                catch (Exception e) { Log.Warning("[modLang] could not read rows: " + e.Message); }
                if (rows == null) continue;
                foreach (var r in rows)
                {
                    if (r == null) continue;
                    string k = OrderGuard.Norm(r.PackageId);
                    if (string.IsNullOrEmpty(k)) continue;
                    if (!result.ContainsKey(k)) result[k] = r;
                }
            }
            return result;
        }

        // ---- 제안 순서 ----

        public static List<string> SuggestedOrder(List<string> working, Dictionary<string, MlMod> installed,
            out List<OrderViolation> refused)
        {
            refused = new List<OrderViolation>();
            if (LastSort == null) return null;

            var after = new Dictionary<string, List<string>>();
            if (working != null && installed != null)
            {
                foreach (var id in working)
                {
                    if (id == null) continue;
                    if (!OwnMods.IsOwn(id)) continue;
                    MlMod m;
                    if (!installed.TryGetValue(OrderGuard.Norm(id), out m)) continue;
                    var a = new List<string>();
                    a.AddRange(m.LoadAfter);
                    foreach (var dep in m.Deps)
                        if (dep != null && !string.IsNullOrEmpty(dep.Id)) a.Add(dep.Id);
                    after[OrderGuard.Norm(id)] = a;
                }
            }

            List<string> proposed;
            try { proposed = OwnMods.PlaceOwn(LastSort.order, working, after); }
            catch (Exception e)
            {
                Log.Warning("[modLang] could not place own mods: " + e.Message);
                return null;
            }

            try
            {
                refused = OrderGuard.NewViolations(working, proposed, RulesFor(working, installed));
            }
            catch (Exception e)
            {
                Log.Warning("[modLang] could not validate the proposed order: " + e.Message);
                return null;
            }

            return (refused != null && refused.Count > 0) ? null : proposed;
        }

        public static List<string> PackAfter(Dictionary<string, MlMod> installed)
        {
            var list = new List<string>();
            if (installed == null) return list;
            MlMod m;
            if (!installed.TryGetValue(OrderGuard.Norm(OwnMods.KoreanPackId), out m)) return list;
            list.AddRange(m.LoadAfter);
            foreach (var dep in m.Deps)
                if (dep != null && !string.IsNullOrEmpty(dep.Id)) list.Add(dep.Id);
            return list;
        }

        // ---- 모드 상세 정보 ----

        public static MlModInfo Info(string id)
        {
            try
            {
                var m = ModLister.GetModWithIdentifier(OrderGuard.Norm(id), ignorePostfix: true);
                if (m == null) return null;

                var info = new MlModInfo { Id = id };
                info.Name = m.Name;
                info.Authors = m.AuthorsString;
                info.Description = m.Description;
                info.Url = m.Url;

                if (m.Source == ContentSource.SteamWorkshop && !string.IsNullOrEmpty(m.FolderName))
                {
                    bool digits = true;
                    foreach (char c in m.FolderName)
                        if (c < '0' || c > '9') { digits = false; break; }
                    if (digits) info.WorkshopId = m.FolderName;
                }

                if (m.SupportedVersionsReadOnly != null)
                    foreach (var v in m.SupportedVersionsReadOnly)
                        if (v != null) info.Versions.Add(v.Major + "." + v.Minor);

                try { info.Preview = m.PreviewImage; }
                catch { info.Preview = null; }

                return info;
            }
            catch (Exception e)
            {
                Log.Warning("[modLang] could not read mod info: " + e.Message);
                return null;
            }
        }
    }

    /// 모드 목록 창 왼쪽의 소스 한 줄. Kind: mine/modmanager/rml/backup/export.
    public class MlSource
    {
        public string Kind;
        public string Label;
        public string Path;
        public DateTime Time;
    }

    /// 모드 상세 정보 패널용 한 모드의 메타데이터.
    public class MlModInfo
    {
        public string Id;
        public string Name;
        public string Authors;
        public string Description;
        public string Url;
        public string WorkshopId;
        public List<string> Versions = new List<string>();
        public Texture2D Preview;
    }
}
