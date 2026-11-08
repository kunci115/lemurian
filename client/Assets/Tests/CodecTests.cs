// Asserts the SAME golden bytes as server/crates/protocol/src/lib.rs (mod golden).
using System;
using System.Text;
using Lemurian.Net;
using NUnit.Framework;

namespace Lemurian.Tests
{
    public class CodecTests
    {
        static string Hex(byte[] b) { var sb = new StringBuilder(); foreach (var x in b) sb.Append(x.ToString("x2")); return sb.ToString(); }
        static byte[] FromHex(string h) { var b = new byte[h.Length / 2]; for (int i = 0; i < b.Length; i++) b[i] = Convert.ToByte(h.Substring(i * 2, 2), 16); return b; }
        static T Decode<T>(string hex) where T : ServerMsg { var b = FromHex(hex); return (T)Codec.DecodeServer(b, b.Length); }

        [Test] public void Hello() => Assert.AreEqual("00000000020000000000000061620100" + "0700000000000000" + "01020304050607", Hex(Codec.Hello("ab", 1, 7, new byte[] { 1, 2, 3, 4, 5, 6, 7 })));
        [Test] public void Input() => Assert.AreEqual("01000000070000000000803f000080bf", Hex(Codec.Input(7, 1f, -1f)));
        [Test] public void Attack() => Assert.AreEqual("020000000200000009000000", Hex(Codec.Attack(2, 9)));
        [Test] public void Cast() => Assert.AreEqual("0300000003000000650041420f00", Hex(Codec.Cast(3, 101, 1000001)));
        [Test] public void Interact() => Assert.AreEqual("0400000004000000c1c62d00", Hex(Codec.Interact(4, 3000001)));
        [Test] public void Accept() => Assert.AreEqual("0500000005000000e903", Hex(Codec.Accept(5, 1001)));
        [Test] public void TurnIn() => Assert.AreEqual("0600000006000000ea03", Hex(Codec.TurnIn(6, 1002)));
        [Test] public void Choose() => Assert.AreEqual("0700000007000000d40701", Hex(Codec.Choose(7, 2004, 1)));
        [Test] public void Equip() => Assert.AreEqual("0800000008000000" + "11270000", Hex(Codec.Equip(8, 10001)));
        [Test] public void RunMessage() => Assert.AreEqual("0b000000" + "04000000" + "01", Hex(Codec.Run(4, true)));
        [Test] public void UseItemMessage() => Assert.AreEqual("0c000000" + "05000000" + "09000000", Hex(Codec.UseItem(5, 9)));
        [Test] public void BuyMessage() => Assert.AreEqual("0d000000" + "06000000" + "0b00" + "1d250000" + "0300", Hex(Codec.Buy(6, 11, 9501, 3)));
        [Test] public void SellMessage() => Assert.AreEqual("0e000000" + "07000000" + "0c00" + "04000000" + "0200", Hex(Codec.Sell(7, 12, 4, 2)));
        [Test] public void DecodeWallet() { Assert.AreEqual(300ul, Decode<Wallet>("10000000" + "2c01000000000000").Kepeng); }
        [Test] public void JobAdvanceMessage() => Assert.AreEqual("0f000000" + "08000000" + "0d00", Hex(Codec.JobAdvance(8, 13)));
        [Test] public void ChatMessage() => Assert.AreEqual("10000000" + "08000000" + "0200000000000000" + "6869", Hex(Codec.ChatMessage(8, "hi")));
        [Test] public void AskMessage() => Assert.AreEqual("1e000000" + "09000000" + "c1c62d00" + "0200000000000000" + "6869", Hex(Codec.Ask(9, 3000001, "hi")));
        [Test] public void DecodeJob()
        {
            var j = Decode<Job>("12000000" + "0d00" + "01" + "0100000000000000" + "41" + "0100000000000000" + "42" + "0100000000000000" + "0100000000000000" + "4c" + "05000000" + "1e000000" + "01");
            Assert.AreEqual(13, j.Npc); Assert.AreEqual("A", j.Title); Assert.AreEqual("B", j.NextTitle);
            Assert.AreEqual(1, j.Rows.Count); Assert.AreEqual("L", j.Rows[0].Label); Assert.AreEqual(5u, j.Rows[0].Have); Assert.AreEqual(30u, j.Rows[0].Need); Assert.IsTrue(j.CanAdvance);
        }
        [Test] public void DecodeBags() { Assert.AreEqual(2, Decode<Bags>("0f000000" + "02").Owned); }
        [Test] public void StanceMessage() => Assert.AreEqual("0a000000" + "03000000" + "01", Hex(Codec.Stance(3, true)));
        [Test] public void Unequip() => Assert.AreEqual("0900000009000000" + "07", Hex(Codec.Unequip(9, 7)));

