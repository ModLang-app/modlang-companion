using System;
using System.Collections.Generic;
using ModlangCompanion;

namespace ModlangCompanion.Tests
{
    // T-132: 「모드 목록」 관리 창 순수 로직 시험 — 명세 docs/MODLIST_MANAGER.md 1단계.
    // (클린룸: 다른 관리 도구의 코드가 아니라 명세·바닐라 About.xml 규칙만으로 썼다.)
    internal static class ModListManageTests
    {
        public static void Run()
        {
            RunClean();
            RunMove();
            RunEnableDisable();
            RunPlace();
            RunMerge();
            RunReplace();
            RunAnalyzeDeps();
            RunAnalyzeIncompat();
            RunAnalyzeOrder();
            RunAnalyzeVersion();
            RunAnalyzeMisc();
            RunServer();
            RunFlagged();
            RunFilter();
            RunSafeName();
            RunListXmlRoundTrip();
            RunParseAny();
            RunMmListKind();
        }

        static string J(IList<string> l) { return l == null ? "<null>" : string.Join(",", l); }
        static List<string> L(params string[] a) { return new List<string>(a); }

        static void RunClean()
        {
            Program.Eq("clean: norm + dedupe + drop empty", "a.b,c.d", J(ModListEdit.Clean(L("A.B", "c.d_steam", "", null, "a.b", " C.D "))));
            Program.Eq("clean: null", "", J(ModListEdit.Clean(null)));
        }

        static void RunMove()
        {
            var l = L("a", "b", "c", "d");
            Program.True("move up b", ModListEdit.Move(l, "b", -1));
            Program.Eq("move up b order", "b,a,c,d", J(l));
            Program.True("move up at top = false", !ModListEdit.Move(l, "b", -1));
            Program.Eq("move up at top unchanged", "b,a,c,d", J(l));
            Program.True("move down c", ModListEdit.Move(l, "C", 1));
            Program.Eq("move down c order", "b,a,d,c", J(l));
            Program.True("move down at bottom = false", !ModListEdit.Move(l, "c", 1));
            Program.True("move missing = false", !ModListEdit.Move(l, "zz", 1));
            Program.True("move big delta clamps", ModListEdit.Move(l, "c", -10));
            Program.Eq("move big delta order", "c,b,a,d", J(l));
            Program.True("to bottom", ModListEdit.MoveToBottom(l, "c"));
            Program.Eq("to bottom order", "b,a,d,c", J(l));
            Program.True("to top", ModListEdit.MoveToTop(l, "d"));
            Program.Eq("to top order", "d,b,a,c", J(l));
            Program.True("to top already top = false", !ModListEdit.MoveToTop(l, "d"));
            Program.True("to bottom already bottom = false", !ModListEdit.MoveToBottom(l, "c"));
        }

        static void RunEnableDisable()
        {
            var l = L("ludeon.rimworld", "x.lib", "y.mod");
            int i = ModListEdit.Enable(l, "Z.Addon", L("x.lib", "absent.mod"));
            Program.EqI("enable after target index", 2, i);
            Program.Eq("enable after last present target", "ludeon.rimworld,x.lib,z.addon,y.mod", J(l));
            i = ModListEdit.Enable(l, "n.new", null);
            Program.EqI("enable no targets -> end", 4, i);
            Program.Eq("enable no targets order", "ludeon.rimworld,x.lib,z.addon,y.mod,n.new", J(l));
            i = ModListEdit.Enable(l, "x.lib_steam", L("y.mod"));
            Program.EqI("enable already present returns index, no move", 1, i);
            Program.Eq("enable already present unchanged", "ludeon.rimworld,x.lib,z.addon,y.mod,n.new", J(l));
            i = ModListEdit.Enable(l, "w.two", L("ludeon.rimworld", "y.mod"));
            Program.Eq("enable picks latest target", "ludeon.rimworld,x.lib,z.addon,y.mod,w.two,n.new", J(l));
            Program.True("disable present", ModListEdit.Disable(l, "Z.ADDON"));
            Program.Eq("disable order", "ludeon.rimworld,x.lib,y.mod,w.two,n.new", J(l));
            Program.True("disable absent = false", !ModListEdit.Disable(l, "z.addon"));
            Program.EqI("enable empty id = -1", -1, ModListEdit.Enable(l, "", null));
        }

