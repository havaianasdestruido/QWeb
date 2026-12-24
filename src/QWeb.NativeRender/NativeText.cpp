#include <windows.h>
#include <algorithm>
#include <cmath>
#include <cwchar>

struct QWebTextRun
{
    const wchar_t* text;
    HFONT font;
    int color;
    int x;
    int y;
    int width;
    int height;
    int underline;
    int strike;
    int selectedStart;
    int selectedLength;
};

extern "C" __declspec(dllexport) void __cdecl QWebDrawTextRuns(
    HDC dc, const QWebTextRun* runs, int count)
{
    if (dc == nullptr || runs == nullptr || count <= 0) return;
    const int previousMode = SetBkMode(dc, TRANSPARENT);
    for (int i = 0; i < count; ++i)
    {
        const QWebTextRun& run = runs[i];
        if (run.text == nullptr || run.font == nullptr) continue;
        const int length = static_cast<int>(wcslen(run.text));
        if (length == 0) continue;

        const int saved = SaveDC(dc);
        IntersectClipRect(dc, run.x, run.y, run.x + run.width, run.y + run.height);
        HGDIOBJ oldFont = SelectObject(dc, run.font);
        TEXTMETRICW metrics{};
        GetTextMetricsW(dc, &metrics);
        SetTextColor(dc, RGB((run.color >> 16) & 0xff, (run.color >> 8) & 0xff, run.color & 0xff));
        TextOutW(dc, run.x, run.y, run.text, length);

        const int start = (run.selectedLength > 0) ? (run.selectedStart < 0 ? 0 : run.selectedStart) : -1;
        const int selectedLength = start < 0 ? 0 : (std::min)(run.selectedLength, length - start);
        if (selectedLength > 0)
        {
            SIZE before{}, selected{};
            GetTextExtentPoint32W(dc, run.text, start, &before);
            GetTextExtentPoint32W(dc, run.text + start, selectedLength, &selected);
            RECT highlight{ run.x + before.cx, run.y, run.x + before.cx + selected.cx, run.y + run.height };
            const COLORREF previousBackground = SetBkColor(dc, GetSysColor(COLOR_HIGHLIGHT));
            SetTextColor(dc, GetSysColor(COLOR_HIGHLIGHTTEXT));
            ExtTextOutW(dc, highlight.left, run.y, ETO_OPAQUE, &highlight,
                run.text + start, selectedLength, nullptr);
            SetBkColor(dc, previousBackground);
            SetTextColor(dc, GetSysColor(COLOR_HIGHLIGHTTEXT));
            TextOutW(dc, highlight.left, run.y, run.text + start, selectedLength);
        }

        const int decorationWidth = (std::min)(run.width, (std::max)(1, static_cast<int>(std::ceil(metrics.tmAveCharWidth * length))));
        if (run.underline || run.strike)
        {
            HPEN pen = CreatePen(PS_SOLID, (std::max)(1, static_cast<int>(metrics.tmHeight / 14)),
                RGB((run.color >> 16) & 0xff, (run.color >> 8) & 0xff, run.color & 0xff));
            HGDIOBJ oldPen = SelectObject(dc, pen);
            if (run.underline)
            {
                const int y = run.y + metrics.tmAscent + (std::max)(1, static_cast<int>(metrics.tmHeight / 14));
                MoveToEx(dc, run.x, y, nullptr);
                LineTo(dc, run.x + decorationWidth, y);
            }
            if (run.strike)
            {
                const int y = run.y + (std::max)(1, static_cast<int>(metrics.tmAscent * 2 / 3));
                MoveToEx(dc, run.x, y, nullptr);
                LineTo(dc, run.x + decorationWidth, y);
            }
            SelectObject(dc, oldPen);
            DeleteObject(pen);
        }
        SelectObject(dc, oldFont);
        RestoreDC(dc, saved);
    }
    SetBkMode(dc, previousMode);
}
