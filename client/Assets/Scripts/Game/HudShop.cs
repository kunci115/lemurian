using Lemurian.Net;
using UnityEngine;

namespace Lemurian
{
    /// The trader window: a list of what the trader sells with prices (click Buy), your kepeng, and a note that clicking
    /// an item in your open bag sells it (Shift: the whole stack).
    public static partial class Hud
    {
        static Vector2 _shopScroll;

        static void ShopPanel(GameBootstrap g)
        {
            var s = g.S;
            if (!s.ShopOpen) return;
            var r = new Rect(14, 128, 430, 470);
            _panels.Add(r);
            Frame(r, Panel, Edge, 2f);
            string who = "Trader";
            foreach (var kv in g.Ents) if (kv.Key == 3000000u + s.ShopNpc) who = kv.Value.Name;
            Text(new Rect(r.x + 16, r.y + 10, 300, 24), who, 18, GoldText, TextAnchor.UpperLeft, true);
            Text(new Rect(r.xMax - 190, r.y + 12, 172, 22), s.Kepeng + " kepeng", 16, new Color(1f, 0.92f, 0.5f), TextAnchor.UpperRight, true);
            Text(new Rect(r.x + 16, r.y + 38, r.width - 32, 34), "Click an item in your bag to sell it (Shift: the whole stack). Bags open with [I].", 11, Dim, TextAnchor.UpperLeft, false, true);
            var view = new Rect(r.x + 8, r.y + 76, r.width - 16, r.height - 88);
            float rowH = 54f;
            var content = new Rect(0, 0, view.width - 18, Mathf.Max(view.height, s.Shop.Count * rowH));
            _shopScroll = GUI.BeginScrollView(view, _shopScroll, content);
            float y = 0;
            foreach (var e in s.Shop)
            {
                var it = e.Info;
                bool bag = it.Id > 9600 && it.Id <= 9604; int bagNo = (int)it.Id - 9600 + 1;
                bool owned = bag && bagNo <= s.Bags, notNext = bag && !owned && bagNo != s.Bags + 1;
                bool afford = s.Kepeng >= e.Price;
                bool canUse = bag || it.Usable || it.Slot == 255 || Usable(g, it);
                var row = new Rect(0, y, content.width, rowH - 3);
                var mp = Event.current.mousePosition - new Vector2(view.x, view.y) + _shopScroll;
                if (row.Contains(mp)) Fill(row, new Color(1f, 1f, 1f, 0.06f));
                var col = ItemColor(it); Fill(new Rect(4, y + 4, 40, 40), new Color(col.r * 0.25f, col.g * 0.25f, col.b * 0.25f, 0.9f)); Fill(new Rect(4, y + 4, 40, 2), col);
                GUI.DrawTexture(new Rect(6, y + 6, 36, 36), ItemIcons.For(it));
                Text(new Rect(48, y + 3, 230, 20), it.Name, 14, canUse ? GoldText : new Color(1f, 0.55f, 0.45f), TextAnchor.UpperLeft, true);
                string line = bag ? (owned ? "owned" : notNext ? "buy the earlier bags first" : "25 more slots") : it.Usable ? it.Desc : (it.Slot != 255 ? SlotLabel(it.Slot) + "   " + Stats(it) + (it.Level > s.Me.Level ? "   needs Lv " + it.Level : "") : it.Desc);
                Text(new Rect(48, y + 23, 250, 18), line, 11, Dim, TextAnchor.UpperLeft, false, false, true);
                Text(new Rect(content.width - 190, y + 6, 86, 22), e.Price + " k", 14, afford ? new Color(1f, 0.92f, 0.5f) : new Color(1f, 0.5f, 0.4f), TextAnchor.UpperRight, true);
                if (!owned && !notNext)
                {
                    if (GUI.Button(new Rect(content.width - 96, y + 6, 60, 30), "Buy", _btnS ?? GUI.skin.button) && afford) g.Buy(it.Id, 1);
                    if (it.Usable && GUI.Button(new Rect(content.width - 34, y + 6, 32, 30), "x5", _btnS ?? GUI.skin.button) && s.Kepeng >= e.Price * 5ul) g.Buy(it.Id, 5);
                }
                Fill(new Rect(4, y + rowH - 2, content.width - 8, 1f), new Color(1f, 1f, 1f, 0.08f));
                y += rowH;
            }
            GUI.EndScrollView();
            if (GUI.Button(new Rect(r.xMax - 32, r.y + 6, 24, 24), "x", _btnS ?? GUI.skin.button)) g.CloseShop();
        }
    }
}