        static void RunPlace()
        {
            var l = L("modlang.koreanpack", "ludeon.rimworld", "a.mod", "b.mod");
            int i = ModListEdit.Place(l, "modlang.koreanpack", L("a.mod", "b.mod"));
            Program.Eq("place moves after last target", "ludeon.rimworld,a.mod,b.mod,modlang.koreanpack", J(l));
            Program.EqI("place index", 3, i);
            var l2 = L("ludeon.rimworld", "a.mod");
            ModListEdit.Place(l2, "modlang.koreanpack", L("zz.none"));
            Program.Eq("place inserts at end when no target present", "ludeon.rimworld,a.mod,modlang.koreanpack", J(l2));
            var l3 = L("ludeon.rimworld", "a.mod", "modlang.koreanpack", "c.mod");
            ModListEdit.Place(l3, "modlang.koreanpack", L("ludeon.rimworld"));
            Program.Eq("place may move earlier", "ludeon.rimworld,modlang.koreanpack,a.mod,c.mod", J(l3));
        }

        static void RunMerge()
        {
            var cur = L("ludeon.rimworld", "a.mod", "c.mod");
            var inc = L("brrainz.harmony", "ludeon.rimworld", "a.mod", "b.mod", "c.mod", "d.mod");
            Program.Eq("merge keeps current, inserts after incoming predecessor",
                "brrainz.harmony,ludeon.rimworld,a.mod,b.mod,c.mod,d.mod", J(ModListEdit.Merge(cur, inc)));
            var cur2 = L("ludeon.rimworld", "c.mod", "a.mod");
            Program.Eq("merge does not reorder current",
                "ludeon.rimworld,c.mod,a.mod,b.mod", J(ModListEdit.Merge(cur2, L("a.mod", "b.mod", "c.mod"))));
            Program.Eq("merge with nothing in common appends",
                "x.one,x.two,y.one", J(ModListEdit.Merge(L("x.one", "x.two"), L("y.one"))));
            Program.Eq("merge normalizes + dedupes", "a.mod,b.mod", J(ModListEdit.Merge(L("A.MOD"), L("a.mod_steam", "B.mod", "b.mod"))));
            Program.Eq("merge null current", "a.mod", J(ModListEdit.Merge(null, L("a.mod"))));
        }

        static void RunReplace()
        {
            List<string> missing;
            var got = ModListEdit.Replace(L("ludeon.rimworld", "A.Mod", "gone.mod", "a.mod", "b.mod"),
                id => id != "gone.mod", out missing);
            Program.Eq("replace keeps installed in order", "ludeon.rimworld,a.mod,b.mod", J(got));
            Program.Eq("replace reports missing", "gone.mod", J(missing));
        }

        static Dictionary<string, MlMod> Installed()
        {
            var d = new Dictionary<string, MlMod>(StringComparer.Ordinal);
            Action<MlMod> add = m => d[m.Id] = m;
            add(new MlMod { Id = "ludeon.rimworld", Name = "Core", Official = true });
            add(new MlMod { Id = "brrainz.harmony", Name = "Harmony", Versions = L("1.5", "1.6") });
            add(new MlMod
            {
                Id = "a.addon", Name = "Addon", Versions = L("1.6"),
                Deps = new List<MlDep> { new MlDep { Id = "brrainz.harmony", Name = "Harmony" }, new MlDep { Id = "x.lib", Name = "X Lib", Alternatives = L("x.lib.continued") } },
                LoadAfter = L("brrainz.harmony"),
            });
            add(new MlMod { Id = "x.lib.continued", Name = "X Lib (Continued)", Versions = L("1.6") });
            add(new MlMod { Id = "b.mod", Name = "B", Versions = L("1.6"), Incompatible = L("c.mod") });
            add(new MlMod { Id = "c.mod", Name = "C", Versions = L("1.6"), Incompatible = L("b.mod") });
            add(new MlMod { Id = "old.mod", Name = "Old", Versions = L("1.4", "1.5") });
            add(new MlMod { Id = "nover.mod", Name = "No versions" });
            add(new MlMod { Id = "early.mod", Name = "Early", Versions = L("1.6"), LoadBefore = L("a.addon") });
            return d;
        }

        static int Count(List<MlIssue> l, MlIssueKind k) { int n = 0; foreach (var i in l) if (i.Kind == k) n++; return n; }
        static MlIssue First(List<MlIssue> l, MlIssueKind k) { foreach (var i in l) if (i.Kind == k) return i; return null; }

