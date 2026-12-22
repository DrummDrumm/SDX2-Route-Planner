using System;

namespace SDX2_RoutePlanner;

/// <summary>A list longer than its room, cut into pages.</summary>
public static class ListPages
{
    /// <summary>
    /// The items on a page: with room for them all, all of them (Pages 1); otherwise one row is kept for the page buttons.
    /// A page past the last one (the list got shorter) is the last.
    /// </summary>
    public static (int First, int Count, int Page, int Pages) Of(int items, int rows, int page)
    {
        if (items <= rows) return (0, items, 0, 1);
        int per = Math.Max(1, rows - 1), pages = (items + per - 1) / per;
        page = Math.Max(0, Math.Min(pages - 1, page));
        return (page * per, Math.Min(per, items - page * per), page, pages);
    }
}
