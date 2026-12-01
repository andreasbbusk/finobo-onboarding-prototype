#!/usr/bin/env python3
"""Build a readable ERD from the local platform schema.

Mermaid places every box itself. One diagram of the whole schema crosses
its lines, and that placement cannot be saved. Each parent table therefore
gets its own diagram: the parent, the tables that reference it, and only
those links. A new foreign key is drawn under the table it points at, so
later runs stay a set of stars.
"""

from __future__ import annotations

import json
import os
import subprocess
import sys
import urllib.parse
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
SCHEMA = os.environ.get("DB_SCHEMA", "platform")

CATALOG_SQL = """
SELECT json_build_object(
  'tables', COALESCE((
    SELECT json_agg(json_build_object(
      'name', c.relname,
      'columns', (
        SELECT json_agg(json_build_object(
          'name', a.attname,
          'type', pg_catalog.format_type(a.atttypid, a.atttypmod),
          'primary_key', EXISTS (
            SELECT 1
            FROM pg_constraint pk
            WHERE pk.conrelid = c.oid
              AND pk.contype = 'p'
              AND a.attnum = ANY (pk.conkey)
          )
        ) ORDER BY a.attnum)
        FROM pg_attribute a
        WHERE a.attrelid = c.oid
          AND a.attnum > 0
          AND NOT a.attisdropped
      )
    ) ORDER BY c.relname)
    FROM pg_class c
    JOIN pg_namespace n ON n.oid = c.relnamespace
    WHERE n.nspname = :'schema'
      AND c.relkind = 'r'
  ), '[]'::json),
  'foreign_keys', COALESCE((
    SELECT json_agg(json_build_object(
      'child', child.relname,
      'parent', parent.relname,
      'columns', (
        SELECT json_agg(att.attname ORDER BY ord.ordinality)
        FROM unnest(con.conkey) WITH ORDINALITY AS ord(attnum, ordinality)
        JOIN pg_attribute att
          ON att.attrelid = con.conrelid
         AND att.attnum = ord.attnum
      ),
      'required', (
        SELECT bool_and(att.attnotnull)
        FROM unnest(con.conkey) AS key(attnum)
        JOIN pg_attribute att
          ON att.attrelid = con.conrelid
         AND att.attnum = key.attnum
      ),
      'unique_child', EXISTS (
        SELECT 1
        FROM pg_index index
        WHERE index.indrelid = con.conrelid
          AND index.indisunique
          AND index.indpred IS NULL
          AND index.indnkeyatts = cardinality(con.conkey)
          AND (
            SELECT array_agg(column_number ORDER BY ordinality)
            FROM unnest(index.indkey::smallint[]) WITH ORDINALITY AS key(column_number, ordinality)
            WHERE ordinality <= index.indnkeyatts
          ) = con.conkey
      )
    ) ORDER BY parent.relname, child.relname)
    FROM pg_constraint con
    JOIN pg_class child ON child.oid = con.conrelid
    JOIN pg_class parent ON parent.oid = con.confrelid
    JOIN pg_namespace n ON n.oid = con.connamespace
    JOIN pg_namespace parent_namespace ON parent_namespace.oid = parent.relnamespace
    WHERE con.contype = 'f'
      AND n.nspname = :'schema'
      AND parent_namespace.nspname = :'schema'
  ), '[]'::json)
);
"""

TYPE_NAMES = {
    "timestamp with time zone": "timestamptz",
    "timestamp without time zone": "timestamp",
    "character varying": "varchar",
    "double precision": "float8",
}


def main() -> None:
    catalog = fetch_catalog()
    tables = {table["name"]: table for table in catalog["tables"]}
    foreign_keys = catalog["foreign_keys"]
    require_identifiers(tables, foreign_keys)

    markdown = render_markdown(tables, foreign_keys)
    overview = render_overview(foreign_keys)
    (ROOT / "docs" / "database-erd.md").write_text(markdown)
    (ROOT / "docs" / "database-erd.mmd").write_text(overview)
    if "erDiagram" not in markdown or not overview.startswith("erDiagram\n"):
        raise SystemExit("The generated ERD is empty.")


def fetch_catalog() -> dict:
    user = urllib.parse.quote(os.environ.get("DB_USER", "postgres"), safe="")
    host = os.environ.get("DB_HOST", "127.0.0.1")
    port = os.environ.get("DB_PORT", "8422")
    name = os.environ.get("DB_NAME", "postgres")
    url = f"postgres://{user}@{host}:{port}/{name}?sslmode=disable"
    sql = CATALOG_SQL.replace(":'schema'", quote_literal(SCHEMA))
    completed = subprocess.run(
        ["psql", url, "-v", "ON_ERROR_STOP=1", "-At"],
        input=sql,
        text=True,
        capture_output=True,
        check=False,
    )
    if completed.returncode != 0:
        message = completed.stderr.strip() or "psql failed"
        raise SystemExit(message)
    return json.loads(completed.stdout)


def quote_literal(value: str) -> str:
    return "'" + value.replace("'", "''") + "'"


def require_identifiers(tables: dict, foreign_keys: list[dict]) -> None:
    names = list(tables)
    for table in tables.values():
        names.extend(column["name"] for column in table["columns"])
    for foreign_key in foreign_keys:
        names.extend([foreign_key["child"], foreign_key["parent"]])
        names.extend(foreign_key["columns"])
    invalid = sorted({name for name in names if not is_identifier(name)})
    if invalid:
        raise SystemExit(f"Schema names are not safe in a Mermaid ERD: {', '.join(invalid)}")


def is_identifier(name: str) -> bool:
    return name.isidentifier() and name.isascii()


