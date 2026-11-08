using System.Collections.Generic;
using Lemurian.Net;
using UnityEngine;

namespace Lemurian
{
    /// A thing we draw: player, mob or NPC. Position comes from the server; we only smooth it.
    public sealed class Entity
    {
        public uint Id;
        public GameObject Go;
        public Transform T;
        public ActorAnim Anim;
        public Vector3 Target;
        /// Server positions stamped on arrival; the renderer reads this a fixed delay in the past.
        public readonly SnapshotTrack Track = new SnapshotTrack();
        public uint Hp, MaxHp; public ushort Kind;
        public byte Level, Class, State, PrevState;
        /// Unpacked from the wire state byte: boss phase 0-3 and whether the enrage timer has started.
        public byte Phase; public bool Enraged;
        public string Name = "";
        public bool IsMob, IsNpc, IsFx, Seen, Initialised;
        public int Tier;
        public string LookKey = "";
        public byte Marker;      // NPC quest marker: 1 available, 2 ready to turn in, 3 in progress
        public float LastHurt;
    }

    public sealed class FloatText { public Vector3 Pos; public string Text; public Color C; public float Born; public float Size = 1f; }
    public sealed class LogLine { public string Text; public byte Kind; public float Born; }

    /// Everything the HUD shows. Filled from server messages; the client holds no game rules.
    public sealed class GameState
    {
        public uint MyId;
        public bool Joined;
        public float LastPacket;
        public SelfState Me = new SelfState { Hp = 100, MaxHp = 100, Resource = 100, Level = 1, Xp = 0, XpNext = 100, MaxFp = 100, Energy = 100 };
        public string ZoneName = "Kemuning Reach";
        public List<LandmarkInfo> Landmarks = new List<LandmarkInfo>();
        public Dictionary<ushort, MobKindInfo> MobKinds = new Dictionary<ushort, MobKindInfo>();
        /// Display names of the characters in the zone, by entity id (the server sends the whole list when someone joins or leaves).
        public Dictionary<uint, string> Names = new Dictionary<uint, string>();
        public List<NpcInfo> Npcs = new List<NpcInfo>();
        public List<NodeInfo> Nodes = new List<NodeInfo>();
        public List<SkillInfo> Skills = new List<SkillInfo>();
        public List<QuestLog> Quests = new List<QuestLog>();
        public List<ItemInfo> Items = new List<ItemInfo>();
        public List<ItemInfo> ItemsBuilding = new List<ItemInfo>();
        public uint[] Equipped = new uint[11];
        /// The kingdom set worn in the most pieces and what it pays (percentages); empty family means none is active.
        public string SetFamily = ""; public int SetPieces; public int SetHpPct, SetDmgPct, SetDefPct;
        public uint[] Mastery = new uint[8];
        /// Stance: false = relaxed (weapons put away), true = combat.
        public bool Combat = true;
        public static readonly string[] WeaponTypes = { "Knife", "Sword", "Bow", "Gun", "Mace", "Staff", "Spear", "Special" };
        public static int MasteryLevel(uint points) { return (int)Mathf.Floor(Mathf.Sqrt(points / 10f)); }
        public bool ShowEquipment;
        /// Bags owned (1..5) and which bag windows are open (bag 1 is the one `I` toggles).
        public int Bags = 1; public bool[] BagOpen = new bool[5];
        /// Drag and drop: the bag entry being dragged (-1 none) or the worn slot being dragged (-1 none).
        /// Client-only; the server still decides whether the piece may move.
        public int DragBag = -1, DragSlot = -1;
        /// Hotbar drag: the skill in hand (0 none) and the slot it was lifted from (-1 = from the skills list).
        public ushort DragSkill;
        public int DragBarFrom = -1;
        /// Money, and the trader window (open while standing near a trader that has sent its stock).
        public ulong Kepeng;
        /// Level Up Job window (open while next to a job master).
        public bool JobOpen; public Job JobInfo;
        /// Auto-potion macro (key Y): use a potion by itself when HP / FP / Energy falls under the chosen percent. Saved on this device.
        public bool ShowAuto, ShowSkills;
        /// The world map (key M): the whole zone at once, where the minimap only shows the nearest 100 steps.
        public bool ShowMap;
        public bool[] AutoOn = new bool[3];
        public int[] AutoPct = { 40, 25, 20 };
        public ushort ShopNpc; public bool ShopOpen; public readonly System.Collections.Generic.List<ShopItem> Shop = new System.Collections.Generic.List<ShopItem>();
        /// Attunement (docs/design/equipment-upgrades.md): grade per worn slot (11) and per bag entry, the Pande's
        /// tables, and the sheen of other players by entity id. Display only; the server rolls and decides.
        public byte[] EquipGrades = new byte[11]; public byte[] BagGrades = new byte[0];
        public AttuneRules Rules;
        /// True while a Vein-smith's counter is open. Rules are cached for the session (tooltips need the
        /// percentages anywhere), so the strip is gated on this, not on Rules existing.
        public bool PandeShop;
        public readonly Dictionary<uint, byte[]> PlayerGrades = new Dictionary<uint, byte[]>();
        /// Penjaga companions in view, by entity id. Vessel 0 means the companion is gone and the wisp hides.
        public readonly Dictionary<uint, SpiritAura> SpiritAuras = new Dictionary<uint, SpiritAura>();
        /// The piece the Pande's strip is pointed at: place 0 = worn slot, 1 = bag entry. -1 = nothing chosen.
        public int AttunePlace = -1, AttuneIndex = -1;
        /// Gold pulse on the target after an attempt, and a shorter red one when the note slips.
        public float AttuneFx = -10f, AttuneFailFx = -10f;