        static void RunAnalyzeDeps()
        {
            var ins = Installed();
            var r = ModListAnalyzer.Analyze(L("ludeon.rimworld", "a.addon"), ins, "1.6");
            Program.EqI("missing deps: harmony + x.lib", 2, Count(r, MlIssueKind.MissingDependency));
            var m = First(r, MlIssueKind.MissingDependency);
            Program.Eq("missing dep id is the mod", "a.addon", m.Id);
            Program.True("missing dep severe", m.Severe);
            r = ModListAnalyzer.Analyze(L("ludeon.rimworld", "brrainz.harmony", "x.lib.continued", "a.addon"), ins, "1.6");
            Program.EqI("alternative satisfies dep", 0, Count(r, MlIssueKind.MissingDependency));
            Program.EqI("clean list has no issues", 0, r.Count);
        }

        static void RunAnalyzeIncompat()
        {
            var r = ModListAnalyzer.Analyze(L("ludeon.rimworld", "b.mod", "c.mod"), Installed(), "1.6");
            Program.EqI("incompatible pair reported once", 1, Count(r, MlIssueKind.Incompatible));
            var i = First(r, MlIssueKind.Incompatible);
            Program.True("incompatible severe", i.Severe);
            Program.True("incompatible names both", (i.Id == "b.mod" && i.Other == "c.mod") || (i.Id == "c.mod" && i.Other == "b.mod"));
            r = ModListAnalyzer.Analyze(L("ludeon.rimworld", "b.mod"), Installed(), "1.6");
            Program.EqI("incompatible only when both present", 0, Count(r, MlIssueKind.Incompatible));
        }

        static void RunAnalyzeOrder()
        {
            var r = ModListAnalyzer.Analyze(L("ludeon.rimworld", "a.addon", "brrainz.harmony", "x.lib.continued"), Installed(), "1.6");
            var o = First(r, MlIssueKind.OrderBroken);
            Program.True("order broken found", o != null);
            Program.Eq("order broken later = addon", "a.addon", o != null ? o.Id : null);
            Program.Eq("order broken earlier = harmony", "brrainz.harmony", o != null ? o.Other : null);
            Program.True("order broken not severe", o != null && !o.Severe);
            r = ModListAnalyzer.Analyze(L("ludeon.rimworld", "brrainz.harmony", "x.lib.continued", "a.addon", "early.mod"), Installed(), "1.6");
            o = First(r, MlIssueKind.OrderBroken);
            Program.True("loadBefore broken found", o != null && o.Id == "a.addon" && o.Other == "early.mod");
        }

        static void RunAnalyzeVersion()
        {
            var r = ModListAnalyzer.Analyze(L("ludeon.rimworld", "old.mod", "nover.mod"), Installed(), "1.6");
            Program.EqI("version unsupported only for declared lists", 1, Count(r, MlIssueKind.VersionUnsupported));
            Program.Eq("version unsupported id", "old.mod", First(r, MlIssueKind.VersionUnsupported).Id);
            r = ModListAnalyzer.Analyze(L("ludeon.rimworld", "old.mod"), Installed(), "1.5");
            Program.EqI("version ok for 1.5", 0, Count(r, MlIssueKind.VersionUnsupported));
            r = ModListAnalyzer.Analyze(L("ludeon.rimworld", "old.mod"), Installed(), null);
            Program.EqI("no game version -> no version check", 0, Count(r, MlIssueKind.VersionUnsupported));
        }

        static void RunAnalyzeMisc()
        {
            var r = ModListAnalyzer.Analyze(L("ludeon.rimworld", "gone.mod", "LUDEON.RIMWORLD"), Installed(), "1.6");
            Program.EqI("not installed", 1, Count(r, MlIssueKind.NotInstalled));
            Program.Eq("not installed id", "gone.mod", First(r, MlIssueKind.NotInstalled).Id);
            Program.EqI("duplicate", 1, Count(r, MlIssueKind.Duplicate));
            Program.EqI("analyze null order", 0, ModListAnalyzer.Analyze(null, Installed(), "1.6").Count);
            Program.EqI("analyze null installed -> every id not installed", 1, ModListAnalyzer.Analyze(L("a.b"), null, "1.6").Count);
        }

        static void RunServer()
        {
            var s = new SortResult();
            s.incompatible.Add(L("b.mod", "c.mod"));
            s.incompatible.Add(L("b.mod", "absent.mod"));
            s.missingDeps["a.addon"] = L("x.lib");
            s.missingDeps["absent.mod"] = L("y.lib");
            s.unsupported.AddRange(L("old.mod", "absent.mod"));
            s.cycles.Add(L("p.one", "p.two"));
            var order = L("ludeon.rimworld", "a.addon", "b.mod", "c.mod", "old.mod", "p.one", "p.two");
            var r = ModListAnalyzer.FromServer(s, order);
            Program.EqI("server incompatible only when both in order", 1, Count(r, MlIssueKind.ServerIncompatible));
            Program.EqI("server missing dep only for mods in order", 1, Count(r, MlIssueKind.ServerMissingDependency));
            Program.Eq("server missing dep other", "x.lib", First(r, MlIssueKind.ServerMissingDependency).Other);
            Program.EqI("server unsupported only in order", 1, Count(r, MlIssueKind.ServerUnsupported));
            Program.EqI("server cycle one issue per member in order", 2, Count(r, MlIssueKind.ServerCycle));
            Program.True("server incompatible severe", First(r, MlIssueKind.ServerIncompatible).Severe);
            Program.EqI("server null", 0, ModListAnalyzer.FromServer(null, order).Count);
        }

