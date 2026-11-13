using System.Collections.Generic;
using ModlangCompanion;

namespace ModlangCompanion.Tests
{
    // pipeline T-123(오너 2026-11-14 맥 실게임 시험) — 점검 창: 본편·DLC 는 공식 한국어, modLang 자체는 따로,
    // 확인할 것이 먼저 오는 묶음·요약 수. 정렬: modLang 모드는 서버에 보내지 않고 대상 모드 뒤(동반 모드는 맨 끝)에 둔다.
    internal static class CheckViewTests
    {
        static Dictionary<string, string> It(string pid, string korean, string name = null, string slug = null)
        {
            var d = new Dictionary<string, string> { { "package_id", pid }, { "korean", korean }, { "permission", "unknown" } };
            if (name != null) d["name"] = name;
            if (slug != null) d["slug"] = slug;
            return d;
        }

        public static void Run()
        {
            RunOwnAndOfficial();
            RunBuild();
            RunPlaceOwn();
        }

        static void RunOwnAndOfficial()
        {
            Program.True("own.companion", OwnMods.IsOwn("modlang.companion"));
            Program.True("own.pack", OwnMods.IsOwn("modlang.koreanpack"));
            Program.True("own.personal", OwnMods.IsOwn("modlang.personal.erin.vte"));
            Program.True("own.compat", OwnMods.IsOwn("modlang.compatpatches"));
            Program.True("own.case", OwnMods.IsOwn("ModLang.KoreanPack"));
            Program.True("own.steam", OwnMods.IsOwn("modlang.companion_steam"));
            Program.True("own.compat17", OwnMods.IsOwn("modlang.compat17"));
            Program.True("own.not.other", !OwnMods.IsOwn("modlangx.thing"));
            Program.True("own.not.synth", !OwnMods.IsOwn("modlang.synthbase"));   // 자가 시험 합성 모드는 보통 모드(정렬 안전장치 시험)
            Program.True("own.not.probe", !OwnMods.IsOwn("modlang.loadprobe"));
            Program.True("own.not.personal.empty", !OwnMods.IsOwn("modlang.personal."));
            Program.True("own.not.null", !OwnMods.IsOwn(null));
            Program.True("own.not.ludeon", !OwnMods.IsOwn("ludeon.rimworld"));

            Program.True("official.core", OwnMods.IsOfficial("ludeon.rimworld"));
            Program.True("official.royalty", OwnMods.IsOfficial("Ludeon.RimWorld.Royalty"));
            Program.True("official.odyssey", OwnMods.IsOfficial("ludeon.rimworld.odyssey"));
            Program.True("official.future.dlc", OwnMods.IsOfficial("ludeon.rimworld.newdlc"));
            Program.True("official.not.fake", !OwnMods.IsOfficial("ludeon.rimworldmod"));
            Program.True("official.not.other", !OwnMods.IsOfficial("brrainz.harmony"));

            var ext = OwnMods.External(new List<string> { "brrainz.harmony", "modlang.companion", "ludeon.rimworld", "modlang.koreanpack", "a.mod", "modlang.personal.a.mod" });
            Program.Eq("own.external", "brrainz.harmony,ludeon.rimworld,a.mod", string.Join(",", ext));
            Program.EqI("own.external.null", 0, OwnMods.External(null).Count);
        }

