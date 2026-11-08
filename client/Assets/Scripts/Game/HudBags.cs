using Lemurian.Net;
using System.Text;
using UnityEngine;

namespace Lemurian
{
    /// Bags: five bag buttons (bottom right), one bag window per owned bag with 25 slots (5 x 5), tooltips,
    /// click or right-click to use a potion or equip gear. Bags 2 to 5 are bought from traders (locked until then).
    public static partial class Hud
    {
        const int BagCols = 5, BagCell = 52, BagGap = 3;
        static readonly int[] BagPrice = { 0, 150, 600, 2000, 6000 };
        static readonly System.Collections.Generic.List<Rect> _panels = new System.Collections.Generic.List<Rect>();
        static int _tipItem = -1; static Vector2 _tipAt;
        // Drop targets as they were drawn last frame: the equipment rows, and each open bag window.
        static readonly Rect[] _equipDrop = new Rect[11];
        static readonly bool[] _equipLive = new bool[11];
        static readonly System.Collections.Generic.List<Rect> _bagDrop = new System.Collections.Generic.List<Rect>();
        struct BagSlotRect { public Rect R; public int Index; };
        static readonly System.Collections.Generic.List<BagSlotRect> _bagCells = new System.Collections.Generic.List<BagSlotRect>();

        /// Which equipment slot an item kind may go into. Pieces 0..6 have one home; a ring fits either ring
        /// slot and an amulet either amulet slot. The server still chooses the exact free slot.
        public static bool ItemFitsSlot(byte itemSlot, int equipSlot)
        {
            if (equipSlot < 0 || equipSlot > 10) return false;
            if (itemSlot <= 6) return itemSlot == equipSlot;
            if (itemSlot == 7) return equipSlot == 7 || equipSlot == 8;
            if (itemSlot == 9) return equipSlot == 9 || equipSlot == 10;
            return false;
        }

        static bool DragActive(GameState s) { return s != null && (s.DragBag >= 0 || s.DragSlot >= 0); }

        /// Development only: LEMURIAN_DRAG="bag,3" or "slot,2" holds a drag open so a screenshot can check the
        /// ghost and the highlighted targets. Play never sets it.
        static void DevDrag(GameState s)
        {
            var v = System.Environment.GetEnvironmentVariable("LEMURIAN_DRAG");
            if (string.IsNullOrEmpty(v)) return;
            var p = v.Split(',');
            int idx;
            if (p.Length != 2 || !int.TryParse(p[1], out idx)) return;
            if (p[0] == "bag" && s.Items.Count > 0) { s.DragBag = Mathf.Clamp(idx, 0, s.Items.Count - 1); s.DragSlot = -1; s.DragSkill = 0; }
            else if (p[0] == "slot") { s.DragSlot = Mathf.Clamp(idx, 0, s.Equipped.Length - 1); s.DragBag = -1; s.DragSkill = 0; }
            else if (p[0] == "skill" && idx > 0) { s.DragSkill = (ushort)idx; s.DragBag = -1; s.DragSlot = -1; }
        }

        /// The piece under the cursor while a drag is running, for the ghost icon.
        static bool DragItem(GameState s, out ItemInfo it)
        {
            it = default(ItemInfo);
            if (s.DragBag >= 0 && s.DragBag < s.Items.Count) { it = s.Items[s.DragBag]; return true; }
            if (s.DragSlot >= 0 && s.DragSlot < s.Equipped.Length)
            {
                uint uid = s.Equipped[s.DragSlot];
                if (uid != 0) foreach (var x in s.Items) if (x.Uid == uid) { it = x; return true; }
            }
            return false;
        }

        static void Outline(Rect r, Color c, float b = 1.5f)
        {
            Fill(new Rect(r.x, r.y, r.width, b), c);
            Fill(new Rect(r.x, r.yMax - b, r.width, b), c);
            Fill(new Rect(r.x, r.y, b, r.height), c);
            Fill(new Rect(r.xMax - b, r.y, b, r.height), c);
        }