        // ---- Penjaga spirit slot (docs/design/spirit-slot.md). The server owns every rule; these are for the sheet.
        /// The one-slot spirit beside the eleven worn slots. Null until the server has spoken this session.
        public SpiritState Spirit;
        /// The listening site and its prices; sent on join and on every zone move, so the sheet works away from the counter.
        public SpiritRules SpiritRules;
        /// True while the medallion's panel is open.
        public bool SpiritOpen;
        /// Gold pulse after the rite or a binding.
        public float SpiritFx = -10f;

        // ---- player trading (docs/design/trade.md). The server owns every rule; these mirror what it last sent.
        /// A trade window is open, with `TradeWith` beside you. Each side sees its own offer as `Mine` and the
        /// other's as `Theirs`, so one message fills both panes.
        public bool Trading;
        public uint TradeWith; public string TradeWithName = "";
        public List<TradeLine> TradeMine = new List<TradeLine>();
        public List<TradeLine> TradeTheirs = new List<TradeLine>();
        public ulong TradeMineKepeng, TradeTheirsKepeng;
        public bool TradeMineOk, TradeTheirsOk;
        /// The invitation on the table (`InviteFrom` 0 = none) and when it arrived; the server expires it after 20 s.
        public uint InviteFrom; public string InviteName = ""; public float InviteT = -100f;
        /// The kepeng field's text while it is being edited, and whether it holds the keyboard this frame.
        public string TradeKepengText = ""; public bool TradeTyping;

        // ---- party (docs/design/party.md). Session state owned by the server; these mirror its last roster.
        /// Every member in join order, the leader's id, and the invitation on the table.
        public List<PartyMember> Party = new List<PartyMember>();
        public uint PartyLeader;
        public uint PartyInviteFrom; public string PartyInviteName = ""; public float PartyInviteT = -100f;
        public bool InParty { get { return Party.Count > 0; } }

        public const byte BondMax = 100, StrainMax = 5;
        public bool SpiritKnown { get { return Spirit != null && (Spirit.Vessel != 0 || VesselInBag() != null); } }

