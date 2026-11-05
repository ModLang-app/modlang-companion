using System;
using System.Collections.Generic;
using ModlangCompanion;

namespace ModlangCompanion.Tests
{
    internal static class ProviderTests
    {
        internal static void Run()
        {
            // ─────────────────────────────────────────────────────────
            // (1) 프리셋 테이블 정합성
            // ─────────────────────────────────────────────────────────
            {
                var seen = new HashSet<string>(StringComparer.Ordinal);
                bool idsOk = true;
                foreach (var p in LlmProviders.All)
                {
                    if (string.IsNullOrEmpty(p.Id)) { idsOk = false; break; }
                    if (!seen.Add(p.Id)) { idsOk = false; break; }
                }
                Program.True("preset ids non-empty and unique", idsOk);

                Program.Eq("DefaultId is gemini", "gemini", LlmProviders.DefaultId);
                Program.True("Default preset is Free", LlmProviders.Default != null && LlmProviders.Default.Free);

                bool baseOk = true;
                foreach (var p in LlmProviders.All)
                {
                    if (string.IsNullOrEmpty(p.BaseUrl)) continue;
                    if (!LlmAdapters.IsSafeUrl(p.BaseUrl)) { baseOk = false; break; }
                }
                Program.True("every non-empty BaseUrl is safe (https/localhost)", baseOk);

                bool signOk = true;
                foreach (var p in LlmProviders.All)
                {
                    if (string.IsNullOrEmpty(p.SignupUrl)) continue;
                    if (!p.SignupUrl.StartsWith("https://", StringComparison.Ordinal)) { signOk = false; break; }
                }
                Program.True("every non-empty SignupUrl starts with https://", signOk);

                bool freeConsistent = true;
                foreach (var p in LlmProviders.All)
                {
                    if (p.Group == LlmGroup.Free && !p.Free) { freeConsistent = false; break; }
                }
                Program.True("free-group presets have Free=true", freeConsistent);

                bool freeNameOk = true;
                foreach (var p in LlmProviders.All)
                {
                    if (!p.Free) continue;
                    if (p.Name == null) { freeNameOk = false; break; }
                    if (p.Name.IndexOf("무료", StringComparison.Ordinal) < 0 &&
                        p.Name.IndexOf("체험", StringComparison.Ordinal) < 0) { freeNameOk = false; break; }
                }
                Program.True("free preset Names contain 무료 or 체험", freeNameOk);

                Program.True("Find(\"nope\") is null", LlmProviders.Find("nope") == null);
                Program.True("Resolve(\"nope\") is Default",
                    object.ReferenceEquals(LlmProviders.Resolve("nope"), LlmProviders.Default));

                var groq = LlmProviders.Find("groq");
                Program.True("groq MinIntervalSec==2.5", groq != null && groq.MinIntervalSec == 2.5);

                var or = LlmProviders.Find("openrouter");
                Program.True("openrouter MinIntervalSec==3.2", or != null && or.MinIntervalSec == 3.2);
                bool hasReferer = false;
                if (or != null && or.ExtraHeaders != null)
                {
                    foreach (var h in or.ExtraHeaders)
                        if (h.Key == "HTTP-Referer") { hasReferer = true; break; }
                }
                Program.True("openrouter ExtraHeaders contain HTTP-Referer", hasReferer);
            }

            // ─────────────────────────────────────────────────────────
            // (2) BuildChat 어댑터별
            // ─────────────────────────────────────────────────────────
            const string FakeKey = "fake-key-123";
            var emptyPairs = new List<KeyValuePair<string, string>>();

            // OpenAI 계열 (groq 프리셋 사용)
            {
                var groq = LlmProviders.Find("groq");
                var req = LlmAdapters.BuildChat(groq, "https://api.groq.com/openai/v1",
                    "openai/gpt-oss-120b", FakeKey, null, "sys prompt", emptyPairs);

                Program.Eq("openai URL", "https://api.groq.com/openai/v1/chat/completions", req.Url);
                Program.Eq("openai method", "POST", req.Method);

                bool hasAuth = false; string authVal = "";
                foreach (var h in req.Headers)
                    if (h.Key == "Authorization") { hasAuth = true; authVal = h.Value; }
                Program.True("openai Authorization Bearer present", hasAuth && authVal == "Bearer " + FakeKey);

                var body = MiniJson.Parse(req.Body) as Dictionary<string, object>;
                Program.True("openai body parsed", body != null);
                if (body != null)
                {
                    Program.Eq("openai body model", "openai/gpt-oss-120b", body["model"] as string);
                    var msgs = body["messages"] as List<object>;
                    Program.True("openai body messages[0] present", msgs != null && msgs.Count > 0);
                    if (msgs != null && msgs.Count > 0)
                    {
                        var m0 = msgs[0] as Dictionary<string, object>;
                        Program.True("openai messages[0].role==system", m0 != null && (m0["role"] as string) == "system");
                    }
                }
            }

            // Anthropic
            {
                var anth = LlmProviders.Find("anthropic");
                var req = LlmAdapters.BuildChat(anth, "https://api.anthropic.com",
                    "claude-haiku-5-5", FakeKey, null, "sys prompt", emptyPairs);

                Program.Eq("anthropic URL", "https://api.anthropic.com/v1/messages", req.Url);
                Program.Eq("anthropic method", "POST", req.Method);

                bool hasKey = false, hasVer = false;
                string keyVal = "", verVal = "";
                foreach (var h in req.Headers)
                {
                    if (h.Key == "x-api-key") { hasKey = true; keyVal = h.Value; }
                    if (h.Key == "anthropic-version") { hasVer = true; verVal = h.Value; }
                }
                Program.True("anthropic x-api-key", hasKey && keyVal == FakeKey);
                Program.True("anthropic anthropic-version 2023-06-01", hasVer && verVal == "2023-06-01");

                var body = MiniJson.Parse(req.Body) as Dictionary<string, object>;
                Program.True("anthropic body parsed", body != null);
                if (body != null)
                {
                    Program.True("anthropic max_tokens==8192",
                        body.ContainsKey("max_tokens") && Convert.ToInt64(body["max_tokens"]) == 8192L);
                    Program.True("anthropic body has system", body.ContainsKey("system"));
                    var msgs = body["messages"] as List<object>;
                    Program.True("anthropic messages[0] present", msgs != null && msgs.Count > 0);
                    if (msgs != null && msgs.Count > 0)
                    {
                        var m0 = msgs[0] as Dictionary<string, object>;
                        Program.True("anthropic messages[0].content present", m0 != null && m0.ContainsKey("content"));
                    }
                }
            }

            // Gemini
            {
                var gem = LlmProviders.Find("gemini");
                var req = LlmAdapters.BuildChat(gem, "https://generativelanguage.googleapis.com",
                    "gemini-2.5-flash", FakeKey, null, "sys prompt", emptyPairs);

                Program.Eq("gemini URL",
                    "https://generativelanguage.googleapis.com/v1beta/models/gemini-2.5-flash:generateContent",
                    req.Url);
                Program.Eq("gemini method", "POST", req.Method);

                bool hasGoog = false; string googVal = "";
                foreach (var h in req.Headers)
                    if (h.Key == "x-goog-api-key") { hasGoog = true; googVal = h.Value; }
                Program.True("gemini x-goog-api-key", hasGoog && googVal == FakeKey);

                var body = MiniJson.Parse(req.Body) as Dictionary<string, object>;
                Program.True("gemini body parsed", body != null);
                if (body != null)
                {
                    var si = body["systemInstruction"] as Dictionary<string, object>;
                    Program.True("gemini systemInstruction present", si != null);
                    if (si != null)
                    {
                        var parts = si["parts"] as List<object>;
                        Program.True("gemini systemInstruction.parts[0].text",
                            parts != null && parts.Count > 0 &&
                            ((parts[0] as Dictionary<string, object>)?["text"] as string) == "sys prompt");
                    }
                    var contents = body["contents"] as List<object>;
                    Program.True("gemini contents[0].role==user",
                        contents != null && contents.Count > 0 &&
                        (((contents[0] as Dictionary<string, object>)?["role"]) as string) == "user");

                    var gc = body["generationConfig"] as Dictionary<string, object>;
                    Program.True("gemini generationConfig.responseMimeType==application/json",
                        gc != null && (gc["responseMimeType"] as string) == "application/json");
                }
            }

            // Azure (기본 버전 + 커스텀 버전)
            {
                var az = LlmProviders.Find("azure");
                var req = LlmAdapters.BuildChat(az, "https://myres.openai.azure.com",
                    "my-deploy", FakeKey, null, "sys", emptyPairs);
                Program.Eq("azure URL default version",
                    "https://myres.openai.azure.com/openai/deployments/my-deploy/chat/completions?api-version=2024-10-21",
                    req.Url);
                bool hasApiKey = false; string apiKeyVal = "";
                foreach (var h in req.Headers)
                    if (h.Key == "api-key") { hasApiKey = true; apiKeyVal = h.Value; }
                Program.True("azure api-key header", hasApiKey && apiKeyVal == FakeKey);

                var req2 = LlmAdapters.BuildChat(az, "https://myres.openai.azure.com",
                    "my-deploy", FakeKey, "2025-01-01", "sys", emptyPairs);
                Program.Eq("azure URL custom version",
                    "https://myres.openai.azure.com/openai/deployments/my-deploy/chat/completions?api-version=2025-01-01",
                    req2.Url);
            }

            // openrouter extra headers
            {
                var or = LlmProviders.Find("openrouter");
                var req = LlmAdapters.BuildChat(or, "https://openrouter.ai/api/v1",
                    "deepseek/deepseek-chat-v3-0324:free", FakeKey, null, "sys", emptyPairs);
                bool hasRef = false;
                foreach (var h in req.Headers) if (h.Key == "HTTP-Referer") { hasRef = true; break; }
                Program.True("openrouter HTTP-Referer propagated", hasRef);
            }

            // trailing slash trimmed
            {
                var groq = LlmProviders.Find("groq");
                var req = LlmAdapters.BuildChat(groq, "https://api.groq.com/openai/v1/",
                    "m", FakeKey, null, "s", emptyPairs);
                Program.Eq("trailing slash trimmed",
                    "https://api.groq.com/openai/v1/chat/completions", req.Url);
            }

            // ollama empty key -> no Authorization
            {
                var ollama = LlmProviders.Find("ollama");
                var req = LlmAdapters.BuildChat(ollama, "http://localhost:11434/v1",
                    "qwen2.5:7b", "", null, "sys", emptyPairs);
                bool hasAuth = false;
                foreach (var h in req.Headers) if (h.Key == "Authorization") { hasAuth = true; break; }
                Program.True("ollama empty key -> no Authorization", !hasAuth);
            }

            // ─────────────────────────────────────────────────────────
            // (3) ParseContent / ParseTotalTokens
            // ─────────────────────────────────────────────────────────
            Program.Eq("anthropic content parse",
                "hello anthropic",
                LlmAdapters.ParseContent(LlmAdapter.Anthropic,
                    "{\"content\":[{\"type\":\"text\",\"text\":\"hello anthropic\"}]}"));

            Program.Eq("gemini content parse (parts concatenated)",
                "hi gem",
                LlmAdapters.ParseContent(LlmAdapter.Gemini,
                    "{\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"hi \"},{\"text\":\"gem\"}]}}]}"));

            Program.Eq("openai content parse",
                "hi openai",
                LlmAdapters.ParseContent(LlmAdapter.OpenAi,
                    "{\"choices\":[{\"message\":{\"content\":\"hi openai\"}}]}"));

            Program.True("anthropic malformed -> null",
                LlmAdapters.ParseContent(LlmAdapter.Anthropic, "not json") == null);
            Program.True("gemini malformed -> null",
                LlmAdapters.ParseContent(LlmAdapter.Gemini, "not json") == null);
            Program.True("openai empty -> null",
                LlmAdapters.ParseContent(LlmAdapter.OpenAi, "") == null);

            Program.EqI("anthropic total tokens",
                30, (int)LlmAdapters.ParseTotalTokens(LlmAdapter.Anthropic,
                    "{\"usage\":{\"input_tokens\":10,\"output_tokens\":20}}"));
            Program.EqI("gemini total tokens",
                100, (int)LlmAdapters.ParseTotalTokens(LlmAdapter.Gemini,
                    "{\"usageMetadata\":{\"totalTokenCount\":100}}"));
            Program.EqI("openai total tokens",
                42, (int)LlmAdapters.ParseTotalTokens(LlmAdapter.OpenAi,
                    "{\"usage\":{\"total_tokens\":42}}"));
            Program.EqI("anthropic missing tokens -1",
                -1, (int)LlmAdapters.ParseTotalTokens(LlmAdapter.Anthropic, "{}"));
            Program.EqI("gemini missing tokens -1",
                -1, (int)LlmAdapters.ParseTotalTokens(LlmAdapter.Gemini, "{}"));
            Program.EqI("openai missing tokens -1",
                -1, (int)LlmAdapters.ParseTotalTokens(LlmAdapter.OpenAi, "{}"));

            // ─────────────────────────────────────────────────────────
            // (4) ParseModelList / BuildModelList
            // ─────────────────────────────────────────────────────────
            {
                string gemJson = "{\"models\":[" +
                    "{\"name\":\"models/gemini-2.5-pro\",\"supportedGenerationMethods\":[\"generateContent\",\"countTokens\"]}," +
                    "{\"name\":\"models/gemini-2.5-flash\",\"supportedGenerationMethods\":[\"generateContent\"]}," +
                    "{\"name\":\"models/embedding-001\",\"supportedGenerationMethods\":[\"embedContent\"]}," +
                    "{\"name\":\"models/gemini-2.5-flash\",\"supportedGenerationMethods\":[\"generateContent\"]}" +
                    "]}";
                var gList = LlmAdapters.ParseModelList(LlmAdapter.Gemini, gemJson);
                Program.EqI("gemini model list count", 2, gList.Count);
                if (gList.Count == 2)
                {
                    Program.Eq("gemini list[0] stripped", "gemini-2.5-flash", gList[0]);
                    Program.Eq("gemini list[1] stripped", "gemini-2.5-pro", gList[1]);
                }

                string oaJson = "{\"data\":[{\"id\":\"gpt-4\"},{\"id\":\"gpt-3.5-turbo\"},{\"id\":\"gpt-4\"}]}";
                var oList = LlmAdapters.ParseModelList(LlmAdapter.OpenAi, oaJson);
                Program.EqI("openai model list count", 2, oList.Count);
                if (oList.Count == 2)
                {
                    Program.Eq("openai list[0] sorted", "gpt-3.5-turbo", oList[0]);
                    Program.Eq("openai list[1] sorted", "gpt-4", oList[1]);
                }
            }

            {
                var groq = LlmProviders.Find("groq");
                var anth = LlmProviders.Find("anthropic");
                var gem = LlmProviders.Find("gemini");
                var az = LlmProviders.Find("azure");

                var r1 = LlmAdapters.BuildModelList(groq, "https://api.groq.com/openai/v1", FakeKey, null);
                Program.Eq("BuildModelList openai URL", "https://api.groq.com/openai/v1/models", r1.Url);
                Program.Eq("BuildModelList openai method", "GET", r1.Method);

                var r2 = LlmAdapters.BuildModelList(anth, "https://api.anthropic.com", FakeKey, null);
                Program.Eq("BuildModelList anthropic URL", "https://api.anthropic.com/v1/models", r2.Url);

                var r3 = LlmAdapters.BuildModelList(gem, "https://generativelanguage.googleapis.com", FakeKey, null);
                Program.Eq("BuildModelList gemini URL",
                    "https://generativelanguage.googleapis.com/v1beta/models", r3.Url);

                var r4 = LlmAdapters.BuildModelList(az, "https://myres.openai.azure.com", FakeKey, null);
                Program.Eq("BuildModelList azure default version",
                    "https://myres.openai.azure.com/openai/models?api-version=2024-10-21", r4.Url);
            }

            // ─────────────────────────────────────────────────────────
            // (5) 오류 분류 / 재시도
            // ─────────────────────────────────────────────────────────
            Program.True("429 plain -> RateLimit",
                LlmAdapters.ClassifyError(429, "rate limited") == LlmErrorKind.RateLimit);
            Program.True("429 daily -> DailyQuota",
                LlmAdapters.ClassifyError(429, "exceeded your current quota") == LlmErrorKind.DailyQuota);
            Program.True("429 per day -> DailyQuota",
                LlmAdapters.ClassifyError(429, "You hit requests per day limit") == LlmErrorKind.DailyQuota);
            Program.True("gemini PerMinute -> RateLimit",
                LlmAdapters.ClassifyError(429, "RESOURCE_EXHAUSTED: Quota exceeded for PerMinute") == LlmErrorKind.RateLimit);
            Program.True("401 -> Auth", LlmAdapters.ClassifyError(401, "") == LlmErrorKind.Auth);
            Program.True("403 -> Auth", LlmAdapters.ClassifyError(403, "") == LlmErrorKind.Auth);
            Program.True("402 -> DailyQuota", LlmAdapters.ClassifyError(402, "") == LlmErrorKind.DailyQuota);
            Program.True("500 -> Other", LlmAdapters.ClassifyError(500, "") == LlmErrorKind.Other);
            Program.True("200 -> None", LlmAdapters.ClassifyError(200, "") == LlmErrorKind.None);

            Program.True("RetryAfter(\"3\")==3", LlmAdapters.RetryAfterSeconds("3") == 3.0);
            Program.True("RetryAfter(\"\")==0", LlmAdapters.RetryAfterSeconds("") == 0.0);
            Program.True("RetryAfter(\"abc\")==0", LlmAdapters.RetryAfterSeconds("abc") == 0.0);
            Program.True("RetryAfter(\"500\")==60 (clamp)", LlmAdapters.RetryAfterSeconds("500") == 60.0);

            Program.True("Backoff(0,0)==2", LlmAdapters.BackoffSeconds(0, 0) == 2.0);
            Program.True("Backoff(1,0)==4", LlmAdapters.BackoffSeconds(1, 0) == 4.0);
            Program.True("Backoff(2,0)==8", LlmAdapters.BackoffSeconds(2, 0) == 8.0);
            Program.True("Backoff(0,5)==5", LlmAdapters.BackoffSeconds(0, 5) == 5.0);

            // ─────────────────────────────────────────────────────────
            // (6) PersonalQuota
            // ─────────────────────────────────────────────────────────
            Program.EqI("RequestsNeeded(81,40)==3", 3, PersonalQuota.RequestsNeeded(81, 40));
            Program.EqI("RequestsNeeded(0,40)==0", 0, PersonalQuota.RequestsNeeded(0, 40));
            Program.EqI("RequestsNeeded(40,40)==1", 1, PersonalQuota.RequestsNeeded(40, 40));

            {
                var e1 = PersonalQuota.Estimate(100, 40, 3000, null, null, 0, 0);
                Program.True("unknown limits -> Known false", !e1.Known);
                Program.True("unknown limits -> FitsToday true", e1.FitsToday);
            }
            {
                // groq 유사: rpd 1000, tpd 200000, 작은 작업(1요청) -> fit
                var e2 = PersonalQuota.Estimate(40, 40, 600, 1000, 200000, 0, 0);
                Program.True("groq-like small job fits", e2.Known && e2.FitsToday);
            }
            {
                // rpd 10, 사용 9 -> 남은 1 < 필요 2 -> not fit, percent 1..99
                var e3 = PersonalQuota.Estimate(80, 40, 1200, 10, null, 9, 0);
                Program.True("limited job FitsToday false", !e3.FitsToday);
                Program.True("limited job PercentToday 1..99",
                    e3.PercentToday >= 1 && e3.PercentToday <= 99);
            }
            {
                // rpd 50, 사용 50 -> percent 0
                var e4 = PersonalQuota.Estimate(80, 40, 1200, 50, null, 50, 0);
                Program.EqI("exhausted rpd PercentToday==0", 0, e4.PercentToday);
            }

            // ─────────────────────────────────────────────────────────
            // (7) UsageStore
            // ─────────────────────────────────────────────────────────
            {
                var store = new Dictionary<string, string>();
                var day1 = new DateTime(2025, 1, 15);
                var day2 = new DateTime(2025, 1, 16);

                UsageStore.Add(store, "prov", day1, 5, 100);
                UsageStore.Add(store, "prov", day1, 3, 50);

                int r; long t;
                UsageStore.Get(store, "prov", day1, out r, out t);
                Program.EqI("usage same-day requests accumulate", 8, r);
                Program.True("usage same-day tokens accumulate", t == 150L);

                UsageStore.Get(store, "prov", day2, out r, out t);
                Program.EqI("usage next-day requests reset", 0, r);
                Program.True("usage next-day tokens reset", t == 0L);

                store["bad"] = "garbage";
                UsageStore.Get(store, "bad", day1, out r, out t);
                Program.EqI("garbled value requests 0", 0, r);
                Program.True("garbled value tokens 0", t == 0L);

                var obs = new Dictionary<string, string>();
                UsageStore.RecordObserved(obs, "p1", 5);
                Program.EqI("observed 5", 5, UsageStore.GetObserved(obs, "p1"));
                UsageStore.RecordObserved(obs, "p1", 0);
                Program.EqI("observed not overwritten by 0", 5, UsageStore.GetObserved(obs, "p1"));
                Program.EqI("observed missing -> 0", 0, UsageStore.GetObserved(obs, "missing"));
            }

            // ─────────────────────────────────────────────────────────
            // (8) PersonalCacheIo
            // ─────────────────────────────────────────────────────────
            {
                string h1 = PersonalCacheIo.Hash("hello");
                string h2 = PersonalCacheIo.Hash("hello");
                string h3 = PersonalCacheIo.Hash("world");
                Program.Eq("hash is stable", h1, h2);
                Program.True("hash differs for different text", h1 != h3);

                string englishOriginal = "He said \"hi\"\nnext 줄 한국어";
                string englishChanged = "He said \"hi\"\nnext 줄 다른";

                var entries = new Dictionary<string, CacheEntry>();
                entries["K|F|x"] = new CacheEntry {
                    Hash = PersonalCacheIo.Hash(englishOriginal),
                    Text = "번역 결과"
                };

                string ser = PersonalCacheIo.Serialize(entries);
                var parsed = PersonalCacheIo.Parse(ser);
                Program.True("roundtrip has key", parsed.ContainsKey("K|F|x"));
                if (parsed.ContainsKey("K|F|x"))
                {
                    Program.Eq("roundtrip hash", entries["K|F|x"].Hash, parsed["K|F|x"].Hash);
                    Program.Eq("roundtrip text", "번역 결과", parsed["K|F|x"].Text);
                }

                string outText;
                Program.True("TryGetValid true for unchanged English",
                    PersonalCacheIo.TryGetValid(parsed, "K|F|x", englishOriginal, out outText) &&
                    outText == "번역 결과");
                Program.True("TryGetValid false when English changed",
                    !PersonalCacheIo.TryGetValid(parsed, "K|F|x", englishChanged, out outText));

                var garbage = PersonalCacheIo.Parse("not json at all");
                Program.EqI("Parse garbage -> empty", 0, garbage.Count);

                Program.Eq("StableKey format", "Kind|File|Key",
                    PersonalCacheIo.StableKey("Kind", "File", "Key"));

                string sf = PersonalCacheIo.SafeFileName("Ludeon.Foo/Bar");
                Program.True("SafeFileName ends with .json",
                    sf != null && sf.EndsWith(".json", StringComparison.Ordinal));
                Program.True("SafeFileName has no '/'", sf != null && sf.IndexOf('/') < 0);
            }

            // ─────────────────────────────────────────────────────────
            // (9) LlmMigration
            // ─────────────────────────────────────────────────────────
            {
                string prov, burl, mo, ko;

                bool m1 = LlmMigration.Migrate("", "", "", out prov, out burl, out mo, out ko);
                Program.True("migration empty -> false", !m1);

                bool m2 = LlmMigration.Migrate("https://api.deepseek.com/v1", "deepseek-chat", "my-key",
                    out prov, out burl, out mo, out ko);
                Program.True("migration default endpoint -> true", m2);
                Program.Eq("migration default provider", "deepseek", prov);
                Program.Eq("migration default key preserved", "my-key", ko);
                Program.Eq("migration default model preserved", "deepseek-chat", mo);

                bool m3 = LlmMigration.Migrate("https://example.com/v1", "m", "key2",
                    out prov, out burl, out mo, out ko);
                Program.True("migration custom endpoint -> true", m3);
                Program.Eq("migration custom provider", "custom", prov);
                Program.Eq("migration custom baseUrl preserved", "https://example.com/v1", burl);
                Program.Eq("migration custom model preserved", "m", mo);
                Program.Eq("migration custom key preserved", "key2", ko);

                bool m4 = LlmMigration.Migrate("https://api.deepseek.com/v1/", "deepseek-chat", "",
                    out prov, out burl, out mo, out ko);
                Program.True("migration default w/ trailing slash + no key -> false", !m4);
            }
        }
    }
}