        /// Resolve a drag on the frame the mouse comes up. A bag piece dropped on its row equips; a worn piece
        /// dropped on any open bag window comes off. Anything else, including an incompatible row, cancels.
        static void ResolveDrag(GameBootstrap g)
        {
            var s = g.S;
            if (!DragActive(s)) return;
            var ev = Event.current;
            if (ev == null) return;
            if (ev.type != EventType.MouseUp)
            {
                // A release outside the window can lose the MouseUp event; do not leave the ghost stuck.
                if (ev.type != EventType.MouseDown && !Input.GetMouseButton(0)) { s.DragBag = -1; s.DragSlot = -1; }
                return;
            }
            var m = Mouse();
            if (s.DragBag >= 0)
            {
                bool handled = false;
                // Gear may also go straight onto its row in the equipment sheet.
                if (s.DragBag < s.Items.Count && s.ShowEquipment && !s.ShopOpen)
                {
                    var it = s.Items[s.DragBag];
                    if (!IsWorn(s, it.Uid) && it.Slot != 255 && !it.Usable)
                        for (int slot = 0; slot < _equipLive.Length; slot++)
                        {
                            if (!_equipLive[slot] || !_equipDrop[slot].Contains(m)) continue;
                            if (!ItemFitsSlot(it.Slot, slot)) s.AddLog("That piece does not go there.", 3);
                            else if (!Usable(g, it)) s.AddLog(it.Level > s.Me.Level ? it.Name + " needs level " + it.Level + "." : "Your class cannot wear " + it.Name + ".", 3);
                            else g.EquipItem(it.Uid);
                            handled = true;
                            break;
                        }
                }
                // Dropping on your own side of an open trade offers the piece; the server checks it is not worn,
                // not a quest item and not already on the table.
                if (!handled && s.DragBag < s.Items.Count && TradeDropAt(s, m))
                {
                    var it = s.Items[s.DragBag];
                    if (IsWorn(s, it.Uid)) s.AddLog("Take " + it.Name + " off first.", 4);
                    else if (it.QuestItem) s.AddLog(it.Name + " cannot be traded.", 4);
                    else g.OfferItem(it.Uid);
                    handled = true;
                }
                // Dropping on another bag cell swaps the two stacks.
                if (!handled)
                    foreach (var c in _bagCells)
                        if (c.Index != s.DragBag && c.R.Contains(m)) { g.MoveItem(s.DragBag, c.Index); break; }
            }
            else if (s.DragSlot >= 0)
            {
                foreach (var br in _bagDrop) if (br.Contains(m)) { g.UnequipSlot((byte)s.DragSlot); break; }
            }
            s.DragBag = -1; s.DragSlot = -1;
        }

        /// The dragged piece or skill follows the cursor above every panel.
        static void DragGhost(GameBootstrap g)
        {
            if (DragActive(g.S)) DragItemGhost(g);
            if (g.S != null && g.S.DragSkill != 0) SkillDragGhost(g.S);
        }

        static void SkillDragGhost(GameState s)
        {
            var m = Mouse();
            var r = new Rect(m.x - 24, m.y - 24, 48, 48);
            Fill(r, new Color(0.02f, 0.03f, 0.05f, 0.72f));
            GUI.DrawTexture(new Rect(r.x + 2, r.y + 2, 44, 44), Icons.For(s.DragSkill));
            Outline(r, new Color(1f, 0.86f, 0.45f, 0.7f), 1f);
        }

        static void DragItemGhost(GameBootstrap g)
        {
            ItemInfo it;
            if (!DragItem(g.S, out it)) return;
            var m = Mouse();
            var r = new Rect(m.x - 24, m.y - 24, 48, 48);
            Fill(r, new Color(0.02f, 0.03f, 0.05f, 0.72f));
            GUI.DrawTexture(new Rect(r.x + 2, r.y + 2, 44, 44), ItemIcons.For(it));
            Outline(r, new Color(1f, 0.86f, 0.45f, 0.7f), 1f);
        }

        /// True when the mouse (screen pixels, y up) is over a bag window or the bag bar: world clicks are ignored there.
        public static bool OverPanel(Vector2 screenMouse)
        {
            var m = new Vector2(screenMouse.x / _scale, (Screen.height - screenMouse.y) / _scale);
            foreach (var r in _panels) if (r.Contains(m)) return true;
            return false;
        }

        static void BeginPanels() { _panels.Clear(); _tipItem = -1; }

        const int AttuneH = 142;
        static bool AttuneShown(GameState s) { return s != null && s.ShopOpen && s.PandeShop && s.Rules != null; }
        static Rect BagRect(int bag, bool attune = false)
        {
            float h = 38 + BagCols * (BagCell + BagGap) + 12 + (attune ? AttuneH : 0);
            float y = 330 - bag * 36 - (attune ? AttuneH : 0);
            return new Rect(_w - 316 - bag * 38, y, BagCols * (BagCell + BagGap) + 22, h);
        }

