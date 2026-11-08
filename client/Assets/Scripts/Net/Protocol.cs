// Mirror of server/crates/protocol/src/lib.rs (bincode 1.x, fixint, little-endian).
// Enum = u32 variant index. String/Vec = u64 length prefix. bool = 1 byte.
// If you change the Rust protocol, change this file and the byte fixtures in Tests/.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Mathf = UnityEngine.Mathf;

namespace Lemurian.Net
{
    public struct PlayerState { public uint Id; public float X, Y; public ushort Hp, MaxHp; public byte Level, Class; public byte[] Look, App; } // Look: head, upper, lower, gloves, boots, weapon, shield = (set tier + 1) << 4; weapon byte low 3 bits = weapon type, bit 3 = relaxed
    public struct MobState { public uint Id; public float X, Y; public uint Hp, MaxHp; public ushort Kind; public byte State; } // State bits 0-1 AI, 2-3 phase, 4 enraged
    public struct NpcInfo { public uint Id; public string Name, Title; public float X, Y; public byte Marker; }
    public struct NodeInfo { public uint Id; public string Name; public float X, Y; }
    public struct LandmarkInfo { public string Name; public float X, Y, Radius; }
    public struct MobKindInfo { public ushort Kind; public string Name; public byte Level; public bool Boss; }
    public struct SkillInfo { public ushort Id; public string Name; public byte Level; public uint CooldownMs; public ushort Cost, Range; public byte Target, Rank; public uint Uses, Next; } // Target: 0 none, 1 hostile, 2 friendly
    /// `Uid` is the server's per-character instance id for this bag entry; it names the exact piece, where `Id` only
    /// names its definition. Worn slots (`Equipment.Slots`) hold uids too.
    public struct ItemInfo { public uint Id, Uid; public string Name, Desc; public uint Count; public bool QuestItem; public byte Slot, Level; public ushort Hp, Dmg, Def; public byte Classes, WType; public bool Usable; public uint Sell; public byte Tier; }
    public struct ShopItem { public ItemInfo Info; public uint Price; } // Slot: 0-6 exact, 7 ring, 9 amulet, 255 none

