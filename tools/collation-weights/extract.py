"""Reads the collation weights off a SQL Server; see README.md."""
import gzip, json, os, re, subprocess, sys, tempfile, unicodedata

SQLCMD = os.environ["SQLCMD"].split() + ["-I", "-y", "0", "-b"]

# The letters a language writes with several characters, each in the cases it has.
DIGRAPHS = {
    "Albanian_100": "dh gj ll nj rr sh th xh zh", "Bosnian_Latin": "dž lj nj", "Croatian": "dž lj nj", "Breton": "c'h ch",
    "Czech": "ch", "Slovak": "ch", "Upper_Sorbian": "ch", "Danish_Greenlandic": "aa", "Danish_Norwegian": "aa",
    "Hungarian_Technical": "", "Hungarian": "cs dzs dz gy ly ny sz ty zs", "Maori": "ng wh", "Mapudungan": "ch ll ng tr",
    "Serbian_Cyrillic": "dž lj nj", "Serbian_Latin": "dž lj nj", "Traditional_Spanish": "ch ll", "Uighur": "ch gh nh sh",
    "Vietnamese": "ch gi kh ng nh ph qu th tr", "Welsh": "ch dd ff ll ng ph rh th",
}
FIRST_DIGRAPH = 70000

# A character no version knows, which keeps two letters from being one.
NOTHING = "\u0378"

# A table of each version, whose expansions are asked for before the rest.
BASES = {"80": "Latin1_General", "90": "Indic_General_90", "100": "Latin1_General_100"}

# What some characters weigh as that Unicode has no decomposition of, or another.
EXPANSIONS = {
    "Æ": "AE", "æ": "ae", "Þ": "TH", "þ": "th", "ß": "ss", "ẞ": "SS", "Œ": "OE", "œ": "oe", "ȸ": "db", "ȹ": "qp",
    "Ǽ": "ÁÉ", "ǽ": "áé", "Ǣ": "ĀĒ", "ǣ": "āē", "װ": "וו", "ױ": "וי", "ײ": "יי", "ᴂ": "ae", "ᴭ": "AE", "ᵆ": "ae",
    "㎕": "μℓ", "㎖": "mℓ", "㎗": "dℓ", "㎘": "kℓ", "㎠": "cm²", "㎡": "m²", "㎤": "cm³", "㎥": "m³", "㎟": "m㎑", "㎢": "k㎑",
    "ﬅ": "ſt", "ʩ": "fn", "ʪ": "ls", "ʫ": "lz", "ᴁ": "AE", "\u0F77": "\u0FB2\u0F71\u0F80", "\u0F79": "\u0FB3\u0F71\u0F80",
}
# The Canadian syllabics in e are the ones in a and an i.
EXPANSIONS.update({pair[0]: pair[1] + "ᐃ" for pair in "ᐁᐊ ᐂᐋ ᐯᐸ ᐰᐹ ᑌᑕ ᑍᑖ ᑫᑲ ᑬᑳ ᒉᒐ ᒊᒑ ᒣᒪ ᒤᒫ ᓀᓇ ᓁᓈ ᓓᓚ ᓔᓛ ᓭᓴ ᓮᓵ ᔦᔭ ᔧᔮ ᕂᕋ ᕅᕌ ᕓᕙ ᕔᕚ ᕾᖄ ᙯᖃ ᖎᖔ ᙰᖓ".split()})

# Marks of a known accent, the same under every name: any number is a few of them.
MARKS = {1: 0x3099, 2: 0x309A, 45: 0x05BB, 46: 0x05BC, 47: 0x05BD, 48: 0x05BF, 49: 0x05C0, 50: 0x05C1, 51: 0x05C2}
MARKS.update({accent: 0x0591 + accent - 3 for accent in range(3, 34) if accent != 20})
MARKS.update({accent: 0x05B0 + accent - 34 for accent in range(34, 44)})