        [Test] public void DecodeWelcome() => Assert.AreEqual(5u, Decode<Welcome>("0000000005000000").Id);

        [Test]
        public void DecodeHit()
        {
            var h = Decode<Hit>("0200000001000000020000001600000001");
            Assert.AreEqual(22u, h.Damage); Assert.IsTrue(h.Kill);
        }

        [Test]
        public void DecodeSnapshot()
        {
            var s = Decode<Snapshot>("01000000" + "0300000000000000"
                + "0100000000000000" + "01000000" + "0000803f" + "00000040" + "7800" + "9000" + "02" + "01" + "11220000314100" + "01020304050607"
                + "0100000000000000" + "09000000" + "00000000" + "00000000" + "50000000" + "64000000" + "0300" + "01");
            Assert.AreEqual(3ul, s.Tick);
            Assert.AreEqual(1, s.Players.Count); Assert.AreEqual(2f, s.Players[0].Y);
            Assert.AreEqual(120, s.Players[0].Hp); Assert.AreEqual(2, s.Players[0].Level);
            Assert.AreEqual(7, s.Players[0].Look.Length); Assert.AreEqual(0x11, s.Players[0].Look[0]); Assert.AreEqual(0x41, s.Players[0].Look[5]); Assert.AreEqual(7, s.Players[0].App.Length); Assert.AreEqual(3, s.Players[0].App[2]);
            Assert.AreEqual(80, s.Mobs[0].Hp); Assert.AreEqual(3, s.Mobs[0].Kind); Assert.AreEqual(1, s.Mobs[0].State);
        }

        [Test]
        public void DecodeQuestLog()
        {
            var q = Decode<QuestLog>("03000000" + "e903" + "0100000000000000" + "41" + "0100000000000000" + "42" + "03000000" + "05000000" + "01" + "00004841" + "000080c0" + "0000c040");
            Assert.AreEqual(1001, q.Quest); Assert.AreEqual("A", q.Title); Assert.AreEqual("B", q.Text);
            Assert.AreEqual(3u, q.Progress); Assert.AreEqual(5u, q.Goal); Assert.AreEqual(1, q.Status);
            Assert.AreEqual(12.5f, q.X); Assert.AreEqual(-4f, q.Y); Assert.AreEqual(6f, q.Radius);
        }

        [Test]
        public void DecodeSnapshotDelta()
        {
            var d = Decode<SnapshotDelta>("16000000" + "0300000000000000" + "0100000000000000"
                + "01000000" + "c800" + "2c01" + "0400" + "01" + "0500" + "06" + "07" + "00000000000000" + "00000000000000"
                + "0000000000000000"
                + "0200000000000000" + "09000000" + "0a000000");
            Assert.AreEqual(3ul, d.Tick);
            Assert.AreEqual(1, d.Players.Count); Assert.AreEqual(200, d.Players[0].X); Assert.AreEqual(300, d.Players[0].Y);
            Assert.AreEqual(4, d.Players[0].Hp); Assert.AreEqual(5, d.Players[0].Rest.MaxHp);
            Assert.AreEqual(6, d.Players[0].Rest.Level); Assert.AreEqual(7, d.Players[0].Rest.Class);
            Assert.AreEqual(0, d.Mobs.Count);
            Assert.AreEqual(2, d.Gone.Count); Assert.AreEqual(9u, d.Gone[0]); Assert.AreEqual(10u, d.Gone[1]);
        }

