using System.Collections.Generic;
using System.IO;
using System.Xml;
using ModlangCompanion;

namespace ModlangCompanion.Tests
{
    // pipeline T-090 — 1.7 대비 경고의 순수 로직(버전 판정·요청 조건·응답 파싱·경고 고르기)과 Keyed 문구 짝.
    internal static class Readiness17Tests
    {
        public static void Run()
        {
            // 버전 판정: 1.6 은 완전 비활성.
            Program.True("r17.ver.16", !Readiness17Logic.IsV17OrLater("1.6.4871 rev598"));
            Program.True("r17.ver.17", Readiness17Logic.IsV17OrLater("1.7.4998 rev1299"));
            Program.True("r17.ver.17plain", Readiness17Logic.IsV17OrLater("1.7"));
            Program.True("r17.ver.18", Readiness17Logic.IsV17OrLater("1.8.1"));
            Program.True("r17.ver.2", Readiness17Logic.IsV17OrLater("2.0.0"));
            Program.True("r17.ver.15", !Readiness17Logic.IsV17OrLater("1.5.4409 rev1118"));
            Program.True("r17.ver.null", !Readiness17Logic.IsV17OrLater(null));
            Program.True("r17.ver.junk", !Readiness17Logic.IsV17OrLater("abc"));
            Program.True("r17.ver.neg", !Readiness17Logic.IsV17OrLater("-1.9"));

            // 요청 조건: 1.7 + 동의 + 한 번만.
            Program.True("r17.q.ok", Readiness17Logic.ShouldQuery("1.7.4998 rev1299", true, false));
            Program.True("r17.q.16", !Readiness17Logic.ShouldQuery("1.6.4871 rev598", true, false));
            Program.True("r17.q.noconsent", !Readiness17Logic.ShouldQuery("1.7.4998 rev1299", false, false));
            Program.True("r17.q.once", !Readiness17Logic.ShouldQuery("1.7.4998 rev1299", true, true));

            string json = "{\"schema\":1,\"game_version\":\"1.7.4998 rev1299\",\"items\":["
                + "{\"package_id\":\"A.Possible\",\"listed\":true,\"harmony3\":\"possible\",\"has_17\":false,\"known_broken\":false},"
                + "{\"package_id\":\"b.broken\",\"listed\":true,\"harmony3\":\"likely\",\"has_17\":false,\"known_broken\":true,\"fix\":\"modlang.compat17.b.broken\"},"
                + "{\"package_id\":\"c.shipped\",\"listed\":true,\"harmony3\":\"none\",\"has_17\":true,\"known_broken\":false},"
                + "{\"package_id\":\"d.likely\",\"listed\":true,\"harmony3\":\"likely\",\"has_17\":false,\"known_broken\":false},"
                + "{\"package_id\":\"e.none\",\"listed\":false,\"harmony3\":\"none\",\"has_17\":false,\"known_broken\":false},"
                + "{\"package_id\":\"f.weird\",\"harmony3\":\"boom\",\"extra\":1},"
                + "{\"package_id\":\"b.broken\",\"harmony3\":\"none\"},"
                + "{\"nope\":1}]}";
            var items = Readiness17Logic.Parse(json);
            Program.EqI("r17.parse.count", 6, items.Count);
            Program.Eq("r17.parse.lower", "a.possible", items[0].PackageId);
            Program.Eq("r17.parse.fix", "modlang.compat17.b.broken", items[1].Fix);
            Program.Eq("r17.parse.unknownRisk", "none", items[5].Harmony3);

            var warn = Readiness17Logic.Warnings(items);
            Program.EqI("r17.warn.count", 3, warn.Count);
            Program.Eq("r17.warn.0", "b.broken", warn[0].PackageId);
            Program.Eq("r17.warn.1", "d.likely", warn[1].PackageId);
            Program.Eq("r17.warn.2", "a.possible", warn[2].PackageId);
            Program.Eq("r17.line.broken", "ModlangR17KnownBroken", Readiness17Logic.LineKey(warn[0]));
            Program.Eq("r17.line.likely", "ModlangR17Likely", Readiness17Logic.LineKey(warn[1]));
            Program.Eq("r17.line.possible", "ModlangR17Possible", Readiness17Logic.LineKey(warn[2]));

            // 꺼진 서버·이상한 응답은 경고 없음.
            Program.EqI("r17.parse.404", 0, Readiness17Logic.Parse("{\"detail\":\"not_enabled\"}").Count);
            Program.EqI("r17.parse.schema2", 0, Readiness17Logic.Parse("{\"schema\":2,\"items\":[{\"package_id\":\"x\",\"known_broken\":true}]}").Count);
            Program.EqI("r17.parse.null", 0, Readiness17Logic.Parse(null).Count);
            Program.EqI("r17.warn.null", 0, Readiness17Logic.Warnings(null).Count);

            // Keyed 문구: 한/영 모두 같은 키가 있다.
            foreach (var key in new[] { "ModlangR17Title", "ModlangR17Intro", "ModlangR17KnownBroken", "ModlangR17Likely",
                                        "ModlangR17Possible", "ModlangR17Fix", "ModlangR17More", "ModlangR17Footer" })
            {
                Program.True("r17.keyed.en." + key, HasKey("English", key));
                Program.True("r17.keyed.ko." + key, HasKey("Korean", key));
            }
        }

        static bool HasKey(string lang, string key)
        {
            string dir = Directory.GetCurrentDirectory();
            for (int i = 0; i < 4 && dir != null; i++)
            {
                string p = Path.Combine(dir, "Languages", lang, "Keyed", "Modlang.xml");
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
