using System;
using System.Collections.Generic;
using ModlangCompanion;

namespace ModlangCompanion.Tests
{
    // xunit 없이 도는 최소 어서션 러너.
    internal static class Program
    {
        static int _pass;
        static int _fail;
        static readonly List<string> _failed = new List<string>();

        static int Main()
        {
            try
            {
                RunMaskAndTruncate();
                RunTransUtil();
                RunPrompts();
                RunJson();
                ProviderTests.Run();
                ReportTests.Run();
                SafetyTests.Run();
                CompatPatchTests.Run();
                LayoutTests.Run();
                Readiness17Tests.Run();
                TrReportTests.Run();
                Compat17Tests.Run();
                PackLogicTests.Run();
                PackFetchTests.Run();
                ContractSampleTests.Run();
                CheckViewTests.Run();
                ModManagerListTests.Run();
                ModListManageTests.Run();
                ModListMoreTests.Run();
                UpdateCheckTests.Run();
            }
            catch (Exception e)
            {
                _fail++;
                _failed.Add("unexpected exception: " + e);
            }

            Console.WriteLine("PASS " + _pass);
            if (_fail > 0)
            {
                Console.WriteLine("FAIL " + _fail);
                foreach (string f in _failed) Console.WriteLine("  - " + f);
                return 1;
            }
            return 0;
        }

        // ---- 러너 ----

        static string Show(string s)
        {
            if (s == null) return "<null>";
            if (s.Length > 160) return s.Substring(0, 160) + "...";
            return s.Replace("\n", "\\n").Replace("\r", "\\r").Replace("\t", "\\t");
        }

        internal static void True(string name, bool cond)
        {
            if (cond) { _pass++; return; }
            _fail++;
            _failed.Add(name);
        }

        internal static void Eq(string name, string expected, string actual)
        {
            True(name + " (expected <" + Show(expected) + "> got <" + Show(actual) + ">)",
                 string.Equals(expected, actual, StringComparison.Ordinal));
        }

        internal static void EqI(string name, int expected, int actual)
        {
            True(name + " (expected " + expected + " got " + actual + ")", expected == actual);
        }

        // ---- LogMask ----