        static void BagBar(GameBootstrap g)
        {
            var s = g.S;
            float x0 = _w - 14 - 5 * 48;
            var bar = new Rect(x0 - 6, 720 - 66, 5 * 48 + 8, 56);
            _panels.Add(bar);
            Frame(bar, new Color(0.04f, 0.06f, 0.08f, 0.8f), Edge);
            for (int i = 0; i < 5; i++)
            {
                var b = new Rect(x0 + i * 48, 720 - 60, 44, 44);
                bool owned = i < s.Bags, open = s.BagOpen[i];
                Fill(b, open ? new Color(0.35f, 0.28f, 0.1f, 0.95f) : new Color(0.08f, 0.1f, 0.13f, 0.95f));
                var col = owned ? new Color(0.85f, 0.62f, 0.25f) : new Color(0.35f, 0.37f, 0.4f);
                // a little satchel: body, flap and strap
                Fill(new Rect(b.x + 9, b.y + 15, 26, 20), col);
                Fill(new Rect(b.x + 9, b.y + 15, 26, 7), new Color(col.r * 0.7f, col.g * 0.7f, col.b * 0.7f, 1f));
                Fill(new Rect(b.x + 18, b.y + 10, 8, 6), new Color(col.r * 0.8f, col.g * 0.8f, col.b * 0.8f, 1f));
                Fill(new Rect(b.x + 20, b.y + 21, 4, 5), new Color(0.15f, 0.12f, 0.08f, 1f));
                Text(new Rect(b.x, b.y + 28, b.width, 14), owned ? (i + 1).ToString() : "lock", 11, owned ? Color.white : new Color(1f, 1f, 1f, 0.5f), TextAnchor.MiddleCenter, true);
                if (b.Contains(Mouse()) && !owned) { _tipItem = -2 - i; _tipAt = Mouse(); }
                if (GUI.Button(b, GUIContent.none, GUIStyle.none))
                {
                    if (owned) s.BagOpen[i] = !s.BagOpen[i];
                    else s.AddLog("Bag " + (i + 1) + " is sold by traders for " + BagPrice[i] + " kepeng.", 4);
                }
            }
        }

        static void BagWindows(GameBootstrap g)
        {
            var s = g.S;
            _bagDrop.Clear();
            _bagCells.Clear();
            for (int bag = 4; bag >= 0; bag--) if (bag < s.Bags && s.BagOpen[bag]) BagWindow(g, bag);
        }

        static Color ItemColor(ItemInfo it)
        {
            if (it.Usable) return it.Name.StartsWith("HP") ? new Color(0.78f, 0.22f, 0.24f) : it.Name.StartsWith("FP") ? new Color(0.25f, 0.5f, 0.9f) : new Color(0.4f, 0.8f, 0.3f);
            if (it.QuestItem) return new Color(0.4f, 0.75f, 0.95f);
            if (it.Slot == 255) return new Color(0.6f, 0.58f, 0.5f);
            return new Color(0.82f, 0.64f, 0.26f);
        }

        static string ItemGlyph(ItemInfo it)
        {
            if (it.Usable) return it.Name.StartsWith("HP") ? "HP" : it.Name.StartsWith("FP") ? "FP" : "EN";
            if (it.Slot == 255) return it.QuestItem ? "Q" : "Jk";
            switch (it.Slot) { case 0: return "He"; case 1: return "Up"; case 2: return "Lo"; case 3: return "Gl"; case 4: return "Bt"; case 5: return "Wp"; case 6: return "Sh"; case 7: case 8: return "Rg"; default: return "Am"; }
        }

