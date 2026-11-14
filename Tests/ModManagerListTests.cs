using System;
using System.Collections.Generic;
using System.IO;
using System.Xml;
using ModlangCompanion;

namespace ModlangCompanion.Tests
{
    // T-130: Mod Manager (Continued) 저장 목록 파일(ModLists/<이름>.xml) 만들기·이름·회전·덮어쓰기 거부 순수 로직 시험.
    // 형식 근거: emipa606/ModManager 1.6.8 (a6b72a4) ModList.cs ExposeData·FromFile, ModListManager.cs BasePath·FilePath.
    internal static class ModManagerListTests
    {
        public static void Run()
        {
            RunNames();
            RunXml();
            RunPrune();
            RunOrderWithEnabled();
            RunSave();
        }

        static readonly DateTime T = new DateTime(2026, 11, 14, 16, 52, 7);

        static MmListMod Lookup(string id)
        {
            switch (OrderGuard.Norm(id))
            {
                case "ludeon.rimworld": return new MmListMod { Id = "ludeon.rimworld", Name = "Core", SteamId = "0" };
                case "brrainz.harmony": return new MmListMod { Id = "brrainz.harmony", Name = "Harmony", SteamId = "2009463077" };
                case "local.mod": return new MmListMod { Id = "local.mod", Name = "Local & <Mod>", SteamId = null };
                case "weird.steam": return new MmListMod { Id = "weird.steam", Name = "Weird\u0001Name\nline", SteamId = "abc" };
                case "noname.mod": return new MmListMod { Id = "noname.mod", Name = "", SteamId = "123" };
                case "mlie.modmanager": return new MmListMod { Id = "mlie.modmanager", Name = "Mod Manager (Continued)", SteamId = "3306654341" };
                case "modlang.koreanpack": return new MmListMod { Id = "modlang.koreanpack", Name = "modLang Korean Pack", SteamId = "0" };
                default: return null; // 설치 안 됨
            }
        }

        static void RunNames()
        {
            Program.Eq("mm.name.sort", "modLang-sort-20261114-165207", ModManagerLists.ListName("sort", T));
            Program.Eq("mm.name.pack", "modLang-pack-20261114-165207", ModManagerLists.ListName("pack", T));
            bool threw = false;
            try { ModManagerLists.ListName("../evil", T); } catch (ArgumentException) { threw = true; }
            Program.True("mm.name.badkind", threw);

            Program.True("mm.our.sort", ModManagerLists.IsOurName("modLang-sort-20261114-165207.xml"));
            Program.True("mm.our.suffix", ModManagerLists.IsOurName("modLang-pack-20261114-165207-2.xml"));
            Program.True("mm.our.user", !ModManagerLists.IsOurName("rjw.xml"));
            Program.True("mm.our.rml", !ModManagerLists.IsOurName("20260608.rml"));
            Program.True("mm.our.short", !ModManagerLists.IsOurName("modLang-sort-2026.xml"));
            Program.True("mm.our.bak", !ModManagerLists.IsOurName("modLang-sort-20261114-165207.xml.bak"));
            Program.True("mm.our.kind", !ModManagerLists.IsOurName("modLang-mine-20261114-165207.xml"));
            Program.True("mm.our.null", !ModManagerLists.IsOurName(null));

            string xml = ModManagerLists.ToXml("modLang-sort-20261114-165207", new List<string> { "ludeon.rimworld" }, Lookup, out _);
            Program.True("mm.ourfile.marker", ModManagerLists.IsOurFile("modLang-sort-20261114-165207.xml", xml));
            Program.True("mm.ourfile.nomarker", !ModManagerLists.IsOurFile("modLang-sort-20261114-165207.xml",
                "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<ModList>\n\t<Name>modLang-sort-20261114-165207</Name>\n</ModList>\n"));
            Program.True("mm.ourfile.username", !ModManagerLists.IsOurFile("rjw.xml", xml));

            Program.True("mm.supports.mlie", ModManagerLists.Supports("mlie.modmanager"));
            Program.True("mm.supports.mlie.case", ModManagerLists.Supports("Mlie.ModManager"));
            Program.True("mm.supports.fluffy", !ModManagerLists.Supports("fluffy.modmanager"));
            Program.True("mm.supports.null", !ModManagerLists.Supports(null));
        }

