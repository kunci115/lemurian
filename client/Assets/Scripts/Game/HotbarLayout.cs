using System.Collections.Generic;

namespace Lemurian
{
    /// Hotbar arrangement rules, kept out of the HUD so they can be tested without a screen.
    /// Slot 0 is the leftmost key, slot 11 the rightmost. 0 means empty.
    public static class HotbarLayout
    {
        public const int Slots = 12;

        /// Build the twelve slots from the skills the server knows and the player's saved order.
        /// Saved ids that no longer exist are dropped, duplicates are ignored, and any skill the saved
        /// order does not mention takes the first free slot in server order. The result has no duplicates.
        public static ushort[] Resolve(IEnumerable<ushort> known, string saved)
        {
            var list = new List<ushort>(known);
            var have = new HashSet<ushort>(list);
            var used = new HashSet<ushort>();
            var slots = new ushort[Slots];
            int at = 0;
            if (!string.IsNullOrEmpty(saved))
            {
                foreach (var token in saved.Split(','))
                {
                    ushort id;
                    if (at >= Slots) break;
                    if (!ushort.TryParse(token, out id) || id == 0 || !have.Contains(id) || !used.Add(id)) continue;
                    slots[at++] = id;
                }
            }
            while (at < Slots && at < slots.Length && slots[at] != 0) at++;
            foreach (var id in list)
            {
                if (at >= Slots) break;
                if (!used.Add(id)) continue;
                while (at < Slots && slots[at] != 0) at++;
                if (at >= Slots) break;
                slots[at++] = id;
            }
            return slots;
        }

        /// Put `id` in `slot`. If it already sits in another slot, that slot receives the piece that was
        /// displaced, so a move never creates a duplicate. Returns false when the slot is out of range.
        public static bool Assign(ushort[] slots, int slot, ushort id)
        {
            if (slots == null || slot < 0 || slot >= slots.Length || id == 0) return false;
            int existing = -1;
            for (int i = 0; i < slots.Length; i++) if (slots[i] == id) { existing = i; break; }
            ushort old = slots[slot];
            slots[slot] = id;
            if (existing >= 0 && existing != slot) slots[existing] = old;
            return true;
        }

        public static string Store(ushort[] slots)
        {
            if (slots == null) return "";
            var parts = new List<string>(slots.Length);
            foreach (var id in slots) if (id != 0) parts.Add(id.ToString());
            return string.Join(",", parts);
        }
    }
}
