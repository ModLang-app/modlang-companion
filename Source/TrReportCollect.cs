using System;
using System.Collections.Generic;
using System.IO;
using RimWorld;
using Verse;

namespace ModlangCompanion
{
    /// 불러온 modLang 번역팩에서 신고 후보 문장을 모은다(T-091).
    /// 키드 번역은 파일 전체 경로로, DefInjected는 파일 이름(slug)으로 우리 팩 소속을 가른다.
    public static class TrReportCollect
    {
        public const string PackPackageId = "modlang.koreanpack";

        public static List<TrEntry> Collect()
        {
            var list = new List<TrEntry>();
            try
            {
                LoadedLanguage lang = LanguageDatabase.activeLanguage;
                if (lang == null) return list;

                // 우리 번역팩(모드) 찾기 — 없으면 신고할 것도 없다.
                ModContentPack pack = null;
                if (LoadedModManager.RunningModsListForReading != null)
                {
                    foreach (ModContentPack mod in LoadedModManager.RunningModsListForReading)
                    {
                        if (mod == null) continue;
                        string id = (mod.PackageId ?? "").ToLowerInvariant();
                        if (string.Equals(id, PackPackageId, StringComparison.Ordinal))
                        {
                            pack = mod;
                            break;
                        }
                    }
                }
                if (pack == null) return list;

                string packRoot = Norm(Path.GetFullPath(pack.RootDir));

                // slug → 모드. 파일 이름만 보고 어느 모드 문장인지 되짚기 위한 표.
                var bySlug = new Dictionary<string, ModContentPack>();
                if (LoadedModManager.RunningModsListForReading != null)
                {
                    foreach (ModContentPack mod in LoadedModManager.RunningModsListForReading)
                    {
                        if (mod == null || mod == pack) continue;

                        string a = TrReportLogic.Slugify(mod.PackageIdPlayerFacing ?? mod.PackageId);
                        if (!string.IsNullOrEmpty(a) && !bySlug.ContainsKey(a)) bySlug.Add(a, mod);

                        string b = TrReportLogic.Slugify(mod.FolderName);
                        if (!string.IsNullOrEmpty(b) && !bySlug.ContainsKey(b)) bySlug.Add(b, mod);
                    }
                }

                LoadedLanguage defLang = LanguageDatabase.defaultLanguage;

                // 키드 번역 — 번역팩 폴더 안의 파일에서 온 것만 고른다.
                if (lang.keyedReplacements != null)
                {
                    foreach (KeyValuePair<string, LoadedLanguage.KeyedReplacement> pair in lang.keyedReplacements)
                    {
                        try
                        {
                            LoadedLanguage.KeyedReplacement r = pair.Value;
                            if (r == null || r.isPlaceholder || string.IsNullOrEmpty(r.value)) continue;

                            string full = r.fileSourceFullPath;
                            if (full == null) continue;
                            if (!Norm(full).StartsWith(packRoot + "/", StringComparison.OrdinalIgnoreCase)) continue;

                            string slug = TrReportLogic.ResolveSlug(string.IsNullOrEmpty(r.fileSource) ? full : r.fileSource, true, bySlug.Keys);
                            if (slug == null) continue;

                            string english = "";
                            if (defLang != null && defLang != lang && defLang.keyedReplacements != null)
                            {
                                LoadedLanguage.KeyedReplacement er;
                                if (defLang.keyedReplacements.TryGetValue(r.key, out er) && er != null) english = er.value ?? "";
                            }

                            list.Add(new TrEntry
                            {
                                Slug = slug,
                                PackageId = PidOf(bySlug[slug]),
                                ModName = bySlug[slug].Name ?? "",
                                Key = r.key ?? "",
                                Korean = r.value ?? "",
                                English = english ?? ""
                            });
                        }
                        catch
                        {
                            // 문장 하나가 이상해도 나머지는 계속 모은다.
                        }
                    }
                }

                // DefInjected — 팩의 파일 이름이 "<slug>.xml"이라 전체 경로 검사 대신 이름으로 가른다.
                if (lang.defInjections != null)
                {
                    foreach (DefInjectionPackage pkg in lang.defInjections)
                    {
                        if (pkg == null || pkg.injections == null) continue;

                        foreach (KeyValuePair<string, DefInjectionPackage.DefInjection> pair in pkg.injections)
                        {
                            try
                            {
                                DefInjectionPackage.DefInjection inj = pair.Value;
                                if (inj == null || inj.isPlaceholder) continue;

                                string slug = TrReportLogic.ResolveSlug(inj.fileSource, false, bySlug.Keys);
                                if (slug == null) continue;

                                if (inj.IsFullListInjection)
                                {
                                    if (inj.fullListInjection == null) continue;

                                    // replacedList 는 IEnumerable<string> 이라 한 번 목록으로 옮긴다.
                                    var replaced = inj.replacedList != null ? new List<string>(inj.replacedList) : null;
                                    for (int i = 0; i < inj.fullListInjection.Count; i++)
                                    {
                                        string item = inj.fullListInjection[i];
                                        if (string.IsNullOrEmpty(item)) continue;

                                        string english = (replaced != null && i < replaced.Count)
                                            ? (replaced[i] ?? "")
                                            : "";

                                        list.Add(new TrEntry
                                        {
                                            Slug = slug,
                                            PackageId = PidOf(bySlug[slug]),
                                            ModName = bySlug[slug].Name ?? "",
                                            Key = (inj.path ?? "") + "." + i,
                                            Korean = item,
                                            English = english
                                        });
                                    }
                                }
                                else
                                {
                                    if (string.IsNullOrEmpty(inj.injection)) continue;

                                    list.Add(new TrEntry
                                    {
                                        Slug = slug,
                                        PackageId = PidOf(bySlug[slug]),
                                        ModName = bySlug[slug].Name ?? "",
                                        Key = inj.path ?? "",
                                        Korean = inj.injection,
                                        English = inj.replacedString ?? ""
                                    });
                                }
                            }
                            catch
                            {
                                // 문장 하나가 이상해도 나머지는 계속 모은다.
                            }
                        }
                    }
                }
            }
            catch (Exception e)
            {
                Log.Warning("[modLang] translation report: could not read loaded translations: " + e.Message);
            }

            return list;
        }

        /// 경로 비교용 — 역슬래시를 슬래시로 바꾸고 끝 슬래시를 지운다.
        /// 신고 대상 모드(번역팩이 아니라 원래 모드)의 packageId(소문자).
        static string PidOf(ModContentPack mod)
        {
            return (mod.PackageIdPlayerFacing ?? mod.PackageId ?? "").ToLowerInvariant();
        }

        static string Norm(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            return path.Replace('\\', '/').TrimEnd('/');
        }
    }
}
