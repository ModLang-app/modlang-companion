using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace ModlangCompanion
{
    // HTTP 요청 묶음
    public class LlmHttpRequest
    {
        public string Method;   // "GET" or "POST"
        public string Url;
        public List<KeyValuePair<string, string>> Headers = new List<KeyValuePair<string, string>>();
        public string Body;     // GET 이면 null
    }

    public enum LlmErrorKind { None, RateLimit, DailyQuota, Auth, Other }

    public static class LlmAdapters
    {
        public const string DefaultAzureApiVersion = "2024-10-21";
        public const int AnthropicMaxTokens = 8192;

        // ---- 요청 생성 ----

        // 채팅 요청. baseUrl 끝 '/' 제거. model = 모델명(azure 는 배포 이름). apiVersion 은 azure 전용.
        public static LlmHttpRequest BuildChat(LlmPreset p, string baseUrl, string model, string key,
            string apiVersion, string system, List<KeyValuePair<string, string>> pairs)
        {
            string b = TrimBase(baseUrl);
            string user = TransUtil.BuildUserObject(pairs);
            LlmHttpRequest r;

            switch (p.Adapter)
            {
                case LlmAdapter.Anthropic:
                    r = NewRequest("POST", b + "/v1/messages");
                    AddHeader(r, "x-api-key", key);
                    AddHeader(r, "anthropic-version", "2023-06-01");
                    r.Body = BuildAnthropicBody(model, system, user);
                    break;

                case LlmAdapter.Gemini:
                    r = NewRequest("POST", b + "/v1beta/models/" + StripModelsPrefix(model) + ":generateContent");
                    AddHeader(r, "x-goog-api-key", key);
                    r.Body = BuildGeminiBody(system, user);
                    break;

                case LlmAdapter.Azure:
                    r = NewRequest("POST", b + "/openai/deployments/" + (model ?? "") +
                        "/chat/completions?api-version=" + AzureVersion(apiVersion));
                    AddHeader(r, "api-key", key);
                    r.Body = TransUtil.BuildRequestJson(model, system, pairs);
                    break;

                default: // OpenAi 계열
                    r = NewRequest("POST", b + "/chat/completions");
                    if (!string.IsNullOrEmpty(key)) AddHeader(r, "Authorization", "Bearer " + key);
                    r.Body = TransUtil.BuildRequestJson(model, system, pairs);
                    break;
            }

            AddExtra(r, p);
            return r;
        }

        // 모델 목록 요청
        public static LlmHttpRequest BuildModelList(LlmPreset p, string baseUrl, string key, string apiVersion)
        {
            string b = TrimBase(baseUrl);
            LlmHttpRequest r;

            switch (p.Adapter)
            {
                case LlmAdapter.Anthropic:
                    r = NewRequest("GET", b + "/v1/models");
                    AddHeader(r, "x-api-key", key);
                    AddHeader(r, "anthropic-version", "2023-06-01");
                    break;

                case LlmAdapter.Gemini:
                    r = NewRequest("GET", b + "/v1beta/models");
                    AddHeader(r, "x-goog-api-key", key);
                    break;

                case LlmAdapter.Azure:
                    r = NewRequest("GET", b + "/openai/models?api-version=" + AzureVersion(apiVersion));
                    AddHeader(r, "api-key", key);
                    break;

                default:
                    r = NewRequest("GET", b + "/models");
                    if (!string.IsNullOrEmpty(key)) AddHeader(r, "Authorization", "Bearer " + key);
                    break;
            }

            AddExtra(r, p);
            return r;
        }

        // ---- 응답 파싱 ----

        // assistant 텍스트 또는 null
        public static string ParseContent(LlmAdapter a, string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            var root = AsObj(MiniJson.Parse(json));
            if (root == null) return null;

            if (a == LlmAdapter.Anthropic)
            {
                var blocks = AsList(Get(root, "content"));
                if (blocks == null) return null;
                for (int i = 0; i < blocks.Count; i++)
                {
                    string t = AsString(Get(AsObj(blocks[i]), "text"));
                    if (t != null) return t;
                }
                return null;
            }

            if (a == LlmAdapter.Gemini)
            {
                var cands = AsList(Get(root, "candidates"));
                if (cands == null || cands.Count == 0) return null;
                var parts = AsList(Get(AsObj(Get(AsObj(cands[0]), "content")), "parts"));
                if (parts == null) return null;
                var sb = new StringBuilder();
                for (int i = 0; i < parts.Count; i++)
                {
                    string t = AsString(Get(AsObj(parts[i]), "text"));
                    if (t != null) sb.Append(t);
                }
                return sb.Length == 0 ? null : sb.ToString();
            }

            return TransUtil.ExtractContent(json);
        }

        // usage 기반 총 토큰, 없으면 -1
        public static long ParseTotalTokens(LlmAdapter a, string json)
        {
            if (string.IsNullOrEmpty(json)) return -1;
            var root = AsObj(MiniJson.Parse(json));
            if (root == null) return -1;

            if (a == LlmAdapter.Anthropic)
            {
                var u = AsObj(Get(root, "usage"));
                if (u == null) return -1;
                double? i = Num(u, "input_tokens");
                double? o = Num(u, "output_tokens");
                if (i == null && o == null) return -1;
                return (long)((i ?? 0) + (o ?? 0));
            }

            if (a == LlmAdapter.Gemini)
            {
                double? t = Num(AsObj(Get(root, "usageMetadata")), "totalTokenCount");
                return t == null ? -1 : (long)t.Value;
            }

            double? total = Num(AsObj(Get(root, "usage")), "total_tokens");
            return total == null ? -1 : (long)total.Value;
        }

        // 모델 이름 목록 (정렬·중복 제거), 실패 시 빈 목록
        public static List<string> ParseModelList(LlmAdapter a, string json)
        {
            var found = new List<string>();
            if (!string.IsNullOrEmpty(json))
            {
                var root = AsObj(MiniJson.Parse(json));
                if (root != null)
                {
                    if (a == LlmAdapter.Gemini)
                    {
                        var arr = AsList(Get(root, "models"));
                        if (arr != null)
                        {
                            for (int i = 0; i < arr.Count; i++)
                            {
                                var m = AsObj(arr[i]);
                                if (!SupportsGenerate(m)) continue;
                                string name = AsString(Get(m, "name"));
                                if (string.IsNullOrEmpty(name)) continue;
                                found.Add(StripModelsPrefix(name));
                            }
                        }
                    }
                    else
                    {
                        var arr = AsList(Get(root, "data"));
                        if (arr != null)
                        {
                            for (int i = 0; i < arr.Count; i++)
                            {
                                string id = AsString(Get(AsObj(arr[i]), "id"));
                                if (!string.IsNullOrEmpty(id)) found.Add(id);
                            }
                        }
                    }
                }
            }

            var set = new HashSet<string>(found, StringComparer.Ordinal);
            var list = new List<string>(set);
            list.Sort(StringComparer.Ordinal);
            return list;
        }

        // ---- 오류 분류 ----

        public static LlmErrorKind ClassifyError(int httpCode, string body)
        {
            if (httpCode >= 200 && httpCode <= 299) return LlmErrorKind.None;
            if (httpCode == 401 || httpCode == 403) return LlmErrorKind.Auth;
            if (httpCode == 402) return LlmErrorKind.DailyQuota;

            if (httpCode == 429)
            {
                string b = body ?? "";
                // Gemini 는 같은 429 안에서 PerDay/PerMinute 로 갈린다
                if (Contains(b, "PerDay")) return LlmErrorKind.DailyQuota;
                if (Contains(b, "PerMinute")) return LlmErrorKind.RateLimit;

                string[] daily =
                {
                    "per day", "perday", "daily", "requests per day", "rpd",
                    "insufficient_quota", "exceeded your current quota", "free_tier_requests"
                };
                for (int i = 0; i < daily.Length; i++)
                    if (Contains(b, daily[i])) return LlmErrorKind.DailyQuota;

                return LlmErrorKind.RateLimit;
            }

            return LlmErrorKind.Other;
        }

        // Retry-After 헤더 값(초). 파싱 실패/0 이하 -> 0, [1,60] 클램프
        public static double RetryAfterSeconds(string headerValue)
        {
            if (string.IsNullOrEmpty(headerValue)) return 0;
            double v;
            if (!double.TryParse(headerValue.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v))
                return 0;
            if (v <= 0) return 0;
            if (v < 1) v = 1;
            if (v > 60) v = 60;
            return v;
        }

        // attempt 0-based. retryAfter>0 이면 그 값, 아니면 2,4,8...
        public static double BackoffSeconds(int attempt, double retryAfter)
        {
            if (retryAfter > 0) return retryAfter;
            if (attempt < 0) attempt = 0;
            return 2.0 * Math.Pow(2.0, attempt);
        }

        public static bool IsSafeUrl(string url)
        {
            return TransUtil.IsSafeEndpoint(url);
        }

        // ---- 내부 도우미 ----

        static string TrimBase(string baseUrl)
        {
            return (baseUrl ?? "").Trim().TrimEnd('/');
        }

        static string AzureVersion(string apiVersion)
        {
            return string.IsNullOrEmpty(apiVersion) ? DefaultAzureApiVersion : apiVersion;
        }

        static LlmHttpRequest NewRequest(string method, string url)
        {
            var r = new LlmHttpRequest { Method = method, Url = url };
            if (method == "POST") AddHeader(r, "Content-Type", "application/json");
            return r;
        }

        static void AddHeader(LlmHttpRequest r, string name, string value)
        {
            r.Headers.Add(new KeyValuePair<string, string>(name, value ?? ""));
        }

        static void AddExtra(LlmHttpRequest r, LlmPreset p)
        {
            if (p == null || p.ExtraHeaders == null) return;
            for (int i = 0; i < p.ExtraHeaders.Count; i++) r.Headers.Add(p.ExtraHeaders[i]);
        }

        static string StripModelsPrefix(string model)
        {
            if (string.IsNullOrEmpty(model)) return "";
            const string prefix = "models/";
            return model.StartsWith(prefix, StringComparison.Ordinal) ? model.Substring(prefix.Length) : model;
        }

        static string BuildAnthropicBody(string model, string system, string user)
        {
            var sb = new StringBuilder();
            sb.Append("{\"model\":\"").Append(MiniJson.Escape(model ?? "")).Append("\",");
            sb.Append("\"max_tokens\":").Append(AnthropicMaxTokens.ToString(CultureInfo.InvariantCulture)).Append(',');
            sb.Append("\"system\":\"").Append(MiniJson.Escape(system ?? "")).Append("\",");
            sb.Append("\"messages\":[{\"role\":\"user\",\"content\":\"").Append(MiniJson.Escape(user)).Append("\"}],");
            sb.Append("\"temperature\":0.2}");
            return sb.ToString();
        }

        static string BuildGeminiBody(string system, string user)
        {
            var sb = new StringBuilder();
            sb.Append("{\"systemInstruction\":{\"parts\":[{\"text\":\"")
              .Append(MiniJson.Escape(system ?? "")).Append("\"}]},");
            sb.Append("\"contents\":[{\"role\":\"user\",\"parts\":[{\"text\":\"")
              .Append(MiniJson.Escape(user)).Append("\"}]}],");
            sb.Append("\"generationConfig\":{\"temperature\":0.2,\"responseMimeType\":\"application/json\"}}");
            return sb.ToString();
        }

        static bool SupportsGenerate(Dictionary<string, object> model)
        {
            var methods = AsList(Get(model, "supportedGenerationMethods"));
            if (methods == null) return false;
            for (int i = 0; i < methods.Count; i++)
                if (string.Equals(methods[i] as string, "generateContent", StringComparison.Ordinal)) return true;
            return false;
        }

        static bool Contains(string haystack, string needle)
        {
            return haystack.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        static object Get(Dictionary<string, object> d, string key)
        {
            object v;
            if (d == null || !d.TryGetValue(key, out v)) return null;
            return v;
        }

        static Dictionary<string, object> AsObj(object o)
        {
            return o as Dictionary<string, object>;
        }

        static List<object> AsList(object o)
        {
            return o as List<object>;
        }

        static string AsString(object o)
        {
            return o as string;
        }

        static double? Num(Dictionary<string, object> d, string key)
        {
            object v = Get(d, key);
            if (v is double) return (double)v;
            if (v is long) return (long)v;
            if (v is int) return (int)v;
            return null;
        }
    }
}