        static void RunFlagged()
        {
            var issues = new List<MlIssue>
            {
                new MlIssue { Kind = MlIssueKind.Incompatible, Id = "b.mod", Other = "c.mod", Severe = true },
                new MlIssue { Kind = MlIssueKind.MissingDependency, Id = "a.addon", Other = "x.lib", Severe = true },
                new MlIssue { Kind = MlIssueKind.OrderBroken, Id = "d.mod", Other = "e.mod" },
            };
            var f = ModListAnalyzer.Flagged(issues);
            Program.True("flagged incompatible both", f.Contains("b.mod") && f.Contains("c.mod"));
            Program.True("flagged missing dep mod, not the absent dep", f.Contains("a.addon") && !f.Contains("x.lib"));
            Program.True("flagged order later only", f.Contains("d.mod") && !f.Contains("e.mod"));
        }

        static void RunFilter()
        {
            var row = new MlRowInfo { Id = "fixture.core", Name = "Fixture Core Framework", KoreanGroup = "todo", HasIssue = true, Local = true };
            Program.True("filter all", ModListFilter.Matches(row, "", MlFilterKind.All));
            Program.True("query name substring ci", ModListFilter.Matches(row, "CORE fr", MlFilterKind.All));
            Program.True("query id", ModListFilter.Matches(row, "fixture.co", MlFilterKind.All));
            Program.True("query miss", !ModListFilter.Matches(row, "zzz", MlFilterKind.All));
            Program.True("query trimmed", ModListFilter.Matches(row, "  core  ", MlFilterKind.All));
            Program.True("issues", ModListFilter.Matches(row, null, MlFilterKind.Issues));
            Program.True("needs korean", ModListFilter.Matches(row, null, MlFilterKind.NeedsKorean));
            Program.True("not has korean", !ModListFilter.Matches(row, null, MlFilterKind.HasKorean));
            Program.True("local", ModListFilter.Matches(row, null, MlFilterKind.Local));
            Program.True("not official", !ModListFilter.Matches(row, null, MlFilterKind.Official));
            Program.True("not modlang", !ModListFilter.Matches(row, null, MlFilterKind.Modlang));
            var own = new MlRowInfo { Id = "modlang.koreanpack", Name = "modLang Korean Pack", Own = true, KoreanGroup = null };
            Program.True("own -> modlang filter", ModListFilter.Matches(own, null, MlFilterKind.Modlang));
            Program.True("unknown korean group not in needs korean", !ModListFilter.Matches(own, null, MlFilterKind.NeedsKorean));
            var off = new MlRowInfo { Id = "ludeon.rimworld", Name = "Core", Official = true, KoreanGroup = "translated" };
            Program.True("official", ModListFilter.Matches(off, null, MlFilterKind.Official));
            Program.True("has korean", ModListFilter.Matches(off, null, MlFilterKind.HasKorean));
            Program.True("no issue -> not in issues", !ModListFilter.Matches(off, null, MlFilterKind.Issues));
        }

        static void RunSafeName()
        {
            Program.Eq("safe name keeps korean + spaces", "내 목록 1", NamedModLists.SafeName("  내 목록 1  "));
            Program.Eq("safe name replaces path chars", "a_b_c_d", NamedModLists.SafeName("a/b\\c:d"));
            Program.Eq("safe name no dot-dot", "_", NamedModLists.SafeName(".."));
            Program.Eq("safe name strips trailing dots", "list", NamedModLists.SafeName("list..."));
            Program.True("safe name empty -> null", NamedModLists.SafeName("   ") == null);
            Program.True("safe name null -> null", NamedModLists.SafeName(null) == null);
            Program.Eq("safe name reserved", "_CON", NamedModLists.SafeName("CON"));
            Program.Eq("safe name reserved ci", "_com1", NamedModLists.SafeName("com1"));
            Program.EqI("safe name max 60", 60, NamedModLists.SafeName(new string('x', 200)).Length);
            Program.Eq("safe name control chars", "ab", NamedModLists.SafeName("a\tb\n"));
        }