        /// The mustika carried in the bag, if this people's vessel is there. Quest items only; never worn.
        public ItemInfo? VesselInBag()
        {
            foreach (var it in Items)
                if (it.QuestItem && it.Name.EndsWith("Mustika")) return it;
            return null;
        }

        /// The vessel's display name, from the state first and the bag second.
        public string SpiritName()
        {
            if (Spirit != null && Spirit.Vessel != 0)
                foreach (var it in Items) if (it.Id == Spirit.Vessel) return it.Name;
            var bag = VesselInBag();
            return bag.HasValue ? bag.Value.Name : "Mustika";
        }

        /// Bond rank as words: the server sends the number, the client names it.
        public static string RankName(byte rank)
        {
            switch (rank) { case 5: return "Bernama"; case 3: return "Menetap"; case 1: return "Mendengar"; default: return "Tidur"; }
        }

        /// Index into the rules' three columns (rank 1, 3, 5), or -1 for a dormant spirit.
        public static int RankColumn(byte rank) { return rank >= 5 ? 2 : rank >= 3 ? 1 : rank >= 1 ? 0 : -1; }
        public Dialogue Dialogue;
        public List<LogLine> Log = new List<LogLine>();
        public List<FloatText> Floats = new List<FloatText>();
        public Dictionary<ushort, float> CdEnd = new Dictionary<ushort, float>();
        public Dictionary<ushort, float> CdLen = new Dictionary<ushort, float>();
        public float ChannelStart, ChannelEnd;
        public float DeadUntil;
        public float HurtT = -10f;
        public uint Target;
        // ---- pit boss (docs/design/world-structure.md §5). The zone's arena circle and the boss cast on the wire.
        /// Where the open-world pit is and how far its leash reaches; `HasArena` false in ordinary zones.
        public bool HasArena; public ArenaInfo Arena;
        /// The latest telegraphed boss cast and the window it resolves in (the server owns the damage).
        public MobCast Cast; public float CastStart, CastEnd;
        public string Banner = "", BannerSub = "";
        public float BannerT = -10f;
        public string Toast = "";
        public float ToastT = -10f;
        public Color ToastColor = Color.white;
        public bool ShowInventory, ShowQuests, ShowHelp = true, ShowOptions;
        /// Zone chat input: Enter opens it, Enter sends, Escape closes. While open, keys type and the character stands still.
        public bool ChatOpen;
        public string ChatText = "";
        /// When the chat was opened beside an NPC, the line is a question to that NPC (Ask) instead of zone chat.
        public uint ChatNpcId;
        public string ChatNpcName = "";
        public string Status = "Menghubungkan ke server...";
        /// Signed-in account (empty = playing as a guest with the device token) and the last auth message.
        public string AccountEmail = "", AuthMsg = ""; public bool AuthBusy;
        public int LandmarkIndex = -1;
        public string Prompt = "";
        public ushort ChosenClass;
        /// Name other players see over this character's head. Kept on this machine; the server trims and caps it.
        public string PlayerName = "Pelaut";

        // ---- character flow (docs/design/character-flow.md)
        public enum Screen { Title, Race, Check, Creator, Intro, Play }
        public Screen Scr = Screen.Title;
        public int Race;                         // 0 Atlantean, 1 Garudhar
        public int Step;                         // creator: 0 job, 1 body, 2 face and hair, 3 review
        public ushort PickClass;
        public byte[] PickApp = new byte[7];
        public bool ExistsKnown, Exists; public ushort ExistsClass; public int ExistsLevel; public byte[] ExistsApp = new byte[7];
        public string CheckMsg = ""; public bool Checking, ConfirmDelete;
        public int IntroPage; public float IntroStart;
        public string Hint = "Find the quest-giver marked  (!)";

        public bool Dead { get { return DeadUntil > Time.time; } }
        public bool Channeling { get { return ChannelEnd > Time.time; } }

