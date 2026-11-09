using System;
using System.Collections.Generic;
using ModlangCompanion;

namespace ModlangCompanion.Tests
{
    // 설정 창 배치(탭·카드 줄 바꿈·버튼 흐름·스크롤 판정) 순수 계산 시험.
    internal static class LayoutTests
    {
        public static void Run()
        {
            // 카드 3장, 최소 190·간격 12 → 한 줄에 필요한 폭 594.
            Program.EqI("layout.cols.wide", 3, SettingsLayout.CardColumns(864f, 3));
            Program.EqI("layout.cols.exact", 3, SettingsLayout.CardColumns(594f, 3));
            Program.EqI("layout.cols.justUnder", 1, SettingsLayout.CardColumns(593f, 3));
            Program.EqI("layout.cols.narrow.no2plus1", 1, SettingsLayout.CardColumns(450f, 3));
            Program.EqI("layout.cols.tiny", 1, SettingsLayout.CardColumns(120f, 3));
            Program.EqI("layout.cols.zero", 1, SettingsLayout.CardColumns(0f, 3));
            Program.EqI("layout.cols.nan", 1, SettingsLayout.CardColumns(float.NaN, 3));
            Program.EqI("layout.cols.single", 1, SettingsLayout.CardColumns(2000f, 1));
            // 개인 번역 두 단(최소 300·간격 20 → 620).
            Program.EqI("layout.personal.two", 2, SettingsLayout.CardColumns(620f, 2, SettingsLayout.PersonalColumnMinWidth, SettingsLayout.PersonalColumnGap));
            Program.EqI("layout.personal.one", 1, SettingsLayout.CardColumns(619f, 2, SettingsLayout.PersonalColumnMinWidth, SettingsLayout.PersonalColumnGap));

            Program.True("layout.colw.3", Math.Abs(SettingsLayout.ColumnWidth(612f, 3, 12f) - 196f) < 0.001f);
            Program.True("layout.colw.1", Math.Abs(SettingsLayout.ColumnWidth(400f, 1, 12f) - 400f) < 0.001f);
            Program.True("layout.colw.neg", SettingsLayout.ColumnWidth(10f, 3, 12f) == 0f);

            int c, r;
            SettingsLayout.Slot(2, 3, out c, out r);
            Program.True("layout.slot.wide", c == 2 && r == 0);
            SettingsLayout.Slot(2, 1, out c, out r);
            Program.True("layout.slot.stack", c == 0 && r == 2);

            var rows = SettingsLayout.RowHeights(new List<float> { 80f, 120f, 95f }, 3);
            Program.True("layout.rows.wide", rows.Count == 1 && rows[0] == 120f);
            rows = SettingsLayout.RowHeights(new List<float> { 80f, 120f, 95f }, 1);
            Program.True("layout.rows.stack", rows.Count == 3 && rows[0] == 80f && rows[2] == 95f);
            Program.True("layout.stack.h", Math.Abs(SettingsLayout.StackHeight(rows, 12f) - (295f + 24f)) < 0.001f);
            Program.True("layout.stack.empty", SettingsLayout.StackHeight(new List<float>(), 12f) == 0f);

            var flow = SettingsLayout.FlowRows(new List<float> { 150f, 220f }, 400f, 10f);
            Program.True("layout.flow.oneRow", flow[0] == 0 && flow[1] == 0);
            flow = SettingsLayout.FlowRows(new List<float> { 150f, 220f }, 300f, 10f);
            Program.True("layout.flow.wrap", flow[0] == 0 && flow[1] == 1);
            flow = SettingsLayout.FlowRows(new List<float> { 500f, 100f, 100f }, 300f, 10f);
            Program.True("layout.flow.oversize", flow[0] == 0 && flow[1] == 1 && flow[2] == 1);

            Program.EqI("layout.tab.default", SettingsLayout.TabMain, SettingsLayout.ClampTab(-1));
            Program.EqI("layout.tab.over", SettingsLayout.TabMain, SettingsLayout.ClampTab(7));
            Program.EqI("layout.tab.keep", SettingsLayout.TabSettings, SettingsLayout.ClampTab(2));

            Program.True("layout.scroll.no", !SettingsLayout.NeedsScroll(500f, 500f));
            Program.True("layout.scroll.yes", SettingsLayout.NeedsScroll(501f, 500f));
        }
    }
}