        static void RunMaskAndTruncate()
        {
            int c;

            Eq("mask.win", @"C:\Users\<user>\Documents\x.txt", LogMask.Mask(@"C:\Users\bob\Documents\x.txt", out c));
            EqI("mask.win.count", 1, c);

            Eq("mask.win.forward", "C:/Users/<user>/Docs/x.txt", LogMask.Mask("C:/Users/bob/Docs/x.txt", out c));
            EqI("mask.win.forward.count", 1, c);

            Eq("mask.win.lowerUsers", @"C:\Users\<user>\a", LogMask.Mask(@"C:\users\bob\a", out c));
            EqI("mask.win.lowerUsers.count", 1, c);

            Eq("mask.home", "/home/<user>/.config", LogMask.Mask("/home/bob/.config", out c));
            EqI("mask.home.count", 1, c);

            Eq("mask.mac", "/Users/<user>/Library", LogMask.Mask("/Users/bob/Library", out c));
            EqI("mask.mac.count", 1, c);

            Eq("mask.steam", "id <steamid> ok", LogMask.Mask("id 76561198000000000 ok", out c));
            EqI("mask.steam.count", 1, c);

            Eq("mask.steam.adjacent", "x176561198000000000y", LogMask.Mask("x176561198000000000y", out c));
            EqI("mask.steam.adjacent.count", 0, c);

            Eq("mask.steam.18digits", "765611980000000001", LogMask.Mask("765611980000000001", out c));
            EqI("mask.steam.18digits.count", 0, c);

            Eq("mask.multi",
               @"C:\Users\<user>\x /home/<user>/y <steamid>",
               LogMask.Mask(@"C:\Users\ab\x /home/cd/y 76561198000000000", out c));
            EqI("mask.multi.count", 3, c);

            Eq("mask.plain", "no paths here", LogMask.Mask("no paths here", out c));
            EqI("mask.plain.count", 0, c);

            Eq("mask.ip", "conn <ip> ok", LogMask.Mask("conn 192.168.1.20 ok", out c));
            EqI("mask.ip.count", 1, c);

            Eq("mask.ip.loopbackKept", "127.0.0.1", LogMask.Mask("127.0.0.1", out c));
            EqI("mask.ip.loopbackKept.count", 0, c);

            Eq("mask.ip.octetOver", "999.1.1.1", LogMask.Mask("999.1.1.1", out c));
            EqI("mask.ip.octetOver.count", 0, c);

            Eq("mask.email", "mail <email> x", LogMask.Mask("mail bob@example.com x", out c));
            EqI("mask.email.count", 1, c);

            Eq("mask.null", "", LogMask.Mask(null, out c));
            EqI("mask.null.count", 0, c);

            Eq("firstLines.2", "a\nb", LogMask.FirstLines("a\nb\nc", 2));
            Eq("firstLines.over", "a\nb", LogMask.FirstLines("a\nb", 5));
            Eq("firstLines.zero", "", LogMask.FirstLines("a\nb", 0));
            Eq("firstLines.crlf", "a\nb", LogMask.FirstLines("a\r\nb\r\nc", 2));

            string exact = new string('x', LogMask.MaxChars);
            True("truncate.exact", ReferenceEquals(exact, LogMask.Truncate(exact)));

            string big = new string('a', LogMask.MaxChars + 10) + "TAIL";
            string tr = LogMask.Truncate(big);
            True("truncate.head", tr.StartsWith(new string('a', LogMask.HeadChars), StringComparison.Ordinal));
            True("truncate.marker", tr.Contains("[modLang]"));
            True("truncate.tail", tr.EndsWith("TAIL", StringComparison.Ordinal));
            EqI("truncate.length", LogMask.HeadChars + "\n[modLang] … truncated …\n".Length + LogMask.MaxChars, tr.Length);
        }

        // ---- TransUtil ----

