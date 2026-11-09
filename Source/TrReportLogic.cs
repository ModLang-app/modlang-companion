using System;
using System.Collections.Generic;

namespace ModlangCompanion
{
    /// 불러온 modLang 번역팩의 문장 하나(T-091).
    public class TrEntry
    {
        public string Slug = "";
        public string PackageId = "";
        public string ModName = "";
        public string Key = "";
        public string Korean = "";
        public string English = "";
    }

    /// 검색 결과 한 줄 — 점수가 클수록 앞.
    public class TrMatch
    {
        public TrEntry Entry;
        public int Score;
    }

    /// 「이 문장 신고」의 순수 로직(게임 API 없음 — 시험 프로젝트에서도 컴파일된다). 구현 전 자리(RED).
    public static class TrReportLogic
    {
        public const string Path = "";
        public const int MaxText = 300, MaxSuggest = 300, MaxNote = 500, MaxKey = 300, MaxGameVersion = 40, MaxResults = 50, MinQuery = 2;
        public static readonly string[] Kinds = new string[0];

        public static string KindLabelKey(string kind) { throw new NotImplementedException(); }
        public static string Slugify(string packageId) { throw new NotImplementedException(); }
        public static string ResolveSlug(string fileName, bool keyed, ICollection<string> slugs) { throw new NotImplementedException(); }
        public static string NormalizeForSearch(string s) { throw new NotImplementedException(); }
        public static List<TrMatch> Search(IList<TrEntry> entries, string query, int max = MaxResults) { throw new NotImplementedException(); }
        public static string Validate(string kind, string suggestion, string note) { throw new NotImplementedException(); }
        public static string BuildPayload(TrEntry entry, string kind, string suggestion, string note, string gameVersion) { throw new NotImplementedException(); }
        public static string ResponseMessageKey(long code) { throw new NotImplementedException(); }
    }
}
