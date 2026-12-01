using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using ModlangCompanion;

namespace ModlangCompanion.Tests
{
    // T-135 — 모드별 내용 주소 팩(GET /v1/packs/<slug>-<sha16>.zip·묶음 POST /v1/packs/bundle)을 받아
    // 서버 pack.json 과 똑같은 파일로 합친다. 옛 서버(필드 없음)면 Plan 이 null → pack.json 으로.
    internal static class PackFetchTests
    {
        static byte[] Zip(params string[] nameText)
        {
            using (var ms = new MemoryStream())
            {
                using (var za = new ZipArchive(ms, ZipArchiveMode.Create, true))
                {
                    for (int i = 0; i + 1 < nameText.Length; i += 2)
                    {
                        var e = za.CreateEntry(nameText[i]);
                        using (var s = e.Open())
                        {
                            var b = new UTF8Encoding(false).GetBytes(nameText[i + 1]);
                            s.Write(b, 0, b.Length);
                        }
                    }
                }
                return ms.ToArray();
            }
        }

        static byte[] Stored(Dictionary<string, byte[]> members)
        {
            using (var ms = new MemoryStream())
            {
                using (var za = new ZipArchive(ms, ZipArchiveMode.Create, true))
                {
                    foreach (var kv in members)
                    {
                        var e = za.CreateEntry(kv.Key, CompressionLevel.NoCompression);
                        using (var s = e.Open()) s.Write(kv.Value, 0, kv.Value.Length);
                    }
                }
                return ms.ToArray();
            }
        }

        static Dictionary<string, string> Item(string slug, string pid, string korean, byte[] zip, string url = null)
        {
            var d = new Dictionary<string, string> { { "package_id", pid.ToLowerInvariant() }, { "slug", slug }, { "korean", korean } };
            if (zip != null)
            {
                string sha = CompatPatchLogic.Sha256Hex(zip);
                d["pack_sha256"] = sha;
                d["pack_url"] = url ?? "/v1/packs/" + slug + "-" + sha.Substring(0, 16) + ".zip";
                d["pack_package_id"] = pid;
            }
            return d;
        }

