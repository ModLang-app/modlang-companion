using System;
using System.Collections.Generic;
using System.Globalization;

namespace ModlangCompanion
{
    /// /v1/readiness17 응답의 모드 하나(pipeline T-090).
    public class Readiness17Item
    {
        public string PackageId = "";
        public bool Listed;
        public string Harmony3 = "none";   // likely | possible | none
        public bool Has17;
        public bool KnownBroken;
        public string Fix = "";            // 검증된 modLang 1.7 호환 모드 packageId(있을 때만)
    }

    /// 1.7 대비 경고의 순수 로직(게임 API 없음 — 시험 프로젝트에서도 컴파일된다).
    /// 결정 0019: 1.7 베타 결과는 공개하지 않는다 — 서버 플래그가 꺼져 있으면 /v1/readiness17 이 404 이고, 이 경로는 아무것도 띄우지 않는다.
    /// 게임 1.6 에서는 요청 자체를 하지 않는다.
    public static class Readiness17Logic
    {
        public const string Path = "/v1/readiness17";

        /// 게임 버전 문자열("1.7.4998 rev1299" 등)이 1.7 이상인가.
        public static bool IsV17OrLater(string version)
        {
            if (string.IsNullOrEmpty(version)) return false;
            var s = version.Trim();
            int sp = s.IndexOf(' ');
            if (sp > 0) s = s.Substring(0, sp);
            var parts = s.Split('.');
            if (parts.Length < 2) return false;
            int major, minor;
            if (!int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out major)) return false;
            if (!int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out minor)) return false;
            return major > 1 || (major == 1 && minor >= 7);
        }

        /// 요청할지: 1.7 이상 + 동의 + 이번 실행에서 아직 안 함.
        public static bool ShouldQuery(string gameVersion, bool consented, bool alreadyQueried)
        {
            return consented && !alreadyQueried && IsV17OrLater(gameVersion);
        }

        public static List<Readiness17Item> Parse(string json)
        {
            var result = new List<Readiness17Item>();
            var root = MiniJson.Parse(json) as Dictionary<string, object>;
            if (root == null) return result;
            object schema;
            if (!root.TryGetValue("schema", out schema) || !(schema is double) || (double)schema != 1) return result;
            object items;
            if (!root.TryGetValue("items", out items)) return result;
            var arr = items as List<object>;
            if (arr == null) return result;
            var seen = new HashSet<string>();
            foreach (var o in arr)
            {
                var d = o as Dictionary<string, object>;
                if (d == null) continue;
                var it = new Readiness17Item
                {
                    PackageId = Str(d, "package_id").ToLowerInvariant(),
                    Listed = Bool(d, "listed"),
                    Harmony3 = Str(d, "harmony3"),
                    Has17 = Bool(d, "has_17"),
                    KnownBroken = Bool(d, "known_broken"),
                    Fix = Str(d, "fix"),
                };
                if (it.PackageId.Length == 0 || !seen.Add(it.PackageId)) continue;
                if (it.Harmony3 != "likely" && it.Harmony3 != "possible") it.Harmony3 = "none";
                result.Add(it);
            }
            return result;
        }

        /// 경고할 모드: 제작자 1.7 판이 없고(알려진 깨짐 또는 Harmony 3 거절 위험). 알려진 깨짐 → likely → possible 순.
        public static List<Readiness17Item> Warnings(List<Readiness17Item> items)
        {
            var list = new List<Readiness17Item>();
            if (items == null) return list;
            foreach (var it in items)
            {
                if (it.Has17) continue;
                if (it.KnownBroken || it.Harmony3 == "likely" || it.Harmony3 == "possible") list.Add(it);
            }
            list.Sort(delegate (Readiness17Item a, Readiness17Item b)
            {
                int r = Rank(a).CompareTo(Rank(b));
                return r != 0 ? r : string.CompareOrdinal(a.PackageId, b.PackageId);
            });
            return list;
        }

        static int Rank(Readiness17Item it)
        {
            if (it.KnownBroken) return 0;
            return it.Harmony3 == "likely" ? 1 : 2;
        }

        /// 줄마다 쓸 번역 키(Keyed). 대체 패치가 있으면 ...Fix 키를 덧붙인다.
        public static string LineKey(Readiness17Item it)
        {
            if (it.KnownBroken) return "ModlangR17KnownBroken";
            return it.Harmony3 == "likely" ? "ModlangR17Likely" : "ModlangR17Possible";
        }

        static string Str(Dictionary<string, object> d, string k)
        {
            object v;
            return d.TryGetValue(k, out v) && v is string ? (string)v : "";
        }

        static bool Bool(Dictionary<string, object> d, string k)
        {
            object v;
            return d.TryGetValue(k, out v) && v is bool && (bool)v;
        }
    }
}