    public abstract class ServerMsg { }
    public sealed class Welcome : ServerMsg { public uint Id; }
    public sealed class Snapshot : ServerMsg
    {
        public ulong Tick;
        public List<PlayerState> Players = new List<PlayerState>();
        public List<MobState> Mobs = new List<MobState>();
    }
    public sealed class Hit : ServerMsg { public uint Attacker, Target, Damage; public bool Kill; }
    /// Only what changed since the last snapshot this client got: entries that are new or different, and the ids that
    /// left the view. A full `Snapshot` arrives on join and as a keyframe every few seconds and repairs anything a
    /// dropped datagram lost. Positions are whole centimetres; `Rest` (vitals, stance, look) is null when unchanged.
    public sealed class SnapshotDelta : ServerMsg { public ulong Tick; public List<PlayerDelta> Players = new List<PlayerDelta>(); public List<MobDelta> Mobs = new List<MobDelta>(); public List<uint> Gone = new List<uint>(); }
    public sealed class PlayerDelta { public uint Id; public short X, Y; public ushort Hp; public PlayerRest Rest; }
    public sealed class PlayerRest { public ushort MaxHp; public byte Level, Class; public byte[] Look, App; }
    public sealed class MobDelta { public uint Id; public short X, Y; public uint Hp; public MobRest Rest; }
    public sealed class MobRest { public uint MaxHp; public ushort Kind; public byte State; } // State packed: bits 0-1 AI, 2-3 phase, 4 enraged
    public sealed class QuestLog : ServerMsg { public ushort Quest; public string Title, Text; public uint Progress, Goal; public byte Status; public float X, Y, Radius; }
    public sealed class SelfState : ServerMsg { public uint Hp, MaxHp, Resource; public byte Level; public uint Xp, XpNext, MaxFp = 100; public byte Energy = 100, JobTier = 1; }
    /// How many of the five bags (25 slots each) the character owns.
    public sealed class Bags : ServerMsg { public byte Owned = 1; }
    public sealed class Wallet : ServerMsg { public ulong Kepeng; }
    public struct JobRow { public string Label; public uint Have, Need; }
    /// The Level Up Job window: current title and tier, the next title, what each trial needs and how far the character is.
    public sealed class Job : ServerMsg { public ushort Npc; public byte Tier; public string Title, NextTitle; public List<JobRow> Rows = new List<JobRow>(); public bool CanAdvance; }
    /// Characters in the zone by id and display name: a full list in chunks when you join, then one entry at a time
    /// as people come and go. An empty name means that id is gone. Cosmetic only.
    public sealed class PlayerNames : ServerMsg { public bool Full; public byte Chunk; public bool Last; public Dictionary<uint, string> Names = new Dictionary<uint, string>(); }
    /// A greeting said in the zone. The server has already trimmed and capped it.
    public sealed class Chat : ServerMsg { public uint From; public string Name, Text; }
    /// The kingdom set worn in the most pieces; `Pieces` 0 means none is active.
    public sealed class SetBonus : ServerMsg { public string Family; public byte Pieces, HpPct, DmgPct, DefPct; }
    /// One attunement attempt resolved by the Pande. Result: 1 held, 2 snapped, 3 forgot a grade, 4 refused (nothing spent).
    public sealed class AttuneResult : ServerMsg { public uint Item; public byte Grade, Result; public string Text; }
    /// Every grade this character's gear holds: 11 worn slots, then one per bag slot. 0 = +0.
    public sealed class Grades : ServerMsg { public byte[] Equip = new byte[11]; public byte[] Bag = new byte[0]; }
    /// The attunement tables (base grains/fees; the server scales them by the target's family tier).
    public sealed class AttuneRules : ServerMsg { public byte[] Chances = new byte[8], Grains = new byte[8]; public uint[] Fees = new uint[8]; public byte[] Pct = new byte[8]; }
    /// Another character's worn grades in look order (head, upper, lower, gloves, boots, weapon, shield).
    public sealed class PlayerGrades : ServerMsg { public uint Id; public byte[] Grades = new byte[7]; }
    /// The Penjaga slot: Vessel 0 means empty. Rank is 0, 1, 3 or 5; ReadySecs is the rest of the ward cooldown.
    public sealed class SpiritState : ServerMsg { public uint Vessel; public byte Bond, Strain, Rank, ReadySecs; public bool Bound; }
    /// One ritual resolved. Action as sent; Result 1 done, 2 refused (nothing spent).
    public sealed class SpiritResult : ServerMsg { public byte Action, Result; public uint Vessel; public byte Bond; public string Text; }
    /// The Penjaga rule table; Absorb, Every and BrandPct hold rank 1, 3 and 5 in that order.
    public sealed class SpiritRules : ServerMsg { public ushort Site; public byte BindGrains, RebindGrains, RiteGrains, DayCap, WeekBond; public byte[] Absorb = new byte[3], Every = new byte[3], BrandPct = new byte[3]; }
    /// A companion visible around one character. Vessel 0 means none (released, sleeping or rank 0).
    public sealed class SpiritAura : ServerMsg { public uint Id, Vessel; public byte Rank; }
    /// One offered bag entry in the trade window: the owner's instance id and what it is.
    public struct TradeLine { public uint Uid, Id, Count; public byte Grade; }
    /// Someone asks you to trade; answer with `TradeAccept(seq, From)` or `TradeCancel`.
    public sealed class TradeInvite : ServerMsg { public uint From; public string Name; }
    /// The trade window, sent to both sides after every change. `Mine`/`Theirs` are mirrored per side.
    public sealed class TradeState : ServerMsg
    {
        public uint With; public string WithName;
        public List<TradeLine> Mine = new List<TradeLine>(), Theirs = new List<TradeLine>();
        public ulong MineKepeng, TheirsKepeng;
        public bool MineOk, TheirsOk;
    }
    /// The trade ended. Result: 0 cancelled, 1 completed, 2 refused (`Text` says why).
    public sealed class TradeClosed : ServerMsg { public byte Result; public string Text; }
    /// One row of the party roster.
    public struct PartyMember { public uint Id; public string Name; public ushort Hp, MaxHp; public byte Level, Class; }
    /// Someone asks you to join their party; answer with `PartyAccept(seq, From)` or `PartyLeave(seq)`.
    public sealed class PartyInvite : ServerMsg { public uint From; public string Name; }
    /// The party roster, sent on every change and about once a second for HP. An empty `Members` means you are out.
    public sealed class PartyState : ServerMsg { public uint Leader; public List<PartyMember> Members = new List<PartyMember>(); }
    /// One line of NPC speech from the server's speech layer. `Secs` times the mouth when `Voice` is empty;
    /// when a TTS clip key arrives, play it and call `Mouth.SpeakLevel` with its loudness each frame.
    public sealed class Speech : ServerMsg { public uint Npc; public string Speaker, Text; public float Secs; public string Voice; }
    /// A boss wind-up started: draw the ground telegraph now; damage resolves server-side after `Ms`.
    /// Shape: 0 circle, 1 box, 2 arc. Positions are centimetres from the world origin.
    public sealed class MobCast : ServerMsg { public uint Mob; public byte Shape; public short X, Y, Radius; public ushort Ms, Seq; }
    /// The pit arena a zone announces: centre and radius in metres.
    public struct ArenaInfo { public float X, Y, Radius; }
    public sealed class Shop : ServerMsg { public ushort Npc; public byte Chunk; public bool Last; public List<ShopItem> Entries = new List<ShopItem>(); public bool Pande; }
    public sealed class Dialogue : ServerMsg
    {
        public uint Npc; public string Speaker, Title; public List<string> Lines = new List<string>();
        public byte Action; public ushort Quest; public string Reward;
    }
    public sealed class Notice : ServerMsg { public byte Kind; public string Text; }
    public sealed class Zone : ServerMsg
    {
        public string Name;
        public List<LandmarkInfo> Landmarks = new List<LandmarkInfo>();
        public List<MobKindInfo> Mobs = new List<MobKindInfo>();
        public bool HasArena;
        public ArenaInfo Arena;
    }
    public sealed class Npcs : ServerMsg
    {
        public List<NpcInfo> Npc = new List<NpcInfo>();
        public List<NodeInfo> Nodes = new List<NodeInfo>();
    }
    public sealed class Skills : ServerMsg { public List<SkillInfo> List = new List<SkillInfo>(); }
    public sealed class Inventory : ServerMsg { public byte Chunk; public bool Last; public List<ItemInfo> Items = new List<ItemInfo>(); }
    public sealed class Equipment : ServerMsg { public uint[] Slots = new uint[11]; }
    /// Weapon mastery points per type: 0 knife, 1 sword, 2 bow, 3 gun, 4 mace, 5 staff, 6 spear, 7 special. Level = floor(sqrt(points / 10)).
    public sealed class Mastery : ServerMsg { public uint[] Points = new uint[8]; }
    public sealed class Channel : ServerMsg { public byte Secs; }
    public sealed class Died : ServerMsg { public byte RespawnSecs; }