        public static void Run()
        {
            byte[] a = Zip("Languages/Korean/Keyed/aa.xml", "<LanguageData><A>가</A></LanguageData>",
                           "LICENSE_ATTRIBUTION/aa_mod.txt", "attr a",
                           "About/About.xml", "<evil/>");
            byte[] b = Zip("Languages/Korean/Keyed/aa.xml", "<LanguageData><A>덮으면 안 됨</A></LanguageData>",
                           "Languages/Korean/Keyed/bb.xml", "<LanguageData/>",
                           "LICENSE_ATTRIBUTION/bb_mod.txt", "attr b");

            // ---- Plan: 공개 항목 순서·중복 제거·주소 검증 ----
            var items = new List<Dictionary<string, string>>
            {
                Item("aa_mod", "Aa.Mod", "published", a),
                Item("xx_mod", "x.mod", "forbidden", null),
                Item("bb_mod", "b&c", "published", b),
                Item("aa_mod", "Aa.Mod", "published", a),
                Item("nozip_mod", "nz.mod", "published", null), // 새 서버인데 zip 없음 → 서버 POST 처럼 뺀다
            };
            var plan = PackFetchLogic.Plan(items);
            Program.True("fetch.plan.notnull", plan != null);
            Program.EqI("fetch.plan.count", 2, plan.Count);
            Program.Eq("fetch.plan.0.slug", "aa_mod", plan[0].Slug);
            Program.Eq("fetch.plan.0.name", "aa_mod-" + CompatPatchLogic.Sha256Hex(a).Substring(0, 16), plan[0].Name);
            Program.Eq("fetch.plan.0.url", "/v1/packs/" + plan[0].Name + ".zip", plan[0].Url);
            Program.Eq("fetch.plan.0.pid", "Aa.Mod", plan[0].PackageId);
            Program.Eq("fetch.plan.1.slug", "bb_mod", plan[1].Slug);

            // 옛 서버: 공개 항목이 있는데 pack 필드가 하나도 없으면 null(→ pack.json)
            var old = new List<Dictionary<string, string>> { Item("aa_mod", "Aa.Mod", "published", null) };
            Program.True("fetch.plan.oldserver", PackFetchLogic.Plan(old) == null);
            Program.True("fetch.plan.empty", PackFetchLogic.Plan(new List<Dictionary<string, string>>()) == null);

            // 서버가 내준 주소가 규칙과 다르면(다른 slug·다른 해시·밖 주소) 그 항목 전체를 믿지 않는다 → null
            string sa = CompatPatchLogic.Sha256Hex(a);
            foreach (var bad in new[] { "https://evil.example/x.zip", "/v1/packs/bb_mod-" + sa.Substring(0, 16) + ".zip",
                                        "/v1/packs/aa_mod-0000000000000000.zip", "/v1/packs/../aa_mod-" + sa.Substring(0, 16) + ".zip" })
            {
                var bi = new List<Dictionary<string, string>> { Item("aa_mod", "Aa.Mod", "published", a, bad) };
                Program.True("fetch.plan.badurl " + bad, PackFetchLogic.Plan(bi) == null);
            }
            var badSha = Item("aa_mod", "Aa.Mod", "published", a);
            badSha["pack_sha256"] = "ZZ" + badSha["pack_sha256"].Substring(2);
            Program.True("fetch.plan.badsha", PackFetchLogic.Plan(new List<Dictionary<string, string>> { badSha }) == null);

            // ---- Verify: 바이트 sha256 이 맞아야 ----
            Program.True("fetch.verify.ok", PackFetchLogic.Verify(a, plan[0]));
            Program.True("fetch.verify.wrong", !PackFetchLogic.Verify(b, plan[0]));
            Program.True("fetch.verify.null", !PackFetchLogic.Verify(null, plan[0]));
            Program.Eq("fetch.cachefile", plan[0].Name + ".zip", PackFetchLogic.CacheFileName(plan[0]));
            Program.True("fetch.cachefile.match", PackFetchLogic.IsCacheFileName(plan[0].Name + ".zip"));
            Program.True("fetch.cachefile.nomatch", !PackFetchLogic.IsCacheFileName("notes.txt"));

            // ---- 묶음 나누기: 검증 통과한 것만, 이름이 다르거나 내용이 틀리면 뺀다 ----
            var bundle = Stored(new Dictionary<string, byte[]>
            {
                { plan[0].Name + ".zip", a },
                { plan[1].Name + ".zip", a }, // 내용 틀림
                { "other-0000000000000000.zip", b },
            });
            var split = PackFetchLogic.SplitBundle(bundle, plan);
            Program.EqI("fetch.split.count", 1, split.Count);
            Program.True("fetch.split.a", split.ContainsKey(plan[0].Name));
            Program.EqI("fetch.split.garbage", 0, PackFetchLogic.SplitBundle(new byte[] { 1, 2, 3 }, plan).Count);

            // ---- About.xml: 서버 _about_xml 과 바이트까지 같게(html.escape quote=True) ----
            string expectedAbout = "<ModMetaData><name>modLang Korean Pack</name><author>modLang</author><packageId>modlang.koreanpack</packageId>"
                + "<supportedVersions><li>1.6</li></supportedVersions><loadAfter><li>Aa.Mod</li><li>b&amp;c&quot;&#x27;&lt;&gt;</li></loadAfter>"
                + "<description>Korean translations for the selected mods.\n\nPortions of the materials used to create this content/mod are trademarks "
                + "and/or copyrighted works of Ludeon Studios Inc. All rights reserved by Ludeon. This content/mod is not official and is not endorsed by Ludeon."
                + "</description></ModMetaData>";
            Program.Eq("fetch.about", expectedAbout, PackFetchLogic.AboutXml(new List<string> { "Aa.Mod", "b&c\"'<>" }));

            // ---- 합치기: 서버 pack.json 과 같은 규칙(About 은 우리 것만, 먼저 온 팩이 이김(대소문자 무시)) ----
            var zips = new Dictionary<string, byte[]> { { plan[0].Name, a }, { plan[1].Name, b } };
            List<string> included;
            var files = PackFetchLogic.Merge(plan, zips, out included);
            Program.True("fetch.merge.notnull", files != null);
            Program.EqI("fetch.merge.included", 2, included.Count);
            Program.Eq("fetch.merge.included.0", "aa_mod", included[0]);
            Program.EqI("fetch.merge.count", 5, files.Count);
            Program.True("fetch.merge.about.ours", files["About/About.xml"].Contains("<packageId>modlang.koreanpack</packageId>")
                && files["About/About.xml"].Contains("<li>Aa.Mod</li><li>b&amp;c</li>"));
            Program.Eq("fetch.merge.firstwins", "<LanguageData><A>가</A></LanguageData>", files["Languages/Korean/Keyed/aa.xml"]);
            Program.True("fetch.merge.attr", files.ContainsKey("LICENSE_ATTRIBUTION/aa_mod.txt") && files.ContainsKey("LICENSE_ATTRIBUTION/bb_mod.txt"));
            foreach (var k in files.Keys) Program.True("fetch.merge.safe " + k, PackLogic.IsSafePackPath(k));

            // 빠진 zip 이나 못 읽는 zip 이 있으면 null(→ pack.json 으로 물러남)
            Program.True("fetch.merge.missing", PackFetchLogic.Merge(plan, new Dictionary<string, byte[]> { { plan[0].Name, a } }, out included) == null);
            Program.True("fetch.merge.broken", PackFetchLogic.Merge(plan, new Dictionary<string, byte[]> { { plan[0].Name, a }, { plan[1].Name, new byte[] { 9, 9 } } }, out included) == null);
            Program.True("fetch.merge.unsafe", PackFetchLogic.Merge(new List<PackRef> { plan[0] },
                new Dictionary<string, byte[]> { { plan[0].Name, Zip("Other/x.txt", "x") } }, out included) == null);

            // ---- 받는 방법: 빠진 것이 적으면 GET(가장자리 캐시), 많으면 묶음 한 번 ----
            Program.True("fetch.mode.get", PackFetchLogic.UseBundle(PackFetchLogic.GetThreshold) == false);
            Program.True("fetch.mode.bundle", PackFetchLogic.UseBundle(PackFetchLogic.GetThreshold + 1));
            Program.True("fetch.concurrency", PackFetchLogic.Concurrency >= 2 && PackFetchLogic.Concurrency <= 8);
            Program.Eq("fetch.bundle.body", "{\"packs\":[\"" + plan[0].Name + "\",\"" + plan[1].Name + "\"]}", PackFetchLogic.BundleBody(plan));

            RunRetryAndFallback(plan);
        }