        static void RunTransUtil()
        {
            EqI("tokens.count", 3, TransUtil.Tokens("a {0} b [PAWN_nameDef] c {1}").Count);
            True("tokens.sorted", TransUtil.Tokens("{0} [A]").Count == 2
                                  && TransUtil.Tokens("{0} [A]")[0] == "[A]");

            True("placeholders.reorder", TransUtil.PlaceholdersMatch("x {0} [A]", "y [A] {0}"));
            True("placeholders.diff", !TransUtil.PlaceholdersMatch("x {0}", "x {1}"));
            True("placeholders.missing", !TransUtil.PlaceholdersMatch("x {0} [A]", "x {0}"));
            True("placeholders.null", TransUtil.PlaceholdersMatch(null, null));
            True("placeholders.null2", !TransUtil.PlaceholdersMatch("{0}", null));

            Eq("fences.json", "{\"a\":1}", TransUtil.StripFences("```json\n{\"a\":1}\n```"));
            Eq("fences.bare", "abc", TransUtil.StripFences("```\nabc\n```"));
            Eq("fences.plain", "{\"a\":1}", TransUtil.StripFences("  {\"a\":1}  "));

            Eq("content.basic", "hello",
               TransUtil.ExtractContent("{\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":\"hello\"}}]}"));
            Eq("content.missing", null, TransUtil.ExtractContent("{\"choices\":[]}"));
            Eq("content.bad", null, TransUtil.ExtractContent("not json"));
            Eq("content.nonstring", null, TransUtil.ExtractContent("{\"choices\":[{\"message\":{\"content\":5}}]}"));

            var map = TransUtil.ParseIdMap("```json\n{\"Greeting\":\"\\ud55c\\uad6d\",\"Num\":5,\"Empty\":\"\"}\n```");
            EqI("idmap.count", 2, map.Count);
            Eq("idmap.unicode", "한국", map.ContainsKey("Greeting") ? map["Greeting"] : null);
            True("idmap.numbersDropped", !map.ContainsKey("Num"));
            EqI("idmap.noJson", 0, TransUtil.ParseIdMap("no json here").Count);
            EqI("idmap.withProse", 1, TransUtil.ParseIdMap("result: {\"a\":\"b\"} done").Count);

            Eq("sanitize.basic", "mymodv1.2", TransUtil.SanitizePackageId("  My Mod!! v1.2 "));
            Eq("sanitize.dots", "a.b", TransUtil.SanitizePackageId("a...b"));
            Eq("sanitize.trim", "abc", TransUtil.SanitizePackageId("..abc.."));
            Eq("sanitize.empty", "unknown", TransUtil.SanitizePackageId("!!!"));
            Eq("sanitize.null", "unknown", TransUtil.SanitizePackageId(null));

            Eq("personal.package", "modlang.personal.mymod", TransUtil.PersonalPackageId("My Mod"));
            Eq("personal.folder", "modLang_Personal_my_mod", TransUtil.PersonalFolderName("My.Mod"));
            Eq("korean.folder", "Korean (한국어)", TransUtil.KoreanFolder);

            Eq("xml.escape", "&lt;b&gt; &amp; &quot;q&quot; &apos;a&apos;",
               TransUtil.XmlEscape("<b> & \"q\" 'a'"));
            Eq("xml.control", "ab", TransUtil.XmlEscape("a\u0001b"));
            Eq("xml.keepTab", "a\tb", TransUtil.XmlEscape("a\tb"));

            var entries = new List<KeyValuePair<string, string>>
            {
                new KeyValuePair<string, string>("greeting", "Hello\nWorld"),
                new KeyValuePair<string, string>("literal", "a\\nb"),
                new KeyValuePair<string, string>("esc", "<x> & \"y\""),
                new KeyValuePair<string, string>("1bad", "skip me")
            };
            string xml = TransUtil.LanguageDataXml(entries);
            True("langdata.header", xml.StartsWith("<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<LanguageData>\n", StringComparison.Ordinal));
            True("langdata.newline", xml.Contains("<greeting>Hello\\nWorld</greeting>"));
            True("langdata.literalBackslashN", xml.Contains("<literal>a\\nb</literal>"));
            True("langdata.escaped", xml.Contains("<esc>&lt;x&gt; &amp; &quot;y&quot;</esc>"));
            True("langdata.skipBadKey", !xml.Contains("1bad"));
            True("langdata.footer", xml.EndsWith("</LanguageData>\n", StringComparison.Ordinal));

            string about = TransUtil.AboutXml("TestMod", "someone.testmod", "modlang.personal.testmod");
            True("about.name", about.Contains("<name>[개인용] TestMod 한국어 (modLang 개인 번역)</name>"));
            True("about.author", about.Contains("<author>modLang Companion (local)</author>"));
            True("about.packageId", about.Contains("<packageId>modlang.personal.testmod</packageId>"));
            True("about.version", about.Contains("<li>1.6</li>"));
            True("about.loadAfter",
                 about.Contains("<loadAfter>\n    <li>someone.testmod</li>\n  </loadAfter>"));
            True("about.description", about.Contains("personal use only") && about.Contains("AI")
                                      && about.Contains("개인용 기계 번역"));

            True("endpoint.https", TransUtil.IsSafeEndpoint("https://api.openai.com/v1/chat/completions"));
            True("endpoint.localhostIp", TransUtil.IsSafeEndpoint("http://127.0.0.1:1234/v1"));
            True("endpoint.localhostName", TransUtil.IsSafeEndpoint("http://localhost:8080/v1"));
            True("endpoint.badHttp", !TransUtil.IsSafeEndpoint("http://example.com/v1"));
            True("endpoint.badScheme", !TransUtil.IsSafeEndpoint("ftp://example.com"));
            True("endpoint.empty", !TransUtil.IsSafeEndpoint(""));
            True("endpoint.junk", !TransUtil.IsSafeEndpoint("not a url"));
            True("endpoint.localhostEvil", !TransUtil.IsSafeEndpoint("http://localhost.evil.com"));
            True("endpoint.userinfoTrick", !TransUtil.IsSafeEndpoint("http://127.0.0.1@evil.com"));
            True("endpoint.localhostPort", TransUtil.IsSafeEndpoint("http://localhost:8080/v1"));
            True("endpoint.httpRemote", !TransUtil.IsSafeEndpoint("http://example.com"));
            Eq("endpoint.host", "api.openai.com", TransUtil.EndpointHost("https://api.openai.com/v1"));
            Eq("endpoint.host.bad", "?", TransUtil.EndpointHost("nope"));
        }

