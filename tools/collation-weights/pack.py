"""Writes the weights extract.py read as the simulator's resource; see README.md."""
import base64, bisect, collections, gzip, json, os, sys, unicodedata, zlib

from extract import BASES, FIRST_DIGRAPH, digraphs, version

RESOURCE = os.path.join(os.path.dirname(os.path.abspath(__file__)), "../../src/SqlServerSimulator/Collation.Weights.txt")

# The East Asian families with an order of ideographs of their own here; the
# others borrow one (CollationWeights.Neighbor), a table each being most of the
# resource.
IDEOGRAPHS = ["Chinese_PRC", "Chinese_PRC_Stroke", "Chinese_Taiwan_Stroke", "Japanese", "Japanese_Unicode", "Korean_Wansung",
              "Chinese_Traditional_Stroke_Count_100", "Japanese_Bushu_Kakusu_100"]

# The kinds of character, by the number the resource has for each.
LETTER, MINIMAL, MARK, EXPANDS, REPEATS, NOTHING = range(6)
KINDS = {"L": LETTER, "M": MINIMAL, "D": MARK, "X": EXPANDS, "W": NOTHING}

REPEATING = set(map(ord, "ーｰゝゞヽヾ々〱〲"))
UMLAUTS = {"ä": "ae", "Ä": "AE", "ö": "oe", "Ö": "OE", "ü": "ue", "Ü": "UE"}
NO_FORM = (1, 1, 1, 1, 1, 1, 0)

Weight = collections.namedtuple("Weight", "kind flag letter accent form")


def is_kana(c):
    return 0x3041 <= c <= 0x30FF or 0x31F0 <= c <= 0x31FF or 0x32D0 <= c <= 0x32FE or 0x3300 <= c <= 0x3357 or 0xFF66 <= c <= 0xFF9D


def is_east_asian(family):
    return family.startswith(("Chinese", "Japanese", "Korean"))


def is_ideographic(c):
    return 0x2E80 <= c < 0x2FE0 or 0x3003 <= c <= 0x3007 or 0x3100 <= c < 0x31C0 or 0x3200 <= c < 0xA000 or 0xAC00 <= c < 0xD7A4 or 0xF900 <= c < 0xFB00


def numbered(values):
    return {value: n + 1 for n, value in enumerate(sorted(set(values)))}


class Table:
    """A family's weights by character, the digraphs' from FIRST_DIGRAPH on."""

    def __init__(self, folder, family, base=None):
        self.family, self.version = family, version(family)
        self.digraphs = {FIRST_DIGRAPH + n: letters for n, letters in enumerate(digraphs(family))}
        read, lines = {}, {}
        with gzip.open(os.path.join(folder, family + ".txt.gz"), "rt", encoding="utf-8") as file:
            for line in file:
                name, rest = line.rstrip("\n").split("|", 1)
                lines[name] = rest.split()
        for entry in lines["weights"]:
            code, kind, keeps, letter, place, accent, ranks = entry.split(":")
            read[int(code)] = [kind, int(keeps), int(letter), int(place), int(accent or 0), tuple(map(int, ranks.split(","))) if ranks else (1,) * 6]
        self.composed = set(map(int, lines["composed"]))
        self.apart = set(map(int, lines["apart"]))
        for c in self.apart | (set(map(ord, UMLAUTS)) if family.startswith("German_PhoneBook") else set()):
            read[c][0] = "X"
        if family.startswith("Tamazight"):
            # A mark on the few letters it is used with there, and else a symbol.
            degree = base.weights[ord("°")]
            before = max((weight.letter, c) for c, weight in base.weights.items() if weight.letter < degree.letter and read.get(c, "W")[0] == "L")[1]
            read[ord("°")] = ["L", degree.flag, read[before][2] + 0.5, 0, degree.accent, (1,) * 6]

        letters = collections.defaultdict(list)
        for c, entry in read.items():
            if entry[0] == "L":
                letters[entry[2]].append(c)
        forms = {}
        for members in letters.values():
            kana = any(map(is_kana, members))
            by_size = collections.defaultdict(list)
            for c in members:
                by_size[read[c][5][0]].append(c)
            for size, same in by_size.items():
                case, width, both, kind = (numbered(read[c][5][level] for c in same) for level in range(1, 5))
                for c in same:
                    ranks = read[c][5]
                    of_case, of_width, of_both = case[ranks[1]], width[ranks[2]], both[ranks[3]]
                    if kana or c in REPEATING:
                        of_width = of_both = of_case
                    # A repeating mark is as wide as any kana but the halfwidth.
                    forms[c] = (size, of_case, of_width, of_both, kind[ranks[4]], 1 if kana and 0xFF66 <= c <= 0xFF9D or c == 0xFF70 else 2)
        minimal = numbered(entry[3] for entry in read.values() if entry[0] == "M")
        ties = collections.Counter(entry[3] for entry in read.values() if entry[0] == "M")

        self.weights = {}
        for c, (kind, keeps, letter, place, accent, _) in read.items():
            if kind == "L":
                if base is not None and c in base.weights and base.weights[c].kind in (LETTER, REPEATS):
                    keeps = base.weights[c].flag
                repeats = c in REPEATING or c == 0x303B and self.version in ("100", "140") or c == 0x2015 and family.startswith("Japanese")
                self.weights[c] = Weight(REPEATS if repeats else LETTER, keeps, letter, accent, (*forms[c], self.sought(c, forms)))
            elif kind == "M":
                # Its last bit is the wide one's of two that are one.
                self.weights[c] = Weight(MINIMAL, 0, 0, 2 * minimal[place] + (c in (0xFF07, 0xFF0D) and ties[place] > 1), NO_FORM)
            else:
                self.weights[c] = Weight(KINDS[kind], int(kind == "X" and c in self.apart), 0, accent if kind == "D" else 0, NO_FORM)

    def sought(self, c, forms):
        """What a search from version 100 tells a character by whatever the name says of width: a superscript, not a fullwidth one."""
        if self.version not in ("100", "140"):
            return 0
        kind, _, plain = unicodedata.decomposition(chr(c)).partition(" ") if c < FIRST_DIGRAPH else ("", "", "")
        return forms[int(plain, 16) if kind in ("<wide>", "<narrow>", "<font>") and int(plain, 16) in forms else c][2]

    def is_letter(self, c):
        return c in self.weights and self.weights[c].kind in (LETTER, REPEATS)

    def letters_with_marks(self):
        """The characters equal to a letter and marks that don't add up to them: a letter the language has apart."""
        found = []
        for c in sorted(self.composed):
            if not self.is_letter(c):
                continue
            first, *marks = map(ord, unicodedata.normalize("NFD", chr(c)))
            whole = self.weights[c]
            if not self.is_letter(first) or any(m in self.weights and self.weights[m].kind != MARK or m not in self.weights and self.version == "80" for m in marks) \
                    or (self.weights[first].letter, self.weights[first].accent + sum(self.weights[m].accent for m in marks if m in self.weights), self.weights[first].form) != (whole.letter, whole.accent, whole.form):
                found.append((unicodedata.normalize("NFD", chr(c)), c))
        return found


