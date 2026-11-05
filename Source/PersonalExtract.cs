using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Xml;
using Verse;

namespace ModlangCompanion
{
    /// 번역 후보 한 건. Keyed 문자열이거나 Def 주입 경로 하나.
    public class PersonalItem
    {
        public string Id;       // "i0", "i1", ... — 요청 JSON 의 키로 쓴다
        public string Kind;     // "Keyed" 또는 "Def"
        public string File;     // Keyed: Keyed 폴더 기준 상대경로. Def: def 타입 이름
        public string Key;      // Keyed 키 이름 또는 Def 주입 경로(suggestedPath)
        public string English;
    }

    /// 모드에서 번역할 만한 영어 문자열을 뽑아낸다(읽기 전용, 네트워크 없음).
    public static class PersonalExtract
    {
        /// 개인 번역 후보 모드. 공식/자체 모드는 제외, 한국어가 없는 모드를 먼저.
        public static List<ModContentPack> Candidates()
        {
            var list = new List<ModContentPack>();
            foreach (var mod in LoadedModManager.RunningModsListForReading)
            {
                if (mod == null) continue;
                if (mod.IsOfficialMod) continue;

                string id = (mod.PackageId ?? "").ToLowerInvariant();
                if (id.StartsWith("ludeon.") || id.StartsWith("modlang.")) continue;

                list.Add(mod);
            }

            list.Sort((a, b) =>
            {
                bool ka = HasKorean(a);
                bool kb = HasKorean(b);
                if (ka != kb) return ka ? 1 : -1;
                return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
            return list;
        }

        /// Languages/Korean* 폴더가 하나라도 있으면 true.
        public static bool HasKorean(ModContentPack mod)
        {
            if (mod == null) return false;
            try
            {
                foreach (string folder in mod.foldersToLoadDescendingOrder)
                {
                    if (string.IsNullOrEmpty(folder)) continue;
                    string langs = Path.Combine(folder, "Languages");
                    if (!Directory.Exists(langs)) continue;

                    foreach (string dir in Directory.GetDirectories(langs))
                    {
                        string name = Path.GetFileName(dir);
                        if (name != null && name.StartsWith("Korean", StringComparison.OrdinalIgnoreCase)) return true;
                    }
                }
            }
            catch (Exception e)
            {
                Log.Warning("[modLang] could not scan Languages folders: " + e.Message);
            }
            return false;
        }

        /// Keyed + DefInjected 후보를 뽑는다. 이미 한국어가 있는 항목은 건너뛴다.
        public static List<PersonalItem> Extract(ModContentPack mod)
        {
            var items = new List<PersonalItem>();
            if (mod == null) return items;

            var seen = new HashSet<string>(StringComparer.Ordinal);
            HashSet<string> doneKeyed;
            HashSet<string> doneDef;
            CollectTranslated(mod, out doneKeyed, out doneDef);

            // (a) Keyed — English/Keyed 아래 모든 xml. 폴더 우선순위(내림차순) 순서로 먼저 온 것이 이긴다.
            foreach (string folder in mod.foldersToLoadDescendingOrder)
            {
                if (string.IsNullOrEmpty(folder)) continue;
                string keyedRoot = Path.Combine(folder, "Languages", "English", "Keyed");
                if (!Directory.Exists(keyedRoot)) continue;

                foreach (string file in XmlFiles(keyedRoot))
                {
                    string rel = Relative(keyedRoot, file);
                    XmlDocument doc = Load(file);
                    if (doc == null || doc.DocumentElement == null) continue;

                    foreach (XmlNode node in doc.DocumentElement.ChildNodes)
                    {
                        var el = node as XmlElement;
                        if (el == null) continue;

                        string text = el.InnerText;
                        if (string.IsNullOrEmpty(text)) continue;
                        if (!seen.Add("K|" + rel + "|" + el.Name)) continue;
                        if (doneKeyed.Contains(el.Name)) continue;

                        items.Add(new PersonalItem
                        {
                            Kind = "Keyed",
                            File = rel,
                            Key = el.Name,
                            English = text
                        });
                    }
                }
            }

            // (b) DefInjected — 리스트 주입(isCollection)은 v2 에서 건너뛴다.
            //     항목 순서/개수가 원본 Def 와 정확히 맞아야 해서 어긋나면 게임이 깨진다.
            ModMetaData meta = null;
            try { meta = mod.ModMetaData; } catch { }

            foreach (Type defType in GenDefDatabase.AllDefTypesWithDatabases())
            {
                Type t = defType;
                try
                {
                    DefInjectionUtility.ForEachPossibleDefInjection(t, delegate (
                        string suggestedPath, string normalizedPath, bool isCollection,
                        string currentValue, IEnumerable<string> currentValueCollection,
                        bool translationAllowed, bool fullListTranslationAllowed,
                        FieldInfo fieldInfo, Def def)
                    {
                        if (!translationAllowed) return;
                        if (isCollection) return;
                        if (!DefInjectionUtility.ShouldCheckMissingInjection(currentValue, fieldInfo, def)) return;
                        if (!seen.Add("D|" + t.Name + "|" + suggestedPath)) return;
                        if (doneDef.Contains(suggestedPath)) return;

                        items.Add(new PersonalItem
                        {
                            Kind = "Def",
                            File = t.Name,   // 주입 대상 def 타입(폴더명)
                            Key = suggestedPath,
                            English = currentValue
                        });
                    }, meta);
                }
                catch (Exception e)
                {
                    Log.Warning("[modLang] def scan failed for " + t.Name + ": " + e.Message);
                }
            }

            // (c) 최종 순서대로 id 부여.
            for (int i = 0; i < items.Count; i++) items[i].Id = "i" + i;
            return items;
        }

        /// Languages/Korean*/Keyed, DefInjected 에 이미 있는 키/요소 이름을 모은다.
        static void CollectTranslated(ModContentPack mod, out HashSet<string> keyed, out HashSet<string> def)
        {
            keyed = new HashSet<string>(StringComparer.Ordinal);
            def = new HashSet<string>(StringComparer.Ordinal);

            try
            {
                foreach (string folder in mod.foldersToLoadDescendingOrder)
                {
                    if (string.IsNullOrEmpty(folder)) continue;
                    string langs = Path.Combine(folder, "Languages");
                    if (!Directory.Exists(langs)) continue;

                    foreach (string langDir in Directory.GetDirectories(langs))
                    {
                        string langName = Path.GetFileName(langDir);
                        if (langName == null || !langName.StartsWith("Korean", StringComparison.OrdinalIgnoreCase)) continue;

                        string keyedRoot = Path.Combine(langDir, "Keyed");
                        if (Directory.Exists(keyedRoot))
                        {
                            foreach (string file in XmlFiles(keyedRoot))
                            {
                                XmlDocument doc = Load(file);
                                if (doc == null || doc.DocumentElement == null) continue;
                                CollectNames(doc.DocumentElement, keyed);
                            }
                        }

                        string defRoot = Path.Combine(langDir, "DefInjected");
                        if (Directory.Exists(defRoot))
                        {
                            foreach (string file in XmlFiles(defRoot))
                            {
                                XmlDocument doc = Load(file);
                                if (doc == null || doc.DocumentElement == null) continue;
                                CollectNames(doc.DocumentElement, def);
                            }
                        }
                    }
                }
            }
            catch (Exception e)
            {
                Log.Warning("[modLang] could not scan existing Korean files: " + e.Message);
            }
        }

        static void CollectNames(XmlElement el, HashSet<string> set)
        {
            foreach (XmlNode node in el.ChildNodes)
            {
                var child = node as XmlElement;
                if (child == null) continue;
                set.Add(child.Name);
                CollectNames(child, set);
            }
        }

        static XmlDocument Load(string file)
        {
            try
            {
                var doc = new XmlDocument();
                doc.Load(file);
                return doc;
            }
            catch (Exception e)
            {
                Log.Warning("[modLang] could not read xml " + Path.GetFileName(file) + ": " + e.Message);
                return null;
            }
        }

        static List<string> XmlFiles(string root)
        {
            var list = new List<string>();
            try
            {
                string[] files = Directory.GetFiles(root, "*.xml", SearchOption.AllDirectories);
                Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                list.AddRange(files);
            }
            catch (Exception e)
            {
                Log.Warning("[modLang] could not list xml files in " + root + ": " + e.Message);
            }
            return list;
        }

        static string Relative(string root, string file)
        {
            string rel = file.Substring(root.Length).TrimStart('\\', '/');
            return rel.Replace('\\', '/');
        }
    }
}
