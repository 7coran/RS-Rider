using System;
using System.IO;
using Sapien.Combat;
using Sapien.Loot;

namespace Sapien.Accounts
{
    public sealed partial class Resident
    {
        /// <summary>What was offered to the neighbour, and how both records stand here while they are on their way in or out.</summary>
        internal Crossing AccountGoes, Goes;
        /// <summary>What the store had last, when the server they came from went down in the very moment they left it.</summary>
        internal byte[] AccountWas, Was;
        /// <summary>Between two servers, or gone but not stored yet: nobody may forget them because they are silent.</summary>
        internal bool OnTheWay => At is Stage.Crossing or Stage.Over or Stage.Leaving;
    }

    // Going over to a server beside this one in the middle of the game, between two ticks and without a new connection.
    //
    //     here: MayGo -> Pack -> Went, or Back when the line broke        there: Read -> Arrive
    //
    // Whoever has just arrived plays on at once. Until the store says that the other server's last word is in it, a few thousandths of a second later,
    // nothing passes between them and anybody else (Belongings.Unsettled): what they ask for meanwhile they ask again, and it is done then.
    public sealed partial class Roster
    {
        internal bool Settled(Resident r) => Keeper.CanExchange(r.Key) && Keeper.CanExchange(r.AccountKey);

        /// <summary>Whether this player can be handed to a neighbour now.</summary>
        public bool MayGo(Body b) =>
            !Lost && MoveTo == null && _byBody.TryGetValue(b, out var r) && r.At == Resident.Stage.In && r.Desk == null && Settled(r)
            && b.Goods.Passed == r.Passed && b.Goods.Bank.Passed == r.Banked && b.Goods.Market.Passed == r.Dealt;

        /// <summary>At the end of a tick, after <see cref="Step"/>: all that is kept of this player, for the neighbour. They stay ours until <see cref="Went"/>.</summary>
        public void Pack(Body b, BinaryWriter w)
        {
            var r = _byBody[b];
            Here(r);
            // both or neither: MayGo has seen that both can
            if (!Keeper.Offer(r.AccountKey, out r.AccountGoes) || !Keeper.Offer(r.Key, out r.Goes)) throw new InvalidOperationException("this player can't go now");
            r.At = Resident.Stage.Over;
            w.Write(r.Who.Id); w.Write(r.Who.Person); w.Write(r.Entry.Place);
            Write(w, in r.AccountGoes); Write(w, in r.Goes);
        }

        static void Write(BinaryWriter w, in Crossing c) { w.Write(c.From); w.Write(c.Moves); w.Write(c.Body.Length); w.Write(c.Body); }
        static Crossing ReadCrossing(BinaryReader r, RecordKey key) => new Crossing { Key = key, From = r.ReadInt32(), Moves = r.ReadInt32(), Body = r.ReadBytes(r.ReadInt32()) };

        /// <summary>The neighbour has them. From here on they are that server's.</summary>
        public void Went(Body b, int server)
        {
            if (!_byBody.Remove(b, out var r)) return;
            Keeper.Handed(in r.AccountGoes, server);
            Keeper.Handed(in r.Goes, server);
            r.HoldsAccount = r.HoldsCharacter = false;
            Forget(r);
        }

        /// <summary>
        /// The line to the neighbour broke, and they play on here. They stay unsettled until it is known that the neighbour never got them (<see cref="Sure"/>);
        /// when it did get them, <see cref="Went"/> after all: what they did here since then is as if it had never been.
        /// </summary>
        /// <param name="with">What was packed, read again: their belongings were made anew from it.</param>
        public void Back(Body b, Resident with)
        {
            if (!_byBody.TryGetValue(b, out var r)) return;
            (r.At, r.Book, r.Entry, r.Save) = (Resident.Stage.In, with.Book, with.Entry, with.Save);
            b.Goods.Restore(r.Save);
            Attach(r);
            Keeper.Hold(r.AccountKey, r.Book.Write);
            b.Goods.Unsettled = true;
            Seen(r);
        }
        public void Sure(Body b) { if (_byBody.TryGetValue(b, out var r)) { Keeper.Keep(r.AccountKey); Keeper.Keep(r.Key); } }

        /// <summary>Whom a neighbour hands over. Null when what it says can't be read.</summary>
        public Resident Read(BinaryReader from)
        {
            var r = new Resident { Who = new Account { Id = from.ReadInt64(), Person = from.ReadInt64() }, Proof = "" };
            byte place = from.ReadByte();
            r.AccountKey = RecordKey.Account(r.Who.Id);
            r.AccountGoes = ReadCrossing(from, r.AccountKey);
            if (!AccountSave.Read(r.AccountGoes.Body, out var book) || book.At(place) is not { } entry) return null;
            (r.Book, r.Entry, r.Key) = (book, entry, AccountSave.KeyOf(r.Who.Id, entry));
            r.Goes = ReadCrossing(from, r.Key);
            if (CharacterSave.Read(r.Goes.Body, out var save) != CharacterSave.ReadResult.Ok) return null;
            (r.Save, save.Name) = (save, entry.Who.Name);
            return r;
        }