def render_markdown(tables: dict, foreign_keys: list[dict]) -> str:
    hubs = parent_tables(foreign_keys)
    isolated = [
        name
        for name in sorted(tables)
        if name not in hubs and all(foreign_key["child"] != name for foreign_key in foreign_keys)
    ]
    sections = [intro(), contents(hubs, isolated)]
    for hub in hubs:
        sections.append(hub_section(hub, tables, foreign_keys))
    if isolated:
        sections.append(isolated_section(isolated, tables))
    return "\n".join(sections)


def intro() -> str:
    return "\n".join(
        [
            "# Database ERD",
            "",
            "The diagrams are generated from the local `postgres` database, schema",
            f"`{SCHEMA}`, after the schema runner has applied its scripts.",
            "",
            "Each diagram is one parent table and the tables with a foreign key to it.",
            "Only those links are drawn, so the lines stay a star. A new foreign key",
            "is added under the table it references. A table that points at two parents",
            "is drawn in both diagrams.",
            "",
            "`pnpm dev:infra` and `pnpm dev:reset` regenerate these files after they",
            "apply the schema. To regenerate without applying the schema again:",
            "",
            "```bash",
            "./scripts/generate-database-erd.sh",
            "```",
            "",
            "`person.auth_user_id` has no foreign key in this schema. A later script",
            "drops the local `auth.users` stand-in when the connecting role owns it.",
            "",
        ]
    )


def contents(hubs: list[str], isolated: list[str]) -> str:
    lines = ["## Contents", ""]
    lines.extend(f"- [{hub}](#{hub})" for hub in hubs)
    if isolated:
        lines.append("- [Tables without foreign keys](#tables-without-foreign-keys)")
    return "\n".join(lines) + "\n"


def hub_section(hub: str, tables: dict, foreign_keys: list[dict]) -> str:
    links = [foreign_key for foreign_key in foreign_keys if foreign_key["parent"] == hub]
    children = sorted({foreign_key["child"] for foreign_key in links})
    notes = cross_links(hub, children, foreign_keys)
    note = f" {notes}" if notes else ""
    diagram = star_diagram(hub, children, links, tables, foreign_keys)
    return f"## {hub}\n\nTables with a foreign key to `{hub}`.{note}\n\n{diagram}\n"


def cross_links(hub: str, children: list[str], foreign_keys: list[dict]) -> str:
    sentences = []
    for child in children:
        others = sorted(
            {
                foreign_key["parent"]
                for foreign_key in foreign_keys
                if foreign_key["child"] == child and foreign_key["parent"] != hub
            }
        )
        for other in others:
            sentences.append(f"`{child}` is also shown under `{other}`.")
    return " ".join(sentences)


def star_diagram(
    hub: str,
    children: list[str],
    links: list[dict],
    tables: dict,
    foreign_keys: list[dict],
) -> str:
    blocks = [entity_block(tables[hub], foreign_keys)]
    blocks.extend(entity_block(tables[child], foreign_keys) for child in children)
    relationships = [relationship_line(foreign_key) for foreign_key in sorted(links, key=link_order)]
    return fence([*blocks, *relationships], "LR")


def isolated_section(names: list[str], tables: dict) -> str:
    blocks = [entity_block(tables[name], []) for name in names]
    diagram = fence(blocks, "TB")
    return f"## Tables without foreign keys\n\n{diagram}\n"


def render_overview(foreign_keys: list[dict]) -> str:
    lines = ["erDiagram", "    direction LR"]
    lines.extend(relationship_line(foreign_key) for foreign_key in foreign_keys)
    return "\n".join(lines) + "\n"


def fence(body: list[str], direction: str) -> str:
    inner = "\n".join(body)
    return f"```mermaid\nerDiagram\n    direction {direction}\n{inner}\n```"


def entity_block(table: dict, foreign_keys: list[dict]) -> str:
    foreign_columns = {
        column
        for foreign_key in foreign_keys
        if foreign_key["child"] == table["name"]
        for column in foreign_key["columns"]
    }
    rows = ["    " + table["name"] + " {"]
    rows.extend(
        f"        {mermaid_type(column['type'])} {column['name']} {column_keys(column, foreign_columns)}".rstrip()
        for column in table["columns"]
    )
    rows.append("    }")
    return "\n".join(rows)


def column_keys(column: dict, foreign_columns: set[str]) -> str:
    keys = []
    if column["primary_key"]:
        keys.append("PK")
    if column["name"] in foreign_columns:
        keys.append("FK")
    return ",".join(keys)


def relationship_line(foreign_key: dict) -> str:
    parent_side = "||" if foreign_key["required"] else "|o"
    child_side = "o|" if foreign_key["unique_child"] else "o{"
    label = ", ".join(foreign_key["columns"])
    return (
        f'    {foreign_key["parent"]} {parent_side}--{child_side} '
        f'{foreign_key["child"]} : "{label}"'
    )


def link_order(foreign_key: dict) -> tuple[str, str]:
    return (foreign_key["child"], foreign_key["columns"][0])


def parent_tables(foreign_keys: list[dict]) -> list[str]:
    incoming: dict[str, int] = {}
    for foreign_key in foreign_keys:
        incoming[foreign_key["parent"]] = incoming.get(foreign_key["parent"], 0) + 1
    return sorted(incoming, key=lambda name: (-incoming[name], name))


def mermaid_type(sql_type: str) -> str:
    for prefix, name in TYPE_NAMES.items():
        if sql_type.startswith(prefix):
            return name + sql_type[len(prefix) :].replace(" ", "")
    return sql_type.replace(" ", "_")


if __name__ == "__main__":
    main()