        // ---- 프롬프트 / 요청 본문 / 키 마스킹 ----

        static void RunPrompts()
        {
            var glossary = new List<KeyValuePair<string, string>>
            {
                new KeyValuePair<string, string>("Steel", "강철"),
                new KeyValuePair<string, string>("ab", "무시"),
                new KeyValuePair<string, string>("", "무시"),
                new KeyValuePair<string, string>("plank", "판자"),
                new KeyValuePair<string, string>("Silver", "은")
            };
            var batch = new List<string>
            {
                "Steel plate needed.",
                "A wooden plank here.",
                "Steelcutter is different."
            };

            var matched = TransUtil.MatchGlossary(batch, glossary, 10);
            EqI("glossary.count", 2, matched.Count);
            Eq("glossary.first", "Steel", matched.Count > 0 ? matched[0].Key : null);
            Eq("glossary.second", "plank", matched.Count > 1 ? matched[1].Key : null);
            EqI("glossary.max", 1, TransUtil.MatchGlossary(batch, glossary, 1).Count);

            var single = new List<KeyValuePair<string, string>>
            {
                new KeyValuePair<string, string>("Steel", "강철")
            };
            EqI("glossary.wordBoundary", 0, TransUtil.MatchGlossary(new List<string> { "Steelcutter" }, single, 10).Count);
            EqI("glossary.caseInsensitive", 1, TransUtil.MatchGlossary(new List<string> { "a steel wall" }, single, 10).Count);
            EqI("glossary.shortSkipped", 0,
                TransUtil.MatchGlossary(new List<string> { "ab cd" },
                    new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>("ab", "x") }, 10).Count);

            string sp = TransUtil.SystemPrompt(new List<KeyValuePair<string, string>>());
            True("prompt.base", sp.Contains("You translate RimWorld mod strings from English to Korean."));
            True("prompt.noFences", sp.Contains("no code fences"));
            True("prompt.noGlossary", !sp.Contains("Use these official"));

            string sp2 = TransUtil.SystemPrompt(single);
            True("prompt.glossaryHeader", sp2.Contains("Use these official RimWorld Korean terms:"));
            True("prompt.glossaryLine", sp2.Contains("Steel -> 강철"));

            string body = TransUtil.BuildRequestJson("gpt-x", "SYS",
                new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>("k1", "v \"1\"") });

            var root = MiniJson.Parse(body) as Dictionary<string, object>;
            True("request.parse", root != null);
            if (root == null) return;

            Eq("request.model", "gpt-x", root.ContainsKey("model") ? root["model"] as string : null);
            True("request.temperature",
                 root.ContainsKey("temperature") && root["temperature"] is double && (double)root["temperature"] == 0.2);

            var msgs = root.ContainsKey("messages") ? root["messages"] as List<object> : null;
            True("request.messages", msgs != null && msgs.Count == 2);
            if (msgs == null || msgs.Count != 2) return;

