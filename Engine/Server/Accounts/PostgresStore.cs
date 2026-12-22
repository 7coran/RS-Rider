using System;
using System.Collections.Generic;
using System.IO;
using Npgsql;
using NpgsqlTypes;

namespace Sapien.Accounts
{
    /// <summary>The store for real servers. The rules themselves are in schema.sql, so they hold whoever talks to the database.</summary>
    public sealed class PostgresStore : IRecordStore, IDisposable
    {
        const string LostRights = "SA001";

        readonly NpgsqlDataSource _db;

        public PostgresStore(string connection)
        {
            var b = new NpgsqlConnectionStringBuilder(connection) { MaxAutoPrepare = 20, AutoPrepareMinUsages = 2 };
            _db = NpgsqlDataSource.Create(b.ConnectionString);
        }

        /// <summary>Create or update the tables. Run once per release, before the servers start.</summary>
        public void Install()
        {
            using var r = new StreamReader(typeof(PostgresStore).Assembly.GetManifestResourceStream("schema.sql"));
            // Several may start at once; one at a time then.
            using var c = _db.CreateCommand("BEGIN; SELECT pg_advisory_xact_lock(7236251);\n" + r.ReadToEnd() + "\nCOMMIT;");
            c.ExecuteNonQuery();
        }

        T Run<T>(string sql, Func<NpgsqlCommand, T> run)
        {
            try
            {
                using NpgsqlCommand c = _db.CreateCommand(sql);
                return run(c);
            }
            catch (PostgresException e) when (e.SqlState == LostRights) { throw new NotOwnerException(e.MessageText); }
        }