        /// <summary>
        /// They stand here now, with their belongings made: like <see cref="Enter"/> for somebody a neighbour handed over. False when that is old news, and
        /// they are to go out of the world again.
        /// </summary>
        public bool Arrive(Resident r, Body body)
        {
            if (_byAccount.TryGetValue(r.Who.Id, out var there) && there.At != Resident.Stage.In)
            {
                // somebody who knocked here and was not in yet, or whose last word is still on its way out; or they came over before and left at once,
                // while the neighbour had them back: then what they were here is as if it had never been, and nothing of it is stored
                if (there.At != Resident.Stage.Leaving) Forget(there);
                else if (Keeper.CanArrive(in r.AccountGoes) && Keeper.CanArrive(in r.Goes)) { there.HoldsAccount = there.HoldsCharacter = false; Forget(there); }
            }
            (r.At, r.Body) = (Resident.Stage.In, body);
            _byBody[body] = r;
            body.Goods.Restore(r.Save);
            Attach(r);
            body.Goods.Unsettled = true;
            // both or neither
            bool ours = !_byAccount.ContainsKey(r.Who.Id) && Keeper.CanArrive(in r.AccountGoes) && Keeper.CanArrive(in r.Goes)
                && Keeper.Arrive(in r.AccountGoes, r.Book.Write) && Keeper.Arrive(in r.Goes, buffer => Write(r, buffer));
            if (ours)
            {
                r.HoldsAccount = r.HoldsCharacter = true;
                _byAccount[r.Who.Id] = r;
                _all.Add(r);
                Seen(r);
            }
            else r.At = Resident.Stage.Crossing;        // nothing of them is stored here
            return ours;
        }

        void Attach(Resident r)
        {
            r.Body.Goods.Bank = new Banker(r.Body.Goods, r.Book.Bank);
            r.Body.Goods.Market = new Market.Trafficker(r.Body.Goods, r.Book.Mailbox, Market, r.Who.Id);
            r.Dealt = 0;
        }

        /// <summary>
        /// The server they came from went down before its last word was stored. What it told us may rest on trades that never happened, so account and
        /// character are both what the store had last.
        /// </summary>
        void SentBack(Resident r, in KeeperEvent e)
        {
            if (e.Key == r.Key) r.Was = e.Body; else r.AccountWas = e.Body;
            if (r.At == Resident.Stage.Leaving) { byte[] body = e.Body; Keeper.Hold(e.Key, to => { body.CopyTo(to, 0); return body.Length; }); }
            if (r.Was == null || r.AccountWas == null) return;
            if (r.At == Resident.Stage.In)
            {
                if (!AccountSave.Read(r.AccountWas, out var book) || book.At(r.Entry.Place) is not { } entry || CharacterSave.Read(r.Was, out var save) != CharacterSave.ReadResult.Ok) { NotOurs(r); return; }
                Log?.Invoke($"{r.Key} is as it was stored last: the server they came from went down");
                (r.Book, r.Entry, r.Save, save.Name) = (book, entry, save, entry.Who.Name);
                var (bank, market) = (r.Body.Goods.Bank.Mine.Ack, r.Body.Goods.Market.Mine.Ack);
                r.Body.Goods.Restore(save);
                Attach(r);
                (r.Body.Goods.Bank.Mine.Ack, r.Body.Goods.Market.Mine.Ack) = (bank, market);
                Keeper.Hold(r.AccountKey, r.Book.Write);
                Seen(r);
            }
            r.Was = r.AccountWas = null;
        }

        /// <summary>
        /// Somebody else has them, or one of the two records at least: they go out of the world here. Whichever is still ours is let go as the store
        /// had it last; one that the store has not answered for yet waits for that (<see cref="LeftBehind"/>).
        /// </summary>
        void NotOurs(Resident r)
        {
            if (r.At is not (Resident.Stage.In or Resident.Stage.Leaving)) return;
            GiveBack(r.AccountKey, r.AccountWas ?? r.AccountGoes.Body);
            GiveBack(r.Key, r.Was ?? r.Goes.Body);
            r.HoldsAccount = r.HoldsCharacter = false;
            if (r.At == Resident.Stage.Leaving) { Forget(r); return; }
            r.At = Resident.Stage.Crossing;
            SendOut?.Invoke(r.Body);
        }

        void GiveBack(RecordKey key, byte[] body)
        {
            if (body == null || !Keeper.Holds(key)) return;
            Keeper.Hold(key, to => { body.CopyTo(to, 0); return body.Length; });
            Keeper.LetGo(key);      // or later, when it is settled
        }

        /// <summary>The store's answer for a record whose player is not here any more.</summary>
        bool LeftBehind(Resident r, in KeeperEvent e)
        {
            if (r != null && r.At is Resident.Stage.In or Resident.Stage.Leaving && (e.Key == r.Key && r.HoldsCharacter || e.Key == r.AccountKey && r.HoldsAccount)) return false;
            if (e.Kind == KeeperEventKind.SentBack) GiveBack(e.Key, e.Body); else Keeper.LetGo(e.Key);
            // they knocked here again and asked for it meanwhile
            if (r != null && r.At is Resident.Stage.Account or Resident.Stage.Character) r.AskAgain = true;
            return true;
        }

        /// <summary>Nothing may reach them from outside: what is written for them is frozen, or half of it is about to be replaced.</summary>
        static bool Deaf(Resident r) => r.At == Resident.Stage.Leaving || r.Was != null || r.AccountWas != null;

        /// <summary>They left the game before their arrival here was stored: their last state waits for that.</summary>
        void LeaveLater(Resident r)
        {
            Here(r);
            var buffer = new byte[Keeper.MaxBody];
            byte[] book = buffer.AsSpan(0, r.Book.Write(buffer)).ToArray(), own = buffer.AsSpan(0, Write(r, buffer)).ToArray();
            Keeper.Hold(r.AccountKey, to => { book.CopyTo(to, 0); return book.Length; });
            Keeper.Hold(r.Key, to => { own.CopyTo(to, 0); return own.Length; });
            (r.At, r.Body) = (Resident.Stage.Leaving, null);
        }
    }
}