        static void RunListXmlRoundTrip()
        {
            var ids = L("ludeon.rimworld", "a.mod", "b&<mod>");
            string xml = NamedModLists.ToXml("내 & 목록", ids, id => id == "a.mod" ? "A <Mod>" : null, new DateTime(2026, 11, 14, 18, 0, 0));
            Program.True("list xml has marker", xml.Contains(NamedModLists.Marker));
            Program.True("list xml escapes", xml.Contains("&lt;") && !xml.Contains("<Mod>"));
            var p = NamedModLists.ParseAny(xml);
            Program.Eq("roundtrip format", "modlang", p.Format);
            Program.Eq("roundtrip name", "내 & 목록", p.Name);
            Program.Eq("roundtrip ids", "ludeon.rimworld,a.mod,b&<mod>", J(p.Ids));
            Program.Eq("roundtrip names aligned", "A <Mod>", p.Names.Count == 3 ? p.Names[1] : "<count " + p.Names.Count + ">");
        }

        static void RunParseAny()
        {
            string mm = "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<ModList>\n\t<Name>rjw</Name>\n\t<modIds>\n\t\t<li>ludeon.rimworld</li>\n\t\t<li>Rim.Job.World_steam</li>\n\t</modIds>\n\t<modNames>\n\t\t<li>Core</li>\n\t\t<li>RJW</li>\n\t</modNames>\n\t<modSteamWorkshopIds><li>0</li><li>0</li></modSteamWorkshopIds>\n</ModList>";
            var p = NamedModLists.ParseAny(mm);
            Program.Eq("mm format", "modmanager", p.Format);
            Program.Eq("mm name", "rjw", p.Name);
            Program.Eq("mm ids norm", "ludeon.rimworld,rim.job.world", J(p.Ids));
            Program.Eq("mm names", "Core,RJW", J(p.Names));

            string mc = ModListBackupFormat.ToXml("1.6.4630 rev467", L("brrainz.harmony", "ludeon.rimworld"), L("ludeon.rimworld"), "export", new DateTime(2026, 11, 14));
            p = NamedModLists.ParseAny(mc);
            Program.Eq("modsconfig format", "modsconfig", p.Format);
            Program.Eq("modsconfig ids (activeMods only)", "brrainz.harmony,ludeon.rimworld", J(p.Ids));

            string rml = "<?xml version=\"1.0\" encoding=\"utf-8\"?><savedModList><meta><gameVersion>1.6</gameVersion></meta><modList><ids><li>ludeon.rimworld</li><li>x.mod</li></ids><names><li>Core</li><li>X</li></names></modList></savedModList>";
            p = NamedModLists.ParseAny(rml);
            Program.Eq("rml format", "rml", p.Format);
            Program.Eq("rml ids", "ludeon.rimworld,x.mod", J(p.Ids));

            p = NamedModLists.ParseAny("# my list\nludeon.rimworld\r\n  Brrainz.Harmony  \n\nnot a package id\n// comment\nx.mod\nx.mod\n");
            Program.Eq("text format", "text", p.Format);
            Program.Eq("text ids", "ludeon.rimworld,brrainz.harmony,x.mod", J(p.Ids));

            p = NamedModLists.ParseAny("<!DOCTYPE x [<!ENTITY a \"b\">]><ModList><modIds><li>a.b</li></modIds></ModList>");
            Program.True("dtd rejected", p.Format == null && p.Ids.Count == 0);
            p = NamedModLists.ParseAny("<ModList><modIds><li>a.b</li>");
            Program.True("broken xml rejected", p.Format == null && p.Ids.Count == 0);
            p = NamedModLists.ParseAny("");
            Program.True("empty rejected", p.Format == null && p.Ids.Count == 0);
            p = NamedModLists.ParseAny(null);
            Program.True("null rejected", p != null && p.Format == null);
            p = NamedModLists.ParseAny("just words here\nand more");
            Program.True("text without ids rejected", p.Format == null && p.Ids.Count == 0);
            p = NamedModLists.ParseAny("<Other><li>a.b</li></Other>");
            Program.True("unknown xml rejected", p.Format == null && p.Ids.Count == 0);
        }

        static void RunMmListKind()
        {
            var t = new DateTime(2026, 11, 14, 16, 52, 7);
            Program.Eq("mm list kind name", "modLang-list-20261114-165207", ModManagerLists.ListName("list", t));
            Program.True("mm list kind ours", ModManagerLists.IsOurName("modLang-list-20261114-165207.xml"));
        }
    }
}