        static void BagWindow(GameBootstrap g, int bag)
        {
            var s = g.S;
            bool attune = bag == 0 && AttuneShown(s);
            var r = BagRect(bag, attune);
            _panels.Add(r);
            _bagDrop.Add(r);
            Frame(r, Panel, Edge, 2f);
            if (s.DragSlot >= 0) Outline(new Rect(r.x - 2, r.y - 2, r.width + 4, r.height + 4), new Color(1f, 0.86f, 0.45f, 0.65f));
            int first = bag * 25, used = Mathf.Clamp(s.Items.Count - first, 0, 25);
            Text(new Rect(r.x + 14, r.y + 8, 200, 24), "Bag " + (bag + 1) + (bag == 0 ? "  [I]" : ""), 17, GoldText, TextAnchor.UpperLeft, true);
            Text(new Rect(r.xMax - 90, r.y + 10, 52, 20), used + "/25", 13, used >= 25 ? new Color(1f, 0.5f, 0.4f) : Dim, TextAnchor.UpperRight);
            if (bag == 0) Text(new Rect(r.x + 104, r.y + 10, 130, 20), s.Kepeng + " kepeng", 13, new Color(1f, 0.92f, 0.5f), TextAnchor.UpperLeft, true);
            if (GUI.Button(new Rect(r.xMax - 32, r.y + 6, 24, 24), "x", _btnS ?? GUI.skin.button)) s.BagOpen[bag] = false;
            float gx = r.x + 11, gy = r.y + 38;
            for (int c = 0; c < 25; c++)
            {
                var cell = new Rect(gx + (c % BagCols) * (BagCell + BagGap), gy + (c / BagCols) * (BagCell + BagGap), BagCell, BagCell);
                Fill(cell, new Color(0.02f, 0.03f, 0.04f, 0.9f));
                Fill(new Rect(cell.x, cell.y, cell.width, 1f), new Color(1f, 1f, 1f, 0.1f));
                int idx = first + c;
                if (idx >= s.Items.Count) continue;
                var it = s.Items[idx];
                _bagCells.Add(new BagSlotRect { R = cell, Index = idx });
                // While a stack is being pulled, another cell glows as the swap target.
                if (s.DragBag >= 0 && s.DragBag != idx && cell.Contains(Mouse()))
                { Fill(cell, new Color(1f, 0.86f, 0.45f, 0.10f)); Outline(cell, new Color(1f, 0.86f, 0.45f, 0.7f)); }
                var col = ItemColor(it);
                Fill(new Rect(cell.x + 2, cell.y + 2, cell.width - 4, cell.height - 4), new Color(col.r * 0.25f, col.g * 0.25f, col.b * 0.25f, 0.9f));
                Fill(new Rect(cell.x + 2, cell.y + 2, cell.width - 4, 2f), new Color(col.r, col.g, col.b, 0.8f));
                GUI.DrawTexture(new Rect(cell.x + 4, cell.y + 4, cell.width - 8, cell.height - 8), ItemIcons.For(it));
                bool worn = IsWorn(s, it.Uid);
                int grade = s.GradeAt(1, idx);
                if (it.Count > 1) Text(new Rect(cell.x, cell.yMax - 17, cell.width - 4, 15), it.Count.ToString(), 12, Color.white, TextAnchor.LowerRight, true);
                if (worn) Text(new Rect(cell.x + 4, cell.y + 3, 20, 12), "E", 11, new Color(0.5f, 1f, 0.6f), TextAnchor.UpperLeft, true);
                if (grade > 0) Text(new Rect(cell.x, cell.y + 3, cell.width - 4, 12), "+" + grade, 11, GradeGold(grade), TextAnchor.UpperRight, true);
                bool picked = attune && s.AttunePlace == 1 && s.AttuneIndex == idx;
                if (picked) { Fill(new Rect(cell.x - 1, cell.y - 1, cell.width + 2, 2f), GradeGold(grade)); Fill(new Rect(cell.x - 1, cell.yMax - 1, cell.width + 2, 2f), GradeGold(grade)); Fill(new Rect(cell.x - 1, cell.y, 2f, cell.height), GradeGold(grade)); Fill(new Rect(cell.xMax - 1, cell.y, 2f, cell.height), GradeGold(grade)); }
                if (cell.Contains(Mouse()) && !DragActive(s)) { _tipItem = idx; _tipAt = Mouse(); Fill(cell, new Color(1f, 1f, 1f, 0.12f)); }
                if (GUI.Button(cell, GUIContent.none, GUIStyle.none))
                {
                    if (s.ShopOpen)
                    {
                        // a Pande's shop turns the bag into a target list: click gear to point the strip at it; Shift still sells
                        if (attune && !Event.current.shift && CanAttuneTarget(it)) { s.AttunePlace = 1; s.AttuneIndex = idx; }
                        else g.SellSlot(idx, Event.current.shift ? it.Count > 99 ? 99 : (int)it.Count : 1);
                    }
                    else if (it.Usable) g.UseBagSlot(idx);
                    else if (it.Slot != 255 && !worn && Usable(g, it)) g.EquipItem(it.Uid);
                }
                // Any stack can be pulled out of the bag: gear can go on its row, anything can swap with another cell.
                if (!s.ShopOpen && Event.current.type == EventType.MouseDown && cell.Contains(Mouse()))
                { s.DragBag = idx; s.DragSlot = -1; }
            }
            if (attune) AttuneStrip(g, new Rect(r.x + 11, gy + BagCols * (BagCell + BagGap) + 6, r.width - 22, AttuneH - 16));
        }

