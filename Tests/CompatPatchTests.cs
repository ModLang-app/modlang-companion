using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using ModlangCompanion;

namespace ModlangCompanion.Tests
{
    // 호환 패치(T-058) 순수 로직: 목록 파싱·적용 대상·manifest·클래스 허용 목록·zip 경로·지우기 집합.
    internal static class CompatPatchTests
    {
        // 실제 게시본(id 3)과 같은 모양.
        const string GoodXml = "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<Patch>\n"
            + "  <!-- modLang compat patch -->\n"
            + "  <Operation Class=\"PatchOperationFindMod\" MayRequire=\"oskarpotocki.vfe.pirates,vanillaexpanded.vwel\">\n"
            + "    <mods><li>Vanilla Factions Expanded - Pirates</li></mods>\n"
            + "    <match Class=\"PatchOperationFindMod\">\n"
            + "      <mods><li>Vanilla Weapons Expanded - Laser</li></mods>\n"
            + "      <match Class=\"PatchOperationSequence\">\n"
            + "        <operations>\n"
            + "          <li Class=\"PatchOperationReplace\">\n"
            + "            <xpath>Defs/ThingDef[defName=&quot;VWEL_Bullet_LaserRifle&quot;]/causefireChance</xpath>\n"
            + "            <value><causefireChance>0.1</causefireChance></value>\n"
            + "          </li>\n"
            + "        </operations>\n"
            + "      </match>\n"
            + "      <nomatch Class=\"PatchOperationTest\"><xpath>Defs</xpath></nomatch>\n"
            + "    </match>\n"
            + "    <nomatch Class=\"PatchOperationTest\"><xpath>Defs</xpath></nomatch>\n"
            + "  </Operation>\n</Patch>\n";

        static CompatPatchInfo Info(string xml, int id = 3, bool experimental = false)
        {
            return new CompatPatchInfo
            {
                Id = id,
                Pids = new List<string> { "oskarpotocki.vfe.pirates", "vanillaexpanded.vwel" },
                Names = new List<string> { "Vanilla Factions Expanded - Pirates", "Vanilla Weapons Expanded - Laser" },
                Kind = "override",
                Experimental = experimental,
                Sha256 = CompatPatchLogic.Sha256Hex(Encoding.UTF8.GetBytes(xml)),
                VerifiedAt = "2026-11-07T05:54:45+00:00",
            };
        }

        static string V(string xml) { return CompatPatchLogic.ValidatePatchXml(Encoding.UTF8.GetBytes(xml), Info(xml)); }

        public static void Run()
        {
            RunList();
            RunPlan();
            RunXml();
            RunZip();
            RunPaths();
        }

        static void RunList()
        {
            string json = "{\"schema\":1,\"generated_at\":\"g\",\"patches\":["
                + "{\"id\":1,\"pids\":[\"VanillaExpanded.VFESecurity\",\"vanillaexpanded.vwe\"],\"names\":[\"A\",\"B\"],\"kind\":\"override\",\"experimental\":false,"
                + "\"summary\":\"s\",\"verified_at\":\"2026-11-07T05:38:17+00:00\",\"sha256\":\"6F8487DB949748CE71794B37E29FBA95DC65C463F098B57C2975741E4B7681CE\",\"size\":1259,\"download\":\"/v1/compatpatches/1.zip\",\"future_field\":{\"x\":[1]}},"
                + "{\"id\":2,\"pids\":[\"a\"],\"names\":[\"A\"],\"kind\":\"ce_support\",\"experimental\":true,\"sha256\":\"" + new string('a', 64) + "\"},"
                + "{\"id\":4,\"pids\":[\"a\",\"b\"],\"sha256\":\"short\"},"
                + "{\"id\":1.5,\"pids\":[\"a\"],\"sha256\":\"" + new string('b', 64) + "\"},"
                + "{\"pids\":[\"a\"],\"sha256\":\"" + new string('b', 64) + "\"}"
                + "]}";
            var list = CompatPatchLogic.ParseList(json);
            Program.EqI("compat.list.count", 2, list.Count);
            Program.Eq("compat.list.pid.lower", "vanillaexpanded.vfesecurity", list[0].Pids[0]);
            Program.Eq("compat.list.sha.lower", "6f8487db949748ce71794b37e29fba95dc65c463f098b57c2975741e4b7681ce", list[0].Sha256);
            Program.True("compat.list.exp", list[1].Experimental && !list[0].Experimental);
            Program.EqI("compat.list.bad", 0, CompatPatchLogic.ParseList("not json").Count);

            var active = new List<string> { "VanillaExpanded.VWE", "vanillaexpanded.vfesecurity", "a" };
            Program.EqI("compat.applicable.noexp", 1, CompatPatchLogic.Applicable(list, active, false).Count);
            Program.EqI("compat.applicable.exp", 2, CompatPatchLogic.Applicable(list, active, true).Count);
            Program.EqI("compat.applicable.oneside", 0, CompatPatchLogic.Applicable(list, new List<string> { "vanillaexpanded.vwe" }, true).Count);

            Program.Eq("compat.listpath", "/v1/compatpatches?experimental=0&pids=a%2Cb.c", CompatPatchLogic.ListPath(new List<string> { "A", "b.c" }, false));
            var many = new List<string>();
            for (int i = 0; i < 400; i++) many.Add("someauthor.somemodname" + i);
            Program.Eq("compat.listpath.toolong", "/v1/compatpatches?experimental=1", CompatPatchLogic.ListPath(many, true));
        }