    public static class Codec
    {
        public const int MaxPacket = 1200;

        // ---- Client -> Server ----
        static BinaryWriter Begin(uint tag, out MemoryStream ms)
        {
            ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            w.Write(tag);
            return w;
        }

        public static byte[] Hello(string name, ushort cls, ulong token = 0, byte[] app = null)
        {
            var w = Begin(0, out var ms);
            var b = Encoding.UTF8.GetBytes(name);
            w.Write((ulong)b.Length); w.Write(b);
            w.Write(cls); w.Write(token);
            for (int i = 0; i < 7; i++) w.Write(app != null && i < app.Length ? app[i] : (byte)0);
            return ms.ToArray();
        }

        public static byte[] Input(uint seq, float dirX, float dirY)
        {
            var w = Begin(1, out var ms);
            w.Write(seq); w.Write(dirX); w.Write(dirY);
            return ms.ToArray();
        }

        public static byte[] Attack(uint seq, uint target)
        {
            var w = Begin(2, out var ms);
            w.Write(seq); w.Write(target);
            return ms.ToArray();
        }

        public static byte[] Cast(uint seq, ushort skill, uint target)
        {
            var w = Begin(3, out var ms);
            w.Write(seq); w.Write(skill); w.Write(target);
            return ms.ToArray();
        }