        static bool CanAttuneTarget(ItemInfo it) { return it.Slot != 255 && !it.QuestItem && !it.Usable; }

        static Color GradeGold(int grade) { return grade >= 6 ? new Color(1f, 0.95f, 0.72f) : grade >= 4 ? new Color(1f, 0.82f, 0.38f) : new Color(0.75f, 0.86f, 1f); }

        /// Stats as the piece would show them at a grade: the base number plus the table's percentage, rounded up.
        /// Display only; the server's own total is the one used in combat.
        static string StatsAt(GameState s, ItemInfo it, byte grade)
        {
            var r = s.Rules;
            int pct = r != null && grade < r.Pct.Length ? r.Pct[grade] : 0;
            var sb = new StringBuilder();
            if (it.Hp > 0) sb.Append("+").Append(Up(it.Hp, pct)).Append(" HP  ");
            if (it.Dmg > 0) sb.Append("+").Append(Up(it.Dmg, pct)).Append(" DMG  ");
            if (it.Def > 0) sb.Append("+").Append(Up(it.Def, pct)).Append(" DEF  ");
            if (it.Slot != 255) sb.Append("Lv").Append(it.Level);
            return sb.ToString();
        }
        static int Up(int baseV, int pct) { return baseV <= 0 || pct <= 0 ? baseV : (int)(((long)baseV * (100 + pct) + 99) / 100); }
        static int GradeVal(GameState s, int baseV, byte grade)
        {
            var r = s.Rules;
            int pct = r != null && grade < r.Pct.Length ? r.Pct[grade] : 0;
            return Up(baseV, pct);
        }

        /// Three rows under bag 1 while a Pande's shop is open: the target, what the next attempt costs, and the act.
        static void AttuneStrip(GameBootstrap g, Rect a)
        {
            var s = g.S;
            if (s.Rules == null) return;
            _panels.Add(a);
            Fill(new Rect(a.x, a.y, a.width, 1.5f), new Color(0.85f, 0.68f, 0.28f, 0.6f));
            Text(new Rect(a.x, a.y + 5, a.width, 18), "Pande Mustika", 13, new Color(0.95f, 0.82f, 0.45f), TextAnchor.UpperLeft, true);
            // ---- row 1: what the next note lands on
            bool have; ItemInfo it = s.ItemAt(s.AttunePlace, s.AttuneIndex, out have);
            int wornCount = WornGear(s).Count;
            var prev = new Rect(a.x + 4, a.y + 25, 24, 24); var next = new Rect(a.xMax - 28, a.y + 25, 24, 24);
            if (GUI.Button(prev, "<", _btnS ?? GUI.skin.button)) CycleWorn(s, -1);
            if (GUI.Button(next, ">", _btnS ?? GUI.skin.button)) CycleWorn(s, 1);
            string target = have
                ? (s.AttunePlace == 0 ? SlotLabel(it.Slot) + ": " : "Bag: ") + it.Name + (s.GradeAt(s.AttunePlace, s.AttuneIndex) > 0 ? "  +" + s.GradeAt(s.AttunePlace, s.AttuneIndex) : "")
                : s.AttunePlace == 0 ? "No worn piece chosen" : "Click bag gear to choose it";
            Text(new Rect(a.x + 34, a.y + 27, a.width - 72, 22), target, 12, have ? GradeGold(s.GradeAt(s.AttunePlace, s.AttuneIndex)) : Dim, TextAnchor.MiddleLeft, true, have, true);
            if (wornCount == 0 && s.AttunePlace == 0)
                Text(new Rect(a.x + 34, a.y + 43, a.width - 72, 14), "or click a piece in the bag", 11, new Color(0.5f, 0.54f, 0.56f), TextAnchor.UpperLeft, false, false, true);
            // ---- row 2: the next chance and its price
            byte grade = have ? s.GradeAt(s.AttunePlace, s.AttuneIndex) : (byte)0;
            string cost;
            if (!have) cost = "Choose gear to attune.";
            else if (grade >= 7) cost = "Already +7: every note it can hold is learned.";
            else
            {
                byte nx = (byte)(grade + 1);
                uint need = GameState.AttuneGrains(s.Rules, it, nx), held = s.GrainHeld(), fee = GameState.AttuneFee(s.Rules, it, nx);
                cost = "Next +" + nx + ": " + GameState.AttuneChance(s.Rules, nx) + "%   " + need + " grains (" + held + " owned)   " + fee + " kepeng";
            }
            Text(new Rect(a.x + 4, a.y + 54, a.width - 8, 20), cost, 12, new Color(0.78f, 0.8f, 0.82f), TextAnchor.UpperLeft, false, false, true);
            // ---- row 3: the act, with the reason it is refused
            string why = AttuneReason(s, have, it, grade);
            var b = new Rect(a.x + 4, a.y + 80, 108, 30);
            bool can = why.Length == 0;
            GUI.enabled = can;
            if (GUI.Button(b, "Attune", _btnS ?? GUI.skin.button)) g.Attune();
            GUI.enabled = true;
            Text(new Rect(a.x + 120, a.y + 82, a.width - 124, 30), can ? "The Pande takes the grain." : why, 11, can ? new Color(0.6f, 0.9f, 0.7f) : new Color(1f, 0.62f, 0.45f), TextAnchor.MiddleLeft, false, false, true);
            // the pulse: gold after a held note, a short red flicker when it slips
            if (Time.time - s.AttuneFx < 0.8f) Fill(new Rect(a.x, a.y + 25, a.width, 85), new Color(1f, 0.9f, 0.5f, 0.10f * (1f - (Time.time - s.AttuneFx) / 0.8f)));
            if (Time.time - s.AttuneFailFx < 0.5f) Fill(new Rect(a.x, a.y + 25, a.width, 85), new Color(1f, 0.3f, 0.2f, 0.12f * (1f - (Time.time - s.AttuneFailFx) / 0.5f)));
        }