        static void RunPlan()
        {
            var a = new CompatPatchInfo { Id = 1, Sha256 = new string('a', 64) };
            var b = new CompatPatchInfo { Id = 3, Sha256 = new string('b', 64) };
            var c = new CompatPatchInfo { Id = 5, Sha256 = new string('c', 64) };
            var installed = new Dictionary<int, string> { { 1, new string('a', 64) }, { 3, new string('0', 64) }, { 7, new string('7', 64) } };
            var plan = CompatPatchLogic.Plan(installed, new List<CompatPatchInfo> { a, b, c });
            Program.Eq("compat.plan.keep", "1", string.Join(",", plan.Keep));
            Program.Eq("compat.plan.download", "3,5", string.Join(",", plan.Download));
            Program.Eq("compat.plan.remove", "7", string.Join(",", plan.Remove));
            // 서버가 모두 내리면 모두 지운다
            var empty = CompatPatchLogic.Plan(installed, new List<CompatPatchInfo>());
            Program.Eq("compat.plan.dropall", "1,3,7", string.Join(",", empty.Remove));
            Program.EqI("compat.plan.fresh", 3, CompatPatchLogic.Plan(new Dictionary<int, string>(), new List<CompatPatchInfo> { a, b, c }).Download.Count);
        }

        static void RunXml()
        {
            Program.Eq("compat.xml.good", null, V(GoodXml));

            Program.True("compat.xml.class.patchop",
                V(GoodXml.Replace("PatchOperationReplace", "PatchOperationAddModExtension")).Contains("not allowed"));
            Program.True("compat.xml.class.conditional",
                V(GoodXml.Replace("<match Class=\"PatchOperationSequence\">", "<match Class=\"PatchOperationConditional\">")) != null);
            Program.True("compat.xml.top.notfindmod",
                V(GoodXml.Replace("<Operation Class=\"PatchOperationFindMod\"", "<Operation Class=\"PatchOperationSequence\"")) != null);
            Program.True("compat.xml.mayrequire",
                V(GoodXml.Replace("MayRequire=\"oskarpotocki.vfe.pirates,vanillaexpanded.vwel\"", "MayRequire=\"oskarpotocki.vfe.pirates\"")).Contains("MayRequire"));
            // 바깥 FindMod 하나만 있으면(한쪽 모드만 확인) 거부
            string oneGate = GoodXml.Replace("<mods><li>Vanilla Weapons Expanded - Laser</li></mods>", "<mods><li>Vanilla Factions Expanded - Pirates</li></mods>");
            Program.True("compat.xml.gate.both", V(oneGate) != null && V(oneGate).Contains("gated"));
            Program.True("compat.xml.findmod.other",
                V(GoodXml.Replace("<li>Vanilla Weapons Expanded - Laser</li>", "<li>Some Other Mod</li>")).Contains("involved"));
            Program.True("compat.xml.nomatch.op",
                V(GoodXml.Replace("<nomatch Class=\"PatchOperationTest\"><xpath>Defs</xpath></nomatch>\n  </Operation>",
                    "<nomatch Class=\"PatchOperationRemove\"><xpath>Defs/ThingDef[defName=\"X\"]</xpath></nomatch>\n  </Operation>")) != null);
            Program.True("compat.xml.test.xpath",
                V(GoodXml.Replace("<nomatch Class=\"PatchOperationTest\"><xpath>Defs</xpath></nomatch>\n    </match>",
                    "<nomatch Class=\"PatchOperationTest\"><xpath>Defs/ThingDef</xpath></nomatch>\n    </match>")) != null);
            Program.True("compat.xml.xpath.slashslash",
                V(GoodXml.Replace("Defs/ThingDef[defName=&quot;VWEL_Bullet_LaserRifle&quot;]/causefireChance", "//ThingDef")).Contains("xpath"));
            Program.True("compat.xml.xpath.func",
                V(GoodXml.Replace("/causefireChance</xpath>", "/causefireChance[contains(.,'x')]</xpath>")).Contains("xpath"));
            Program.True("compat.xml.newdef",
                V(GoodXml.Replace("<value><causefireChance>0.1</causefireChance></value>", "<value><ThingDef><defName>Evil</defName></ThingDef></value>")).Contains("new defs"));
            Program.True("compat.xml.dtd",
                V(GoodXml.Replace("<?xml version=\"1.0\" encoding=\"utf-8\"?>\n", "<?xml version=\"1.0\"?>\n<!DOCTYPE Patch [<!ENTITY x \"y\">]>\n")) != null);
            Program.True("compat.xml.root", V(GoodXml.Replace("<Patch>", "<Defs>").Replace("</Patch>", "</Defs>")) != null);
            Program.True("compat.xml.twotops",
                V(GoodXml.Replace("</Patch>", "<Operation Class=\"PatchOperationTest\"><xpath>Defs</xpath></Operation></Patch>")) != null);
            Program.True("compat.xml.big", V(GoodXml.Replace("<!-- modLang compat patch -->", "<!-- " + new string('x', 17000) + " -->")) != null);
            // 값 안의 li Class(컴프 등)는 연산 클래스가 아니므로 허용
            Program.Eq("compat.xml.valueclass", null,
                V(GoodXml.Replace("<value><causefireChance>0.1</causefireChance></value>", "<value><comps><li Class=\"CompProperties_Glower\"><glowRadius>3</glowRadius></li></comps></value>")));
        }

