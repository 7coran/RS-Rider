-- Accounts and saving on PostgreSQL (16 or later). PostgresStore runs this at start; every statement may be repeated.
-- What the rules are and why: Engine/Rules/Accounts/Keeper.cs and Docs/ACCOUNTS.md.

CREATE TABLE IF NOT EXISTS server (
    id       int GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    name     text NOT NULL,
    number   bigint NOT NULL DEFAULT 0,      -- the last batch stored
    patience int NOT NULL,                   -- seconds of silence before others may declare it dead
    spoke    timestamptz NOT NULL DEFAULT clock_timestamp(),
    alive    boolean NOT NULL DEFAULT true   -- goes false once and never back
) WITH (fillfactor = 50);

CREATE TABLE IF NOT EXISTS record (
    kind  smallint NOT NULL,
    id    bigint NOT NULL,
    owner int NOT NULL,                      -- 0 = nobody
    moves int NOT NULL,
    sent_by int NOT NULL DEFAULT 0,          -- the server that handed it over in a crossing; 0 = claimed
    saved timestamptz NOT NULL DEFAULT now(),
    body  bytea,
    PRIMARY KEY (kind, id)
) WITH (fillfactor = 60, autovacuum_vacuum_scale_factor = 0.02);
-- Bodies are small and written often: kept in the row, unpacked, where an update needs no index work.
ALTER TABLE record ALTER COLUMN body SET STORAGE MAIN;
CREATE INDEX IF NOT EXISTS record_owner ON record (owner) WHERE owner <> 0;

CREATE TABLE IF NOT EXISTS letter (
    id      bigint PRIMARY KEY,
    to_kind smallint NOT NULL,
    to_id   bigint NOT NULL,
    kind    smallint NOT NULL,
    lies_on int NOT NULL,                    -- a thing on the ground in that server's world; 0 = a real letter
    sent    timestamptz NOT NULL DEFAULT now(),
    body    bytea
);
CREATE INDEX IF NOT EXISTS letter_to ON letter (to_kind, to_id);

CREATE TABLE IF NOT EXISTS book (
    at        timestamptz NOT NULL DEFAULT now(),
    server    int NOT NULL,
    from_kind smallint NOT NULL, from_id bigint NOT NULL,
    to_kind   smallint NOT NULL, to_id   bigint NOT NULL,
    item      bigint NOT NULL,
    count     int NOT NULL,
    reason    smallint NOT NULL
);
CREATE INDEX IF NOT EXISTS book_at ON book USING brin (at);

-- All there is about a person: which account a Steam number (or the like) belongs to. No name, no address, no mail.
CREATE TABLE IF NOT EXISTS account (
    id     bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    person bigint,                           -- null = a person of its own
    made   date NOT NULL DEFAULT current_date
);
CREATE INDEX IF NOT EXISTS account_person ON account (person) WHERE person IS NOT NULL;
CREATE TABLE IF NOT EXISTS identity (
    provider text NOT NULL,
    subject  text NOT NULL,
    account  bigint NOT NULL REFERENCES account,
    PRIMARY KEY (provider, subject)
);

-- Who goes by which name, in the form names are compared in. One name, one character, in the whole game.
CREATE TABLE IF NOT EXISTS name (
    folded    text PRIMARY KEY,
    character bigint NOT NULL
);
CREATE INDEX IF NOT EXISTS name_character ON name (character);

-- One batch of one server, all or nothing. SA001 = this server has lost its rights and must stop.
CREATE OR REPLACE FUNCTION store_batch(
    me int, num bigint,
    r_kind smallint[], r_id bigint[], r_owner int[], r_body bytea[],            -- r_owner: -1 stays, 0 free, else the next owner
    l_id bigint[], l_to_kind smallint[], l_to_id bigint[], l_kind smallint[], l_lies int[], l_body bytea[],
    taken bigint[],
    b_fk smallint[], b_fi bigint[], b_tk smallint[], b_ti bigint[], b_item bigint[], b_count int[], b_reason smallint[]
) RETURNS void LANGUAGE plpgsql AS $$
DECLARE last bigint; n int;
BEGIN
    -- Holds the server's row until the end, so nobody can declare it dead halfway.
    SELECT number INTO last FROM server WHERE id = me AND alive FOR UPDATE;
    IF NOT FOUND THEN RAISE EXCEPTION 'server % was declared dead', me USING ERRCODE = 'SA001'; END IF;
    IF last = num THEN RETURN; END IF;       -- it had arrived after all
    IF last <> num - 1 THEN RAISE EXCEPTION 'server % sent batch % after %', me, num, last USING ERRCODE = 'SA001'; END IF;
    UPDATE server SET number = num, spoke = clock_timestamp() WHERE id = me;

    IF cardinality(r_id) > 0 THEN
        UPDATE record r SET
            body  = coalesce(w.body, r.body),
            owner = CASE WHEN w.owner < 0 THEN r.owner ELSE w.owner END,
            moves = CASE WHEN w.owner < 0 THEN r.moves ELSE r.moves + 1 END,
            sent_by = CASE WHEN w.owner < 0 THEN r.sent_by WHEN w.owner = 0 THEN 0 ELSE me END,
            saved = now()
        FROM unnest(r_kind, r_id, r_owner, r_body) AS w(kind, id, owner, body)
        WHERE r.kind = w.kind AND r.id = w.id AND r.owner = me;
        GET DIAGNOSTICS n = ROW_COUNT;
        IF n <> cardinality(r_id) THEN RAISE EXCEPTION 'server % owns only % of % records', me, n, cardinality(r_id) USING ERRCODE = 'SA001'; END IF;
    END IF;
    IF cardinality(l_id) > 0 THEN
        INSERT INTO letter (id, to_kind, to_id, kind, lies_on, body) SELECT * FROM unnest(l_id, l_to_kind, l_to_id, l_kind, l_lies, l_body);
    END IF;
    IF cardinality(taken) > 0 THEN
        DELETE FROM letter WHERE id = ANY (taken);
        GET DIAGNOSTICS n = ROW_COUNT;
        IF n <> cardinality(taken) THEN RAISE EXCEPTION 'server % used % letters, % were there', me, cardinality(taken), n USING ERRCODE = 'SA001'; END IF;
    END IF;
    IF cardinality(b_item) > 0 THEN
        INSERT INTO book (server, from_kind, from_id, to_kind, to_id, item, count, reason)
            SELECT me, * FROM unnest(b_fk, b_fi, b_tk, b_ti, b_item, b_count, b_reason);
    END IF;
