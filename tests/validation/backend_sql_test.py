"""Exercise schema and transaction SQL against SQLite directly. Does not execute C#."""

import json, pathlib, sqlite3, tempfile, re, time

source = (pathlib.Path(__file__).resolve().parents[2] / "src/Scm.Core/Library.Maintenance.cs").read_text()
storage = (
    pathlib.Path(__file__).resolve().parents[2] / "src/Scm.Core/Library.Storage.cs"
).read_text()
schema_version = re.search(r"const int SchemaVersion = (\d+);", storage).group(1)
schema = storage.split('string Schema = $"""')[1].split('"""')[0].replace("{SchemaVersion}", schema_version)
checks = []


def check(name, condition):
    assert condition, name
    checks.append(name)
    print("PASS:", name)


with tempfile.TemporaryDirectory() as d:
    path = pathlib.Path(d) / "fixture.db"
    c = sqlite3.connect(path)
    c.executescript("PRAGMA foreign_keys=ON;" + schema)
    names = [r[1] for r in c.execute("PRAGMA table_info(items)")]
    values = [
        {
            "id": "old",
            "creator": "Old",
            "deleted": 0,
            "favorite": 0,
            "bookmark": 0,
            "rating": 0,
        }.get(name, "")
        for name in names
    ]
    c.execute("INSERT INTO items VALUES(" + ",".join("?" * len(values)) + ")", values)
    check(
        "version 10 contains normalized items",
        c.execute("PRAGMA user_version").fetchone() == (10,) and "payload" not in names,
    )
    c.execute("INSERT INTO item_fields VALUES('old',0,'Pages','12')")
    for label, sqltext in [
        ("case collisions rejected", "INSERT INTO item_fields VALUES('old',1,'pages','99')"),
        (
            "orphan editions rejected",
            "INSERT INTO item_editions VALUES('lost',0,'A','','','','','','','{}')",
        ),
        ("non-array title tags rejected", "INSERT INTO item_titles VALUES('old',0,'Test','{}')"),
        ("blank alternative titles rejected", "INSERT INTO item_titles VALUES('old',0,'   ','[]')"),
        ("invalid ratings rejected", "UPDATE items SET rating=6"),
    ]:
        try:
            c.execute(sqltext)
        except sqlite3.IntegrityError:
            check(label, True)
        else:
            raise AssertionError(label)
    c.commit()
    c.execute("DELETE FROM items")
    check(
        "cascaded child cleanup", c.execute("SELECT count(*) FROM item_fields").fetchone() == (0,)
    )
    c.rollback()
    check("child delete rollback", c.execute("SELECT value FROM item_fields").fetchone() == ("12",))
    c.execute("INSERT INTO catalogue_config VALUES(1,?)", ('{"Artists":["Old"]}',))
    c.commit()

    def change():
        c.execute("UPDATE items SET creator=? WHERE id=?", ("New", "old"))
        c.execute(
            "INSERT INTO journal(stamp,label,state,changes) VALUES('now','Rename Creator','Applied',?)",
            (json.dumps([{"Id": "old"}]),),
        )
        c.execute(
            "INSERT INTO journal_config(seq,before_payload,after_payload) VALUES(last_insert_rowid(),?,?)",
            ('{"Artists":["Old"]}', '{"Artists":["New"]}'),
        )
        c.execute(
            "INSERT INTO catalogue_config(id,payload) VALUES(1,?) ON CONFLICT(id) DO UPDATE SET payload=excluded.payload",
            ('{"Artists":["New"]}',),
        )

    change()
    c.rollback()
    check(
        "combined transaction rolls back item, config and journal",
        c.execute("SELECT creator FROM items").fetchone() == ("Old",)
        and c.execute("SELECT payload FROM catalogue_config").fetchone() == ('{"Artists":["Old"]}',)
        and not c.execute("SELECT * FROM journal_config").fetchall(),
    )
    change()
    c.commit()
    check(
        "combined transaction commits",
        c.execute("SELECT payload FROM catalogue_config").fetchone() == ('{"Artists":["New"]}',)
        and c.execute("SELECT count(*) FROM journal_config").fetchone() == (1,),
    )
    index_source = (
        pathlib.Path(__file__).resolve().parents[2] / "src/Scm.Core/HistoryIndex.cs"
    ).read_text()

    def sql(name):
        return re.search(r"const string " + name + r' = @?"([^"]+)"', index_source).group(1)

    query = sql("ByItem")
    args = {"upper": 2**63 - 1, "work": "old", "limit": 101}
    rows = c.execute(query, args).fetchall()
    check(
        "paged history includes settings snapshots",
        len(rows) == 1 and rows[0][5:] == ('{"Artists":["Old"]}', '{"Artists":["New"]}'),
    )
    check(
        "item filter and pagination boundary",
        not c.execute(query, {**args, "work": "missing"}).fetchall()
        and not c.execute(query, {**args, "upper": rows[0][0] - 1}).fetchall(),
    )
    check(
        "history lookup seeks the item index",
        any(
            "SEARCH i USING PRIMARY KEY" in row[3]
            for row in c.execute("EXPLAIN QUERY PLAN " + query, args)
        ),
    )
    c.execute("UPDATE journal SET changes=?", ('[{"Id":"other"}]',))
    check(
        "history index tracks rewritten changes",
        not c.execute(query, args).fetchall()
        and len(c.execute(query, {**args, "work": "other"}).fetchall()) == 1,
    )
    c.rollback()
    check("history index rolls back with journal", len(c.execute(query, args).fetchall()) == 1)
    b = sqlite3.connect(pathlib.Path(d) / "backup.db")
    c.backup(b)
    check(
        "SQLite backup retains new config tables",
        b.execute("SELECT payload FROM catalogue_config").fetchone() == ('{"Artists":["New"]}',)
        and b.execute("SELECT count(*) FROM journal_config").fetchone() == (1,),
    )
    b.close()
    c.close()
    # Exercise exact production SQL for history trimming against independent SQLite.
    c = sqlite3.connect(path)
    c.execute(
        "INSERT INTO journal(stamp,label,state,changes) VALUES('now','Second','Applied','[]'),('now','Redo','Undone','[]'),('now','Old branch','Abandoned','[]')"
    )
    c.commit()
    schema_trim = re.search(r'"(CREATE TEMP TABLE prune_ids.*?OFFSET \$keep;)"', source).group(1)
    create, fill = schema_trim.split(";")[:2]
    c.execute(create)
    c.execute(fill, {"keep": 1})
    c.execute("INSERT INTO prune_ids SELECT seq FROM journal WHERE state='Abandoned'")
    c.execute("DELETE FROM journal_config WHERE seq IN (SELECT seq FROM prune_ids)")
    c.execute("DELETE FROM journal WHERE seq IN (SELECT seq FROM prune_ids)")
    c.commit()
    check(
        "history trim preserves newest applied and every redo",
        c.execute("SELECT state FROM journal ORDER BY seq").fetchall()
        == [("Applied",), ("Undone",)],
    )
    check(
        "history trim removes only corresponding config history",
        c.execute("SELECT COUNT(*) FROM journal_config").fetchone() == (0,)
        and c.execute("SELECT COUNT(*) FROM catalogue_config").fetchone() == (1,),
    )
    check(
        "trim removes derived item links",
        c.execute("SELECT COUNT(*) FROM journal_items").fetchone() == (0,),
    )
    c.close()
    # Synthetic payload-size comparison; no WebView or C# timing claim.
    items = [
        {
            "Id": str(i),
            "Title": f"Fixture {i}",
            "Creator": "Creator",
            "Notes": "Synthetic " * 50,
            "Tags": ["A", "B"],
            "Editions": [],
        }
        for i in range(10000)
    ]
    full = len(json.dumps({"works": items}, separators=(",", ":")).encode())
    delta = len(
        json.dumps(
            {"works": None, "delta": {"upserts": [items[0]], "removed": []}}, separators=(",", ":")
        ).encode()
    )
    print(
        f"Synthetic 10,000-record catalogue payload: {full:,} bytes full vs {delta:,} bytes one-record delta (excludes common preferences and choice metadata)."
    )
print(f"{len(checks)} independent SQLite checks passed.")