        static byte[] Zip(Dictionary<string, string> entries, CompressionLevel level = CompressionLevel.Optimal)
        {
            using (var ms = new MemoryStream())
            {
                using (var z = new ZipArchive(ms, ZipArchiveMode.Create, true))
                {
                    foreach (var kv in entries)
                    {
                        var e = z.CreateEntry(kv.Key, level);
                        using (var w = e.Open()) { var b = Encoding.UTF8.GetBytes(kv.Value); w.Write(b, 0, b.Length); }
                    }
                }
                return ms.ToArray();
            }
        }

        static string Manifest(CompatPatchInfo p, string patchFile = null, string sha = null)
        {
            return "{\"id\": " + p.Id + ", \"pids\": [\"" + string.Join("\", \"", p.Pids) + "\"], \"names\": [], \"kind\": \"override\", \"experimental\": "
                + (p.Experimental ? "true" : "false") + ", \"summary\": \"s\", \"verified_at\": \"v\", \"patch_file\": \""
                + (patchFile ?? CompatPatchLogic.PatchFile(p.Id)) + "\", \"sha256\": \"" + (sha ?? p.Sha256) + "\"}";
        }

        static void RunZip()
        {
            var p = Info(GoodXml);
            string err;
            var ok = Zip(new Dictionary<string, string> { { "Patches/modlang_compat_3.xml", GoodXml }, { "manifest.json", Manifest(p) } });
            var xml = CompatPatchLogic.VerifyZip(ok, p, out err);
            Program.True("compat.zip.ok (" + err + ")", xml != null && err == null && Encoding.UTF8.GetString(xml) == GoodXml);
            var stored = Zip(new Dictionary<string, string> { { "Patches/modlang_compat_3.xml", GoodXml }, { "manifest.json", Manifest(p) } }, CompressionLevel.NoCompression);
            Program.True("compat.zip.stored", CompatPatchLogic.VerifyZip(stored, p, out err) != null);

            // 목록 sha 와 다르면 버린다(zip 안 manifest 까지 맞춰 바꿔도)
            string tampered = GoodXml.Replace("0.1", "0.9");
            var t = Zip(new Dictionary<string, string> { { "Patches/modlang_compat_3.xml", tampered }, { "manifest.json", Manifest(p) } });
            Program.True("compat.zip.sha", CompatPatchLogic.VerifyZip(t, p, out err) == null && err.Contains("sha256"));
            var t2 = Zip(new Dictionary<string, string> { { "Patches/modlang_compat_3.xml", GoodXml }, { "manifest.json", Manifest(p, null, new string('0', 64)) } });
            Program.True("compat.zip.manifest.sha", CompatPatchLogic.VerifyZip(t2, p, out err) == null && err.Contains("manifest"));
            var t3 = Zip(new Dictionary<string, string> { { "Patches/modlang_compat_3.xml", GoodXml }, { "manifest.json", Manifest(p, "Patches/../x.xml") } });
            Program.True("compat.zip.manifest.file", CompatPatchLogic.VerifyZip(t3, p, out err) == null);
            var t4 = Zip(new Dictionary<string, string> { { "Patches/modlang_compat_3.xml", GoodXml }, { "manifest.json", Manifest(p) }, { "../evil.xml", "x" } });
            Program.True("compat.zip.traversal", CompatPatchLogic.VerifyZip(t4, p, out err) == null && err.Contains("unsafe"));
            var t5 = Zip(new Dictionary<string, string> { { "Patches/modlang_compat_3.xml", GoodXml }, { "manifest.json", Manifest(p) }, { "Assemblies/x.dll", "x" } });
            Program.True("compat.zip.extra", CompatPatchLogic.VerifyZip(t5, p, out err) == null && err.Contains("unexpected"));
            var t6 = Zip(new Dictionary<string, string> { { "Patches/modlang_compat_1.xml", GoodXml }, { "manifest.json", Manifest(p) } });
            Program.True("compat.zip.wrongid", CompatPatchLogic.VerifyZip(t6, p, out err) == null);
            Program.True("compat.zip.garbage", CompatPatchLogic.VerifyZip(Encoding.UTF8.GetBytes("not a zip at all, sorry"), p, out err) == null);
            var expP = Info(GoodXml, 3, true);
            Program.True("compat.zip.expmismatch", CompatPatchLogic.VerifyZip(ok, expP, out err) == null && err.Contains("experimental"));
            var bomb = Zip(new Dictionary<string, string> { { "Patches/modlang_compat_3.xml", new string(' ', 200000) }, { "manifest.json", Manifest(p) } });
            Program.True("compat.zip.bomb", CompatPatchLogic.VerifyZip(bomb, p, out err) == null);
        }