class Writer(bytearray):
    def number(self, n):
        while n >= 128:
            self.append(n & 127 | 128)
            n >>= 7
        self.append(n)

    def signed(self, n):
        self.number(n * 2 if n >= 0 else -n * 2 - 1)

    def text(self, text):
        self.number(len(text))
        for c in text:
            self.number(ord(c))


FORMS = {}


def form_number(form):
    return FORMS.setdefault(form, len(FORMS))


def whole(table):
    writer, last, letter, form = Writer(), -1, 0, -1
    characters = {c: weight for c, weight in table.weights.items() if c < FIRST_DIGRAPH}
    writer.number(len(characters))
    for c, weight in sorted(characters.items()):
        is_letter = weight.kind in (LETTER, REPEATS)
        same = is_letter and form_number(weight.form) == form
        writer.number(c - last - 1)
        writer.number(weight.kind | weight.flag << 3 | (same or not is_letter) << 4)
        if is_letter:
            writer.signed(weight.letter - letter - 1)
            writer.number(weight.accent)
            if not same:
                form = form_number(weight.form)
                writer.number(form)
            letter = weight.letter
        elif weight.kind in (MARK, MINIMAL):
            writer.number(weight.accent)
        last = c
    return writer


def moved(characters, place):
    """Those out of the longest run whose places never fall."""
    tails, ends, before = [], [], []
    for n, c in enumerate(characters):
        at = bisect.bisect_right(tails, place(c))
        before.append(ends[at - 1] if at else None)
        if at == len(tails):
            tails.append(place(c))
            ends.append(n)
        else:
            tails[at], ends[at] = place(c), n
    kept, n = set(), ends[-1]
    while n is not None:
        kept.add(characters[n])
        n = before[n]
    return kept