        // T-166 — 서버가 붐비면(503·429) Retry-After 를 지켜 흔들린 간격으로 다시 묻고, 묶음이 안 되면 pack.json(서버가
        // 더 비싼 경로) 대신 모드별 GET(내용 주소·가장자리 캐시)으로 받는다.
        static void RunRetryAndFallback(List<PackRef> plan)
        {
            // ---- 다시 물을지 ----
            Program.True("retry.code.503", RetryPolicy.IsRetryable(503));
            Program.True("retry.code.429", RetryPolicy.IsRetryable(429));
            Program.True("retry.code.500", !RetryPolicy.IsRetryable(500));
            Program.True("retry.code.413", !RetryPolicy.IsRetryable(413));
            Program.True("retry.code.0", !RetryPolicy.IsRetryable(0));
            Program.True("retry.code.200", !RetryPolicy.IsRetryable(200));
            float d;
            Program.True("retry.first", RetryPolicy.ShouldRetry(503, 0, null, 0.5, out d) && d > 0f);
            Program.True("retry.last", RetryPolicy.ShouldRetry(503, RetryPolicy.MaxRetries - 1, null, 0.5, out d));
            Program.True("retry.exhausted", !RetryPolicy.ShouldRetry(503, RetryPolicy.MaxRetries, null, 0.5, out d));
            Program.True("retry.notretryable", !RetryPolicy.ShouldRetry(404, 0, null, 0.5, out d));
            Program.True("retry.max.small", RetryPolicy.MaxRetries >= 2 && RetryPolicy.MaxRetries <= 4);

            // ---- Retry-After 를 지킨다(초 단위), 흔들림은 더하기만 — 서버가 말한 것보다 일찍 오지 않는다 ----
            Program.True("retry.after.parse", RetryPolicy.ParseRetryAfter("5") == 5);
            Program.True("retry.after.space", RetryPolicy.ParseRetryAfter(" 7 ") == 7);
            Program.True("retry.after.bad", RetryPolicy.ParseRetryAfter("soon") == null);
            Program.True("retry.after.empty", RetryPolicy.ParseRetryAfter("") == null && RetryPolicy.ParseRetryAfter(null) == null);
            Program.True("retry.after.neg", RetryPolicy.ParseRetryAfter("-3") == null);
            float lo = RetryPolicy.Delay(0, "5", 0.0);
            float hi = RetryPolicy.Delay(0, "5", 0.999);
            Program.True("retry.after.respected", lo >= 5f && hi >= lo && hi <= 5f * 1.5f + 0.01f);
            Program.True("retry.after.capped", RetryPolicy.Delay(0, "3600", 0.5) <= RetryPolicy.MaxDelaySeconds + 0.01f);

            // ---- 머리가 없으면 지수 간격 + 흔들림, 상한 ----
            float a0 = RetryPolicy.Delay(0, null, 0.5);
            float a1 = RetryPolicy.Delay(1, null, 0.5);
            float a2 = RetryPolicy.Delay(2, null, 0.5);
            Program.True("retry.backoff.grows", a0 > 0f && a1 > a0 && a2 > a1);
            Program.True("retry.backoff.jitter", RetryPolicy.Delay(1, null, 0.0) < RetryPolicy.Delay(1, null, 0.99));
            Program.True("retry.backoff.cap", RetryPolicy.Delay(20, null, 0.99) <= RetryPolicy.MaxDelaySeconds + 0.01f);

            // ---- 묶음이 안 되면: pack.json 이 아니라 모드별 GET 으로 — 받은 것은 두고 못 받은 것만 ----
            var got = new Dictionary<string, byte[]> { { plan[0].Name, new byte[] { 1 } } };
            var rest = PackFetchLogic.NotReceived(plan, got);
            Program.EqI("fallback.rest.count", plan.Count - 1, rest.Count);
            Program.Eq("fallback.rest.first", plan[1].Name, rest[0].Name);
            Program.EqI("fallback.rest.none", plan.Count, PackFetchLogic.NotReceived(plan, null).Count);

            // ---- 모드별 GET 이 실패했을 때: 붐빔(503·429·413)이면 pack.json 으로 가지 않는다 ----
            Program.True("fallback.packjson.503", !PackFetchLogic.PackJsonAfterGetFailure(503));
            Program.True("fallback.packjson.429", !PackFetchLogic.PackJsonAfterGetFailure(429));
            Program.True("fallback.packjson.413", !PackFetchLogic.PackJsonAfterGetFailure(413));
            Program.True("fallback.packjson.404", PackFetchLogic.PackJsonAfterGetFailure(404)); // 낡은 주소 — 새 목록으로
            Program.True("fallback.packjson.verify", PackFetchLogic.PackJsonAfterGetFailure(200)); // 받았지만 sha 불일치
        }
    }
}
