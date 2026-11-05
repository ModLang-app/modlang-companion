using System;
using System.Collections.Generic;
using ModlangCompanion;

namespace ModlangCompanion.Tests
{
    internal static class ReportTests
    {
        internal static void Run()
        {
            RunNormalize();
            RunFrame();
            RunBuild();
            RunValidate();
            RunModsTrim();
            RunHasReportable();
        }

        static void RunNormalize()
        {
            string n = UserReport.NormalizeSignature("error at 123 in C:\\Users\\bob\\x.dll");
            Program.True("signature numbers masked", n.IndexOf("123") < 0);
            Program.True("signature username masked", n.IndexOf("bob") < 0);

            Program.Eq("signature hex", "<hex>", UserReport.NormalizeSignature("0xDEADBEEF"));
            Program.Eq("signature ip", "<ip>", UserReport.NormalizeSignature("1.2.3.4"));
            Program.Eq("signature email", "<email>", UserReport.NormalizeSignature("a@b.com"));
            Program.Eq("signature winpath", "<path>", UserReport.NormalizeSignature("C:\\Users\\bob\\x.dll"));
            Program.True("signature unixpath", UserReport.NormalizeSignature("/home/user/file.dll").IndexOf("/home") < 0);

            string a = UserReport.NormalizeSignature("hello 42 world C:\\x\\y");
            string b = UserReport.NormalizeSignature(a);
            Program.Eq("signature idempotent", a, b);

            string longMsg = new string('a', 500);
            Program.True("signature 160 cap", UserReport.NormalizeSignature(longMsg).Length <= 160);
            Program.Eq("signature empty -> ?", "?", UserReport.NormalizeSignature(""));
        }

        static void RunFrame()
        {
            Program.Eq("frame token", "Foo.Bar.Baz", UserReport.FrameMethod("at Foo.Bar.Baz in file.cs:10"));
            Program.True("frame no at -> null", UserReport.FrameMethod("Foo.Bar") == null);
            Program.Eq("frame strips chars", "FooBar", UserReport.FrameMethod("at Foo@Bar xyz"));
            Program.True("frame empty at -> null", UserReport.FrameMethod("at ") == null);
        }

        static void RunBuild()
        {
            // 손수 만든 분석 응답
            var analysis = new Dictionary<string, object>();
            analysis["verdict"] = "fail";
            analysis["explain_ko"] = "설명";
            analysis["summary"] = "요약";

            var groups = new List<object>();
            var g1 = new Dictionary<string, object>();
            g1["message"] = "error at C:\\Users\\bob\\x.dll 123";
            g1["count"] = 2.0;
            g1["severity"] = "fatal";

            var sus = new List<object>();
            var s1 = new Dictionary<string, object>();
            s1["package_id"] = "Mod_A";
            s1["evidence"] = "patch";
            sus.Add(s1);
            var s2 = new Dictionary<string, object>();
            s2["package_id"] = "Mod_A"; // dedupe
            s2["evidence"] = "name";
            sus.Add(s2);
            var s3 = new Dictionary<string, object>();
            s3["package_id"] = "BAD PID!"; // invalid pid skipped
            s3["evidence"] = "frame";
            sus.Add(s3);
            g1["suspects"] = sus;

            var fr = new List<object>();
            fr.Add("at X.Y.Z (x)");
            fr.Add("at A.B.C");
            fr.Add("at D.E.F");
            fr.Add("at G.H.I"); // 4th dropped
            g1["frames"] = fr;
            groups.Add(g1);
            analysis["groups"] = groups;

            var mods = new List<string> { "mod_a", "MOD_B", "bad pid!" };
            string json = UserReport.BuildSubmission(analysis, mods, "1.2.3");

            Program.True("build bob absent", json.IndexOf("bob") < 0);
            Program.True("build explain absent", json.IndexOf("explain_ko") < 0);
            Program.True("build summary absent", json.IndexOf("summary") < 0);
            Program.True("build has patch reason", json.IndexOf("\"reason\": \"patch\"") >= 0);
            Program.True("build mods lowercased", json.IndexOf("\"mod_b\"") >= 0);
            Program.True("build valid", UserReport.Validate(json) == null);

            // groups 캡 20 (25개 주입)
            var a2 = new Dictionary<string, object>();
            a2["verdict"] = "warn";
            var gs2 = new List<object>();
            for (int i = 0; i < 25; i++)
            {
                var g = new Dictionary<string, object>();
                g["message"] = "err" + i;
                g["count"] = 1.0;
                g["severity"] = "check";
                g["suspects"] = new List<object>();
                g["frames"] = new List<object>();
                gs2.Add(g);
            }
            a2["groups"] = gs2;
            string j2 = UserReport.BuildSubmission(a2, new List<string>(), null);
            int cnt = 0, idx = 0;
            while ((idx = j2.IndexOf("\"severity\"", idx)) >= 0) { cnt++; idx++; }
            Program.EqI("build groups cap 20", 20, cnt);
            Program.True("build cap-20 valid", UserReport.Validate(j2) == null);

            // MiniJson 재파싱 확인
            var pd = MiniJson.Parse(json) as Dictionary<string, object>;
            Program.True("build parsed dict", pd != null);
            object vv;
            double vd = (pd != null && pd.TryGetValue("v", out vv) && vv is double) ? (double)vv : -1;
            Program.True("build v == 1.0", vd == 1.0);
        }

