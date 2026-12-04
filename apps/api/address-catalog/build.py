"""Build the prototype's read-only SQLite catalog from the pinned DAR and BBR snapshots."""

import argparse
from contextlib import closing
import gzip
import json
from pathlib import Path
import sqlite3
import struct
import tempfile

import duckdb

SNAPSHOTS = "https://datagrundlag.s3.eu-west-1.amazonaws.com/filer/dk/schema="
DAR = "dar/relation=adresse/_gc2_snapshot_date=2026-11-22/data-8b52d358-9296-4fe8-9c7c-8b6029c3c375.parquet"
UNITS = "bbr/relation=enhed/_gc2_snapshot_date=2026-11-29/data-8f077748-ad15-440d-9c41-67e4af231403.parquet"
BUILDINGS = "bbr/relation=bygning/_gc2_snapshot_date=2026-11-29/data-ebe092cc-1398-4804-a35d-c08e142719cf.parquet"
OWNED_APARTMENTS = "bbr/relation=enhedejendomsrelation/_gc2_snapshot_date=2026-11-29/data-0fd6f404-7154-4cae-aa3b-4798d3654858.parquet"
JUTLAND_ADDRESS_COUNT = 1_828_876
SEED = Path(__file__).resolve().parents[1] / "src/FinoboPlatform.Infrastructure/Raadtilbolig/Seed/homes.bin"

# Realized prices per m² for houses, owner apartments and holiday homes, respectively.
# Finans Danmark, Boligmarkedsstatistikken, fourth quarter of 2025, tables 1–3.
LANDSDELE = (
    ({510, 530, 540, 550, 561, 563, 573, 575, 580, 607, 621, 630}, (10964, 17034, 23063)),
    ({615, 706, 707, 710, 727, 730, 740, 741, 746, 751, 766}, (18113, 31056, 23311)),
    ({657, 661, 665, 671, 756, 760, 779, 791}, (9502, 13903, 16924)),
    ({773, 787, 810, 813, 820, 825, 840, 846, 849, 851, 860}, (10305, 18137, 17421)),
)
PRICES = {code: prices for codes, prices in LANDSDELE for code in codes}
PRICE_BUCKET = {"house": 0, "terraced_house": 0, "owner_apartment": 1, "vacation_home": 2}


def normalize(label):
    return " ".join(label.lower().replace(",", " ").replace(".", " ").split())


def demo_records():
    with SEED.open("rb") as seed:
        index_size, _ = struct.unpack("<II", seed.read(8))
        rows = gzip.decompress(seed.read(index_size)).splitlines()
    for row in rows[:5]:
        label, slug, *_ = json.loads(row)
        yield slug, normalize(label), label, None, None, None, None, 0


def register_records(register):
    reader = register.execute(
        """
        WITH dar AS (
            SELECT id_lokalid, adressebetegnelse
            FROM read_parquet(?)
            WHERE status = '3'
              AND TRY_CAST(regexp_extract(adressebetegnelse, ', ([0-9]{4}) [^,]+$', 1) AS INTEGER)
                  BETWEEN 6000 AND 9990
        ), bbr AS (
            SELECT e.adresseidentificerer, e.id_lokalid, e.bygning,
                   TRY_CAST(e.kommunekode AS INTEGER) AS municipality,
                   TRY_CAST(e.enh027arealtilbeboelse AS INTEGER) AS area,
                   e.enh020enhedensanvendelse AS use, e.enh045udlejningsforhold AS tenure
            FROM read_parquet(?) e JOIN dar ON dar.id_lokalid = e.adresseidentificerer
            WHERE e.status = '6'
            QUALIFY COUNT(*) OVER (PARTITION BY e.adresseidentificerer) = 1
        ), buildings AS (
            SELECT id_lokalid, TRY_CAST(byg026opførelsesår AS INTEGER) AS year
            FROM read_parquet(?)
            WHERE status = '6'
        ), apartments AS (
            SELECT DISTINCT enhed FROM read_parquet(?)
            WHERE NULLIF(ejerlejlighed, '') IS NOT NULL
              AND NULLIF(registreringtil, '') IS NULL AND NULLIF(virkningtil, '') IS NULL
        )
        SELECT dar.id_lokalid, dar.adressebetegnelse, bbr.municipality,
               CASE WHEN area BETWEEN 1 AND 9999 THEN area END,
               CASE WHEN year BETWEEN 1000 AND 2026 THEN year END,
               CASE
                 WHEN use = '120' THEN 'house'
                 WHEN use IN ('130', '131', '132') THEN 'terraced_house'
                 WHEN use = '140' AND apartments.enhed IS NOT NULL THEN 'owner_apartment'
                 WHEN use = '510' THEN 'vacation_home'
               END,
               coalesce(tenure = '1', false)
        FROM dar LEFT JOIN bbr ON dar.id_lokalid = bbr.adresseidentificerer
        LEFT JOIN buildings ON buildings.id_lokalid = bbr.bygning
        LEFT JOIN apartments ON apartments.enhed = bbr.id_lokalid
        """,
        [SNAPSHOTS + name for name in (DAR, UNITS, BUILDINGS, OWNED_APARTMENTS)],
    )
    count = 0
    while batch := reader.fetchmany(8192):
        for identifier, label, town, area, year, kind, rented in batch:
            count += 1
            bracket = PRICES.get(town)
            price = bracket[PRICE_BUCKET[kind]] if bracket and kind else None
            yield "dar-" + identifier, normalize(label), label, kind, area, year, price, int(rented)
    if count != JUTLAND_ADDRESS_COUNT:
        raise ValueError(f"Expected {JUTLAND_ADDRESS_COUNT:,} active Jutland addresses, got {count:,}.")


def build(output):
    output.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=output.parent) as temp:
        path = Path(temp) / "addresses.sqlite"
        with closing(sqlite3.connect(path)) as connection, duckdb.connect() as register:
            register.execute("SET threads=2; SET memory_limit='600MB'")
            register.execute("SET temp_directory = ?", [str(Path(temp) / "duckdb")])
            connection.executescript(
                """
                PRAGMA journal_mode=OFF;
                PRAGMA synchronous=OFF;
                CREATE TABLE address (
                    slug TEXT NOT NULL UNIQUE,
                    normalized TEXT NOT NULL,
                    label TEXT NOT NULL,
                    type TEXT,
                    area INTEGER,
                    year INTEGER,
                    price_per_m2 INTEGER,
                    rented INTEGER NOT NULL
                );
                CREATE VIRTUAL TABLE address_search USING fts5(
                    normalized, content='address', content_rowid='rowid', tokenize='trigram', detail=none
                );
                """
            )
            insert = "INSERT INTO address VALUES (?, ?, ?, ?, ?, ?, ?, ?)"
            connection.executemany(insert, demo_records())
            connection.executemany(insert, register_records(register))
            connection.execute("INSERT INTO address_search(address_search) VALUES ('rebuild')")
            connection.execute("INSERT INTO address_search(address_search) VALUES ('optimize')")
            count, area, value = connection.execute(
                "SELECT COUNT(*), COUNT(area), COUNT(price_per_m2) FROM address"
            ).fetchone()
            connection.commit()
        path.replace(output)
    print(f"{count:,} suggestions ({area:,} with an area, {value:,} with a price reference) at {output}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output", type=Path)
    build(parser.parse_args().output)
