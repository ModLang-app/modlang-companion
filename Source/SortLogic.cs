using System.Collections.Generic;

namespace ModlangCompanion
{
    // /v1/sort 응답 파싱 — 게임 API 없이 컴파일되게 SortClient.cs 에서 떼어 냄(T-022, 시험 프로젝트가 같은 코드를 쓴다).
    /// /v1/sort 응답.
    public class SortResult
    {
        public List<string> order = new List<string>();
        public List<string> unknown = new List<string>();
        public List<List<string>> incompatible = new List<List<string>>();
        public Dictionary<string, List<string>> missingDeps = new Dictionary<string, List<string>>();
        /// 순환 하나당 packageId 목록(web 은 목록의 목록을 준다 — T-022 전에는 문자열 배열로 읽어 늘 비었다).
        public List<List<string>> cycles = new List<List<string>>();
        public List<string> unsupported = new List<string>();

        public static SortResult Parse(string json)
        {
            var r = new SortResult();
            if (string.IsNullOrEmpty(json)) return r;

            r.order = MiniJson.ParseStringArray(json, "order");
            r.unknown = MiniJson.ParseStringArray(json, "unknown");
            r.incompatible = MiniJson.ParseNestedStringArray(json, "incompatible");
            r.missingDeps = MiniJson.ParseStringListMap(json, "missing_deps");
            r.cycles = MiniJson.ParseNestedStringArray(json, "cycles");
            r.unsupported = MiniJson.ParseStringArray(json, "unsupported");
            return r;
        }
    }
}