            var sys = msgs[0] as Dictionary<string, object>;
            var user = msgs[1] as Dictionary<string, object>;
            True("request.roles", sys != null && user != null
                                  && (sys["role"] as string) == "system" && (user["role"] as string) == "user");
            Eq("request.system", "SYS", sys != null ? sys["content"] as string : null);

            string userContent = user != null ? user["content"] as string : null;
            var inner = userContent != null ? MiniJson.Parse(userContent) as Dictionary<string, object> : null;
            Eq("request.user.inner", "v \"1\"", inner != null && inner.ContainsKey("k1") ? inner["k1"] as string : null);

            Eq("maskkey.empty", "", TransUtil.MaskKey(""));
            Eq("maskkey.null", "", TransUtil.MaskKey(null));
            Eq("maskkey.exact4", "••••", TransUtil.MaskKey("abcd"));
            Eq("maskkey.short", "••••", TransUtil.MaskKey("ab"));
            Eq("maskkey.long", "••••wxyz", TransUtil.MaskKey("abcdefwxyz"));
        }

        // ---- MiniJson.Parse ----

        static void RunJson()
        {
            var root = MiniJson.Parse("{\"a\":{\"b\":[1,2.5,true,false,null]},\"c\":\"\\u0041\\ud55c\",\"d\":-3}")
                       as Dictionary<string, object>;
            True("json.root", root != null);
            if (root == null) return;

            var a = root.ContainsKey("a") ? root["a"] as Dictionary<string, object> : null;
            var b = a != null && a.ContainsKey("b") ? a["b"] as List<object> : null;
            True("json.nestedArray", b != null);
            if (b == null) return;

            EqI("json.arrayLength", 5, b.Count);
            True("json.number1", b[0] is double && (double)b[0] == 1.0);
            True("json.numberFloat", b[1] is double && (double)b[1] == 2.5);
            True("json.boolTrue", b[2] is bool && (bool)b[2]);
            True("json.boolFalse", b[3] is bool && !(bool)b[3]);
            True("json.nullInArray", b[4] == null);

            Eq("json.unicode", "A한", root.ContainsKey("c") ? root["c"] as string : null);
            True("json.negative", root.ContainsKey("d") && root["d"] is double && (double)root["d"] == -3.0);

            True("json.nullTop", MiniJson.Parse("null") == null);
            True("json.emptyString", MiniJson.Parse("") == null);
            True("json.nullInput", MiniJson.Parse(null) == null);

            var flat = MiniJson.Parse("{\"x y\":{\"z\":\"q\\\"r\"}}") as Dictionary<string, object>;
            var innerFlat = flat != null && flat.ContainsKey("x y") ? flat["x y"] as Dictionary<string, object> : null;
            Eq("json.escapedQuote", "q\"r", innerFlat != null && innerFlat.ContainsKey("z") ? innerFlat["z"] as string : null);

            var arr = MiniJson.Parse("[1,\"two\",[true]]") as List<object>;
            True("json.topArray", arr != null && arr.Count == 3);
            if (arr != null && arr.Count == 3)
            {
                Eq("json.topArray.string", "two", arr[1] as string);
                var nested = arr[2] as List<object>;
                True("json.topArray.nested", nested != null && nested.Count == 1 && nested[0] is bool && (bool)nested[0]);
            }

            var items = MiniJson.ParseItems("{\"items\":[{\"slug\":\"a\",\"adult\":true,\"korean\":\"published\"},{\"slug\":\"b\"}]}");
            EqI("json.items.count", 2, items.Count);
            if (items.Count == 2)
            {
                Eq("json.items.adult", "true", items[0].ContainsKey("adult") ? items[0]["adult"] : null);
                Eq("json.items.slug", "a", items[0].ContainsKey("slug") ? items[0]["slug"] : null);
                Eq("json.items.korean", "published", items[0].ContainsKey("korean") ? items[0]["korean"] : null);
                True("json.items.noAdult", !items[1].ContainsKey("adult"));
            }
        }
    }
}