END $$;

-- Become the owner unless a running server has it.
CREATE OR REPLACE FUNCTION claim_record(me int, k smallint, i bigint, OUT mine boolean, OUT o_owner int, OUT o_moves int, OUT crashed boolean, OUT o_body bytea)
LANGUAGE plpgsql AS $$
BEGIN
    PERFORM 1 FROM server WHERE id = me AND alive;
    IF NOT FOUND THEN RAISE EXCEPTION 'server % was declared dead', me USING ERRCODE = 'SA001'; END IF;
    INSERT INTO record (kind, id, owner, moves) VALUES (k, i, 0, 0) ON CONFLICT DO NOTHING;
    SELECT owner, moves, body INTO o_owner, o_moves, o_body FROM record WHERE kind = k AND id = i FOR UPDATE;
    crashed := false;
    mine := true;
    IF o_owner = me THEN RETURN; END IF;
    -- A statement of its own: it must see servers that started while we waited for the row.
    PERFORM 1 FROM server WHERE id = o_owner AND alive;
    IF FOUND THEN mine := false; o_body := NULL; RETURN; END IF;
    crashed := o_owner <> 0;
    UPDATE record SET owner = me, moves = moves + 1, sent_by = 0 WHERE kind = k AND id = i RETURNING owner, moves INTO o_owner, o_moves;
END $$;

CREATE OR REPLACE FUNCTION close_server(me int) RETURNS void LANGUAGE plpgsql AS $$
BEGIN
    -- Dead first: a batch still under way ends before this, and none can follow.
    UPDATE server SET alive = false WHERE id = me AND alive;
    UPDATE record SET owner = 0, moves = moves + 1 WHERE owner = me;
END $$;

CREATE OR REPLACE FUNCTION account_id(p text, s text) RETURNS bigint LANGUAGE plpgsql AS $$
DECLARE a bigint;
BEGIN
    SELECT account INTO a FROM identity WHERE provider = p AND subject = s;
    IF FOUND THEN RETURN a; END IF;
    -- Two first sign-ins at once: one after the other.
    PERFORM pg_advisory_xact_lock(hashtextextended(p || ':' || s, 0));
    SELECT account INTO a FROM identity WHERE provider = p AND subject = s;
    IF FOUND THEN RETURN a; END IF;
    INSERT INTO account DEFAULT VALUES RETURNING id INTO a;
    INSERT INTO identity VALUES (p, s, a);
    RETURN a;
END $$;

-- Names and the list of characters are only for the server that has the account.
CREATE OR REPLACE FUNCTION owns_account(me int, a bigint) RETURNS void LANGUAGE plpgsql AS $$
BEGIN
    PERFORM 1 FROM server WHERE id = me AND alive FOR SHARE;
    IF NOT FOUND THEN RAISE EXCEPTION 'server % was declared dead', me USING ERRCODE = 'SA001'; END IF;
    PERFORM 1 FROM record WHERE kind = 1 AND id = a AND owner = me FOR SHARE;
    IF NOT FOUND THEN RAISE EXCEPTION 'server % does not own account %', me, a USING ERRCODE = 'SA001'; END IF;
END $$;

CREATE OR REPLACE FUNCTION take_name(me int, a bigint, who bigint, n text) RETURNS boolean LANGUAGE plpgsql AS $$
DECLARE whose bigint;
BEGIN
    PERFORM owns_account(me, a);
    INSERT INTO name VALUES (n, who) ON CONFLICT DO NOTHING;
    SELECT character INTO whose FROM name WHERE folded = n;
    RETURN whose IS NOT DISTINCT FROM who;      -- null: it was given back in this very moment
END $$;

CREATE OR REPLACE FUNCTION tidy_account(me int, a bigint, names text[], gone bigint[]) RETURNS void LANGUAGE plpgsql AS $$
BEGIN
    PERFORM owns_account(me, a);
    DELETE FROM name WHERE character >= a << 8 AND character < (a + 1) << 8 AND folded <> ALL (names);
    DELETE FROM record r WHERE kind = 2 AND id = ANY (gone) AND id >> 8 = a AND NOT EXISTS (SELECT 1 FROM server s WHERE s.id = r.owner AND s.alive);
END $$;
