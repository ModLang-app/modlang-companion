using System.Collections.Generic;
using System.IO;
using System.Xml;
using ModlangCompanion;

namespace ModlangCompanion.Tests
{
    // pipeline T-094 — 1.7 대체 패치 안내(링크만). 직접 받기(DLL)는 오너 재결정 전까지 꺼 둔 채(상수).
    internal static class Compat17Tests
    {
        public static void Run()
        {
            Program.Eq("c17.pkg", "modlang.compat17", Compat17Logic.PackageId);
            Program.Eq("c17.name", "modLang 1.7 Compatibility Patches", Compat17Logic.WorkshopName);
            Program.True("c17.direct.off", !Compat17Logic.DirectDownloadEnabled);

            // 창작마당 링크: 번호가 있으면 그 항목, 없거나 이상하면 검색 페이지(https, Steam 만).
            Program.Eq("c17.url.id", "https://steamcommunity.com/sharedfiles/filedetails/?id=3600000001", Compat17Logic.WorkshopUrl("3600000001"));
            string search = Compat17Logic.WorkshopUrl("");
            Program.True("c17.url.search.host", search.StartsWith("https://steamcommunity.com/workshop/browse/?appid=294100"));
            Program.True("c17.url.search.text", search.Contains("searchtext=modLang%201.7%20Compatibility%20Patches"));
            Program.Eq("c17.url.bad", search, Compat17Logic.WorkshopUrl("12a; javascript:"));
            Program.Eq("c17.url.null", search, Compat17Logic.WorkshopUrl(null));

            var items = new List<Readiness17Item>
            {
                new Readiness17Item { PackageId = "b.broken", KnownBroken = true, Harmony3 = "likely", Fix = "modlang.compat17.b.broken" },
                new Readiness17Item { PackageId = "c.shipped", Has17 = true, Fix = "modlang.compat17.c.shipped" },
                new Readiness17Item { PackageId = "d.likely", Harmony3 = "likely" },
                new Readiness17Item { PackageId = "a.fix", Harmony3 = "possible", Fix = "modlang.compat17.a.fix" },
            };
            var targets = Compat17Logic.FixTargets(items);
            Program.EqI("c17.targets.count", 2, targets.Count);
            Program.Eq("c17.targets.0", "a.fix", targets[0]);
            Program.Eq("c17.targets.1", "b.broken", targets[1]);
            Program.EqI("c17.targets.null", 0, Compat17Logic.FixTargets(null).Count);

            // 안내는: 고칠 모드가 있고 패키지를 아직 켜지 않았을 때만.
            Program.True("c17.offer", Compat17Logic.ShouldOfferWorkshop(items, new[] { "brrainz.harmony", "b.broken" }));
            Program.True("c17.offer.active", !Compat17Logic.ShouldOfferWorkshop(items, new[] { "b.broken", "ModLang.Compat17" }));
            Program.True("c17.offer.none", !Compat17Logic.ShouldOfferWorkshop(new List<Readiness17Item> { items[2] }, new[] { "d.likely" }));
            Program.True("c17.offer.null", !Compat17Logic.ShouldOfferWorkshop(null, null));

            foreach (var key in new[] { "ModlangC17Fix", "ModlangC17Subscribe", "ModlangC17Close", "ModlangC17Hint" })
            {
                Program.True("c17.keyed.en." + key, HasKey("English", key));
                Program.True("c17.keyed.ko." + key, HasKey("Korean", key));
            }
        }

        static readonly string KeyedFile = string.Concat("ModlangCompat17", ".xml");

        static bool HasKey(string lang, string key)
        {
            string dir = Directory.GetCurrentDirectory();
            for (int i = 0; i < 4 && dir != null; i++)
            {
                string keyedDir = Path.Combine(dir, "Languages", lang, "Keyed");
                string p = Path.Combine(keyedDir, KeyedFile);
                if (File.Exists(p))
                {
                    var doc = new XmlDocument();
                    doc.Load(p);
                    return doc.DocumentElement.SelectSingleNode(key) != null;
                }
                dir = Path.GetDirectoryName(dir);
            }
            return false;
        }
    }
}