        static void RunBuild()
        {
            // 오너 맥 상황 축소판: 본편·DLC 가 「사전에 없음」으로 오던 응답 + 우리 모드 + 여러 상태.
            var items = new List<Dictionary<string, string>>
            {
                It("brrainz.harmony", "unknown"),
                It("ludeon.rimworld", "unknown"),
                It("ludeon.rimworld.royalty", "unknown"),
                It("ludeon.rimworld.biotech", "unknown"),
                It("modlang.companion", "unknown"),           // 옛 판은 우리 모드도 보냈다 — 목록에서 빠져야 한다
                It("modlang.koreanpack", "unknown"),
                It("z.packed", "published", "Zeta Packed", "z_packed"),
                It("a.notinpack", "published", "Alpha New", "a_notinpack"),
                It("m.builtin", "builtin", "Mu Builtin", "m_builtin"),
                It("e.external", "external", "Epsilon External", "e_external"),
                It("n.notext", "notext", "Nu NoText", "n_notext"),
                It("f.forbidden", "forbidden", "Foxtrot Forbidden", "f_forbidden"),
                It("p.personalon", "forbidden", "Papa PersonalOn", "p_personalon"),
                It("q.pending", "pending", "Quebec Pending", "q_pending"),
                It("o.notice", "notice", "Oscar Notice", "o_notice"),
                It("u.unchecked", "unchecked", "Uniform Unchecked", "u_unchecked"),
                It("x.unknown", "unknown"),
                It("Z.Packed", "published", "dup"),                 // 대소문자만 다른 중복은 한 번만
            };
            items[11]["withheld_reason"] = "license"; // f.forbidden
            var pack = new List<string> { "Z.Packed", "gone.mod" };
            var personal = new List<string> { "p.personalon" };
            var own = new List<KeyValuePair<string, string>>
            {
                new KeyValuePair<string, string>("modlang.personal.p.personalon", "[개인용] Papa"),
                new KeyValuePair<string, string>("modlang.koreanpack", "modLang Korean Pack"),
                new KeyValuePair<string, string>("modlang.companion", "modLang Companion 2.1.0"),
            };

            var s = CheckView.Build(items, pack, personal, own);

            // 요약 수
            Program.EqI("view.count.todo", 6, s.Count(CheckGroup.Todo));          // a.notinpack·f·q·o·u·x
            Program.EqI("view.count.translated", 6, s.Count(CheckGroup.Translated)); // z·m·e·n·p(personal on)·harmony(글 없는 라이브러리)
            Program.EqI("view.count.official", 3, s.Count(CheckGroup.Official));
            Program.EqI("view.count.modlang", 3, s.Count(CheckGroup.Modlang));
            Program.EqI("view.count.total", 18, s.Total);
            Program.True("view.default.todo", s.DefaultTab == CheckGroup.Todo);

            // 본편·DLC: 사전에 없음이 아니라 공식, 공식 순서대로
            var off = s.Rows(CheckGroup.Official);
            Program.Eq("view.official.order", "ludeon.rimworld,ludeon.rimworld.royalty,ludeon.rimworld.biotech", Pids(off));
            Program.True("view.official.kind", off.TrueForAll(r => r.Kind == "official"));

            // 확인할 것: 할 수 있는 일이 먼저(받기 → 개인 번역 → 원작자 대기 → 번역 전 → 확인 전 → 사전에 없음)
            var todo = s.Rows(CheckGroup.Todo);
            Program.Eq("view.todo.order", "a.notinpack,f.forbidden,o.notice,q.pending,u.unchecked,x.unknown", Pids(todo));
            Program.Eq("view.todo.kind.get", "get", todo[0].Kind);
            Program.Eq("view.todo.kind.personal", "personal_only", todo[1].Kind);
            Program.Eq("view.todo.kind.unknown", "unknown", todo[5].Kind);
            Program.Eq("view.todo.reason", "license", todo[1].Reason);
            Program.Eq("view.todo.slug", "a_notinpack", todo[0].Slug);
            Program.Eq("view.todo.name.fallback", "x.unknown", todo[5].Name);

            // 번역 있음: 설치된 팩 → 개인 번역 켬 → 모드에 포함 → 번역 모드 → 번역할 글 없음
            var tr = s.Rows(CheckGroup.Translated);
            Program.Eq("view.tr.order", "z.packed,p.personalon,m.builtin,e.external,brrainz.harmony,n.notext", Pids(tr));
            Program.Eq("view.tr.kind.pack", "pack", tr[0].Kind);
            Program.Eq("view.tr.kind.personal", "personal_on", tr[1].Kind);

            // modLang: 동반 모드 → 번역팩 → 개인 번역, 서버 응답의 우리 항목은 쓰지 않음(이름은 로컬)
            var ml = s.Rows(CheckGroup.Modlang);
            Program.Eq("view.ml.order", "modlang.companion,modlang.koreanpack,modlang.personal.p.personalon", Pids(ml));
            Program.Eq("view.ml.kind.self", "self", ml[0].Kind);
            Program.Eq("view.ml.kind.pack", "koreanpack", ml[1].Kind);
            Program.Eq("view.ml.kind.personal", "personal", ml[2].Kind);
            Program.Eq("view.ml.name", "modLang Companion 2.1.0", ml[0].Name);

            // 팩이 설치돼 있지 않으면(null) published 는 모두 「받을 수 있음」
            var s2 = CheckView.Build(new List<Dictionary<string, string>> { It("z.packed", "published", "Z") }, null, null, null);
            Program.EqI("view.nopack.todo", 1, s2.Count(CheckGroup.Todo));
            Program.Eq("view.nopack.kind", "get", s2.Rows(CheckGroup.Todo)[0].Kind);

            // 확인할 것이 없으면 기본 탭은 번역 있음, 빈 응답도 안전
            var s3 = CheckView.Build(new List<Dictionary<string, string>> { It("m.builtin", "builtin"), It("ludeon.rimworld", "unknown") }, null, null, null);
            Program.True("view.default.translated", s3.DefaultTab == CheckGroup.Translated);
            var s4 = CheckView.Build(null, null, null, null);
            Program.EqI("view.empty.total", 0, s4.Total);
            Program.True("view.empty.default", s4.DefaultTab == CheckGroup.Todo);
            // 번역도 없고 본편만 있으면 본편 탭
            var s5 = CheckView.Build(new List<Dictionary<string, string>> { It("ludeon.rimworld", "unknown") }, null, null, null);
            Program.True("view.default.official", s5.DefaultTab == CheckGroup.Official);
        }