        static string AttuneReason(GameState s, bool have, ItemInfo it, byte grade)
        {
            if (!have) return "No piece chosen.";
            if (grade >= 7) return "Already +7.";
            if (s.Dead) return "You are dead.";
            if (s.Channeling) return "You are channelling.";
            byte nx = (byte)(grade + 1);
            uint need = GameState.AttuneGrains(s.Rules, it, nx), fee = GameState.AttuneFee(s.Rules, it, nx);
            if (s.GrainHeld() < need) return "Needs " + need + " Mustika Grain.";
            if (s.Kepeng < fee) return "Needs " + fee + " kepeng.";
            return "";
        }

        // ------------------------------------------------------------ Penjaga spirit slot

        /// The medallion's colour by rank: grey asleep, pale blue Mendengar, amber Menetap, gold Bernama.
        static Color SpiritCol(byte rank)
        {
            if (rank >= 5) return new Color(1f, 0.9f, 0.55f);
            if (rank >= 3) return new Color(1f, 0.76f, 0.38f);
            if (rank >= 1) return new Color(0.62f, 0.84f, 1f);
            return new Color(0.5f, 0.52f, 0.55f);
        }

        /// The listening site's name when the client knows this zone's nodes, else the people's own words.
        static string SpiritSite(GameState s)
        {
            var rl = s.SpiritRules;
            if (rl != null)
                foreach (var n in s.Nodes) if (n.Id == rl.Site) return n.Name;
            return s.ChosenClass >= 4 ? "the Cold Hearth" : "the Weeping Core";
        }

