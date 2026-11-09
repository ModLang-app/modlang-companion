using System;
using System.Collections.Generic;

namespace ModlangCompanion
{
    /// 설정 창 배치 계산(순수 — Unity·게임 없이 시험한다). 그리는 쪽은 ModlangCompanion·PersonalSettingsUi.
    public static class SettingsLayout
    {
        // 탭 순서. 저장하지 않고 이 실행 동안만 기억한다(기본 주요 기능).
        public const int TabMain = 0;
        public const int TabPersonal = 1;
        public const int TabSettings = 2;
        public const int TabCount = 3;

        // 큰 카드: 한 장이 이 폭보다 좁아지면 나란히 두지 않고 세로로 쌓는다.
        public const float CardMinWidth = 190f;
        public const float CardGap = 12f;

        // 개인 번역 탭 두 단: 한 단이 이 폭보다 좁으면 한 단으로.
        public const float PersonalColumnMinWidth = 300f;
        public const float PersonalColumnGap = 20f;

        /// 저장된 탭 번호를 범위 안으로. 이상한 값이면 주요 기능.
        public static int ClampTab(int tab)
        {
            return tab >= 0 && tab < TabCount ? tab : TabMain;
        }

        /// count 장을 width 안에 놓을 열 수. 전부 한 줄에 들어가면 count, 아니면 1(세로로 쌓기).
        /// 2+1 처럼 한 장만 아래로 떨어지는 어중간한 배치는 만들지 않는다.
        public static int CardColumns(float width, int count, float minWidth = CardMinWidth, float gap = CardGap)
        {
            if (count <= 1) return 1;
            if (float.IsNaN(width) || width <= 0f) return 1;
            float need = count * minWidth + (count - 1) * gap;
            return width + 0.01f >= need ? count : 1;
        }

        /// cols 열일 때 한 장의 폭(사이 간격을 뺀 균등 분할). 0 미만이 되지 않는다.
        public static float ColumnWidth(float width, int cols, float gap = CardGap)
        {
            if (cols < 1) cols = 1;
            float w = (width - (cols - 1) * gap) / cols;
            return w > 0f ? w : 0f;
        }

        /// i 번째 칸의 (열, 행).
        public static void Slot(int index, int cols, out int col, out int row)
        {
            if (cols < 1) cols = 1;
            col = index % cols;
            row = index / cols;
        }

        /// 칸마다 잰 내용 높이 → 줄마다 가장 큰 높이(같은 줄 카드는 높이를 맞춘다).
        public static List<float> RowHeights(IList<float> heights, int cols)
        {
            if (cols < 1) cols = 1;
            var rows = new List<float>();
            if (heights == null) return rows;
            for (int i = 0; i < heights.Count; i++)
            {
                int r = i / cols;
                float h = Math.Max(0f, heights[i]);
                if (r >= rows.Count) rows.Add(h);
                else if (h > rows[r]) rows[r] = h;
            }
            return rows;
        }

        /// 줄 높이들을 gap 간격으로 쌓은 전체 높이.
        public static float StackHeight(IList<float> rowHeights, float gap = CardGap)
        {
            if (rowHeights == null || rowHeights.Count == 0) return 0f;
            float sum = 0f;
            for (int i = 0; i < rowHeights.Count; i++) sum += rowHeights[i];
            return sum + (rowHeights.Count - 1) * gap;
        }

        /// 작은 버튼 줄 바꿈: 각 버튼이 몇 번째 줄에 가는지. maxWidth 보다 넓은 버튼은 혼자 한 줄(그리는 쪽이 폭을 줄인다).
        public static int[] FlowRows(IList<float> widths, float maxWidth, float gap)
        {
            if (widths == null) return new int[0];
            var rows = new int[widths.Count];
            int row = 0;
            float x = 0f;
            for (int i = 0; i < widths.Count; i++)
            {
                float w = Math.Max(0f, widths[i]);
                if (x > 0f && x + gap + w > maxWidth + 0.01f)
                {
                    row++;
                    x = 0f;
                }
                if (x > 0f) x += gap;
                x += w;
                rows[i] = row;
            }
            return rows;
        }

        /// 내용이 보이는 높이보다 길 때만 스크롤.
        public static bool NeedsScroll(float contentHeight, float viewHeight)
        {
            return contentHeight > viewHeight + 0.5f;
        }
    }
}
