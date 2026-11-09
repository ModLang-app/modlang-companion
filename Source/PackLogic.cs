using System;
using System.Collections.Generic;
using System.Text;

namespace ModlangCompanion
{
    /// 배포를 멈춘 번역 팩 한 건.
    public class WithdrawnPack
    {
        public string PackageId;
        public string Name;
        public string Reason;
    }

    /// 팩 경로 허용 검사와 철회 알림 로직. UnityEngine/Verse 없이 컴파일된다.
    public static class PackLogic
    {
        public const string AboutPath = "About/About.xml";
        public const string AttributionDir = "LICENSE_ATTRIBUTION/";

        /// 상대 경로·슬래시만·`..`/`:` 없음·앞 슬래시 없음. 허용: About/About.xml, Languages/ 이하,
        /// LICENSE_ATTRIBUTION/<이름>.txt(한 단계, .txt 만). 대소문자 구분(Ordinal).
        public static bool IsSafePackPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            if (path.IndexOf('\\') >= 0) return false;
            if (path.IndexOf(':') >= 0) return false;
            if (path[0] == '/') return false;
            if (path.IndexOf("..", StringComparison.Ordinal) >= 0) return false;

            if (string.Equals(path, AboutPath, StringComparison.Ordinal)) return true;
            if (path.StartsWith("Languages/", StringComparison.Ordinal)) return true;

            if (path.StartsWith(AttributionDir, StringComparison.Ordinal) && path.EndsWith(".txt", StringComparison.Ordinal))
            {
                string name = path.Substring(AttributionDir.Length, path.Length - AttributionDir.Length - 4);
                if (name.Length == 0) return false;
                if (name.IndexOf('/') >= 0) return false;
                return true;
            }
            return false;
        }

        /// About.xml 의 <loadAfter> 안 <li> 텍스트를 순서대로(트림 후 비어 있지 않은 것만). 단순 문자열 스캔.
        public static List<string> InstalledPackageIds(string aboutXml)
        {
            var r = new List<string>();
            if (string.IsNullOrEmpty(aboutXml)) return r;

            int start = aboutXml.IndexOf("<loadAfter>", StringComparison.Ordinal);
            if (start < 0) return r;
            start += "<loadAfter>".Length;
            int end = aboutXml.IndexOf("</loadAfter>", start, StringComparison.Ordinal);
            if (end < 0) return r;

            string section = aboutXml.Substring(start, end - start);
            int i = 0;
            while (true)
            {
                int li = section.IndexOf("<li>", i, StringComparison.Ordinal);
                if (li < 0) break;
                int liStart = li + "<li>".Length;
                int liEnd = section.IndexOf("</li>", liStart, StringComparison.Ordinal);
                if (liEnd < 0) break;
                string text = section.Substring(liStart, liEnd - liStart).Trim();
                if (text.Length > 0) r.Add(text);
                i = liEnd + "</li>".Length;
            }
            return r;
        }

        /// 설치된 팩에 들어 있는데 korean 이 forbidden·personal 인 항목을 철회 목록으로. package_id 중복은 무시.
        public static List<WithdrawnPack> Withdrawn(List<string> installedPids, List<Dictionary<string, string>> items)
        {
            var r = new List<WithdrawnPack>();
            if (installedPids == null || items == null) return r;

            var installed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in installedPids)
                if (!string.IsNullOrEmpty(p)) installed.Add(p);

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var it in items)
            {
                if (it == null) continue;

                string pid;
                if (!it.TryGetValue("package_id", out pid) || string.IsNullOrEmpty(pid)) continue;

                string korean;
                if (!it.TryGetValue("korean", out korean)) continue;
                if (korean != "forbidden" && korean != "personal") continue;

                if (!installed.Contains(pid)) continue;
                if (!seen.Add(pid)) continue;

                string name;
                it.TryGetValue("name", out name);
                if (string.IsNullOrEmpty(name)) name = pid;

                string reason;
                it.TryGetValue("withheld_reason", out reason);
                if (reason == null) reason = "";

                r.Add(new WithdrawnPack { PackageId = pid, Name = name, Reason = reason });
            }
            return r;
        }

        /// 항목당 한 줄("- 이름 — 이유"), max 개까지만. 넘치면 "+남은 수" 줄을 덧붙인다.
        public static string WithdrawnLines(List<WithdrawnPack> list, int max)
        {
            if (list == null || list.Count == 0) return "";

            int take = max < 0 ? 0 : max;
            if (take > list.Count) take = list.Count;

            var sb = new StringBuilder();
            for (int i = 0; i < take; i++)
            {
                var w = list[i];
                if (sb.Length > 0) sb.Append('\n');
                sb.Append("- ").Append(w != null ? w.Name : "");
                if (w != null && !string.IsNullOrEmpty(w.Reason)) sb.Append(" — ").Append(w.Reason);
            }

            if (list.Count > max)
            {
                if (sb.Length > 0) sb.Append('\n');
                sb.Append('+').Append(list.Count - max);
            }
            return sb.ToString();
        }
    }
}