        static void RunPlaceOwn()
        {
            var after = new Dictionary<string, List<string>>
            {
                { "modlang.personal.a", new List<string> { "a" } },
                { "modlang.koreanpack", new List<string> { "a", "b", "c" } },
                { "modlang.companion", new List<string>() },
                { "modlang.compatpatches", new List<string> { "not.active" } },
            };

            // 서버는 우리 모드를 모른다(보내지 않음). 팩은 대상 뒤에, 동반 모드는 지금 바로 앞 모드(본편) 뒤에 그대로.
            var current = new List<string> { "brrainz.harmony", "ludeon.rimworld", "modlang.companion", "c", "a", "modlang.personal.a", "b", "modlang.koreanpack" };
            var order = new List<string> { "brrainz.harmony", "ludeon.rimworld", "a", "b", "c" };
            var r = OwnMods.PlaceOwn(order, current, after);
            Program.Eq("place.basic", "brrainz.harmony,ludeon.rimworld,modlang.companion,a,modlang.personal.a,b,c,modlang.koreanpack", string.Join(",", r));

            // 지금 순서에서 번역팩끼리의 앞뒤(어느 번역이 이기는지)는 지킨다 — 번역팩이 개인 번역보다 앞이면 그대로.
            var cur2 = new List<string> { "a", "b", "modlang.koreanpack", "modlang.personal.a" };
            var r2 = OwnMods.PlaceOwn(new List<string> { "b", "a" }, cur2, after);
            Program.Eq("place.keep.relative", "b,a,modlang.koreanpack,modlang.personal.a", string.Join(",", r2));

            // 대상이 목록에 없는 우리 모드는 끝, 서버 순서에 우리 모드가 섞여 와도 다시 놓는다(동반 모드는 지금 앞 모드 a 뒤),
            // 서버 순서에 빠진 활성 모드는 뒤에, 비활성 모드는 버린다.
            var cur3 = new List<string> { "modlang.compatpatches", "x", "a", "modlang.companion", "y" };
            var r3 = OwnMods.PlaceOwn(new List<string> { "modlang.companion", "a", "x", "gone" }, cur3, after);
            Program.Eq("place.no.target", "a,modlang.companion,x,y,modlang.compatpatches", string.Join(",", r3));

            // 규칙 사전에 없는 우리 모드(대상 모름)도 끝, 대소문자·_steam 은 같게 본다
            var cur4 = new List<string> { "modlang.personal.q", "q.mod", "z" };
            var r4 = OwnMods.PlaceOwn(new List<string> { "Q.Mod", "z" }, cur4,
                new Dictionary<string, List<string>> { { "modlang.personal.q", new List<string> { "Q.Mod_steam" } } });
            Program.Eq("place.norm", "q.mod,modlang.personal.q,z", string.Join(",", r4));

            // 결과는 우리 모드의 loadAfter 를 깨지 않는다(OrderGuard 가 적용을 거부하지 않음)
            var rules = new List<ModOrderRule>();
            foreach (var kv in after) { var mr = new ModOrderRule { Id = kv.Key }; mr.After.AddRange(kv.Value); rules.Add(mr); }
            Program.EqI("place.guard.clean", 0, OrderGuard.Find(r, rules).Count);
            Program.EqI("place.null", 0, OwnMods.PlaceOwn(null, null, null).Count);

            // 동반 모드가 맨 앞이면 맨 앞 그대로, 지금 순서 그대로인 제안은 아무것도 옮기지 않는다(자가 시험 sort_apply_ok 와 같은 경우)
            var cur5 = new List<string> { "modlang.companion", "ludeon.rimworld", "a" };
            Program.Eq("place.self.first", "modlang.companion,ludeon.rimworld,a", string.Join(",", OwnMods.PlaceOwn(new List<string> { "ludeon.rimworld", "a" }, cur5, after)));
            var cur6 = new List<string> { "ludeon.rimworld", "modlang.companion", "modlang.synthbase", "modlang.synthaddon" };
            Program.Eq("place.identity", string.Join(",", cur6), string.Join(",", OwnMods.PlaceOwn(cur6, cur6, after)));
        }

        static string Pids(List<CheckRow> rows)
        {
            var l = new List<string>();
            foreach (var r in rows) l.Add(r.PackageId);
            return string.Join(",", l);
        }
    }
}
