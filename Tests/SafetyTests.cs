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
    }
}