def digraphs(family):
    for name in sorted(DIGRAPHS, key=len, reverse=True):
        if family.startswith(name):
            return [form for letter in DIGRAPHS[name].split() for form in dict.fromkeys((letter, letter[0].upper() + letter[1:], letter.upper()))]
    return []


def version(family):
    found = re.search(r"_(90|100|140)$", family)
    return found[1] if found else "80"


def query(sql):
    with tempfile.NamedTemporaryFile("w", suffix=".sql", encoding="utf-8") as script:
        script.write(sql)
        script.flush()
        answer = subprocess.run([*SQLCMD, "-i", script.name], stdin=subprocess.DEVNULL, capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=600)
    if answer.returncode:
        raise SystemExit(answer.stdout[-600:] + answer.stderr)
    return [line.strip() for line in answer.stdout.replace("\0", "").split("\n") if line.strip()]


def literal(text):
    return " + ".join(["cast(N'' as nvarchar(120))"] + [f"nchar({ord(c)})" for c in text])


def accents(total):
    """Marks that add up to total."""
    if total in MARKS or total == 0:
        return chr(MARKS[total]) if total else ""
    return accents(total - 51) + chr(MARKS[51]) if total > 51 else accents(total - 3) + chr(MARKS[3])


def insert(table, rows):
    return "".join(f"insert {table} values " + ", ".join(f"({', '.join(row)})" for row in rows[i:i + 300]) + "\ngo\n" for i in range(0, len(rows), 300))


def set_up():
    """The tables every name is read by; answers what each character that weighs as several letters weighs as."""
    query("""set nocount on
drop table if exists cw_characters, cw_expansions, cw_decompositions, cw_accents
go
create table cw_characters (code int primary key, c nvarchar(3) collate Latin1_General_BIN2)
insert cw_characters select value, nchar(value) from generate_series(0, 65535)
create table cw_expansions (code int, letters nvarchar(120), apart nvarchar(120))
create table cw_decompositions (code int primary key, letters nvarchar(120))
create table cw_accents (accent int primary key, marks nvarchar(120))
go
""" + insert("cw_accents", [(str(accent), literal(accents(accent))) for accent in range(601)])
        + insert("cw_decompositions", [(str(c), literal(unicodedata.normalize("NFD", chr(c)))) for c in range(0xC0, 0x10000)
                                       if not 0xAC00 <= c < 0xE000 and unicodedata.normalize("NFD", chr(c)) != chr(c)]))

    candidates = []
    for c in range(0xA0, 0x10000):
        if not 0xD800 <= c < 0xE000:
            forms = [EXPANSIONS[chr(c)]] if chr(c) in EXPANSIONS else [unicodedata.normalize(form, chr(c)) for form in ("NFKC", "NFKD")]
            candidates += [(c, form) for form in dict.fromkeys(forms) if len(form) > 1]
    query("set nocount on\ndrop table if exists cw_candidates\ngo\ncreate table cw_candidates (n int, code int, letters nvarchar(120))\ngo\n"
          + insert("cw_candidates", [(str(n), str(c), literal(form)) for n, (c, form) in enumerate(candidates)]))
    expansions = {}
    for family in BASES.values():
        # A letter and its accents aren't several letters. Which marks are but
        # accents the version decides: Tibetan writes letters as marks.
        lighter = {chr(int(code)) for line in query(f"set nocount on\nselect string_agg(cast(code as varchar(max)), ' ') from cw_characters where code > 0 and N'x' + c + N'b' = N'xb' collate {family}_CI_AI\ngo\n") for code in line.split()}
        for line in query(f"set nocount on\nselect string_agg(cast(n as varchar(max)), ' ') from cw_candidates where nchar(code) + N'p' = letters + N'p' collate {family}_CI_AS and nchar(code) + N'p' <> N'p' collate {family}_CI_AS\ngo\n"):
            for c, form in (candidates[int(n)] for n in line.split()):
                if sum(x not in lighter for x in form) > 1 and len(form) < len(expansions.get(c, form + "x")):
                    expansions[c] = form
    query("set nocount on\ndrop table cw_candidates\ngo\n" + insert("cw_expansions", [(str(c), literal(form), literal(NOTHING.join(form))) for c, form in sorted(expansions.items())]))
    return expansions