        [Test]
        public void DecodeSnapshotDeltaMob()
        {
            // Same bytes as server/crates/protocol/src/lib.rs delta_mob_golden.
            var d = Decode<SnapshotDelta>("16000000" + "0700000000000000" + "0000000000000000"
                + "0100000000000000" + "09000000" + "6400" + "38ff" + "50000000" + "01" + "78000000" + "0300" + "01"
                + "0000000000000000");
            Assert.AreEqual(0, d.Players.Count);
            Assert.AreEqual(1, d.Mobs.Count);
            Assert.AreEqual(9u, d.Mobs[0].Id);
            Assert.AreEqual(100, d.Mobs[0].X);
            Assert.AreEqual(-200, d.Mobs[0].Y);
            Assert.AreEqual(80, d.Mobs[0].Hp);
            Assert.AreEqual(120, d.Mobs[0].Rest.MaxHp);
            Assert.AreEqual(3, d.Mobs[0].Rest.Kind);
            Assert.AreEqual(1, d.Mobs[0].Rest.State);
            Assert.AreEqual(0, d.Gone.Count);
        }

        [Test]
        public void DecodeSelfState()
        {
            var s = Decode<SelfState>("04000000" + "64000000" + "78000000" + "32000000" + "02" + "82000000" + "04010000" + "68000000" + "4d" + "02");
            Assert.AreEqual(104u, s.MaxFp); Assert.AreEqual(77, s.Energy); Assert.AreEqual(2, s.JobTier);
            Assert.AreEqual(100u, s.Hp); Assert.AreEqual(120u, s.MaxHp); Assert.AreEqual(50u, s.Resource);
            Assert.AreEqual(2, s.Level); Assert.AreEqual(130u, s.Xp); Assert.AreEqual(260u, s.XpNext);
        }

        [Test]
        public void DecodeDialogue()
        {
            var d = Decode<Dialogue>("05000000" + "c1c62d00" + "0100000000000000" + "41" + "0100000000000000" + "54"
                + "0100000000000000" + "0200000000000000" + "6869" + "01" + "e903" + "0100000000000000" + "52");
            Assert.AreEqual(3000001u, d.Npc); Assert.AreEqual("A", d.Speaker); Assert.AreEqual("T", d.Title);
            Assert.AreEqual(1, d.Lines.Count); Assert.AreEqual("hi", d.Lines[0]);
            Assert.AreEqual(1, d.Action); Assert.AreEqual(1001, d.Quest); Assert.AreEqual("R", d.Reward);
        }

        [Test]
        public void DecodeSpeech()
        {
            var s = Decode<Speech>("24000000" + "c1c62d00" + "0200000000000000" + "6162" + "0200000000000000" + "6869" + "0000c03f" + "0000000000000000");
            Assert.AreEqual(3000001u, s.Npc); Assert.AreEqual("ab", s.Speaker); Assert.AreEqual("hi", s.Text);
            Assert.AreEqual(1.5f, s.Secs); Assert.AreEqual("", s.Voice);
        }

        [Test]
        public void DecodeNoticeChannelDied()
        {
            var n = Decode<Notice>("06000000" + "02" + "0100000000000000" + "78");
            Assert.AreEqual(2, n.Kind); Assert.AreEqual("x", n.Text);
            Assert.AreEqual(10, Decode<Channel>("0b0000000a").Secs);
            Assert.AreEqual(3, Decode<Died>("0c00000003").RespawnSecs);
        }

        [Test]
        public void DecodePlayerNames()
        {
            var n = Decode<PlayerNames>("13000000" + "01" + "00" + "01" + "0100000000000000" + "05000000" + "0200000000000000" + "6162");
            Assert.IsTrue(n.Full); Assert.AreEqual(0, n.Chunk); Assert.IsTrue(n.Last);
            Assert.AreEqual("ab", n.Names[5u]);
        }

        [Test]
        public void DecodeChat()
        {
            var n = Decode<Chat>("14000000" + "05000000" + "0200000000000000" + "6162" + "0200000000000000" + "6869");
            Assert.AreEqual(5u, n.From); Assert.AreEqual("ab", n.Name); Assert.AreEqual("hi", n.Text);
        }