        static void Add(NpgsqlCommand c, NpgsqlDbType type, object value) => c.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = type, Value = value ?? DBNull.Value });

        static void AddMany<TIn, TOut>(NpgsqlCommand c, NpgsqlDbType type, List<TIn> from, Func<TIn, TOut> pick)
        {
            var a = new TOut[from.Count];
            for (int i = 0; i < a.Length; i++) a[i] = pick(from[i]);
            Add(c, NpgsqlDbType.Array | type, a);
        }

        public int Open(string name, int patience) => Run("INSERT INTO server (name, patience) VALUES ($1, $2) RETURNING id", c =>
        {
            Add(c, NpgsqlDbType.Text, name);
            Add(c, NpgsqlDbType.Integer, patience);
            return (int)c.ExecuteScalar();
        });

        public void Close(int server) => Run("SELECT close_server($1)", c => { Add(c, NpgsqlDbType.Integer, server); return c.ExecuteNonQuery(); });

        public string NameOf(int server) => Run("SELECT name FROM server WHERE id = $1", c => { Add(c, NpgsqlDbType.Integer, server); return c.ExecuteScalar() as string; });

        public bool Speaks(int server) => Run("SELECT EXISTS (SELECT 1 FROM server WHERE id = $1 AND alive AND spoke > clock_timestamp() - patience * interval '0.5 second')", c => { Add(c, NpgsqlDbType.Integer, server); return (bool)c.ExecuteScalar(); });

        public int Find(string name) => Run("SELECT coalesce(max(id), 0) FROM server WHERE name = $1 AND alive AND spoke > clock_timestamp() - patience * interval '0.5 second'", c => { Add(c, NpgsqlDbType.Text, name); return (int)c.ExecuteScalar(); });

        public bool TakeName(int server, long account, OwnName name) => Run("SELECT take_name($1,$2,$3,$4)", c =>
        {
            Add(c, NpgsqlDbType.Integer, server);
            Add(c, NpgsqlDbType.Bigint, account);
            Add(c, NpgsqlDbType.Bigint, name.Character);
            Add(c, NpgsqlDbType.Text, name.Folded);
            return (bool)c.ExecuteScalar();
        });

        public long Whose(string folded) => Run("SELECT coalesce((SELECT character FROM name WHERE folded = $1), 0)", c => { Add(c, NpgsqlDbType.Text, folded); return (long)c.ExecuteScalar(); });
        public List<long> Playing(List<long> accounts) => Run("SELECT r.id FROM record r JOIN server s ON s.id = r.owner AND s.alive WHERE r.kind = $1 AND r.id = ANY ($2)", c =>
        {
            Add(c, NpgsqlDbType.Smallint, (short)RecordKind.Account);
            AddMany(c, NpgsqlDbType.Bigint, accounts, a => a);
            var playing = new List<long>();
            using NpgsqlDataReader r = c.ExecuteReader();
            while (r.Read()) playing.Add(r.GetInt64(0));
            return playing;
        });
        public bool IsFree(string folded) => Run("SELECT NOT EXISTS (SELECT 1 FROM name WHERE folded = $1)", c => { Add(c, NpgsqlDbType.Text, folded); return (bool)c.ExecuteScalar(); });

        public void Tidy(int server, long account, List<OwnName> names, List<long> gone) => Run("SELECT tidy_account($1,$2,$3,$4)", c =>
        {
            Add(c, NpgsqlDbType.Integer, server);
            Add(c, NpgsqlDbType.Bigint, account);
            AddMany(c, NpgsqlDbType.Text, names, n => n.Folded);
            AddMany(c, NpgsqlDbType.Bigint, gone, id => id);
            return c.ExecuteNonQuery();
        });

        public void StillHere(int server)
        {
            int n = Run("UPDATE server SET spoke = clock_timestamp() WHERE id = $1 AND alive", c => { Add(c, NpgsqlDbType.Integer, server); return c.ExecuteNonQuery(); });
            if (n == 0) throw new NotOwnerException($"Server {server} was declared dead");
        }

        public int BuryTheDead() =>
            Run("UPDATE server SET alive = false WHERE alive AND spoke < clock_timestamp() - patience * interval '1 second'", c => c.ExecuteNonQuery());

        public void Store(int server, Batch b) => Run("SELECT store_batch($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$12,$13,$14,$15,$16,$17,$18,$19,$20)", c =>
        {
            Add(c, NpgsqlDbType.Integer, server);
            Add(c, NpgsqlDbType.Bigint, b.Number);
            AddMany(c, NpgsqlDbType.Smallint, b.Records, r => (short)r.Key.Kind);
            AddMany(c, NpgsqlDbType.Bigint, b.Records, r => r.Key.Id);
            AddMany(c, NpgsqlDbType.Integer, b.Records, r => r.Leaving == Leaving.No ? -1 : r.Leaving == Leaving.Free ? 0 : r.NextOwner);
            AddMany(c, NpgsqlDbType.Bytea, b.Records, r => r.Body);
            AddMany(c, NpgsqlDbType.Bigint, b.Sent, l => l.Id);
            AddMany(c, NpgsqlDbType.Smallint, b.Sent, l => (short)l.To.Kind);
            AddMany(c, NpgsqlDbType.Bigint, b.Sent, l => l.To.Id);
            AddMany(c, NpgsqlDbType.Smallint, b.Sent, l => (short)l.Kind);
            AddMany(c, NpgsqlDbType.Integer, b.Sent, l => l.LiesOn);
            AddMany(c, NpgsqlDbType.Bytea, b.Sent, l => l.Body);
            AddMany(c, NpgsqlDbType.Bigint, b.Taken, id => id);
            AddMany(c, NpgsqlDbType.Smallint, b.Book, l => (short)l.From.Kind);
            AddMany(c, NpgsqlDbType.Bigint, b.Book, l => l.From.Id);
            AddMany(c, NpgsqlDbType.Smallint, b.Book, l => (short)l.To.Kind);
            AddMany(c, NpgsqlDbType.Bigint, b.Book, l => l.To.Id);
            AddMany(c, NpgsqlDbType.Bigint, b.Book, l => unchecked((long)l.Item));
            AddMany(c, NpgsqlDbType.Integer, b.Book, l => l.Count);
            AddMany(c, NpgsqlDbType.Smallint, b.Book, l => (short)l.Reason);
            return c.ExecuteNonQuery();
        });

        /// <summary>
        /// Where somebody should connect: the server that has their account now, so a second sign-in carries on with the first,
        /// or else the running server with the fewest people (it may hold the whole market besides). The name of a server is the address players reach it at.
        /// </summary>
        public (int server, string address) ServerFor(long account) => Run(
            "SELECT s.id, s.name FROM server s WHERE s.alive AND s.spoke > clock_timestamp() - s.patience * interval '0.5 second' " +
            "ORDER BY s.id = (SELECT owner FROM record WHERE kind = $1 AND id = $2) DESC NULLS LAST, (SELECT count(*) FROM record r WHERE r.owner = s.id AND r.owner <> 0 AND r.kind = $1) LIMIT 1", c =>
        {
            AddKey(c, RecordKey.Account(account));
            using NpgsqlDataReader r = c.ExecuteReader();
            return r.Read() ? (r.GetInt32(0), r.GetString(1)) : default;
        });

        static void AddKey(NpgsqlCommand c, RecordKey key)
        {
            Add(c, NpgsqlDbType.Smallint, (short)key.Kind);
            Add(c, NpgsqlDbType.Bigint, key.Id);
        }

        static byte[] Bytes(NpgsqlDataReader r, int at) => r.IsDBNull(at) ? null : r.GetFieldValue<byte[]>(at);

        public Claimed Claim(int server, RecordKey key) => Run("SELECT mine, o_owner, o_moves, crashed, o_body FROM claim_record($1, $2, $3)", c =>
        {
            Add(c, NpgsqlDbType.Integer, server);
            AddKey(c, key);
            using NpgsqlDataReader r = c.ExecuteReader();
            r.Read();
            return new Claimed
            {
                Result = r.GetBoolean(0) ? ClaimResult.Ok : ClaimResult.Elsewhere,
                Owner = r.GetInt32(1), Moves = r.GetInt32(2), AfterCrash = r.GetBoolean(3), Body = Bytes(r, 4),
            };
        });

        public Claimed Look(RecordKey key) => Run(
            "SELECT CASE WHEN s.alive THEN r.owner ELSE 0 END, r.moves, r.body, r.sent_by FROM record r LEFT JOIN server s ON s.id = r.owner WHERE r.kind = $1 AND r.id = $2", c =>
        {
            AddKey(c, key);
            using NpgsqlDataReader r = c.ExecuteReader();
            return r.Read() ? new Claimed { Owner = r.GetInt32(0), Moves = r.GetInt32(1), Body = Bytes(r, 2), SentBy = r.GetInt32(3) } : default;
        });

        public List<Letter> Mail(int server) => Run(
            "SELECT l.id, l.to_kind, l.to_id, l.kind, l.lies_on, l.body FROM record r JOIN letter l ON l.to_kind = r.kind AND l.to_id = r.id " +
            "WHERE r.owner = $1 AND r.owner <> 0 AND NOT EXISTS (SELECT 1 FROM server s WHERE s.id = l.lies_on AND s.alive) ORDER BY l.id", c =>
        {
            Add(c, NpgsqlDbType.Integer, server);
            var mail = new List<Letter>();
            using NpgsqlDataReader r = c.ExecuteReader();
            while (r.Read())
                mail.Add(new Letter
                {
                    Id = r.GetInt64(0), To = new RecordKey((RecordKind)r.GetInt16(1), r.GetInt64(2)), Kind = (byte)r.GetInt16(3), LiesOn = r.GetInt32(4), Body = Bytes(r, 5),
                });
            return mail;
        });

        // ------------------------------------------------------------------ accounts

        Account AccountOf(string provider, string subject) => Run("SELECT a.id, coalesce(a.person, a.id) FROM account_id($1, $2) i JOIN account a ON a.id = i", c =>
        {
            Add(c, NpgsqlDbType.Text, provider);
            Add(c, NpgsqlDbType.Text, subject);
            using NpgsqlDataReader r = c.ExecuteReader();
            // The function's own new row is too new for the outer query's eyes; then it is a person of its own.
            return r.Read() ? new Account { Id = r.GetInt64(0), Person = r.GetInt64(1) } : default;
        });

        public Account SignIn(string provider, string subject, string owner = null)
        {
            Account a = AccountOf(provider, subject);
            if (a.Id == 0) a = AccountOf(provider, subject);
            if (owner == null || owner == subject) return a;
            Account o = AccountOf(provider, owner);
            if (o.Id == 0) o = AccountOf(provider, owner);
            if (a.Person == o.Person) return a;
            SetPerson(a.Id, o.Person);
            a.Person = o.Person;
            return a;
        }

        void SetPerson(long account, long person) => Run("UPDATE account SET person = nullif($2, id) WHERE id = $1", c =>
        {
            Add(c, NpgsqlDbType.Bigint, account);
            Add(c, NpgsqlDbType.Bigint, person);
            return c.ExecuteNonQuery();
        });

        public void OnePerson(long account, long other) => Run(
            "WITH p AS (SELECT min(coalesce(person, id)) AS keep, max(coalesce(person, id)) AS gone FROM account WHERE id IN ($1, $2)) " +
            "UPDATE account a SET person = p.keep FROM p WHERE p.keep <> p.gone AND (a.id = p.gone OR a.person = p.gone)", c =>
        {
            Add(c, NpgsqlDbType.Bigint, account);
            Add(c, NpgsqlDbType.Bigint, other);
            return c.ExecuteNonQuery();
        });

        public void OwnPerson(long account) => SetPerson(account, account);

        public void Dispose() => _db.Dispose();
    }
}