        static void RunValidate()
        {
            const string minJson = "{\"v\":1,\"game_version\":null,\"verdict\":\"ok\",\"mods\":[],\"groups\":[],\"consent\":true,\"consent_version\":\"2026-11-06\"}";
            Program.True("validate min ok", UserReport.Validate(minJson) == null);

            Program.True("reject unknown top key",
                UserReport.Validate("{\"v\":1,\"game_version\":null,\"verdict\":\"ok\",\"mods\":[],\"groups\":[],\"consent\":true,\"consent_version\":\"2026-11-06\",\"x\":1}") != null);
            Program.True("reject missing consent",
                UserReport.Validate("{\"v\":1,\"game_version\":null,\"verdict\":\"ok\",\"mods\":[],\"groups\":[],\"consent_version\":\"2026-11-06\"}") != null);
            Program.True("reject consent false",
                UserReport.Validate("{\"v\":1,\"game_version\":null,\"verdict\":\"ok\",\"mods\":[],\"groups\":[],\"consent\":false,\"consent_version\":\"2026-11-06\"}") != null);
            Program.True("reject wrong consent_version",
                UserReport.Validate("{\"v\":1,\"game_version\":null,\"verdict\":\"ok\",\"mods\":[],\"groups\":[],\"consent\":true,\"consent_version\":\"2025-01-01\"}") != null);
            Program.True("reject uppercase pid",
                UserReport.Validate("{\"v\":1,\"game_version\":null,\"verdict\":\"ok\",\"mods\":[\"MOD\"],\"groups\":[],\"consent\":true,\"consent_version\":\"2026-11-06\"}") != null);
            Program.True("reject count 0",
                UserReport.Validate("{\"v\":1,\"game_version\":null,\"verdict\":\"ok\",\"mods\":[],\"groups\":[{\"severity\":\"check\",\"signature\":\"s\",\"count\":0,\"suspects\":[],\"frames\":[]}],\"consent\":true,\"consent_version\":\"2026-11-06\"}") != null);
            Program.True("reject too many frames",
                UserReport.Validate("{\"v\":1,\"game_version\":null,\"verdict\":\"ok\",\"mods\":[],\"groups\":[{\"severity\":\"check\",\"signature\":\"s\",\"count\":1,\"suspects\":[],\"frames\":[\"a\",\"b\",\"c\",\"d\"]}],\"consent\":true,\"consent_version\":\"2026-11-06\"}") != null);
            Program.True("reject invalid json", UserReport.Validate("not json") != null);
        }

        static void RunModsTrim()
        {
            var manyMods = new List<string>();
            for (int i = 0; i < 5000; i++) manyMods.Add("mod_" + i + "_" + new string('a', 80));

            var ea = new Dictionary<string, object>();
            ea["verdict"] = "ok";
            ea["groups"] = new List<object>();

            string jm = UserReport.BuildSubmission(ea, manyMods, null);
            Program.True("trim within budget", System.Text.Encoding.UTF8.GetByteCount(jm) <= UserReport.BudgetBytes);
            Program.True("trim still valid", UserReport.Validate(jm) == null);
        }

        static void RunHasReportable()
        {
            var empty = new Dictionary<string, object>();
            empty["groups"] = new List<object>();
            Program.True("HasReportable empty", !UserReport.HasReportable(empty));

            var missing = new Dictionary<string, object>();
            Program.True("HasReportable missing", !UserReport.HasReportable(missing));

            var hasOne = new Dictionary<string, object>();
            var gl = new List<object>();
            gl.Add(new Dictionary<string, object>());
            hasOne["groups"] = gl;
            Program.True("HasReportable true", UserReport.HasReportable(hasOne));
        }
    }
}