        [Test]
        public void DecodeSetBonus()
        {
            var b = Decode<SetBonus>("15000000" + "0200000000000000" + "4b75" + "03" + "05" + "05" + "00");
            Assert.AreEqual("Ku", b.Family); Assert.AreEqual(3, b.Pieces);
            Assert.AreEqual(5, b.HpPct); Assert.AreEqual(5, b.DmgPct); Assert.AreEqual(0, b.DefPct);
        }

        [Test] public void AttuneMessage() => Assert.AreEqual("11000000" + "07000000" + "0d00" + "05000000", Hex(Codec.Attune(7, 13, 5)));

        [Test]
        public void DecodeAttuneResult()
        {
            var a = Decode<AttuneResult>("17000000" + "11270000" + "05" + "01" + "0200000000000000" + "6f6b");
            Assert.AreEqual(10001u, a.Item); Assert.AreEqual(5, a.Grade); Assert.AreEqual(1, a.Result); Assert.AreEqual("ok", a.Text);
        }

        [Test]
        public void DecodeGrades()
        {
            var g = Decode<Grades>("18000000" + "0200000000000000" + "0100" + "0100000000000000" + "03");
            Assert.AreEqual(2, g.Equip.Length); Assert.AreEqual(1, g.Equip[0]); Assert.AreEqual(0, g.Equip[1]);
            Assert.AreEqual(1, g.Bag.Length); Assert.AreEqual(3, g.Bag[0]);
        }

        [Test]
        public void DecodeAttuneRules()
        {
            var t = Decode<AttuneRules>("19000000"
                + "00646464643c2819" + "0001010202030406"
                + "0000000028000000500000008c000000dc0000007c0100008a0200004c040000"
                + "0004080c1014191e");
            Assert.AreEqual(100, t.Chances[1]); Assert.AreEqual(60, t.Chances[5]); Assert.AreEqual(25, t.Chances[7]);
            Assert.AreEqual(6, t.Grains[7]); Assert.AreEqual(1100u, t.Fees[7]); Assert.AreEqual(30, t.Pct[7]);
        }

        [Test] public void SpiritMessage() => Assert.AreEqual("12000000" + "07000000" + "0100" + "00", Hex(Codec.Spirit(7, 1, 0)));
        [Test] public void MoveItemMessage() => Assert.AreEqual("13000000" + "0a000000" + "0300" + "0800", Hex(Codec.MoveItem(10, 3, 8)));
        [Test] public void DecodeSpiritState()
        {
            var s = Decode<SpiritState>("1b000000" + "f6230000" + "3f" + "02" + "01" + "03" + "0c");
            Assert.AreEqual(9206u, s.Vessel); Assert.AreEqual(63, s.Bond); Assert.AreEqual(2, s.Strain);
            Assert.IsTrue(s.Bound); Assert.AreEqual(3, s.Rank); Assert.AreEqual(12, s.ReadySecs);
        }
        [Test] public void DecodeSpiritResult()
        {
            var s = Decode<SpiritResult>("1c000000" + "02" + "01" + "f6230000" + "3f" + "0200000000000000" + "6f6b");
            Assert.AreEqual(2, s.Action); Assert.AreEqual(1, s.Result); Assert.AreEqual(9206u, s.Vessel);
            Assert.AreEqual(63, s.Bond); Assert.AreEqual("ok", s.Text);
        }
        [Test] public void DecodeSpiritRules()
        {
            var t = Decode<SpiritRules>("1d000000" + "0100" + "02" + "01" + "01" + "14" + "0f" + "19232d" + "040303" + "0a0a0f");
            Assert.AreEqual(1, t.Site); Assert.AreEqual(2, t.BindGrains); Assert.AreEqual(1, t.RebindGrains);
            Assert.AreEqual(1, t.RiteGrains); Assert.AreEqual(20, t.DayCap); Assert.AreEqual(15, t.WeekBond);
            Assert.AreEqual(new byte[] { 25, 35, 45 }, t.Absorb);
            Assert.AreEqual(new byte[] { 4, 3, 3 }, t.Every);
            Assert.AreEqual(new byte[] { 10, 10, 15 }, t.BrandPct);
        }
        [Test] public void DecodeSpiritAura()
        {
            var a = Decode<SpiritAura>("1e000000" + "01000000" + "f6230000" + "03");
            Assert.AreEqual(1u, a.Id); Assert.AreEqual(9206u, a.Vessel); Assert.AreEqual(3, a.Rank);
            var gone = Decode<SpiritAura>("1e000000" + "01000000" + "00000000" + "00");
            Assert.AreEqual(0u, gone.Vessel); Assert.AreEqual(0, gone.Rank);
        }