        public static byte[] Interact(uint seq, uint target)
        {
            var w = Begin(4, out var ms);
            w.Write(seq); w.Write(target);
            return ms.ToArray();
        }

        public static byte[] Accept(uint seq, ushort quest)
        {
            var w = Begin(5, out var ms);
            w.Write(seq); w.Write(quest);
            return ms.ToArray();
        }

        public static byte[] TurnIn(uint seq, ushort quest)
        {
            var w = Begin(6, out var ms);
            w.Write(seq); w.Write(quest);
            return ms.ToArray();
        }

        /// `uid` names the bag piece to wear (see `ItemInfo.Uid`).
        public static byte[] Equip(uint seq, uint uid)
        {
            var w = Begin(8, out var ms);
            w.Write(seq); w.Write(uid);
            return ms.ToArray();
        }

        public static byte[] Stance(uint seq, bool relaxed)
        {
            var w = Begin(10, out var ms);
            w.Write(seq); w.Write((byte)(relaxed ? 1 : 0));
            return ms.ToArray();
        }

        public static byte[] Run(uint seq, bool on)
        {
            var w = Begin(11, out var ms);
            w.Write(seq); w.Write((byte)(on ? 1 : 0));
            return ms.ToArray();
        }

        /// Drink the consumable whose bag entry carries `uid`.
        public static byte[] UseItem(uint seq, uint uid)
        {
            var w = Begin(12, out var ms);
            w.Write(seq); w.Write(uid);
            return ms.ToArray();
        }

        public static byte[] Buy(uint seq, ushort npc, uint item, ushort count)
        {
            var w = Begin(13, out var ms);
            w.Write(seq); w.Write(npc); w.Write(item); w.Write(count);
            return ms.ToArray();
        }

        /// Sell `count` from the bag entry `uid` to trader `npc`.
        public static byte[] Sell(uint seq, ushort npc, uint uid, ushort count)
        {
            var w = Begin(14, out var ms);
            w.Write(seq); w.Write(npc); w.Write(uid); w.Write(count);
            return ms.ToArray();
        }

        public static byte[] JobAdvance(uint seq, ushort npc)
        {
            var w = Begin(15, out var ms);
            w.Write(seq); w.Write(npc);
            return ms.ToArray();
        }

        public static byte[] ChatMessage(uint seq, string text)
        {
            var w = Begin(16, out var ms);
            w.Write(seq);
            var b = Encoding.UTF8.GetBytes(text ?? "");
            w.Write((ulong)b.Length); w.Write(b);
            return ms.ToArray();
        }

        public static byte[] Unequip(uint seq, byte slot)
        {
            var w = Begin(9, out var ms);
            w.Write(seq); w.Write(slot);
            return ms.ToArray();
        }

        /// Ask the Pande `npc` to attune the piece `uid` (worn or bagged; the uid finds it either way).
        public static byte[] Attune(uint seq, ushort npc, uint uid)
        {
            var w = Begin(17, out var ms);
            w.Write(seq); w.Write(npc); w.Write(uid);
            return ms.ToArray();
        }

        public static byte[] Choose(uint seq, ushort quest, byte choice)
        {
            var w = Begin(7, out var ms);
            w.Write(seq); w.Write(quest); w.Write(choice);
            return ms.ToArray();
        }

        /// A Penjaga ritual: Action 0 bind, 1 release, 2 weekly rite, at a listening Site.
        public static byte[] Spirit(uint seq, ushort site, byte action)
        {
            var w = Begin(18, out var ms);
            w.Write(seq); w.Write(site); w.Write(action);
            return ms.ToArray();
        }

        public static byte[] MoveItem(uint seq, ushort from, ushort to)
        {
            var w = Begin(19, out var ms);
            w.Write(seq); w.Write(from); w.Write(to);
            return ms.ToArray();
        }

        /// Ask player `target` to trade (both must stand within reach; the request expires after a few seconds).
        public static byte[] TradeInvite(uint seq, uint target)
        {
            var w = Begin(20, out var ms);
            w.Write(seq); w.Write(target);
            return ms.ToArray();
        }

        public static byte[] TradeAccept(uint seq, uint from)
        {
            var w = Begin(21, out var ms);
            w.Write(seq); w.Write(from);
            return ms.ToArray();
        }