        static void RunPaths()
        {
            Program.True("compat.path.patch", CompatPatchLogic.IsSafeRelPath("Patches/modlang_compat_12.xml"));
            Program.True("compat.path.about", CompatPatchLogic.IsSafeRelPath("About/About.xml"));
            Program.True("compat.path.record", CompatPatchLogic.IsSafeRelPath("modlang_compat.json"));
            Program.True("compat.path.dotdot", !CompatPatchLogic.IsSafeRelPath("Patches/../../x.xml"));
            Program.True("compat.path.abs", !CompatPatchLogic.IsSafeRelPath("/Patches/modlang_compat_1.xml"));
            Program.True("compat.path.backslash", !CompatPatchLogic.IsSafeRelPath("Patches\\modlang_compat_1.xml"));
            Program.True("compat.path.other", !CompatPatchLogic.IsSafeRelPath("Assemblies/x.dll"));
            Program.True("compat.path.zero", !CompatPatchLogic.IsSafeRelPath("Patches/modlang_compat_0.xml"));

            var about = CompatPatchLogic.AboutXml(new List<CompatPatchInfo> { Info(GoodXml) });
            Program.True("compat.about.id", CompatPatchLogic.AboutIsOurs(about));
            Program.True("compat.about.loadafter", about.Contains("<loadAfter>") && about.Contains("<li>vanillaexpanded.vwel</li>") && about.Contains("<li>oskarpotocki.vfe.pirates</li>"));
            Program.True("compat.about.empty", !CompatPatchLogic.AboutXml(new List<CompatPatchInfo>()).Contains("loadAfter"));

            // 기록 파일은 목록 파서로 다시 읽힌다(다음 동기화 계획에 쓰인다)
            var rec = CompatPatchLogic.RecordJson(new List<CompatPatchInfo> { Info(GoodXml) }, "2026-11-08T00:00:00Z");
            var back = CompatPatchLogic.ParseList(rec);
            Program.True("compat.record.roundtrip", back.Count == 1 && back[0].Id == 3 && back[0].Sha256 == Info(GoodXml).Sha256 && back[0].Names.Count == 2);
        }
    }
}
