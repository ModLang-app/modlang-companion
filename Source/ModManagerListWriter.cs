using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using RimWorld;
using Verse;

namespace ModlangCompanion
{
    /// Mod Manager (Continued) 목록 파일을 게임 쪽 정보로 채워 쓴다. ModsConfig 는 건드리지 않는다(T-130).
    public static class ModManagerListWriter
    {
        public static string Folder { get { return Path.Combine(GenFilePaths.SaveDataFolderPath, ModManagerLists.FolderName); } }

        // 안내 문구(내장). 번역 키가 있으면 Str 이 번역을 먼저 쓴다.
        const string KO1 = "{0} 저장 목록 「{1}」을(를) 만들었습니다. modLang Companion 은 모드 목록(ModsConfig.xml)을 바꾸지 않았습니다.\n\n불러오는 법: 메인 메뉴 「모드」 → 오른쪽 켜진 모드 목록 위의 파일 아이콘(Mod lists) → 「Import mod list...」 → 「From mod list...」 → 「{1}」 클릭(Shift 를 누르면 지금 목록에 더하기만 하니 그냥 클릭). 순서를 확인한 뒤 모드 창을 닫고 게임을 다시 시작하세요.\n\n파일: {2}";
        const string EN1 = "Created the {0} saved list \"{1}\". modLang Companion did not change your mod list (ModsConfig.xml).\n\nTo load it: main menu \"Mods\" → the file icon (Mod lists) above the active mod list → \"Import mod list...\" → \"From mod list...\" → click \"{1}\" (Shift-click only adds to the current list). Check the order, close the mod window and restart the game.\n\nFile: {2}";

        // 설치된 모드 정보. 없으면 null.
        static MmListMod Lookup(string id)
        {
            var m = ModLister.GetModWithIdentifier(OrderGuard.Norm(id), ignorePostfix: true);
            if (m == null) return null;
            string steam = m.Source == ContentSource.SteamWorkshop ? m.FolderName : "0"; // 창작마당 폴더 이름 = 파일 ID(숫자 아니면 순수 로직이 0 으로)
            return new MmListMod { Id = m.PackageId, Name = m.Name, SteamId = steam };
        }

        // Mod Manager 의 목록 캐시를 비운다(공개 정적 메서드 Notify_ModListsChanged — 캐시 필드만 null 로). 성공하면 true.
        public static bool Refresh()
        {
            try
            {
                Type t = GenTypes.GetTypeInAnyAssembly("ModManager.ModListManager");
                if (t == null) return false;
                MethodInfo mi = t.GetMethod("Notify_ModListsChanged", BindingFlags.Public | BindingFlags.Static, null, Type.EmptyTypes, null);
                if (mi == null) return false;
                mi.Invoke(null, null);
                return true;
            }
            catch (Exception e)
            {
                Log.Warning("[modLang] could not refresh Mod Manager lists: " + e.Message);
                return false;
            }
        }

        public static string ButtonLabel()
        {
            return Str.T("ModlangMmListButton", "Mod Manager 목록으로 저장", "Save as Mod Manager list");
        }

        /// kind "sort"|"pack". 파일을 쓰고 불러오는 방법을 창으로 알린다. 성공하면 경로, 아니면 null. ModsConfig 는 건드리지 않는다.
        public static string SaveAndTell(string manager, string kind, List<string> order)
        {
            string path;
            string error;
            List<string> skipped;

            try
            {
                path = ModManagerLists.Save(Folder, kind, order, Lookup, DateTime.Now, ModManagerLists.Keep, out skipped, out error);
            }
            catch (Exception e)
            {
                Log.Error("[modLang] could not write the Mod Manager list: " + e);
                path = null;
                error = "io";
                skipped = new List<string>();
            }

            if (path == null)
            {
                Log.Warning("[modLang] Mod Manager list not written: " + error);
                Messages.Message(Str.T("ModlangMmListFailed",
                    "Mod Manager 목록 파일을 쓰지 못했습니다. 로그를 확인하세요.",
                    "Could not write the Mod Manager list file. See the log."),
                    MessageTypeDefOf.RejectInput, false);
                return null;
            }

            string listName = Path.GetFileNameWithoutExtension(path);
            bool refreshed = Refresh();
            Log.Message("[modLang] wrote Mod Manager list " + Path.GetFileName(path) + " (skipped " + skipped.Count + " not installed); ModsConfig not changed");

            var sb = new StringBuilder();
            sb.Append(Str.T("ModlangMmListSaved", KO1, EN1, ModManagers.Name(manager), listName, Folder));
            if (skipped.Count > 0)
                sb.Append("\n\n").Append(Str.T("ModlangMmListSkipped",
                    "설치되지 않은 모드 {0}개는 목록에서 뺐습니다.",
                    "{0} mod(s) that are not installed were left out.", skipped.Count));
            if (!refreshed)
                sb.Append("\n\n").Append(Str.T("ModlangMmListRestartHint",
                    "목록 메뉴에 「{0}」이(가) 보이지 않으면 게임을 다시 시작한 뒤 불러오세요.",
                    "If \"{0}\" is not in the list menu, restart the game and load it then.", listName));

            Find.WindowStack.Add(new Dialog_MessageBox(sb.ToString()));
            return path;
        }
    }
}