        [Test]
        public void DecodePlayerGrades()
        {
            var p = Decode<PlayerGrades>("1a000000" + "05000000" + "00000000000000");
            Assert.AreEqual(5u, p.Id); Assert.AreEqual(7, p.Grades.Length); Assert.AreEqual(0, p.Grades[5]);
        }

        [Test]
        public void DecodeNpcsAndSkills()
        {
            var m = Decode<Npcs>("08000000" + "0100000000000000"
                + "c1c62d00" + "0100000000000000" + "41" + "0100000000000000" + "54" + "0000803f" + "00000040" + "01"
                + "0000000000000000");
            Assert.AreEqual(1, m.Npc.Count); Assert.AreEqual("A", m.Npc[0].Name); Assert.AreEqual(1, m.Npc[0].Marker); Assert.AreEqual(0, m.Nodes.Count);
            var s = Decode<Skills>("09000000" + "0100000000000000" + "6500" + "0100000000000000" + "52" + "01" + "dc050000" + "0a00" + "1900" + "01" + "02" + "23000000" + "5a000000");
            Assert.AreEqual(2, s.List[0].Rank); Assert.AreEqual(35u, s.List[0].Uses); Assert.AreEqual(90u, s.List[0].Next);
            Assert.AreEqual(101, s.List[0].Id); Assert.AreEqual(1500u, s.List[0].CooldownMs); Assert.AreEqual(25, s.List[0].Range); Assert.AreEqual(1, s.List[0].Target);
        }

        [Test]
        public void DecodeEquipmentAndInventory()
        {
            var e = Decode<Equipment>("0d000000" + "0200000000000000" + "01000000" + "02000000");
            Assert.AreEqual(1u, e.Slots[0]); Assert.AreEqual(2u, e.Slots[1]);
            var inv = Decode<Inventory>("0a000000" + "00" + "01" + "0100000000000000" + "11270000" + "09000000" + "0100000000000000" + "4e" + "0100000000000000" + "44" + "01000000" + "00" + "01" + "04" + "1600" + "0000" + "0600" + "07" + "03" + "01" + "05000000" + "02");
            Assert.AreEqual(0, inv.Chunk); Assert.IsTrue(inv.Last); Assert.AreEqual(1, inv.Items.Count);
            var it = inv.Items[0];
            Assert.AreEqual(10001u, it.Id); Assert.AreEqual(9u, it.Uid); Assert.AreEqual("N", it.Name); Assert.AreEqual(1, it.Slot); Assert.AreEqual(4, it.Level);
            Assert.AreEqual(22, it.Hp); Assert.AreEqual(6, it.Def); Assert.AreEqual(7, it.Classes); Assert.AreEqual(3, it.WType); Assert.IsTrue(it.Usable); Assert.AreEqual(5u, it.Sell);
            var m = Decode<Mastery>("0e000000" + "0200000000000000" + "0a000000" + "00000000");
            Assert.AreEqual(10u, m.Points[0]); Assert.AreEqual(0u, m.Points[1]); Assert.AreEqual(8, m.Points.Length);
        }