        public static byte[] TradeOffer(uint seq, uint uid)
        {
            var w = Begin(22, out var ms);
            w.Write(seq); w.Write(uid);
            return ms.ToArray();
        }

        public static byte[] TradeWithdraw(uint seq, uint uid)
        {
            var w = Begin(23, out var ms);
            w.Write(seq); w.Write(uid);
            return ms.ToArray();
        }

        public static byte[] TradeKepeng(uint seq, ulong amount)
        {
            var w = Begin(24, out var ms);
            w.Write(seq); w.Write(amount);
            return ms.ToArray();
        }

        public static byte[] TradeLock(uint seq, bool on)
        {
            var w = Begin(25, out var ms);
            w.Write(seq); w.Write(on);
            return ms.ToArray();
        }

        public static byte[] TradeCancel(uint seq)
        {
            var w = Begin(26, out var ms);
            w.Write(seq);
            return ms.ToArray();
        }

        /// Ask player `target` to join the party. The inviter leads it if it forms.
        public static byte[] PartyInvite(uint seq, uint target)
        {
            var w = Begin(27, out var ms);
            w.Write(seq); w.Write(target);
            return ms.ToArray();
        }

        public static byte[] PartyAccept(uint seq, uint from)
        {
            var w = Begin(28, out var ms);
            w.Write(seq); w.Write(from);
            return ms.ToArray();
        }

        /// Leave the party, or decline a pending invitation.
        public static byte[] PartyLeave(uint seq)
        {
            var w = Begin(29, out var ms);
            w.Write(seq);
            return ms.ToArray();
        }

        /// Ask an NPC (entity id) a free-form question. The server checks range, rate and that the NPC exists.
        public static byte[] Ask(uint seq, uint npc, string text)
        {
            var w = Begin(30, out var ms);
            w.Write(seq); w.Write(npc);
            var b = Encoding.UTF8.GetBytes(text ?? "");
            w.Write((ulong)b.Length); w.Write(b);
            return ms.ToArray();
        }

        // ---- Server -> Client ----
        static string Str(BinaryReader r)
        {
            ulong n = r.ReadUInt64();
            if (n > MaxPacket) throw new InvalidDataException("string too long");
            var b = r.ReadBytes((int)n);
            if (b.Length != (int)n) throw new EndOfStreamException();
            return Encoding.UTF8.GetString(b);
        }

        static ItemInfo ReadItem(BinaryReader r)
        {
            return new ItemInfo { Id = r.ReadUInt32(), Uid = r.ReadUInt32(), Name = Str(r), Desc = Str(r), Count = r.ReadUInt32(), QuestItem = r.ReadByte() != 0, Slot = r.ReadByte(), Level = r.ReadByte(), Hp = r.ReadUInt16(), Dmg = r.ReadUInt16(), Def = r.ReadUInt16(), Classes = r.ReadByte(), WType = r.ReadByte(), Usable = r.ReadByte() != 0, Sell = r.ReadUInt32(), Tier = r.ReadByte() };
        }

        static void ReadTradeLines(BinaryReader r, List<TradeLine> into)
        {
            ulong n = r.ReadUInt64();
            if (n > 8) throw new InvalidDataException("trade list too long");
            for (ulong i = 0; i < n; i++)
                into.Add(new TradeLine { Uid = r.ReadUInt32(), Id = r.ReadUInt32(), Count = r.ReadUInt32(), Grade = r.ReadByte() });
        }

        static int Count(BinaryReader r, int max)
        {
            ulong n = r.ReadUInt64();
            if (n > (ulong)max) throw new InvalidDataException("vec too long");
            return (int)n;
        }

