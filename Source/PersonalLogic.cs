using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace ModlangCompanion
{
    /// 개인 번역: 남은 할당량 추정, 일일 사용량, 재개 캐시, 구버전 설정 이전.
    public class QuotaEstimate
    {
        public int RequestsNeeded;
        public bool Known;                       // rpd/tpd 중 하나라도 알려졌는가
        public int? RemainingRequestsToday;
        public bool FitsToday;
        public int PercentToday;                 // 0..100
        public int AllowedRequestsToday;
    }

    public static class PersonalQuota
    {
        /// 배치당 문자열 수로 필요한 요청 수(올림).
        public static int RequestsNeeded(int strings, int batch)
        {
            if (strings <= 0) return 0;
            if (batch < 1) batch = 1;
            return (int)(((long)strings + batch - 1) / batch);
        }

        /// 대략 토큰: 글자수/3.
        public static long ApproxTokens(string text)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            return ApproxTokens(text.Length);
        }

        public static long ApproxTokens(int chars)
        {
            if (chars <= 0) return 0;
            return chars / 3;
        }

        /// totalChars = 번역할 영어 전체 글자수.
        /// 요청당 토큰 ~= (2*ApproxTokens(totalChars) + 300*requests)/requests (입력+출력+프롬프트).
        public static QuotaEstimate Estimate(int strings, int batch, long totalChars, int? rpd, int? tpd, int usedRequestsToday, long usedTokensToday)
        {
            int requests = RequestsNeeded(strings, batch);
            var est = new QuotaEstimate();
            est.RequestsNeeded = requests;
            est.Known = rpd.HasValue || tpd.HasValue;

            if (!est.Known)
            {
                est.FitsToday = true;
                est.PercentToday = 100;
                est.AllowedRequestsToday = requests;
                est.RemainingRequestsToday = null;
                return est;
            }

            long allowedByReq = rpd.HasValue ? Math.Max(0L, (long)rpd.Value - usedRequestsToday) : int.MaxValue;

            long tokensPerReq = requests <= 0 ? 1L : (2L * ApproxTokens((int)Math.Min(totalChars, (long)int.MaxValue)) + 300L * requests) / requests;
            if (tokensPerReq < 1) tokensPerReq = 1;

            long allowedByTok = int.MaxValue;
            if (tpd.HasValue)
            {
                long spare = (long)tpd.Value - usedTokensToday;
                allowedByTok = spare <= 0 ? 0L : spare / tokensPerReq;
                if (allowedByTok > int.MaxValue) allowedByTok = int.MaxValue;
            }

            long allowed = Math.Min(allowedByReq, allowedByTok);
            est.FitsToday = allowed >= requests;
            est.PercentToday = requests <= 0 ? 100 : (int)Math.Min(100L, allowed * 100L / requests);
            est.AllowedRequestsToday = (int)Math.Min(allowed, (long)requests);
            est.RemainingRequestsToday = rpd.HasValue ? (int?)Math.Max(0L, (long)rpd.Value - usedRequestsToday) : null;
            return est;
        }
    }

    /// 프로바이더별 일일 사용량: key=providerId, value="yyyy-MM-dd|requests|tokens".
    public static class UsageStore
    {
        public static string DateKey(DateTime localNow)
        {
            return localNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        public static void Get(Dictionary<string, string> store, string provider, DateTime localNow, out int requests, out long tokens)
        {
            requests = 0;
            tokens = 0;
            if (store == null || string.IsNullOrEmpty(provider)) return;

            string raw;
            if (!store.TryGetValue(provider, out raw) || string.IsNullOrEmpty(raw)) return;

            string[] parts = raw.Split('|');
            if (parts.Length != 3) return;
            if (!string.Equals(parts[0], DateKey(localNow), StringComparison.Ordinal)) return; // 다른 날짜면 0

            int r;
            long t;
            if (int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out r)) requests = Math.Max(0, r);
            if (long.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out t)) tokens = Math.Max(0L, t);
        }

        public static void Add(Dictionary<string, string> store, string provider, DateTime localNow, int requests, long tokens)
        {
            if (store == null || string.IsNullOrEmpty(provider)) return;

            int curReq;
            long curTok;
            Get(store, provider, localNow, out curReq, out curTok); // 날짜가 다르면 0,0 으로 리셋됨

            long req = (long)curReq + Math.Max(0, requests);
            long tok = curTok + Math.Max(0L, tokens);
            if (req < 0) req = int.MaxValue;
            if (tok < 0) tok = long.MaxValue;

            store[provider] = DateKey(localNow) + "|" + req.ToString(CultureInfo.InvariantCulture) + "|" + tok.ToString(CultureInfo.InvariantCulture);
        }

        /// 모델 목록 등에서 관측한 값. count>0 일 때만 덮어쓴다.
        public static void RecordObserved(Dictionary<string, string> observed, string provider, int count)
        {
            if (observed == null || string.IsNullOrEmpty(provider) || count <= 0) return;
            observed[provider] = count.ToString(CultureInfo.InvariantCulture);
        }

        public static int GetObserved(Dictionary<string, string> observed, string provider)
        {
            if (observed == null || string.IsNullOrEmpty(provider)) return 0;
            string raw;
            if (!observed.TryGetValue(provider, out raw) || string.IsNullOrEmpty(raw)) return 0;
            int n;
            if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) return 0;
            return n < 0 ? 0 : n;
        }
    }

    public class CacheEntry
    {
        public string Hash;
        public string Text;
    }

    /// 재개 캐시. StableKey(Kind|File|Key) 기준이라 항목 id 가 밀려도 유지된다.
    public static class PersonalCacheIo
    {
        public static string StableKey(string kind, string file, string key)
        {
            return (kind ?? "") + "|" + (file ?? "") + "|" + (key ?? "");
        }

        /// FNV-1a 64bit, 소문자 16진수 16자. null 은 "" 의 해시.
        public static string Hash(string english)
        {
            if (english == null) english = "";
            byte[] bytes = Encoding.UTF8.GetBytes(english);
            ulong h = 14695981039346656037UL;
            unchecked
            {
                for (int i = 0; i < bytes.Length; i++)
                {
                    h ^= bytes[i];
                    h *= 1099511628211UL;
                }
            }
            return h.ToString("x16", CultureInfo.InvariantCulture);
        }

        /// {"v":1,"e":{"<key>":{"h":"..","t":".."}}}
        public static string Serialize(Dictionary<string, CacheEntry> entries)
        {
            var sb = new StringBuilder();
            sb.Append("{\"v\":1,\"e\":{");
            if (entries != null)
            {
                bool first = true;
                foreach (KeyValuePair<string, CacheEntry> kv in entries)
                {
                    if (kv.Value == null) continue;
                    if (!first) sb.Append(',');
                    first = false;
                    sb.Append('"').Append(MiniJson.Escape(kv.Key)).Append("\":{");
                    sb.Append("\"h\":\"").Append(MiniJson.Escape(kv.Value.Hash ?? "")).Append("\",");
                    sb.Append("\"t\":\"").Append(MiniJson.Escape(kv.Value.Text ?? "")).Append("\"}");
                }
            }
            sb.Append("}}");
            return sb.ToString();
        }

        public static Dictionary<string, CacheEntry> Parse(string json)
        {
            var result = new Dictionary<string, CacheEntry>();
            if (string.IsNullOrEmpty(json)) return result;

            var root = MiniJson.Parse(json) as Dictionary<string, object>;
            if (root == null) return result;

            object vObj;
            if (!root.TryGetValue("v", out vObj) || !(vObj is double) || (double)vObj != 1.0) return result;

            object eObj;
            if (!root.TryGetValue("e", out eObj)) return result;
            var map = eObj as Dictionary<string, object>;
            if (map == null) return result;

            foreach (KeyValuePair<string, object> kv in map)
            {
                var item = kv.Value as Dictionary<string, object>;
                if (item == null) continue;

                object hObj, tObj;
                if (!item.TryGetValue("h", out hObj) || !(hObj is string)) continue;
                if (!item.TryGetValue("t", out tObj) || !(tObj is string)) continue;

                var ce = new CacheEntry();
                ce.Hash = (string)hObj;
                ce.Text = (string)tObj;
                result[kv.Key] = ce;
            }
            return result;
        }

        public static bool TryGetValid(Dictionary<string, CacheEntry> cache, string stableKey, string english, out string text)
        {
            text = null;
            if (cache == null || stableKey == null) return false;

            CacheEntry ce;
            if (!cache.TryGetValue(stableKey, out ce) || ce == null) return false;
            if (string.IsNullOrEmpty(ce.Text)) return false;
            if (!string.Equals(ce.Hash, Hash(english), StringComparison.Ordinal)) return false;

            text = ce.Text;
            return true;
        }

        public static string SafeFileName(string packageId)
        {
            return TransUtil.SanitizePackageId(packageId) + ".json";
        }
    }

    public static class LlmMigration
    {
        const string OldDeepSeekBase = "https://api.deepseek.com/v1";
        const string DefaultOldModel = "deepseek-chat";

        /// v2 필드 -> v2.1. 이전할 게 없으면 false (출력은 빈 문자열).
        public static bool Migrate(string endpoint, string model, string key, out string provider, out string baseUrl, out string modelOut, out string keyOut)
        {
            provider = "";
            baseUrl = "";
            modelOut = "";
            keyOut = "";

            string ep = (endpoint ?? "").Trim();
            string md = (model ?? "").Trim();
            string k = (key ?? "").Trim();

            string epTrim = ep.TrimEnd('/');
            bool epEmptyOrDefault = epTrim.Length == 0 || string.Equals(epTrim, OldDeepSeekBase, StringComparison.OrdinalIgnoreCase);
            bool mdEmptyOrDefault = md.Length == 0 || string.Equals(md, DefaultOldModel, StringComparison.OrdinalIgnoreCase);

            if (k.Length == 0 && epEmptyOrDefault && mdEmptyOrDefault) return false;

            provider = ep.IndexOf("api.deepseek.com", StringComparison.OrdinalIgnoreCase) >= 0 ? "deepseek" : "custom";
            baseUrl = ep;
            modelOut = md;
            keyOut = k;
            return true;
        }
    }
}