        [Test]
        public void TradeMessagesMatchTheRustGoldens()
        {
            Assert.AreEqual("14000000" + "0b000000" + "42420f00", Hex(Codec.TradeInvite(11, 1000002)));
            Assert.AreEqual("15000000" + "11000000" + "42420f00", Hex(Codec.TradeAccept(17, 1000002)));
            Assert.AreEqual("16000000" + "0c000000" + "29230000", Hex(Codec.TradeOffer(12, 9001)));
            Assert.AreEqual("17000000" + "10000000" + "07000000", Hex(Codec.TradeWithdraw(16, 7)));
            Assert.AreEqual("18000000" + "0d000000" + "fa00000000000000", Hex(Codec.TradeKepeng(13, 250)));
            Assert.AreEqual("19000000" + "0e000000" + "01", Hex(Codec.TradeLock(14, true)));
            Assert.AreEqual("1a000000" + "0f000000", Hex(Codec.TradeCancel(15)));
        }

        [Test]
        public void DecodeTradeStateAndClosed()
        {
            var t = Decode<TradeState>("20000000" + "05000000" + "02000000000000006162"
                + "0100000000000000" + "29230000" + "11270000" + "02000000" + "03"
                + "0000000000000000" + "0000000000000000" + "0000000000000000" + "01" + "01");
            Assert.AreEqual(5u, t.With); Assert.AreEqual("ab", t.WithName);
            Assert.AreEqual(1, t.Mine.Count); Assert.AreEqual(0, t.Theirs.Count);
            Assert.AreEqual(9001u, t.Mine[0].Uid); Assert.AreEqual(10001u, t.Mine[0].Id);
            Assert.AreEqual(2u, t.Mine[0].Count); Assert.AreEqual(3, t.Mine[0].Grade);
            Assert.IsTrue(t.MineOk); Assert.IsTrue(t.TheirsOk); Assert.AreEqual(0ul, t.MineKepeng);
            var c = Decode<TradeClosed>("21000000" + "01" + "02000000000000006f6b");
            Assert.AreEqual(1, c.Result); Assert.AreEqual("ok", c.Text);
        }

        [Test]
        public void PartyMessages()
        {
            // Tags 27..29 client-side, mirroring protocol::ClientMsg (docs/design/party.md).
            Assert.AreEqual("1b000000" + "0b000000" + "42420f00", Hex(Codec.PartyInvite(11, 1000002)));
            Assert.AreEqual("1c000000" + "11000000" + "42420f00", Hex(Codec.PartyAccept(17, 1000002)));
            Assert.AreEqual("1d000000" + "12000000", Hex(Codec.PartyLeave(18)));
        }

        [Test]
        public void DecodePartyInviteAndRoster()
        {
            var i = Decode<PartyInvite>("22000000" + "05000000" + "02000000000000006162");
            Assert.AreEqual(5u, i.From); Assert.AreEqual("ab", i.Name);
            var s = Decode<PartyState>("23000000" + "05000000" + "0200000000000000"
                + "05000000" + "0200000000000000" + "6162" + "7800" + "c800" + "09" + "02"
                + "07000000" + "0200000000000000" + "6364" + "0f00" + "2800" + "03" + "04");
            Assert.AreEqual(5u, s.Leader); Assert.AreEqual(2, s.Members.Count);
            Assert.AreEqual("ab", s.Members[0].Name); Assert.AreEqual(120, s.Members[0].Hp);
            Assert.AreEqual(200, s.Members[0].MaxHp); Assert.AreEqual(9, s.Members[0].Level);
            Assert.AreEqual(4, s.Members[1].Class);
            var empty = Decode<PartyState>("23000000" + "00000000" + "0000000000000000");
            Assert.AreEqual(0, empty.Members.Count);
        }

        [Test]
        public void GarbageNeverThrows()
        {
            Assert.IsNull(Codec.DecodeServer(new byte[] { 1, 2, 3 }, 3));
            Assert.IsNull(Codec.DecodeServer(new byte[0], 0));
            var huge = FromHex("01000000" + "0000000000000000" + "ffffffffffffffff");
            Assert.IsNull(Codec.DecodeServer(huge, huge.Length));
            var hugeStr = FromHex("06000000" + "02" + "ffffffffffffff7f");
            Assert.IsNull(Codec.DecodeServer(hugeStr, hugeStr.Length));
        }
    }
}
