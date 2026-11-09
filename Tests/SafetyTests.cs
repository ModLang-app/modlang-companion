using System;
using System.Collections.Generic;
using ModlangCompanion;

namespace ModlangCompanion.Tests
{
    // 모드 목록 안전장치(백업 형식·순서 보호·초기화 감지) 순수 로직 시험.
    internal static class SafetyTests
    {
        public static void Run()
        {
            RunBackupFormat();
            RunPrune();
            RunGuard();
            RunResetDetect();
            RunManagers();
        }

        static void RunBackupFormat()
        {
            var t = new DateTime(2026, 11, 7, 15, 30, 12, 123);
            string name = ModListBackupFormat.FileName(t);
            Program.Eq("backup.name", "ModsConfig.modlang-backup-20261107-153012-123.xml", name);
            DateTime back;
            Program.True("backup.name.parse", ModListBackupFormat.TryParseTime(name, out back) && back == t);
            Program.True("backup.name.other", !ModListBackupFormat.IsBackupName("ModsConfig.xml"));

            var mods = new List<string> { "ludeon.rimworld", "Brrainz.Harmony", "a&b.mod", "x--y" };
            string xml = ModListBackupFormat.ToXml("1.6.4871 rev598", mods, new List<string> { "ludeon.rimworld.royalty" }, "sort -- test", t);
            var parsed = ModListBackupFormat.ParseActive(xml);
            Program.EqI("backup.roundtrip.count", 4, parsed.Count);
            Program.Eq("backup.roundtrip.lower", "brrainz.harmony", parsed[1]);
            Program.Eq("backup.roundtrip.amp", "a&b.mod", parsed[2]);
            Program.True("backup.comment.safe", xml.IndexOf("sort -- test") < 0);
            Program.EqI("backup.knownExp", 1, ModListBackupFormat.ParseList(xml, "knownExpansions").Count);

            // 게임이 쓰는 ModsConfig.xml 모양도 읽힌다
            string game = "﻿<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<ModsConfigData>\n  <version>1.6.4871 rev600</version>\n  <activeMods>\n    <li>ludeon.rimworld</li>\n    <li>modlang.companion</li>\n  </activeMods>\n  <knownExpansions>\n    <li>ludeon.rimworld.royalty</li>\n  </knownExpansions>\n</ModsConfigData>";
            var g = ModListBackupFormat.ParseActive(game);
            Program.EqI("backup.gamefile.count", 2, g.Count);
            Program.EqI("backup.empty", 0, ModListBackupFormat.ParseActive("").Count);
        }

        static void RunPrune()
        {
            var names = new List<string>();
            for (int i = 0; i < 8; i++) names.Add(ModListBackupFormat.FileName(new DateTime(2026, 11, 7, 10, 0, i)));
            names.Add("pending-change.txt");
            var drop = ModListBackupFormat.ToPrune(names, 5);
            Program.EqI("prune.count", 3, drop.Count);
            Program.Eq("prune.oldest", names[0], drop[0]);
            Program.True("prune.keeps.newest", !drop.Contains(names[7]));
            Program.EqI("prune.under", 0, ModListBackupFormat.ToPrune(names.GetRange(0, 3), 5).Count);
        }

        static List<ModOrderRule> SynthRules()
        {
            var addon = new ModOrderRule { Id = "modlang.synthaddon" };
            addon.After.Add("Modlang.SynthBase");
            var harmony = new ModOrderRule { Id = "brrainz.harmony" };
            harmony.Before.Add("ludeon.rimworld");
            return new List<ModOrderRule> { addon, harmony, new ModOrderRule { Id = "modlang.synthbase" } };
        }

