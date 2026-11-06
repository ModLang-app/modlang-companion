using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace ModlangCompanion
{
    /// 서드파티 라이브러리 없이 최소한의 JSON만 다루는 손수 작성 파서/이스케이퍼.
    public static class MiniJson
    {
        public static string Escape(string s)
        {
            if (s == null) return "";
            var sb = new StringBuilder(s.Length + 8);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20)
                        {
                            sb.Append("\\u").Append(((int)c).ToString("x4"));
                        }
                        else
                        {
                            sb.Append(c);
                        }
                        break;
                }
            }
            return sb.ToString();
        }

        /// 범용 파서: Dictionary<string,object> / List<object> / string / double / bool / null.
        /// 형식이 잘못되면 예외 없이 null을 반환한다.
        public static object Parse(string json)
        {
            if (json == null) return null;
            try
            {
                return new StrictParser(json).ParseDocument();
            }
            catch
            {
                return null;
            }
        }


        /// "items" 배열을 관용적으로 찾고, 각 객체의 문자열 필드(또는 null 리터럴, bare true/false 리터럴)를 담아 반환한다.
        /// bare true/false 리터럴은 "true"/"false" 문자열로 저장된다.
        public static List<Dictionary<string, string>> ParseItems(string json)
        {
            var result = new List<Dictionary<string, string>>();
            if (string.IsNullOrEmpty(json)) return result;

            int i = json.IndexOf("\"items\"", StringComparison.Ordinal);
            if (i < 0) return result;
            i += 7;

            while (i < json.Length && json[i] != '[') i++;
            if (i >= json.Length) return result;
            i++;

            while (i < json.Length)
            {
                while (i < json.Length && (char.IsWhiteSpace(json[i]) || json[i] == ',')) i++;
                if (i >= json.Length || json[i] == ']') break;
                if (json[i] != '{') { i++; continue; }

                var obj = new Dictionary<string, string>();
                i++; // '{'

                while (i < json.Length)
                {
                    while (i < json.Length && (char.IsWhiteSpace(json[i]) || json[i] == ',')) i++;
                    if (i >= json.Length) break;
                    if (json[i] == '}') { i++; break; }
                    if (json[i] != '"') { i++; continue; }

                    string key = ReadString(json, ref i);
                    while (i < json.Length && (char.IsWhiteSpace(json[i]) || json[i] == ':')) i++;
                    if (i >= json.Length) break;

                    if (json[i] == '"')
                    {
                        obj[key] = ReadString(json, ref i);
                    }
                    else if (IsNullLiteral(json, i))
                    {
                        obj[key] = null;
                        i += 4;
                    }
                    else if (i + 4 <= json.Length && string.CompareOrdinal(json, i, "true", 0, 4) == 0)
                    {
                        obj[key] = "true";
                        i += 4;
                    }
                    else if (i + 5 <= json.Length && string.CompareOrdinal(json, i, "false", 0, 5) == 0)
                    {
                        obj[key] = "false";
                        i += 5;
                    }
                    else
                    {
                        while (i < json.Length && json[i] != ',' && json[i] != '}') i++;
                    }
                }

                result.Add(obj);
            }

            return result;
        }

        /// 최상위 키의 문자열 값. 없거나 문자열이 아니면 null.
        public static string ParseString(string json, string key)
        {
            int i = FindValueStart(json, key);
            if (i < 0 || i >= json.Length || json[i] != '"') return null;
            return ReadString(json, ref i);
        }

        /// 최상위 키의 문자열 배열.
        public static List<string> ParseStringArray(string json, string key)
        {
            var list = new List<string>();
            int i = FindValueStart(json, key);
            if (i < 0 || i >= json.Length || json[i] != '[') return list;
            i++;

            while (i < json.Length)
            {
                SkipWhitespace(json, ref i);
                if (i >= json.Length) break;
                char c = json[i];
                if (c == ']') break;
                if (c == ',') { i++; continue; }
                if (c == '"') { list.Add(ReadString(json, ref i)); continue; }
                SkipValue(json, ref i);
            }
            return list;
        }

        /// 배열의 배열(예: 비호환 쌍 목록).
        public static List<List<string>> ParseNestedStringArray(string json, string key)
        {
            var list = new List<List<string>>();
            int i = FindValueStart(json, key);
            if (i < 0 || i >= json.Length || json[i] != '[') return list;
            i++;

            while (i < json.Length)
            {
                SkipWhitespace(json, ref i);
                if (i >= json.Length) break;
                char c = json[i];
                if (c == ']') break;
                if (c == ',') { i++; continue; }
                if (c != '[') { SkipValue(json, ref i); continue; }

                i++;
                var inner = new List<string>();
                while (i < json.Length)
                {
                    SkipWhitespace(json, ref i);
                    if (i >= json.Length) break;
                    char d = json[i];
                    if (d == ']') { i++; break; }
                    if (d == ',') { i++; continue; }
                    if (d == '"') { inner.Add(ReadString(json, ref i)); continue; }
                    SkipValue(json, ref i);
                }
                list.Add(inner);
            }
            return list;
        }

        /// 평면 문자열 객체(`{ "경로": "내용" }`).
        public static Dictionary<string, string> ParseStringMap(string json, string key)
        {
            var map = new Dictionary<string, string>();
            int i = FindValueStart(json, key);
            if (i < 0 || i >= json.Length || json[i] != '{') return map;
            i++;

            while (i < json.Length)
            {
                SkipWhitespace(json, ref i);
                if (i >= json.Length) break;
                char c = json[i];
                if (c == '}') break;
                if (c == ',') { i++; continue; }
                if (c != '"') { SkipValue(json, ref i); continue; }

                string k = ReadString(json, ref i);
                SkipWhitespace(json, ref i);
                if (i < json.Length && json[i] == ':') i++;
                SkipWhitespace(json, ref i);
                if (i >= json.Length) break;

                if (json[i] == '"') map[k] = ReadString(json, ref i);
                else if (IsNullLiteral(json, i)) { map[k] = null; i += 4; }
                else SkipValue(json, ref i);
            }
            return map;
        }

        /// 문자열 → 문자열 배열 객체(`{ "id": ["의존", ...] }`).
        public static Dictionary<string, List<string>> ParseStringListMap(string json, string key)
        {
            var map = new Dictionary<string, List<string>>();
            int i = FindValueStart(json, key);
            if (i < 0 || i >= json.Length || json[i] != '{') return map;
            i++;

            while (i < json.Length)
            {
                SkipWhitespace(json, ref i);
                if (i >= json.Length) break;
                char c = json[i];
                if (c == '}') break;
                if (c == ',') { i++; continue; }
                if (c != '"') { SkipValue(json, ref i); continue; }

                string k = ReadString(json, ref i);
                SkipWhitespace(json, ref i);
                if (i < json.Length && json[i] == ':') i++;
                SkipWhitespace(json, ref i);
                if (i >= json.Length) break;

                var inner = new List<string>();
                if (json[i] == '[')
                {
                    i++;
                    while (i < json.Length)
                    {
                        SkipWhitespace(json, ref i);
                        if (i >= json.Length) break;
                        char d = json[i];
                        if (d == ']') { i++; break; }
                        if (d == ',') { i++; continue; }
                        if (d == '"') { inner.Add(ReadString(json, ref i)); continue; }
                        SkipValue(json, ref i);
                    }
                }
                else
                {
                    SkipValue(json, ref i);
                }
                map[k] = inner;
            }
            return map;
        }

        static int FindValueStart(string json, string key)
        {
            if (string.IsNullOrEmpty(json) || string.IsNullOrEmpty(key)) return -1;
            int i = json.IndexOf("\"" + key + "\"", StringComparison.Ordinal);
            if (i < 0) return -1;
            i += key.Length + 2;
            SkipWhitespace(json, ref i);
            if (i >= json.Length || json[i] != ':') return -1;
            i++;
            SkipWhitespace(json, ref i);
            return i;
        }

        static void SkipWhitespace(string json, ref int i)
        {
            while (i < json.Length && char.IsWhiteSpace(json[i])) i++;
        }

        /// 값 하나를 건너뛴다. 어떤 경우에도 최소 한 글자는 진행한다.
        static void SkipValue(string json, ref int i)
        {
            SkipWhitespace(json, ref i);
            if (i >= json.Length) return;

            char c = json[i];
            if (c == '"') { ReadString(json, ref i); return; }
            if (c == '[' || c == '{') { SkipBalanced(json, ref i); return; }

            int before = i;
            while (i < json.Length && json[i] != ',' && json[i] != '}' && json[i] != ']') i++;
            if (i == before) i++;
        }

        static void SkipBalanced(string json, ref int i)
        {
            if (i >= json.Length) return;
            int depth = 0;
            while (i < json.Length)
            {
                char c = json[i];
                if (c == '"') { ReadString(json, ref i); continue; }
                if (c == '[' || c == '{') { depth++; i++; continue; }
                if (c == ']' || c == '}')
                {
                    depth--;
                    i++;
                    if (depth <= 0) return;
                    continue;
                }
                i++;
            }
        }

        static bool IsNullLiteral(string json, int i)
        {
            if (i + 4 > json.Length) return false;
            return json[i] == 'n' && json[i + 1] == 'u' && json[i + 2] == 'l' && json[i + 3] == 'l';
        }

        static string ReadString(string json, ref int i)
        {
            // json[i] == '"'
            i++;
            var sb = new StringBuilder();
            while (i < json.Length)
            {
                char c = json[i];
                if (c == '\\' && i + 1 < json.Length)
                {
                    i++;
                    char e = json[i];
                    switch (e)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'u':
                            if (i + 4 < json.Length)
                            {
                                int code = 0;
                                for (int k = 1; k <= 4; k++) code = code * 16 + HexVal(json[i + k]);
                                sb.Append((char)code);
                                i += 4;
                            }
                            break;
                        default: sb.Append(e); break;
                    }
                    i++;
                }
                else if (c == '"')
                {
                    i++;
                    return sb.ToString();
                }
                else
                {
                    sb.Append(c);
                    i++;
                }
            }
            return sb.ToString();
        }

        static int HexVal(char c)
        {
            if (c >= '0' && c <= '9') return c - '0';
            if (c >= 'a' && c <= 'f') return c - 'a' + 10;
            if (c >= 'A' && c <= 'F') return c - 'A' + 10;
            return 0;
        }

        /// 엄격한 재귀 하강 파서. 형식 오류 시 JsonParseException을 던진다(Parse가 catch).
        private sealed class StrictParser
        {
            readonly string json;
            int i;

            public StrictParser(string json)
            {
                this.json = json;
                this.i = 0;
            }

            public object ParseDocument()
            {
                SkipWhitespace();
                object value = ParseValue(0);
                SkipWhitespace();
                if (i < json.Length) throw new JsonParseException();
                return value;
            }

            object ParseValue(int depth)
            {
                if (depth > 64) throw new JsonParseException();
                SkipWhitespace();
                if (i >= json.Length) throw new JsonParseException();

                char c = json[i];
                if (c == '{') return ParseObject(depth);
                if (c == '[') return ParseArray(depth);
                if (c == '"') return ReadString();
                if (c == 't') { Expect("true"); return true; }
                if (c == 'f') { Expect("false"); return false; }
                if (c == 'n') { Expect("null"); return null; }
                return ReadNumber();
            }

            Dictionary<string, object> ParseObject(int depth)
            {
                var dict = new Dictionary<string, object>();
                i++; // '{'
                SkipWhitespace();
                if (i < json.Length && json[i] == '}') { i++; return dict; }

                while (true)
                {
                    SkipWhitespace();
                    if (i >= json.Length || json[i] != '"') throw new JsonParseException();
                    string key = ReadString();
                    SkipWhitespace();
                    if (i >= json.Length || json[i] != ':') throw new JsonParseException();
                    i++;
                    dict[key] = ParseValue(depth + 1);
                    SkipWhitespace();
                    if (i >= json.Length) throw new JsonParseException();
                    if (json[i] == ',') { i++; continue; }
                    if (json[i] == '}') { i++; return dict; }
                    throw new JsonParseException();
                }
            }

            List<object> ParseArray(int depth)
            {
                var list = new List<object>();
                i++; // '['
                SkipWhitespace();
                if (i < json.Length && json[i] == ']') { i++; return list; }

                while (true)
                {
                    list.Add(ParseValue(depth + 1));
                    SkipWhitespace();
                    if (i >= json.Length) throw new JsonParseException();
                    if (json[i] == ',') { i++; continue; }
                    if (json[i] == ']') { i++; return list; }
                    throw new JsonParseException();
                }
            }

            string ReadString()
            {
                // json[i] == '"'
                i++;
                var sb = new StringBuilder();
                while (i < json.Length)
                {
                    char c = json[i];
                    if (c == '"') { i++; return sb.ToString(); }
                    if (c == '\\')
                    {
                        i++;
                        if (i >= json.Length) throw new JsonParseException();
                        char e = json[i];
                        switch (e)
                        {
                            case '"': sb.Append('"'); break;
                            case '\\': sb.Append('\\'); break;
                            case '/': sb.Append('/'); break;
                            case 'n': sb.Append('\n'); break;
                            case 'r': sb.Append('\r'); break;
                            case 't': sb.Append('\t'); break;
                            case 'b': sb.Append('\b'); break;
                            case 'f': sb.Append('\f'); break;
                            case 'u':
                            {
                                if (i + 4 >= json.Length) throw new JsonParseException();
                                int code = 0;
                                for (int k = 1; k <= 4; k++)
                                {
                                    int h = HexValue(json[i + k]);
                                    if (h < 0) throw new JsonParseException();
                                    code = code * 16 + h;
                                }
                                // 서러게이트 쌍은 자연히 두 개의 char로 붙는다.
                                sb.Append((char)code);
                                i += 4;
                                break;
                            }
                            default: throw new JsonParseException();
                        }
                        i++;
                    }
                    else if (c < 0x20)
                    {
                        throw new JsonParseException();
                    }
                    else
                    {
                        sb.Append(c);
                        i++;
                    }
                }
                throw new JsonParseException();
            }

            object ReadNumber()
            {
                int start = i;
                while (i < json.Length)
                {
                    char d = json[i];
                    if ((d >= '0' && d <= '9') || d == '-' || d == '+' || d == '.' || d == 'e' || d == 'E') i++;
                    else break;
                }
                if (i == start) throw new JsonParseException();

                string s = json.Substring(start, i - start);
                double num;
                if (!double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out num))
                    throw new JsonParseException();
                return num;
            }

            void Expect(string literal)
            {
                if (i + literal.Length > json.Length) throw new JsonParseException();
                if (string.CompareOrdinal(json, i, literal, 0, literal.Length) != 0) throw new JsonParseException();
                i += literal.Length;
            }

            void SkipWhitespace()
            {
                while (i < json.Length && char.IsWhiteSpace(json[i])) i++;
            }

            static int HexValue(char c)
            {
                if (c >= '0' && c <= '9') return c - '0';
                if (c >= 'a' && c <= 'f') return c - 'a' + 10;
                if (c >= 'A' && c <= 'F') return c - 'A' + 10;
                return -1;
            }
        }

        private sealed class JsonParseException : Exception { }
    }
}