        // ---- attunement helpers (display only; the server owns every rule)
        /// Grade held by the piece at a place/index. Bag indexes are `Items` indexes, the same ones `Grades.bag` uses.
        public byte GradeAt(int place, int index)
        {
            var arr = place == 0 ? EquipGrades : BagGrades;
            if (arr == null || index < 0 || index >= arr.Length) return 0;
            return arr[index];
        }

        /// The instance id (0 = nothing) at a place/index: worn slot `place == 0`, bag index otherwise.
        public uint UidAt(int place, int index)
        {
            if (index < 0) return 0;
            if (place == 0) return index < Equipped.Length ? Equipped[index] : 0;
            return index < Items.Count ? Items[index].Uid : 0;
        }

        /// The bag entry carrying `uid`, if the client holds it.
        public ItemInfo ByUid(uint uid, out bool have)
        {
            have = false;
            if (uid != 0) foreach (var it in Items) if (it.Uid == uid) { have = true; return it; }
            return default(ItemInfo);
        }

        /// The item a place/index points at, if the client knows it. Worn slots hold uids, so a duplicate copy in
        /// the bag can never be mistaken for the worn one.
        public ItemInfo ItemAt(int place, int index, out bool have)
        {
            have = false;
            ItemInfo none = default(ItemInfo);
            if (index < 0) return none;
            if (place == 0)
            {
                if (index >= Equipped.Length || Equipped[index] == 0) return none;
                return ByUid(Equipped[index], out have);
            }
            if (index >= Items.Count) return none;
            have = Items[index].Id != 0 && Items[index].Name != null;
            return have ? Items[index] : none;
        }

        /// The first worn gear slot, for the strip's default target, or -1 when nothing is worn.
        public int FirstWornGear()
        {
            for (int i = 0; i < Equipped.Length; i++)
            {
                if (Equipped[i] == 0) continue;
                foreach (var it in Items) if (it.Uid == Equipped[i]) { if (it.Slot != 255) return i; break; }
            }
            return -1;
        }

        /// Grain and fee an attempt would spend, from the Pande's tables and the piece's set tier (display only).
        /// The tier comes from the server (gear family), not the item's level: story gear breaks the level rule.
        public static int AttuneTier(ItemInfo it) { return it.Tier > 9 ? 9 : it.Tier; }
        public static uint AttuneGrains(AttuneRules r, ItemInfo it, byte next)
        {
            if (r == null || next >= r.Grains.Length) return 0;
            return (uint)r.Grains[next] + (uint)(AttuneTier(it) / 3);
        }
        public static uint AttuneFee(AttuneRules r, ItemInfo it, byte next)
        {
            if (r == null || next >= r.Fees.Length) return 0;
            ulong baseFee = r.Fees[next];
            return (uint)((baseFee * (ulong)(100 + 25 * AttuneTier(it)) + 99) / 100);
        }
        public static byte AttuneChance(AttuneRules r, byte next)
        {
            return r == null || next >= r.Chances.Length ? (byte)0 : r.Chances[next];
        }
        /// Mustika Grain held, summed over every bag stack.
        public uint GrainHeld()
        {
            uint n = 0;
            foreach (var it in Items) if (it.Name == "Mustika Grain") n += it.Count;
            return n;
        }

        public void AddLog(string text, byte kind)
        {
            Log.Add(new LogLine { Text = text, Kind = kind, Born = Time.time });
            if (Log.Count > 40) Log.RemoveAt(0);
        }

        public void SetToast(string text, Color c)
        {
            Toast = text; ToastT = Time.time; ToastColor = c;
        }

        public void UpsertQuest(QuestLog q)
        {
            int i = Quests.FindIndex(x => x.Quest == q.Quest);
            if (q.Status == 2) { if (i >= 0) Quests.RemoveAt(i); return; }
            if (i >= 0) Quests[i] = q; else Quests.Add(q);
        }

        public bool KnownQuest(ushort id) { return Quests.Exists(x => x.Quest == id); }

        public SkillInfo? SkillById(ushort id)
        {
            foreach (var s in Skills) if (s.Id == id) return s;
            return null;
        }
    }
}