        static List<string> Li(XmlDocument d, string tag)
        {
            var r = new List<string>();
            var node = d.DocumentElement[tag];
            if (node == null) return r;
            foreach (XmlNode li in node.ChildNodes)
                if (li.NodeType == XmlNodeType.Element) r.Add(li.InnerText);
            return r;
        }

        static void RunXml()
        {
            var order = new List<string> { "ludeon.rimworld", "Brrainz.Harmony", "local.mod", "missing.mod", "brrainz.harmony_steam", "weird.steam", "noname.mod" };
            List<string> skipped;
            string xml = ModManagerLists.ToXml("modLang-sort-20261114-165207", order, Lookup, out skipped);
            Program.True("mm.xml.notnull", xml != null);
            if (xml == null) return;

            Program.True("mm.xml.decl", xml.StartsWith("<?xml version=\"1.0\" encoding=\"utf-8\"?>", StringComparison.Ordinal));
            int marker = xml.IndexOf(ModManagerLists.Marker, StringComparison.Ordinal);
            int root = xml.IndexOf("<ModList>", StringComparison.Ordinal);
            Program.True("mm.xml.marker.before.root", marker > 0 && root > marker);
            Program.EqI("mm.xml.skipped.count", 1, skipped.Count);
            Program.Eq("mm.xml.skipped.id", "missing.mod", skipped.Count > 0 ? skipped[0] : null);

            var d = new XmlDocument();
            bool loaded = true;
            try { d.LoadXml(xml); } catch (Exception) { loaded = false; }
            Program.True("mm.xml.wellformed", loaded);
            if (!loaded) return;

            Program.Eq("mm.xml.root", "ModList", d.DocumentElement.Name);
            Program.Eq("mm.xml.name", "modLang-sort-20261114-165207", d.DocumentElement["Name"] != null ? d.DocumentElement["Name"].InnerText : null);
            Program.True("mm.xml.nocolor", d.DocumentElement["Color"] == null); // 기본 흰색은 Scribe 가 생략한다 — 우리도 쓰지 않는다

            var ids = Li(d, "modIds");
            var names = Li(d, "modNames");
            var steam = Li(d, "modSteamWorkshopIds");
            Program.EqI("mm.xml.ids.count", 5, ids.Count);
            Program.EqI("mm.xml.names.balanced", ids.Count, names.Count);
            Program.EqI("mm.xml.steam.balanced", ids.Count, steam.Count);
            if (ids.Count != 5 || names.Count != 5 || steam.Count != 5) return;

            Program.Eq("mm.xml.id0", "ludeon.rimworld", ids[0]);
            Program.Eq("mm.xml.id1.lower", "brrainz.harmony", ids[1]);
            Program.Eq("mm.xml.id2", "local.mod", ids[2]);
            Program.Eq("mm.xml.id3", "weird.steam", ids[3]); // missing.mod 빠지고 harmony 중복 빠짐
            Program.Eq("mm.xml.id4", "noname.mod", ids[4]);
            Program.Eq("mm.xml.name1", "Harmony", names[1]);
            Program.Eq("mm.xml.name2.escaped", "Local & <Mod>", names[2]);
            Program.Eq("mm.xml.name3.ctrl", "WeirdName line", names[3]);
            Program.Eq("mm.xml.name4.fallback", "noname.mod", names[4]);
            Program.Eq("mm.xml.steam0", "0", steam[0]);
            Program.Eq("mm.xml.steam1", "2009463077", steam[1]);
            Program.Eq("mm.xml.steam2.local", "0", steam[2]);
            Program.Eq("mm.xml.steam3.bad", "0", steam[3]);
            Program.Eq("mm.xml.steam4", "123", steam[4]);
            Program.True("mm.xml.raw.amp", xml.IndexOf("Local &amp; &lt;Mod&gt;", StringComparison.Ordinal) > 0);

            List<string> sk2;
            Program.True("mm.xml.allmissing.null", ModManagerLists.ToXml("modLang-sort-20261114-165207", new List<string> { "missing.mod", "other.missing" }, Lookup, out sk2) == null);
            Program.EqI("mm.xml.allmissing.skipped", 2, sk2.Count);
            Program.True("mm.xml.empty.null", ModManagerLists.ToXml("modLang-sort-20261114-165207", new List<string>(), Lookup, out _) == null);
            Program.True("mm.xml.nullorder.null", ModManagerLists.ToXml("modLang-sort-20261114-165207", null, Lookup, out _) == null);
        }

