using System;
using System.Collections.Generic;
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

        /// "items" 배열을 관용적으로 찾고, 각 객체의 문자열 필드(또는 null 리터럴)를 담아 반환한다.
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
                    else
                    {
                        while (i < json.Length && json[i] != ',' && json[i] != '}') i++;
                    }
                }

                result.Add(obj);
            }

            return result;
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
    }
}
