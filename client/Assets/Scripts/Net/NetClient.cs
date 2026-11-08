using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace Lemurian.Net
{
    /// UDP client. Receives on a background thread, hands messages to the main thread via a queue.
    /// Sends INTENT only; sequence numbers strictly increase.
    public sealed class NetClient
    {
        readonly UdpClient _udp;
        readonly Thread _rx;
        volatile bool _running = true;
        uint _seq;
        public readonly ConcurrentQueue<ServerMsg> Inbox = new ConcurrentQueue<ServerMsg>();

        public NetClient(string host, int port)
        {
            _udp = new UdpClient();
            _udp.Connect(host, port);
            _rx = new Thread(RecvLoop) { IsBackground = true, Name = "lemurian-rx" };
            _rx.Start();
        }

        void RecvLoop()
        {
            var any = new IPEndPoint(IPAddress.Any, 0);
            while (_running)
            {
                try
                {
                    var data = _udp.Receive(ref any);
                    var msg = Codec.DecodeServer(data, data.Length);
                    if (msg != null) Inbox.Enqueue(msg);
                }
                catch (SocketException) { if (!_running) return; }
                catch (System.ObjectDisposedException) { return; }
            }
        }

        void Send(byte[] b) { try { _udp.Send(b, b.Length); } catch (SocketException) { } }

        /// Character token kept on this device (0 = no persistence): it identifies the saved character on the server.
        public ulong Token;
        /// Appearance chosen in the creator: gender, skin tone, hair colour, eye colour, height, build.
        public byte[] App = new byte[7];
        public void SendHello(string name, ushort cls) => Send(Codec.Hello(name, cls, Token, App));
        public void SendInput(float x, float y) => Send(Codec.Input(++_seq, x, y));
        public void SendCast(ushort skill, uint target) => Send(Codec.Cast(++_seq, skill, target));
        public void SendAttack(uint target) => Send(Codec.Attack(++_seq, target));
        public void SendInteract(uint target) => Send(Codec.Interact(++_seq, target));
        public void SendAccept(ushort quest) => Send(Codec.Accept(++_seq, quest));
        public void SendTurnIn(ushort quest) => Send(Codec.TurnIn(++_seq, quest));
        public void SendEquip(uint uid) => Send(Codec.Equip(++_seq, uid));
        public void SendUnequip(byte slot) => Send(Codec.Unequip(++_seq, slot));
        public void SendBuy(ushort npc, uint item, ushort count) => Send(Codec.Buy(++_seq, npc, item, count));
        public void SendSell(ushort npc, uint uid, ushort count) => Send(Codec.Sell(++_seq, npc, uid, count));
        public void SendJobAdvance(ushort npc) => Send(Codec.JobAdvance(++_seq, npc));
        public void SendRun(bool on) => Send(Codec.Run(++_seq, on));
        public void SendUseItem(uint uid) => Send(Codec.UseItem(++_seq, uid));
        public void SendStance(bool relaxed) => Send(Codec.Stance(++_seq, relaxed));
        public void SendChoose(ushort quest, byte choice) => Send(Codec.Choose(++_seq, quest, choice));
        public void SendChat(string text) => Send(Codec.ChatMessage(++_seq, text));
        public void SendAsk(uint npc, string text) => Send(Codec.Ask(++_seq, npc, text));
        public void SendAttune(ushort npc, uint uid) => Send(Codec.Attune(++_seq, npc, uid));
        public void SendSpirit(ushort site, byte action) => Send(Codec.Spirit(++_seq, site, action));
        public void SendMoveItem(ushort from, ushort to) => Send(Codec.MoveItem(++_seq, from, to));
        public void SendTradeInvite(uint target) => Send(Codec.TradeInvite(++_seq, target));
        public void SendTradeAccept(uint from) => Send(Codec.TradeAccept(++_seq, from));
        public void SendTradeOffer(uint uid) => Send(Codec.TradeOffer(++_seq, uid));
        public void SendTradeWithdraw(uint uid) => Send(Codec.TradeWithdraw(++_seq, uid));
        public void SendTradeKepeng(ulong amount) => Send(Codec.TradeKepeng(++_seq, amount));
        public void SendTradeLock(bool on) => Send(Codec.TradeLock(++_seq, on));
        public void SendTradeCancel() => Send(Codec.TradeCancel(++_seq));
        public void SendPartyInvite(uint target) => Send(Codec.PartyInvite(++_seq, target));
        public void SendPartyAccept(uint from) => Send(Codec.PartyAccept(++_seq, from));
        public void SendPartyLeave() => Send(Codec.PartyLeave(++_seq));

        public void Close() { _running = false; _udp.Close(); }
    }
}