        /// One compact panel beside the equipment sheet: the mustika, its bond and the three acts. The server checks
        /// place, distance, calm, grain and the week; the buttons only send intent, and a refusal spends nothing.
        static void SpiritPanel(GameBootstrap g)
        {
            var s = g.S;
            if (!s.SpiritKnown || s.SpiritRules == null) return;
            var r = new Rect(430, 120, 400, 124);
            _panels.Add(r);
            Frame(r, Panel, Edge, 2f);
            var st = s.Spirit; var rl = s.SpiritRules;
            bool have = st != null && st.Vessel != 0;
            byte bond = have ? st.Bond : (byte)0, rank = have ? st.Rank : (byte)0;
            bool bound = have && st.Bound;
            var col = SpiritCol(rank);
            Text(new Rect(r.x + 14, r.y + 6, 240, 18), "Penjaga   " + s.SpiritName(), 14, col, TextAnchor.UpperLeft, true);
            if (GUI.Button(new Rect(r.xMax - 30, r.y + 4, 22, 22), "x", _btnS ?? GUI.skin.button)) s.SpiritOpen = false;
            Text(new Rect(r.xMax - 210, r.y + 7, 172, 18), have ? (bound ? "bound" : "sleeping") : "unbound", 12,
                 bound ? new Color(0.6f, 1f, 0.7f) : Dim, TextAnchor.UpperRight, true);
            Bar(new Rect(r.x + 14, r.y + 28, 250, 10), bond / 100f, col);
            Text(new Rect(r.x + 272, r.y + 24, 112, 18), bond + "/100   " + GameState.RankName(rank), 12, col, TextAnchor.UpperLeft, true);
            int c = GameState.RankColumn(rank);
            string effect;
            if (c < 0) effect = "Ikatan rises with worthy kills and the weekly rite.";
            else if (s.ChosenClass >= 4)
                effect = "Bara brands every " + rl.Every[c] + " hits: burns " + rl.BrandPct[c] + "%/s for 3 s.";
            else effect = "Dwadasa wards " + rl.Absorb[c] + "% of a blow below 30% HP.";
            Text(new Rect(r.x + 14, r.y + 42, r.width - 28, 16), effect, 11, new Color(0.78f, 0.82f, 0.86f), TextAnchor.UpperLeft, false, true);
            if (have && st.Strain > 0)
                Text(new Rect(r.x + 14, r.y + 58, 180, 16), "Gelisah " + st.Strain + "/5   rests one a minute in calm", 11, new Color(1f, 0.7f, 0.45f));
            else if (have && s.ChosenClass < 4 && st.ReadySecs > 0)
                Text(new Rect(r.x + 14, r.y + 58, 180, 16), "Ward readies in " + st.ReadySecs + " s", 11, new Color(0.62f, 0.84f, 1f));
            else
                Text(new Rect(r.x + 14, r.y + 58, 180, 16), "Listen at " + SpiritSite(s), 11, Dim);
            uint need = !have ? rl.BindGrains : !bound ? rl.RebindGrains : rl.RiteGrains;
            Text(new Rect(r.xMax - 232, r.y + 58, 218, 16), "Grain held " + s.GrainHeld() + "   next act " + need, 11,
                 s.GrainHeld() >= need ? new Color(0.7f, 0.9f, 0.75f) : new Color(1f, 0.62f, 0.45f), TextAnchor.UpperRight);
            float bw = (r.width - 40) / 3f;
            var b0 = new Rect(r.x + 14, r.y + 80, bw - 4, 26);
            var b1 = new Rect(b0.x + bw, b0.y, bw - 4, 26);
            var b2 = new Rect(b0.x + bw * 2, b0.y, bw - 4, 26);
            GUI.enabled = !bound;
            if (Button(b0, have ? "Wake" : "Bind")) g.Spirit(0);
            GUI.enabled = true;
            GUI.enabled = bound;
            if (Button(b1, "Release")) g.Spirit(1);
            GUI.enabled = bound && bond < GameState.BondMax;
            if (Button(b2, "Rite")) g.Spirit(2);
            GUI.enabled = true;
            if (Time.time - s.SpiritFx < 0.8f) Fill(new Rect(r.x + 10, r.y + 24, r.width - 20, 86), new Color(1f, 0.9f, 0.5f, 0.12f * (1f - (Time.time - s.SpiritFx) / 0.8f)));
        }

        static System.Collections.Generic.List<int> WornGear(GameState s)
        {
            var list = new System.Collections.Generic.List<int>();
            for (int i = 0; i < s.Equipped.Length; i++)
            {
                if (s.Equipped[i] == 0) continue;
                foreach (var it in s.Items) if (it.Uid == s.Equipped[i]) { if (it.Slot != 255) list.Add(i); break; }
            }
            return list;
        }

        static void CycleWorn(GameState s, int dir)
        {
            var worn = WornGear(s);
            if (worn.Count == 0) { s.AttunePlace = 1; return; }
            int at = worn.IndexOf(s.AttunePlace == 0 ? s.AttuneIndex : -1);
            at = at < 0 ? (dir > 0 ? 0 : worn.Count - 1) : (at + dir + worn.Count) % worn.Count;
            s.AttunePlace = 0; s.AttuneIndex = worn[at];
        }