        static void RunPrune()
        {
            var names = new List<string>
            {
                "modLang-sort-20261110-090000.xml",
                "modLang-pack-20261111-090000.xml",
                "modLang-sort-20261112-090000.xml",
                "modLang-sort-20261112-090000-2.xml",
                "modLang-pack-20261113-090000.xml",
                "modLang-sort-20261114-090000.xml",
                "modLang-sort-20261114-100000.xml",
                "rjw.xml",
            };
            var drop = ModManagerLists.ToPrune(names, 5);
            Program.EqI("mm.prune.count", 2, drop.Count);
            Program.True("mm.prune.oldest", drop.Contains("modLang-sort-20261110-090000.xml") && drop.Contains("modLang-pack-20261111-090000.xml"));
            Program.True("mm.prune.user", !drop.Contains("rjw.xml"));

            var drop2 = ModManagerLists.ToPrune(new List<string> { "modLang-sort-20261112-090000-2.xml", "modLang-sort-20261112-090000.xml" }, 1);
            Program.EqI("mm.prune.suffix.count", 1, drop2.Count);
            Program.Eq("mm.prune.suffix.order", "modLang-sort-20261112-090000.xml", drop2.Count > 0 ? drop2[0] : null);
            Program.EqI("mm.prune.few", 0, ModManagerLists.ToPrune(new List<string> { "modLang-sort-20261112-090000.xml" }, 5).Count);
        }

        static void RunOrderWithEnabled()
        {
            var current = new List<string> { "brrainz.harmony", "ludeon.rimworld", "some.mod", "other.mod", "modlang.companion", "mlie.modmanager" };
            var r = ModManagerLists.OrderWithEnabled(current, "modlang.koreanpack", new List<string> { "some.mod" });
            Program.EqI("mm.enable.count", 7, r.Count);
            int pack = r.IndexOf("modlang.koreanpack");
            Program.True("mm.enable.after.target", pack > r.IndexOf("some.mod") && r.IndexOf("some.mod") >= 0);
            Program.True("mm.enable.keeps.all", r.Contains("other.mod") && r.Contains("modlang.companion") && r.Contains("mlie.modmanager") && r.Contains("ludeon.rimworld"));
            Program.True("mm.enable.order.kept", r.IndexOf("brrainz.harmony") < r.IndexOf("ludeon.rimworld") && r.IndexOf("ludeon.rimworld") < r.IndexOf("some.mod"));

            var r2 = ModManagerLists.OrderWithEnabled(current, "modlang.koreanpack", null);
            Program.Eq("mm.enable.notarget.end", "modlang.koreanpack", r2.Count > 0 ? r2[r2.Count - 1] : null);

            var withPack = new List<string>(current) { "modlang.koreanpack" };
            var r3 = ModManagerLists.OrderWithEnabled(withPack, "modlang.koreanpack", null);
            Program.EqI("mm.enable.nodup", 7, r3.Count);
        }