        static void RunGuard()
        {
            var rules = SynthRules();
            var good = new List<string> { "brrainz.harmony", "ludeon.rimworld", "modlang.synthbase", "modlang.synthaddon" };
            var bad = new List<string> { "brrainz.harmony", "ludeon.rimworld", "modlang.synthaddon", "modlang.synthbase" };
            Program.EqI("guard.good.none", 0, OrderGuard.Find(good, rules).Count);

            var v = OrderGuard.NewViolations(good, bad, rules);
            Program.EqI("guard.bad.one", 1, v.Count);
            Program.Eq("guard.bad.earlier", "modlang.synthbase", v.Count > 0 ? v[0].Earlier : null);
            Program.Eq("guard.bad.later", "modlang.synthaddon", v.Count > 0 ? v[0].Later : null);

            // loadBefore 위반(harmony 가 본편 뒤)
            var bad2 = new List<string> { "ludeon.rimworld", "brrainz.harmony", "modlang.synthbase", "modlang.synthaddon" };
            var v2 = OrderGuard.NewViolations(good, bad2, rules);
            Program.EqI("guard.before.one", 1, v2.Count);
            Program.Eq("guard.before.kind", "loadBefore", v2.Count > 0 ? v2[0].Kind : null);

            // 이미 깨져 있던 규칙은 새 위반으로 치지 않는다
            Program.EqI("guard.preexisting", 0, OrderGuard.NewViolations(bad, bad, rules).Count);

            // 목록에 없는 모드의 규칙은 무시, _steam 접미사 무시
            var partial = new List<string> { "ludeon.rimworld", "modlang.synthaddon_steam" };
            Program.EqI("guard.absent.ignored", 0, OrderGuard.Find(partial, rules).Count);
            var steamBad = new List<string> { "modlang.synthaddon_steam", "modlang.synthbase" };
            Program.EqI("guard.steam.postfix", 1, OrderGuard.Find(steamBad, rules).Count);

            // 자기 자신을 가리키는 규칙·중복 규칙은 한 번만
            var self = new ModOrderRule { Id = "a" };
            self.After.Add("a"); self.After.Add("b"); self.After.Add("B");
            Program.EqI("guard.self.dup", 1, OrderGuard.Find(new List<string> { "a", "b" }, new List<ModOrderRule> { self }).Count);
        }