        static void BagTooltip(GameBootstrap g)
        {
            var s = g.S;
            if (_tipItem <= -2)
            {
                int b = -2 - _tipItem; var t = new Rect(Mathf.Min(_tipAt.x - 200, _w - 220), _tipAt.y - 54, 210, 46);
                Frame(t, new Color(0.03f, 0.04f, 0.06f, 0.96f), Edge);
                Text(new Rect(t.x + 8, t.y + 5, t.width - 16, 36), "Bag " + (b + 1) + " (25 slots)\nSold by traders: " + BagPrice[b] + " kepeng", 12, Color.white, TextAnchor.UpperLeft, false, true);
                return;
            }
            if (_tipItem < 0 || _tipItem >= s.Items.Count) return;
            var it = s.Items[_tipItem];
            bool worn = IsWorn(s, it.Uid), hasCur = false;
            int grade = s.GradeAt(1, _tipItem);
            ItemInfo cur = default(ItemInfo);
            if (it.Slot != 255 && !worn) cur = WornAt(s, it.Slot, out hasCur);
            bool vessel = it.QuestItem && it.Name.EndsWith("Mustika");
            float extra = grade > 0 ? 34f : 0f;
            float w = 280f, h = (hasCur ? 214f : 160f) + extra + (vessel ? 22f : 0f);
            var r = new Rect(Mathf.Clamp(_tipAt.x - w - 12, 8, _w - w - 8), Mathf.Clamp(_tipAt.y - 20, 8, 720 - h - 30), w, h);
            Frame(r, new Color(0.03f, 0.04f, 0.06f, 0.97f), Edge);
            Text(new Rect(r.x + 10, r.y + 6, r.width - 20, 22), it.Name + (grade > 0 ? "  +" + grade : ""), 15, grade > 0 ? GradeGold(grade) : ItemColor(it), TextAnchor.UpperLeft, true);
            string kind = it.Usable ? "Consumable" : vessel ? "Penjaga vessel" : it.QuestItem ? "Quest item" : it.Slot == 255 ? "Item" : SlotLabel(it.Slot);
            Text(new Rect(r.x + 10, r.y + 28, r.width - 20, 18), kind + (it.Slot != 255 ? "   " + StatsAt(s, it, (byte)grade) : "") + (it.Sell > 0 ? "   sells " + it.Sell + " k" : ""), 12, Dim);
            Text(new Rect(r.x + 10, r.y + 48, r.width - 20, 80), it.Desc, 11, new Color(0.75f, 0.78f, 0.8f), TextAnchor.UpperLeft, false, true, true);
            if (grade > 0)
            {
                var rl = s.Rules;
                int pct = rl != null && grade < rl.Pct.Length ? rl.Pct[grade] : 0;
                Text(new Rect(r.x + 10, r.y + 124, r.width - 20, 18), "Attuned +" + grade + ": +" + pct + "% HP, DMG and DEF", 12, GradeGold(grade), TextAnchor.UpperLeft, true);
            }
            if (hasCur)
            {
                // What this piece would replace, and the change in numbers once it is on.
                Fill(new Rect(r.x + 10, r.y + 128 + extra, r.width - 20, 1f), new Color(1f, 1f, 1f, 0.12f));
                Text(new Rect(r.x + 10, r.y + 134 + extra, r.width - 20, 18), "Worn: " + cur.Name, 12, new Color(0.8f, 0.85f, 0.88f), TextAnchor.UpperLeft, false, false, true);
                string d = Delta(it, cur);
                bool gain = !d.Contains("-");
                Text(new Rect(r.x + 10, r.y + 152 + extra, r.width - 20, 18), d.Length > 0 ? d : "No change in HP, DMG or DEF", 12, gain ? new Color(0.55f, 1f, 0.6f) : new Color(1f, 0.68f, 0.4f), TextAnchor.UpperLeft, true);
                Text(new Rect(r.x + 10, r.y + 170 + extra, r.width - 20, 18), StatsAt(s, cur, 0), 11, Dim);
            }
            if (vessel)
            {
                // The stone is never worn or spent; its slot is the one beside the eleven.
                string soul = s.Spirit != null && s.Spirit.Vessel == it.Id
                    ? "Ikatan " + s.Spirit.Bond + "/100   " + GameState.RankName(s.Spirit.Rank) + (s.Spirit.Bound ? "   bound" : "   sleeping")
                    : "Carry it to " + SpiritSite(s) + " to wake it.";
                Text(new Rect(r.x + 10, r.y + 128, r.width - 20, 18), soul, 12, SpiritCol(s.Spirit != null ? s.Spirit.Rank : (byte)0), TextAnchor.UpperLeft, true);
            }
            bool pande = AttuneShown(s) && CanAttuneTarget(it);
            string hint = pande ? "Click to attune this piece   Shift-click to sell" : s.ShopOpen ? (it.Sell > 0 ? "Click to sell for " + it.Sell + " kepeng" : "Cannot be sold") : it.Usable ? "Click to use" : (it.Slot != 255 && !worn && Usable(g, it)) ? "Click to equip" : worn ? "Worn" : "";
            if (hint.Length > 0) Text(new Rect(r.x + 10, hasCur ? r.y + 192 + extra : r.yMax - 24, r.width - 20, 18), hint, 12, new Color(0.6f, 1f, 0.7f));
        }
    }
}