def changes(table, base):
    """
    What a family has otherwise than its version, as (character, weight, letter
    of the version it is or follows, how many of the family's own come between).
    """
    both = [c for c in table.weights if c < FIRST_DIGRAPH and table.is_letter(c) and base.is_letter(c)]
    both.sort(key=lambda c: (base.weights[c].letter, base.weights[c].accent, c))
    votes = collections.defaultdict(collections.Counter)
    for c in moved(both, lambda c: table.weights[c].letter):
        votes[table.weights[c].letter][base.weights[c].letter] += 1
    # Each letter of the version is one of the family's at most, in one order.
    best = {}
    for letter, counts in votes.items():
        for of_base, count in counts.items():
            if count > best.get(of_base, (0,))[0]:
                best[of_base] = (count, letter)
    same = {}
    for of_base, (_, letter) in best.items():
        if letter not in same or votes[letter][of_base] > votes[letter][same[letter]]:
            same[letter] = of_base
    last = 0
    for letter in sorted(same):
        if same[letter] > last:
            last = same[letter]
        else:
            del same[letter]

    members = collections.defaultdict(list)
    for c in table.weights:
        if table.is_letter(c):
            members[table.weights[c].letter].append(c)
    found, anchor, after = [], 0, 0
    for letter in sorted(members):
        shift = 0
        if letter in same:
            anchor, after = same[letter], 0
            shifts = collections.Counter(base.weights[c].accent - table.weights[c].accent for c in members[letter] if base.is_letter(c) and base.weights[c].letter == anchor)
            shift = max(shifts.most_common(1)[0][0] if shifts else 0, -min(table.weights[c].accent for c in members[letter]))
        else:
            after += 1
        for c in sorted(members[letter]):
            weight = table.weights[c]._replace(letter=anchor, accent=table.weights[c].accent + shift)
            if letter not in same or not base.is_letter(c) or base.weights[c] != weight:
                found.append((c, weight, anchor, after))
    for c in range(FIRST_DIGRAPH):
        weight = table.weights.get(c, Weight(NOTHING, 0, 0, 0, NO_FORM))
        if weight.kind not in (LETTER, REPEATS) and weight != base.weights.get(c, Weight(NOTHING, 0, 0, 0, NO_FORM)):
            found.append((c, weight, 0, 0))
    return found


def section(found, letters):
    writer, last, last_anchor, last_after = Writer(), 0, 0, 0
    writer.number(len(found))
    for c, weight, anchor, after in found:
        writer.signed(c - last)
        writer.number(weight.kind | weight.flag << 3)
        if weight.kind in (LETTER, REPEATS):
            writer.signed(anchor - last_anchor)
            writer.signed(after - (last_after if anchor == last_anchor else 0))
            writer.signed(weight.accent)
            writer.number(form_number(weight.form))
            last_anchor, last_after = anchor, after
        elif weight.kind in (MARK, MINIMAL):
            writer.number(weight.accent)
        last = c
    writer.number(len(letters))
    for text, c in letters:
        writer.text(text)
        writer.number(c)
    return writer


def main(folder):
    families = sorted(name[:-7] for name in os.listdir(folder) if name.endswith(".txt.gz"))
    bases = {of: Table(folder, family) for of, family in BASES.items()}
    sections = [("=" + of, whole(table)) for of, table in bases.items()]

    # Version 140 is only that of two Japanese families; its table is all they
    # have otherwise than version 100 but for the ideographs.
    latest = Table(folder, "Japanese_Bushu_Kakusu_140")
    unlike = lambda c: latest.weights.get(c, Weight(NOTHING, 0, 0, 0, NO_FORM)).kind != bases["100"].weights.get(c, Weight(NOTHING, 0, 0, 0, NO_FORM)).kind
    sections.append(("=140", section([change for change in changes(latest, bases["100"])
                                      if unlike(change[0]) and change[0] != 0x2015 or not is_ideographic(change[0]) and change[0] not in (0x2015, 0x5C, 0xA5, 0xFF3C)], [])))

    for family in families:
        # French has every weight of its version: it compares accents from the
        # end of the text, which is all its sweep finds.
        if family in (*BASES.values(), "French_100") or is_east_asian(family) and family not in IDEOGRAPHS:
            continue
        base = bases[version(family)]
        table = Table(folder, family, base)
        letters = [] if is_east_asian(family) else [(text, c) for c, text in table.digraphs.items()] + table.letters_with_marks()
        found = changes(table, base)
        # Three Lao marks come out otherwise in Latin1_General's own sweep.
        if letters or not {change[0] for change in found} <= {0xEC6, 0xEC9, 0xECB}:
            sections.append((family, section(found, letters)))
            print(f"{family}: {len(found)} changes, {len(letters)} letters of several characters")

    with open(os.path.join(folder, "expansions.json"), encoding="utf-8") as file:
        expansions = {int(c): letters for c, letters in json.load(file).items()}
    expansions.update({ord(c): letters for c, letters in UMLAUTS.items()})
    writer = Writer()
    writer.number(len(expansions))
    for c, letters in sorted(expansions.items()):
        writer.number(c)
        writer.text(letters)
    sections.append(("=expansions", writer))

    writer = Writer()
    writer.number(len(FORMS))
    for form in FORMS:
        for level in form:
            writer.number(level)
    sections.append(("=forms", writer))

    with open(RESOURCE, "w", encoding="ascii", newline="\n") as file:
        for name, writer in sections:
            deflate = zlib.compressobj(9, zlib.DEFLATED, -15)
            text = base64.b64encode(deflate.compress(bytes(writer)) + deflate.flush()).decode()
            file.write(f"#{name}\n" + "".join(text[i:i + 200] + "\n" for i in range(0, len(text), 200)))


if __name__ == "__main__":
    main(sys.argv[1])