        static void RunResetDetect()
        {
            Func<string, bool> off = id => id.StartsWith("ludeon.");
            var vanilla = new List<string> { "ludeon.rimworld", "ludeon.rimworld.royalty" };
            var backup = new List<string> { "ludeon.rimworld", "modlang.companion", "modlang.synthbase" };
            Program.True("reset.warn", ResetDetect.ShouldOffer(vanilla, off, backup, true, false, "modlang.companion"));
            Program.True("reset.marker", ResetDetect.ShouldOffer(vanilla, off, backup, false, true, "modlang.companion"));
            Program.True("reset.nosignal", !ResetDetect.ShouldOffer(vanilla, off, backup, false, false, "modlang.companion"));
            Program.True("reset.modsleft", !ResetDetect.ShouldOffer(backup, off, backup, true, true, "modlang.companion"));
            Program.True("reset.backupvanilla", !ResetDetect.ShouldOffer(vanilla, off, new List<string> { "ludeon.rimworld", "modlang.companion" }, true, true, "modlang.companion"));
            Program.True("reset.selfonly", ResetDetect.ShouldOffer(new List<string> { "ludeon.rimworld", "modlang.companion" }, off, backup, false, true, "modlang.companion"));
            Program.True("reset.nobackup", !ResetDetect.ShouldOffer(vanilla, off, null, true, true, "modlang.companion"));
        }
            // 모드 관리 도구 공존(T-096) — 관리 도구가 켜져 있으면 목록을 직접 쓰지 않고, 그 도구의 정상 변경을 초기화로 오보하지 않는다.
        static void RunManagers()
        {
            Program.Eq("mgr.detect.mlie", "mlie.modmanager", ModManagers.Detect(new List<string> { "ludeon.rimworld", "Mlie.ModManager" }));
            Program.Eq("mgr.detect.fluffy", "fluffy.modmanager", ModManagers.Detect(new List<string> { "fluffy.modmanager_steam" }));
            Program.True("mgr.detect.none", ModManagers.Detect(new List<string> { "ludeon.rimworld", "brrainz.harmony" }) == null);
            Program.True("mgr.detect.null", ModManagers.Detect(null) == null);
            Program.Eq("mgr.name", "Mod Manager (Continued)", ModManagers.Name("mlie.modmanager"));
            Program.True("mgr.write.free", ModManagers.ShouldWriteList(new List<string> { "ludeon.rimworld", "modlang.companion" }));
            Program.True("mgr.write.blocked", !ModManagers.ShouldWriteList(new List<string> { "ludeon.rimworld", "mlie.modmanager", "modlang.companion" }));

            // 이동 안내: 지금 순서에 차례로 적용하면 제안 순서가 된다(공통 모드 기준). 최소 이동.
            var cur = new List<string> { "a", "b", "c", "d", "e" };
            var prop = new List<string> { "a", "c", "d", "b", "e" };
            var moves = ModManagers.Moves(cur, prop);
            Program.EqI("mgr.moves.count", 1, moves.Count);
            Program.Eq("mgr.moves.id", "b", moves.Count > 0 ? moves[0].Id : null);
            Program.Eq("mgr.moves.after", "d", moves.Count > 0 ? moves[0].After : null);
            Program.Eq("mgr.moves.apply", string.Join(",", prop), string.Join(",", ModManagers.ApplyMoves(cur, moves)));

            var prop2 = new List<string> { "e", "a", "b", "c", "d" };
            var m2 = ModManagers.Moves(cur, prop2);
            Program.EqI("mgr.moves.top.count", 1, m2.Count);
            Program.True("mgr.moves.top.after", m2.Count == 1 && m2[0].After == null);
            Program.Eq("mgr.moves.top.apply", string.Join(",", prop2), string.Join(",", ModManagers.ApplyMoves(cur, m2)));

            var rev = new List<string> { "e", "d", "c", "b", "a" };
            var m3 = ModManagers.Moves(cur, rev);
            Program.EqI("mgr.moves.rev.count", 4, m3.Count);
            Program.Eq("mgr.moves.rev.apply", string.Join(",", rev), string.Join(",", ModManagers.ApplyMoves(cur, m3)));
            Program.EqI("mgr.moves.same", 0, ModManagers.Moves(cur, cur).Count);
            // 대소문자·_steam 차이는 같은 모드, 한쪽에만 있는 모드는 무시
            Program.EqI("mgr.moves.norm", 0, ModManagers.Moves(new List<string> { "A", "x.y_steam", "only.cur" }, new List<string> { "a", "new.one", "X.Y" }).Count);

            // 감시자: 표식만 있고(게임 경고 없음) 관리 도구가 백업이나 지금 목록에 있으면 되돌리기를 권하지 않는다 — 관리 도구의 「빈 목록으로」일 수 있다.
            Func<string, bool> off = id => id.StartsWith("ludeon.");
            var vanilla = new List<string> { "ludeon.rimworld" };
            var withMgr = new List<string> { "ludeon.rimworld", "brrainz.harmony", "mlie.modmanager", "modlang.companion", "some.mod" };
            Program.True("mgr.reset.marker.backup", !ResetDetect.ShouldOffer(vanilla, off, withMgr, false, true, "modlang.companion"));
            Program.True("mgr.reset.marker.current", !ResetDetect.ShouldOffer(new List<string> { "ludeon.rimworld", "modlang.companion" }, off,
                new List<string> { "ludeon.rimworld", "fluffy.modmanager", "x.y" }, false, true, "modlang.companion"));
            // 게임이 직접 초기화했다고 남겼으면 관리 도구가 있어도 권한다
            Program.True("mgr.reset.gamesaid", ResetDetect.ShouldOffer(vanilla, off, withMgr, true, false, "modlang.companion"));
        }
    }
}