def family_script(family):
    """
    For each character: what it is, its letter, its accent and its rank among the
    forms of the letter with their accents evened out, under six names; and what
    CHECKSUM makes of it, which are the letter's own bytes in a sort key.
    """
    ignoring, accented, cased = family + "_CI_AI", family + "_CI_AS", family + "_CS_AS"
    pairs = "".join(f" union all select {FIRST_DIGRAPH + n}, {literal(letter)}" for n, letter in enumerate(digraphs(family)))
    ranks = ", ',', ".join(f"dense_rank() over (partition by letter order by evened collate {family}{suffix})"
                           for suffix in ("_CI_AS", "_CS_AS", "_CI_AS_WS", "_CS_AS_WS", "_CI_AS_KS", "_CI_AS_KS_WS"))
    # Behind x a character is nothing, an accent, a hyphen or the like, or a
    # letter; o and p end no letter of several characters, and part two letters:
    # x + p is above y + o where x and y are one.
    return f"""set nocount on
drop table if exists cw_weights, cw_first, cw_evened
go
select code, c, kind = case when N'x' + c + N'b' = N'xb' collate {accented} then 'W'
    when N'x' + c + N'b' > N'xb' collate {accented} and N'x' + c + N'b' < N'x' + nchar({MARKS[1]}) + N'b' collate {accented} then 'M'
    when N'x' + c + N'b' = N'xb' collate {ignoring} then 'D' else 'L' end,
    keeps = iif(c + nchar({MARKS[25]}) + N'b' = c + N'b' collate {ignoring}, 0, 1), place = cast(0 as bigint), letter = 0, accent = cast(null as int)
into cw_weights from (select code, c from cw_characters{pairs}) q
go
update cw_weights set kind = 'X' where kind = 'L' and code in (select e.code from cw_expansions e where nchar(e.code) + N'b' = e.letters + N'b' collate {accented})
go
with q as (select code, dense_rank() over (order by c + N'o' collate {accented}) r from cw_weights) update w set place = q.r from cw_weights w join q on q.code = w.code
go
with q as (select *, lag(c) over (order by place, code) before, lag(place) over (order by place, code) place_before from cw_weights where kind = 'L'),
    r as (select *, sum(iif(before is null or (place <> place_before and not (before + N'p' > c + N'o' collate {accented})), 1, 0)) over (order by place, code rows unbounded preceding) n from q)
update w set letter = r.n from cw_weights w join r on r.code = w.code
go
select letter, code, c into cw_first from (select letter, code, c, row_number() over (partition by letter order by place, code) r from cw_weights where kind = 'L') q where r = 1
go
update w set accent = iif(w.code = f.code, 0, a.accent) from cw_weights w join cw_first f on f.letter = w.letter
    left join cw_accents a on w.code <> f.code and a.accent <= 420 and w.c + N'b' = f.c + a.marks + N'b' collate {accented} where w.kind = 'L'
go
update w set accent = a.accent from cw_weights w join cw_accents a on a.accent <= 420 and N'x' + w.c + N'b' = N'x' + a.marks + N'b' collate {accented} where w.kind = 'D'
go
update w set accent = q.highest from cw_weights w join (select w.code, max(iif(w.c + N'b' > f.c + a.marks + N'b' collate {accented}, a.accent, 0)) highest
    from cw_weights w join cw_first f on f.letter = w.letter join cw_accents a on a.accent <= 420 where w.kind = 'L' and w.accent is null group by w.code) q on q.code = w.code
go
select code, letter, evened = (c + a.marks + N'o') collate Latin1_General_BIN2 into cw_evened from cw_weights w join cw_accents a on a.accent = 600 - w.accent
    where kind = 'L' and letter in (select letter from cw_weights where kind = 'L' group by letter having count(*) > 1)
go
select 'weights|' + string_agg(cast(concat(w.code, ':', kind, ':', keeps, ':', w.letter, ':', place, ':', accent, ':', e.ranks) as varchar(max)), ' ') within group (order by w.code)
    from cw_weights w left join (select code, concat({ranks}) ranks from cw_evened) e on e.code = w.code where kind <> 'W'
go
select 'units|' + cast(checksum(N'..' collate {accented}) as varchar(20)) + ' ' + string_agg(cast(concat(code, ':', checksum(c + N'.' collate {accented}), ':', checksum(c collate {accented})) as varchar(max)), ' ') from cw_weights where kind = 'L'
go
select 'composed|' + isnull(string_agg(cast(code as varchar(max)), ' '), '') from cw_decompositions where nchar(code) + N'b' = letters + N'b' collate {cased}
go
select 'apart|' + isnull(string_agg(cast(e.code as varchar(max)), ' '), '') from cw_expansions e join cw_weights w on w.code = e.code and w.kind = 'L'
    where nchar(e.code) + N'b' = e.apart + N'b' collate {accented}
go
drop table cw_weights, cw_first, cw_evened
go
"""