        /// Returns null for anything malformed. Never throws on bad input.
        public static ServerMsg DecodeServer(byte[] buf, int len)
        {
            if (len <= 0 || len > MaxPacket) return null;
            try
            {
                using (var ms = new MemoryStream(buf, 0, len))
                using (var r = new BinaryReader(ms))
                {
                    switch (r.ReadUInt32())
                    {
                        case 0: return new Welcome { Id = r.ReadUInt32() };
                        case 1:
                        {
                            var s = new Snapshot { Tick = r.ReadUInt64() };
                            int np = Count(r, 512);
                            for (int i = 0; i < np; i++)
                                s.Players.Add(new PlayerState { Id = r.ReadUInt32(), X = r.ReadSingle(), Y = r.ReadSingle(), Hp = r.ReadUInt16(), MaxHp = r.ReadUInt16(), Level = r.ReadByte(), Class = r.ReadByte(), Look = r.ReadBytes(7), App = r.ReadBytes(7) });
                            int nm = Count(r, 512);
                            for (int i = 0; i < nm; i++)
                                s.Mobs.Add(new MobState { Id = r.ReadUInt32(), X = r.ReadSingle(), Y = r.ReadSingle(), Hp = r.ReadUInt32(), MaxHp = r.ReadUInt32(), Kind = r.ReadUInt16(), State = r.ReadByte() });
                            return s;
                        }
                        case 2:
                            return new Hit { Attacker = r.ReadUInt32(), Target = r.ReadUInt32(), Damage = r.ReadUInt32(), Kill = r.ReadByte() != 0 };
                        case 3:
                            return new QuestLog { Quest = r.ReadUInt16(), Title = Str(r), Text = Str(r), Progress = r.ReadUInt32(), Goal = r.ReadUInt32(), Status = r.ReadByte(), X = r.ReadSingle(), Y = r.ReadSingle(), Radius = r.ReadSingle() };
                        case 4:
                            return new SelfState { Hp = r.ReadUInt32(), MaxHp = r.ReadUInt32(), Resource = r.ReadUInt32(), Level = r.ReadByte(), Xp = r.ReadUInt32(), XpNext = r.ReadUInt32(), MaxFp = r.ReadUInt32(), Energy = r.ReadByte(), JobTier = r.ReadByte() };
                        case 5:
                        {
                            var d = new Dialogue { Npc = r.ReadUInt32(), Speaker = Str(r), Title = Str(r) };
                            int n = Count(r, 16);
                            for (int i = 0; i < n; i++) d.Lines.Add(Str(r));
                            d.Action = r.ReadByte(); d.Quest = r.ReadUInt16(); d.Reward = Str(r);
                            return d;
                        }
                        case 6: return new Notice { Kind = r.ReadByte(), Text = Str(r) };
                        case 7:
                        {
                            var z = new Zone { Name = Str(r) };
                            int nl = Count(r, 32);
                            for (int i = 0; i < nl; i++) z.Landmarks.Add(new LandmarkInfo { Name = Str(r), X = r.ReadSingle(), Y = r.ReadSingle(), Radius = r.ReadSingle() });
                            int nk = Count(r, 64);
                            for (int i = 0; i < nk; i++) z.Mobs.Add(new MobKindInfo { Kind = r.ReadUInt16(), Name = Str(r), Level = r.ReadByte(), Boss = r.ReadByte() != 0 });
                            z.HasArena = r.ReadByte() != 0;
                            if (z.HasArena) z.Arena = new ArenaInfo { X = r.ReadSingle(), Y = r.ReadSingle(), Radius = r.ReadSingle() };
                            return z;
                        }
                        case 8:
                        {
                            var m = new Npcs();
                            int nn = Count(r, 64);
                            for (int i = 0; i < nn; i++) m.Npc.Add(new NpcInfo { Id = r.ReadUInt32(), Name = Str(r), Title = Str(r), X = r.ReadSingle(), Y = r.ReadSingle(), Marker = r.ReadByte() });
                            int nd = Count(r, 64);
                            for (int i = 0; i < nd; i++) m.Nodes.Add(new NodeInfo { Id = r.ReadUInt32(), Name = Str(r), X = r.ReadSingle(), Y = r.ReadSingle() });
                            return m;
                        }
                        case 9:
                        {
                            var s = new Skills();
                            int n = Count(r, 32);
                            for (int i = 0; i < n; i++) s.List.Add(new SkillInfo { Id = r.ReadUInt16(), Name = Str(r), Level = r.ReadByte(), CooldownMs = r.ReadUInt32(), Cost = r.ReadUInt16(), Range = r.ReadUInt16(), Target = r.ReadByte(), Rank = r.ReadByte(), Uses = r.ReadUInt32(), Next = r.ReadUInt32() });
                            return s;
                        }
                        case 10:
                        {
                            var inv = new Inventory { Chunk = r.ReadByte(), Last = r.ReadByte() != 0 };
                            int n = Count(r, 16);
                            for (int i = 0; i < n; i++) inv.Items.Add(ReadItem(r));
                            return inv;
                        }
                        case 11: return new Channel { Secs = r.ReadByte() };
                        case 12: return new Died { RespawnSecs = r.ReadByte() };
                        case 13:
                        {
                            var e = new Equipment();
                            int n = Count(r, 16);
                            e.Slots = new uint[Mathf.Max(n, 11)];
                            for (int i = 0; i < n; i++) e.Slots[i] = r.ReadUInt32();
                            return e;
                        }
                        case 14:
                        {
                            var m = new Mastery();
                            int n = Count(r, 4);
                            m.Points = new uint[Mathf.Max(n, 8)];
                            for (int i = 0; i < n; i++) m.Points[i] = r.ReadUInt32();
                            return m;
                        }
                        case 15: return new Bags { Owned = r.ReadByte() };
                        case 16: return new Wallet { Kepeng = r.ReadUInt64() };
                        case 18:
                        {
                            var jb = new Job { Npc = r.ReadUInt16(), Tier = r.ReadByte(), Title = Str(r), NextTitle = Str(r) };
                            int n = Count(r, 8);
                            for (int i = 0; i < n; i++) jb.Rows.Add(new JobRow { Label = Str(r), Have = r.ReadUInt32(), Need = r.ReadUInt32() });
                            jb.CanAdvance = r.ReadByte() != 0;
                            return jb;
                        }
                        case 17:
                        {
                            var sh = new Shop { Npc = r.ReadUInt16(), Chunk = r.ReadByte(), Last = r.ReadByte() != 0 };
                            int n = Count(r, 8);
                            for (int i = 0; i < n; i++) sh.Entries.Add(new ShopItem { Info = ReadItem(r), Price = r.ReadUInt32() });
                            sh.Pande = r.ReadByte() != 0;
                            return sh;
                        }
                        case 19:
                        {
                            var pn = new PlayerNames { Full = r.ReadByte() != 0, Chunk = r.ReadByte(), Last = r.ReadByte() != 0 };
                            int n = Count(r, 512);
                            for (int i = 0; i < n; i++) pn.Names[r.ReadUInt32()] = Str(r);
                            return pn;
                        }
                        case 20: return new Chat { From = r.ReadUInt32(), Name = Str(r), Text = Str(r) };
                        case 21: return new SetBonus { Family = Str(r), Pieces = r.ReadByte(), HpPct = r.ReadByte(), DmgPct = r.ReadByte(), DefPct = r.ReadByte() };
                        case 22:
                        {
                            var d = new SnapshotDelta { Tick = r.ReadUInt64() };
                            int np = Count(r, 512);
                            for (int i = 0; i < np; i++)
                            {
                                var p = new PlayerDelta { Id = r.ReadUInt32(), X = r.ReadInt16(), Y = r.ReadInt16(), Hp = r.ReadUInt16() };
                                if (r.ReadByte() != 0)
                                    p.Rest = new PlayerRest { MaxHp = r.ReadUInt16(), Level = r.ReadByte(), Class = r.ReadByte(), Look = r.ReadBytes(7), App = r.ReadBytes(7) };
                                d.Players.Add(p);
                            }
                            int nm = Count(r, 512);
                            for (int i = 0; i < nm; i++)
                            {
                                var m = new MobDelta { Id = r.ReadUInt32(), X = r.ReadInt16(), Y = r.ReadInt16(), Hp = r.ReadUInt32() };
                                if (r.ReadByte() != 0)
                                    m.Rest = new MobRest { MaxHp = r.ReadUInt32(), Kind = r.ReadUInt16(), State = r.ReadByte() };
                                d.Mobs.Add(m);
                            }
                            int ng = Count(r, 512);
                            for (int i = 0; i < ng; i++) d.Gone.Add(r.ReadUInt32());
                            return d;
                        }
                        case 23: return new AttuneResult { Item = r.ReadUInt32(), Grade = r.ReadByte(), Result = r.ReadByte(), Text = Str(r) };
                        case 24:
                        {
                            var g = new Grades();
                            int ne = Count(r, 16);
                            g.Equip = new byte[ne];
                            for (int i = 0; i < ne; i++) g.Equip[i] = r.ReadByte();
                            int nb = Count(r, 128);
                            g.Bag = new byte[nb];
                            for (int i = 0; i < nb; i++) g.Bag[i] = r.ReadByte();
                            return g;
                        }
                        case 25:
                        {
                            var t = new AttuneRules();
                            for (int i = 0; i < 8; i++) t.Chances[i] = r.ReadByte();
                            for (int i = 0; i < 8; i++) t.Grains[i] = r.ReadByte();
                            for (int i = 0; i < 8; i++) t.Fees[i] = r.ReadUInt32();
                            for (int i = 0; i < 8; i++) t.Pct[i] = r.ReadByte();
                            return t;
                        }
                        case 26:
                        {
                            var pg = new PlayerGrades { Id = r.ReadUInt32() };
                            pg.Grades = r.ReadBytes(7);
                            return pg;
                        }
                        case 27:
                            return new SpiritState { Vessel = r.ReadUInt32(), Bond = r.ReadByte(), Strain = r.ReadByte(), Bound = r.ReadByte() != 0, Rank = r.ReadByte(), ReadySecs = r.ReadByte() };
                        case 28:
                            return new SpiritResult { Action = r.ReadByte(), Result = r.ReadByte(), Vessel = r.ReadUInt32(), Bond = r.ReadByte(), Text = Str(r) };
                        case 29:
                        {
                            var t = new SpiritRules { Site = r.ReadUInt16(), BindGrains = r.ReadByte(), RebindGrains = r.ReadByte(), RiteGrains = r.ReadByte(), DayCap = r.ReadByte(), WeekBond = r.ReadByte() };
                            for (int i = 0; i < 3; i++) t.Absorb[i] = r.ReadByte();
                            for (int i = 0; i < 3; i++) t.Every[i] = r.ReadByte();
                            for (int i = 0; i < 3; i++) t.BrandPct[i] = r.ReadByte();
                            return t;
                        }
                        case 30: return new SpiritAura { Id = r.ReadUInt32(), Vessel = r.ReadUInt32(), Rank = r.ReadByte() };
                        case 31: return new TradeInvite { From = r.ReadUInt32(), Name = Str(r) };
                        case 32:
                        {
                            var t = new TradeState { With = r.ReadUInt32(), WithName = Str(r) };
                            ReadTradeLines(r, t.Mine);
                            ReadTradeLines(r, t.Theirs);
                            t.MineKepeng = r.ReadUInt64(); t.TheirsKepeng = r.ReadUInt64();
                            t.MineOk = r.ReadByte() != 0; t.TheirsOk = r.ReadByte() != 0;
                            return t;
                        }
                        case 33: return new TradeClosed { Result = r.ReadByte(), Text = Str(r) };
                        case 34: return new PartyInvite { From = r.ReadUInt32(), Name = Str(r) };
                        case 35:
                        {
                            var t = new PartyState { Leader = r.ReadUInt32() };
                            ulong n = r.ReadUInt64();
                            if (n > MaxPacket) throw new InvalidDataException("party too long");
                            for (ulong i = 0; i < n; i++)
                                t.Members.Add(new PartyMember { Id = r.ReadUInt32(), Name = Str(r), Hp = r.ReadUInt16(), MaxHp = r.ReadUInt16(), Level = r.ReadByte(), Class = r.ReadByte() });
                            return t;
                        }
                        case 36: return new Speech { Npc = r.ReadUInt32(), Speaker = Str(r), Text = Str(r), Secs = r.ReadSingle(), Voice = Str(r) };
                        case 37: return new MobCast { Mob = r.ReadUInt32(), Shape = r.ReadByte(), X = r.ReadInt16(), Y = r.ReadInt16(), Radius = r.ReadInt16(), Ms = r.ReadUInt16(), Seq = r.ReadUInt16() };
                        default: return null;
                    }
                }
            }
            catch (Exception) { return null; }
        }
    }
}