        static string TempDir()
        {
            string d = Path.Combine(Path.GetTempPath(), "modlang-mmtest-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(d);
            return d;
        }

        static void RunSave()
        {
            var order = new List<string> { "ludeon.rimworld", "brrainz.harmony", "mlie.modmanager", "missing.mod" };
            string dir = TempDir();
            try
            {
                // (a) 새 파일을 쓴다 — 이름 = <Name>.xml(Mod Manager 의 FilePath 규칙)
                List<string> skipped; string err;
                string path = ModManagerLists.Save(dir, "sort", order, Lookup, T, 5, out skipped, out err);
                Program.True("mm.save.path", path != null && err == null);
                if (path == null) return;
                Program.Eq("mm.save.file", "modLang-sort-20261114-165207.xml", Path.GetFileName(path));
                Program.Eq("mm.save.dir", Path.GetFullPath(dir), Path.GetDirectoryName(Path.GetFullPath(path)));
                string body = File.ReadAllText(path);
                Program.True("mm.save.ours", ModManagerLists.IsOurFile(Path.GetFileName(path), body));
                Program.True("mm.save.namematch", body.IndexOf("<Name>modLang-sort-20261114-165207</Name>", StringComparison.Ordinal) > 0);
                Program.EqI("mm.save.skipped", 1, skipped.Count);
                Program.True("mm.save.nomodsconfig", !File.Exists(Path.Combine(dir, "ModsConfig.xml")));

                // (b) 같은 이름의 파일이 이미 있으면(같은 초에 두 번, 또는 사용자 파일) 덮지 않고 -2
                string userSame = Path.Combine(dir, "modLang-pack-20261114-165207.xml");
                File.WriteAllText(userSame, "user content");
                string p2 = ModManagerLists.Save(dir, "pack", order, Lookup, T, 5, out skipped, out err);
                Program.Eq("mm.save.suffix", "modLang-pack-20261114-165207-2.xml", p2 != null ? Path.GetFileName(p2) : null);
                Program.Eq("mm.save.user.untouched", "user content", File.ReadAllText(userSame));
                if (p2 != null)
                    Program.True("mm.save.suffix.namematch", File.ReadAllText(p2).IndexOf("<Name>modLang-pack-20261114-165207-2</Name>", StringComparison.Ordinal) > 0);

                // (c) 빈 목록은 쓰지 않는다(Mod Manager 가 「ModList contains no mods」 로 거부)
                int before = Directory.GetFiles(dir).Length;
                string p3 = ModManagerLists.Save(dir, "sort", new List<string> { "missing.mod" }, Lookup, T.AddMinutes(1), 5, out skipped, out err);
                Program.True("mm.save.empty.null", p3 == null);
                Program.Eq("mm.save.empty.err", "empty", err);
                Program.EqI("mm.save.empty.nofile", before, Directory.GetFiles(dir).Length);
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { }
            }

            // (d) 회전: 우리 표식이 있는 파일만, 최근 keep 개만 남긴다. 사용자 목록·표식 없는 같은 꼴 이름은 그대로.
            dir = TempDir();
            try
            {
                for (int i = 0; i < 6; i++)
                {
                    string n = ModManagerLists.ListName("sort", T.AddDays(-10 + i));
                    File.WriteAllText(Path.Combine(dir, n + ".xml"), ModManagerLists.ToXml(n, new List<string> { "ludeon.rimworld" }, Lookup, out _));
                }
                string userList = Path.Combine(dir, "rjw.xml");
                File.WriteAllText(userList, "<ModList><Name>rjw</Name></ModList>");
                string lookalike = Path.Combine(dir, "modLang-sort-20261101-000000.xml"); // 가장 오래된 꼴이지만 표식 없음(사용자가 Mod Manager 로 다시 저장했을 수 있다)
                File.WriteAllText(lookalike, "<ModList><Name>modLang-sort-20261101-000000</Name></ModList>");
                string rml = Path.Combine(dir, "20260608.rml");
                File.WriteAllText(rml, "vanilla");

                List<string> skipped; string err;
                string path = ModManagerLists.Save(dir, "sort", order, Lookup, T, 5, out skipped, out err);
                Program.True("mm.rotate.saved", path != null && File.Exists(path));

                int ours = 0;
                foreach (var f in Directory.GetFiles(dir, "*.xml"))
                    if (ModManagerLists.IsOurFile(Path.GetFileName(f), File.ReadAllText(f))) ours++;
                Program.EqI("mm.rotate.keep", 5, ours);
                Program.True("mm.rotate.user", File.Exists(userList));
                Program.True("mm.rotate.lookalike", File.Exists(lookalike));
                Program.True("mm.rotate.rml", File.Exists(rml));
                Program.True("mm.rotate.oldest.gone", !File.Exists(Path.Combine(dir, ModManagerLists.ListName("sort", T.AddDays(-10)) + ".xml")));
                Program.True("mm.rotate.newest.kept", File.Exists(Path.Combine(dir, ModManagerLists.ListName("sort", T.AddDays(-5)) + ".xml")));
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { }
            }

            // (e) 폴더가 없으면 만든다(Mod Manager 의 BasePath 도 없으면 만든다)
            string root = TempDir();
            try
            {
                string sub = Path.Combine(root, "ModLists");
                List<string> skipped; string err;
                string path = ModManagerLists.Save(sub, "pack", order, Lookup, T, 5, out skipped, out err);
                Program.True("mm.save.mkdir", path != null && File.Exists(path));
            }
            finally
            {
                try { Directory.Delete(root, true); } catch { }
            }
        }
    }
}