# The letters of several characters the varchar data of a SQL_ name has.
SQL_DIGRAPHS = {"SQL_Croatian": "dž lj nj", "SQL_Czech": "ch", "SQL_Hungarian": "cs dz gy ly ny sz ty zs", "SQL_Slovak": "ch"}


def code_page(name):
    page = re.search(r"_CP(\d+)", name)[1]
    return "cp1252" if page == "1" else "cp" + page


def sort_order_script(name):
    """What CHECKSUM makes of each byte alone, which is its weight, and behind an x, which tells how many letters it is."""
    pairs = [form.encode(code_page(name)) for family, letters in SQL_DIGRAPHS.items() if name.startswith(family)
             for letter in letters.split() for form in (letter, letter[0].upper() + letter[1:], letter.upper())]
    digraphs = "".join(f"insert cw_bytes values ({1000 + n}, 0x{pair.hex()})\n" for n, pair in enumerate(pairs))
    return f"""set nocount on
drop table if exists cw_bytes
go
create table cw_bytes (n int, v varchar(9) collate {name})
insert cw_bytes select value, cast(value as binary(1)) from generate_series(0, 255)
insert cw_bytes select 256 + value, 0x78 + cast(value as binary(1)) from generate_series(0, 255)
{digraphs}insert cw_bytes values (512, 0x2078)
go
select 'folds|' + string_agg(cast(concat(n, ':', checksum(v)) as varchar(max)), ' ') within group (order by n) from cw_bytes
go
drop table cw_bytes
go
"""


if __name__ == "__main__":
    folder, *families = sys.argv[1:]
    os.makedirs(folder, exist_ok=True)
    if not os.path.exists(os.path.join(folder, "expansions.json")):
        with open(os.path.join(folder, "expansions.json"), "w", encoding="utf-8") as file:
            json.dump(set_up(), file, ensure_ascii=False)
    if not families:
        families = [name[:-6] for name in query("set nocount on\nselect name from sys.fn_helpcollations() where name like '%[_]CI[_]AS' and name not like 'SQL[_]%' order by name\ngo\n")]
        families += query("set nocount on\nselect name from sys.fn_helpcollations() where name like 'SQL[_]%' and name not like '%[_]BIN%' order by name\ngo\n")
    for family in families:
        path = os.path.join(folder, family + ".txt.gz")
        if not os.path.exists(path):
            lines = query(sort_order_script(family) if family.startswith("SQL_") else family_script(family))
            with gzip.open(path, "wt", encoding="utf-8", compresslevel=1) as file:
                file.write("\n".join(lines))
            print(family, flush=True)
    if len(sys.argv) == 2:
        query("drop table if exists cw_characters, cw_expansions, cw_decompositions, cw_accents\ngo\n")
