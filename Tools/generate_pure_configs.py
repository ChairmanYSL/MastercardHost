# -*- coding: utf-8 -*-
"""Generate the PURE card group configuration files from
PURE Contactless Reader/Kernel Test Environment v2.0 (37 pages).
Requires pypdf.  Usage: python gen_pure.py <pdf> <out_config_pure_dir>
"""
import sys, os, re, json, hashlib
from pypdf import PdfReader

PDF = sys.argv[1]
OUT = sys.argv[2]
reader = PdfReader(PDF)
HEX = set("0123456789abcdefABCDEF")

# --------------------------------------------------------------------------
# 1. PDF helpers (value column only, coordinates in points from bottom-left)
# --------------------------------------------------------------------------
def frags(page_index):
    out = []
    def visitor(text, cm, tm, fd, fs):
        s = text.strip()
        if s:
            out.append((round(tm[5], 1), round(tm[4], 1), s))
    reader.pages[page_index].extract_text(visitor_text=visitor)
    return out

def hex_rows(page_index, xmin=225, ymin=100, ymax=770, xmax=None):
    rows = []
    for y, x, s in frags(page_index):
        if x < xmin or y < ymin or y > ymax:
            continue
        if xmax is not None and x > xmax:
            continue
        t = re.sub(r"\s+", "", s)
        if t and all(c in HEX for c in t):
            rows.append((y, x, t))
    rows.sort(key=lambda t: (-t[0], t[1]))
    return rows

def page23_049():
    h = "".join(t[2] for t in hex_rows(22, ymax=507.7)) + "".join(t[2] for t in hex_rows(23, ymin=480, ymax=760))
    return h.upper()

def page25_053():
    # raw pages 25 and 26: collect rows of CONFIG 053 from below the heading;
    # take the first 1604 hex chars (= BF70 79? bytes, 0x031D value) and verify.
    h = "".join(t[2] for t in hex_rows(24, ymax=450, ymin=80)) + "".join(t[2] for t in hex_rows(25, ymin=205))
    h = h.upper()
    return h[:1604]

def page24_050():
    return "".join(t[2] for t in hex_rows(23, ymin=100, ymax=460)).upper()

# --------------------------------------------------------------------------
# 2. Generic BER-TLV validation
# --------------------------------------------------------------------------
def parse_tlv(h, pos):
    tag = h[pos:pos+2]; pos += 2
    if int(tag[:2], 16) & 0x1f == 0x1f:
        tag += h[pos:pos+2]; pos += 2
    l = int(h[pos:pos+2], 16); pos += 2
    if l == 0x81:
        l = int(h[pos:pos+2], 16); pos += 2
    elif l == 0x82:
        l = int(h[pos:pos+4], 16); pos += 4
    return tag, l, pos, pos + l * 2

def check_bf70(h, label):
    tag, l, s, e = parse_tlv(h, 0)
    assert tag == "BF70" and e == len(h) and e - s == l * 2, (label, tag, l, s, e, len(h))
    p = s
    children = []
    while p < e:
        t, ll, ss, ee = parse_tlv(h, p)
        assert t in ("A2", "A3", "A4"), (label, t)
        # each entry shall contain one data element and the 85 01 setting
        q = ss
        inner = []
        while q < ee:
            it, il, iss, iee = parse_tlv(h, q)
            inner.append(it)
            q = iee
        assert q == ee and inner[-1] == "85", (label, inner)
        children.append((t, inner))
        p = ee
    assert p == e
    return children

def check_bf71(h, label):
    tag, l, s, e = parse_tlv(h, 0)
    assert tag == "BF71" and e == len(h), (label, tag, l, e, len(h))
    t2, l2, s2, e2 = parse_tlv(h, s)
    assert t2 == "9F70" and e == e2, (label, t2, l2)
    return True

# --------------------------------------------------------------------------
# 3. PURE Test Environment data (PURE v2.0, sections 1.5 - 1.10)
# --------------------------------------------------------------------------
AID_1010 = "D9999999991010"
AID_2020 = "D9999999992020"
AID_666 = "D666666666"
RID_D9 = "D999999999"
RID_D6 = "D666666666"

def cents(amount):           # amount string "60.00" -> integer cents
    a, b = amount.split(".")
    return int(a) * 100 + int(b)

def bcd6(amount):            # 6-byte BCD numeric for DF19/DF20/DF21 (EntryPoint emv_bcd2dec)
    return "%012d" % cents(amount)

def bin4(amount):            # 4-byte binary for 9F1B (PURE kernel/EntryPoint emv_hex2dec)
    return "%08X" % cents(amount)

# Table 5 - default reader limits per {AID, transaction type}
LIMITS = {
    (AID_1010, "00"): dict(floor="50.00", trans="100.00", cvm="25.00", term="60.00"),
    (AID_2020, "00"): dict(floor="500.00", trans="1000.00", cvm="250.00", term="600.00"),
    (AID_666,  "00"): dict(floor="50.00", trans="1000.00", cvm="25.00", term="60.00"),
    (AID_1010, "01"): dict(floor="100.00", trans="150.00", cvm="50.00", term="110.00"),
    (AID_1010, "09"): dict(floor="150.00", trans="200.00", cvm="75.00", term="170.00"),
    (AID_1010, "20"): dict(floor="200.00", trans="250.00", cvm="100.00", term="220.00"),
}
# Unspecified non-purchase AID pairs (D9...2020 / D6...) are not listed by the
# test environment; only the explicitly listed {AID,TT} pairs are emitted.

TTS_FOR_AID = {AID_1010: ["00", "01", "09", "20"], AID_2020: ["00"], AID_666: ["00"]}

TAC_DEFAULT = "0000000000"

# Contactless Application / Kernel Capabilities (DF8308), 5 bytes.
# Defaults from Table 4:
#  byte1 = 0x26 (EMV contactless mode + online PIN + signature; vendor bits b5/b4 = 0)
#  byte2 = 0x00
#  byte3 = 0x60 (Consumer Device CVM + Recovery (option 8 supported); Long Tap / Online Tap = 0)
#  byte4 = 0x43 (Application Authentication (option 4 supported) + offline CAM + stop on declined CCID)
#  byte5 = 0xF9 (Reliability TIP, SDA, DDA, EMV CVM, TRM, CDA)
DEFAULT_CAPS = [0x26, 0x00, 0x60, 0x43, 0xF9]
DEFAULT_IMPL_OPTIONS = 0xFF   # all PURE options 1..8 implemented/selected (DF8138)

def caps_hex(values):
    return "".join("%02X" % b for b in values)

def with_bit(byte_index, bit, value, source=None):
    # bit is 1-based EMV bit number: b1 = 0x01 ... b8 = 0x80
    arr = list((source or DEFAULT_CAPS))
    mask = 1 << (bit - 1)
    if value:
        arr[byte_index] |= mask
    else:
        arr[byte_index] &= (~mask) & 0xFF
    return arr

# MTOL is read by the Entrypoint PURE kernel as fixed 3-byte big-endian tags.
def mtol(*tags):
    out = []
    for t in tags:
        assert len(t) % 2 == 0 and len(t) <= 6
        out.append(t.rjust(6, "0").upper())
    return "".join(out)

DEFAULT_MTOL = mtol("8C", "57")
DEFAULT_DDOL = "9F3704"

# ATOL / ATDTOL (reader output lists, PURE has no numeric tag for these)
ATOL_D9 = ("9F02 9F03 9F26 82 9F36 9F27 9F10 9F1A 95 5F2A 9A 9C 9F37 "
           "9F35 57 9F34 84 5F34 5A C7 9F33 9F73 9F77 9F45")
ATOL_D6 = ("9F02 9F03 9F26 82 9F36 9F27 9F10 9F1A 95 5F2A 9A 9C 9F37 "
           "9F35 57 9F34 84 5F34 5A C7 9F33 9F73 9F77")
ATDTOL_DEFAULT = "82959F7784"

def compact(s):
    return re.sub(r"\s+", "", s).upper()

DEFAULT_ATOL = {RID_D9: compact(ATOL_D9), RID_D6: compact(ATOL_D6)}

# --- long values extracted from the PDF (sections 1.6.39 - 1.6.44) ----------
V_BF71_048 = compact("""
BF 71 50 9F 70 4D DF 01 01 DF 02 02 DF 03 03 DF 04 01 DF 05 02 DF 06
03 DF 07 04 DF 08 01 DF 09 02 DF 10 03 DF 11 04 DF 12 01 DF 13 02 DF
14 03 DF 15 04 DF 16 01 DF 17 02 DF 18 03 DF 19 04 DF 22 01 DF 23 02
DF 24 03 DF 25 04 DF 26 01 DF 27 02 5E 01""")
V_BF71_046 = compact("""
BF 71 35 9F 70 32 DF 01 01 DF 02 01 DF 03 01 DF 04 01 DF 05 01 DF 06
01 DF 07 01 DF 08 01 DF 09 01 DF 10 01 DF 11 01 DF 12 01 DF 13 01 DF
14 01 DF 15 01 DF 16 01 5E 01""")
V_BF71_047 = compact("BF 71 0F 9F 70 0C DF 01 7D DF 02 7D DF 03 7D DF 04 7D")
V_BF71_017 = compact("BF 71 09 9F 70 06 DF 01 02 DF 02 01")
V_BF71_019 = compact("BF 71 09 9F 70 06 DF 01 02 DF FF 01")
V_BF71_022 = compact("BF 71 06 9F 70 03 DF 01 02")
V_BF71_040 = V_BF71_022
V_BF71_056 = compact("BF 71 09 9F 70 06 DF 01 02 DF 01 03")
V_BF71_061 = compact("BF 71 03 9F 70 00")
V_BF71_064 = compact("BF 71 09 9F 70 06 DF 01 02 DF 02 01")
for _n, _v in [("048", V_BF71_048), ("046", V_BF71_046), ("047", V_BF71_047),
               ("017", V_BF71_017), ("019", V_BF71_019), ("022", V_BF71_022),
               ("056", V_BF71_056), ("061", V_BF71_061), ("064", V_BF71_064)]:
    check_bf71(_v, _n)

V_BF70_049 = page23_049()
V_BF70_053 = page25_053()
check_bf70(V_BF70_049, "049")
check_bf70(V_BF70_053, "053")
assert V_BF70_049 == V_BF70_053, "049 and 053 BF70 are expected to share the template"
V_9F76_050 = page24_050()
assert len(V_9F76_050) == 500, len(V_9F76_050)

# --- shorter BF70 memory-slot update templates (section 1.6) ---------------
def bf70(entries):
    body = "".join(entries)
    ln = len(body) // 2
    assert ln < 0x80
    value = "BF70%02X" % ln + body
    check_bf70(value, value[:20])
    return value

ENTRY_A2_11 = ["A207DF010111850100", "A208DF02021234850101", "A209DF0303123456850101"]
ENTRY_A2_31 = ["A207DF010131850100", "A208DF02023233850101", "A209DF0303343536850101"]
ENTRY_A3_21 = ["A307DF010121850100", "A308DF02022122850101", "A309DF0303232425850101"]
ENTRY_A4_51 = ["A407DF010151850100", "A408DF02025253850100", "A409DF0303545556850100"]
ENTRY_A4_51_E0 = ["A407DF0101518501E0", "A408DF020252538501E0", "A409DF03035455568501E0"]
ENTRY_A3_41 = ["A307DF040141850100", "A308DF05024243850101", "A309DF0603444546850101"]
ENTRY_A4_51B = ["A407DF010151850100", "A408DF02025253850100", "A409DF0303545556850100"]

V_BF70 = {
    "020": bf70(ENTRY_A2_11),
    "021": bf70(ENTRY_A3_21),
    "022": bf70(ENTRY_A2_11 + ENTRY_A3_21),
    "023": bf70(ENTRY_A4_51),
    "024": bf70(ENTRY_A4_51_E0),
    "025": bf70(ENTRY_A2_31 + ENTRY_A3_41 + ENTRY_A4_51B),
    "039": bf70(ENTRY_A4_51),
    "041": bf70(ENTRY_A2_11),
    "065": bf70(ENTRY_A3_21),
    "066": bf70(ENTRY_A4_51),
    "067": bf70(ENTRY_A4_51_E0),
}

# --------------------------------------------------------------------------
# 4. PURE config data sets (section 1.6): delta from CONFIG 001
# --------------------------------------------------------------------------
# Every config is built from CONFIG 001 then the deltas below are applied.
# keys:
#   aids      -> replacement AID list (also changes rows)
#   clear_tac -> "DF11" / "DF12" / "DF13" removed for every AID
#   tac       -> {tac_key: {aid: value}}; only that AID's TAC overridden
#   caps      -> list of (byte_index0, bit, value) to apply to DF8308
#   options   -> replacement DF8138 value (hex string)
#   bf70,bf71 -> raw BER-TLV template value (None means absent)
#   tt76      -> term param 9F76 value
#   df7f      -> 6-byte/16-byte candidate prefix
#   mtol      -> {rid: mtol value} override (per 5-byte RID prefix)
#   atol/atdtol -> {rid: hex string} override
#   floor_absent_purchase -> bool
#   floor_zero / floor_map -> terminal floor override per AID/TT
#   currency  -> replacement 5F2A ("None" -> absent)
#   autorun   -> True
#   zero...   -> not needed (metadata defaults)
CONFIGS = {}

def cfg(cid, **kw):
    CONFIGS[cid] = kw

cfg("001")
cfg("003", bf70=None, bf71=None)   # both absent, same as 001 (explicitly stated)
cfg("004", caps=[(3, 1, 0)], tac={"DF12": {AID_1010: "0000008000"}})
cfg("005", clear_tac="DF13")
cfg("007", tac={"DF13": {AID_1010: "FCF8D8E000"}})
cfg("009", clear_tac="DF12")
cfg("011", tac={"DF12": {AID_1010: "FCF8D8E000"}})
cfg("013", clear_tac="DF11")
cfg("015", tac={"DF11": {AID_1010: "FCF8D8E000"}})
cfg("017", bf71=V_BF71_017)
cfg("019", bf71=V_BF71_019)
cfg("020", bf70=V_BF70["020"])
cfg("021", bf70=V_BF70["021"])
cfg("022", bf70=V_BF70["022"], bf71=V_BF71_022)
cfg("023", bf70=V_BF70["023"], caps=[(2, 5, 1)])
cfg("024", bf70=V_BF70["024"], caps=[(2, 5, 1)])
cfg("025", bf70=V_BF70["025"], bf71=V_BF71_022)
cfg("026", caps=[(4, 5, 0)])
cfg("027", caps=[(4, 6, 0)])
cfg("028", caps=[(3, 4, 1)])
cfg("029", caps=[(0, 5, 0)])
cfg("030", options=0x0F)
cfg("031", caps=[(2, 8, 1)])
cfg("032", caps=[(2, 6, 0)])
cfg("034", caps=[(4, 4, 0)])
cfg("035", caps=[(3, 2, 0)])
cfg("036", autorun=True)
cfg("037", caps=[(0, 8, 1), (0, 7, 1), (0, 1, 1), (1, 4, 1), (1, 3, 1), (1, 2, 1), (1, 1, 1), (4, 3, 1), (4, 2, 1)])
cfg("038", caps=[(2, 5, 1)])
cfg("039", bf70=V_BF70["039"], caps=[(2, 8, 1)])
cfg("040", bf71=V_BF71_040)
cfg("041", bf70=V_BF70["041"])
cfg("042", floor_absent_purchase=True, floor_map={
    (AID_1010, "00"): "50.00", (AID_2020, "00"): "500.00", (AID_666, "00"): "55.00",
    (AID_1010, "01"): "100.00", (AID_1010, "09"): "150.00", (AID_1010, "20"): "200.00"})
cfg("043", mtol={RID_D9: mtol("8C", "57", "5A", "8D", "5F24"), RID_D6: mtol("8C", "57", "5A", "5F24")})
cfg("044", caps=[(0, 3, 0)])
cfg("045", caps=[(0, 2, 0)])
cfg("046", bf71=V_BF71_046)
cfg("047", bf71=V_BF71_047)
cfg("048", bf71=V_BF71_048)
cfg("049", bf70=V_BF70_049)
cfg("050", tt76=V_9F76_050)
cfg("051", mtol={RID_D9: mtol("8C", "57", "5F20", "8D", "9F08", "9F07", "5F28", "9F42", "8E", "5F25", "5F24", "5A", "5F34", "9F0D", "9F0E", "9F0F", "9F49", "8F", "9F4A", "90", "92", "9F32", "93", "9F23", "9F36", "47", "9F13", "9F1F", "9F11", "43", "9F50", "CD")})
cfg("052", atdtol={RID_D9: compact("82 95 9F 77 84 9A 9C 9F 37 9F 35 57 9F 34 5A 5F 20 94 DF 01 DF 02 DF 03 DF 04 DF 05 DF 06 DF 07 DF 08 DF 09 DF 0A DF 0B 9F 49")})
cfg("053", bf70=V_BF70_053, tt76=V_9F76_050)
cfg("054", df7f="D9999999992020")
cfg("055", df7f="D66666")   # literal PDF value (3 bytes: D6 66 66)
cfg("056", bf71=V_BF71_056)
cfg("057", aids=["D666666666060708090A0B0C0D0E0F10"], df7f="D666666666060708090A0B0C0D0E0F10")
cfg("058", aids=["D888888888"], df7f="D777777777")
cfg("059", tac={"DF12": {AID_1010: "0000008000", AID_2020: "0000008000", AID_666: "0000008000"}}, floor_zero=True)
cfg("060", caps=[(2, 5, 1)], currency=None)
cfg("061", bf71=V_BF71_061)
cfg("062", currency="0840")
cfg("063", caps=[(4, 1, 0)])
cfg("064", bf71=V_BF71_064, caps=[(2, 5, 1)])
cfg("065", bf70=V_BF70["065"], caps=[(2, 5, 1)])
cfg("066", bf70=V_BF70["066"])
cfg("067", bf70=V_BF70["067"])
cfg("068", mtol={RID_D9: mtol("DF21", "DF22", "DF23")})
cfg("069", atol={RID_D9: "9F429F0A"})
cfg("070", atol={RID_D9: "00"})
cfg("071", aids=[AID_1010, AID_2020])

# sanity: check IDs against TOC
expected_ids = ["001","003","004","005","007","009","011","013","015","017","019","020","021","022",
 "023","024","025","026","027","028","029","030","031","032","034","035","036","037","038","039",
 "040","041","042","043","044","045","046","047","048","049","050","051","052","053","054","055",
 "056","057","058","059","060","061","062","063","064","065","066","067","068","069","070","071"]
assert list(CONFIGS.keys()) == expected_ids

# --------------------------------------------------------------------------
# 5. Build AIDParam rows / TermParam for each config
# --------------------------------------------------------------------------
DEFAULT_AIDS = [AID_1010, AID_2020, AID_666]
DEFAULT_TT = {"00", "01", "09", "20"}
TERM_TYPE = "22"          # attended, online-capable merchant terminal
TERM_CAPS = "E0F8C8"      # 9F33 terminal capabilities (vendor value)
ADD_TERM_CAPS = "0000000000"   # 9F40 (vendor value)

def impl_options(c):
    return c.get("options", DEFAULT_IMPL_OPTIONS)

def tt_list(aid, c):
    # Standard financial transaction types from Table 5.
    if aid in TTS_FOR_AID:
        result = list(TTS_FOR_AID[aid])
    else:
        result = ["00"]
    options = impl_options(c)
    # PURE special transaction types used by the Entrypoint PURE kernel
    # (kernels/pure/inc/pure_types.h): 78 = GET DATA, 79 = PUT DATA,
    # 90 = Application Authentication Transaction (Config 001: "90 if IO_Option4 supported").
    if options & 0x80:
        result.append("78")
    if options & 0x40:
        result.append("79")
    if options & 0x10:
        result.append("90")
    return result

def limits_for(aid, tt):
    if tt in ("78", "79", "90"):
        return limits_for(aid, "00")
    if (aid, tt) in LIMITS:
        return LIMITS[(aid, tt)]
    # 057/058 new AIDs: borrow the D666 family purchase profile (057) or 1010 (058)
    if aid == "D666666666060708090A0B0C0D0E0F10":
        return LIMITS[(AID_666, "00")]
    return LIMITS[(AID_1010, "00")]

def status_check_default(aid, tt):
    return aid == AID_1010 and tt in ("00", "09")

def make_rows(c):
    aids = c.get("aids", DEFAULT_AIDS)
    options = impl_options(c)
    rows = []
    for aid in aids:
        for tt in tt_list(aid, c):
            lim = limits_for(aid, tt)
            row = {}
            row["9F06"] = aid
            row["9C"] = tt
            row["9F09"] = "0001"
            # 9F1B: 4-byte binary (PURE kernel and EntryPoint both accept it)
            if c.get("floor_absent_purchase") and tt == "00":
                pass  # only reader contactless floor limit is absent; terminal floor is still present
            row["9F1B"] = bin4(lim["term"])
            row["9F35"] = TERM_TYPE
            # TACs
            for key, dflt in (("DF11", TAC_DEFAULT), ("DF12", TAC_DEFAULT), ("DF13", TAC_DEFAULT)):
                if c.get("clear_tac") == key:
                    continue
                val = c.get("tac", {}).get(key, {}).get(aid, dflt)
                row[key] = val
            if not (c.get("floor_absent_purchase") and tt == "00"):
                row["DF19"] = bcd6(lim["floor"])
            row["DF20"] = bcd6(lim["trans"])
            row["DF21"] = bcd6(lim["cvm"])
            row["1F02"] = "01" if status_check_default(aid, tt) else "00"
            if options & 0x10:
                # Default DDOL is present only when IO_Option4 is supported.
                row["DF14"] = DEFAULT_DDOL
            # per-AID MTOL (defaults to "8C 57")
            rid = aid[:10]
            row["DF830B"] = c.get("mtol", {}).get(rid, DEFAULT_MTOL)
            row["9F33"] = TERM_CAPS
            row["9F40"] = ADD_TERM_CAPS
            if c.get("floor_zero"):
                row["9F1B"] = "00000000"
            if "floor_map" in c and (aid, tt) in c["floor_map"]:
                row["9F1B"] = bin4(c["floor_map"][(aid, tt)])
            rows.append(row)
    return rows

def make_term(c):
    t = {}
    t["9F01"] = "112233445566"
    t["9F1E"] = "IFD00001"
    t["9F15"] = "1122"
    t["9F16"] = None
    t["9F4E"] = "FIME"
    t["9F1A"] = "0056"
    t["9F1C"] = None
    t["9F7C"] = None
    if c.get("currency", "0978") is not None:
        t["5F2A"] = c.get("currency", "0978")
    t["5F36"] = "02"
    t["9F35"] = TERM_TYPE
    t["9F33"] = TERM_CAPS
    t["9F40"] = ADD_TERM_CAPS
    t["1F01"] = "F4F0F0FCAFFEBC"
    caps = DEFAULT_CAPS
    for bi, bit, val in c.get("caps", []):
        caps = with_bit(bi, bit, val, caps)
    t["DF8308"] = caps_hex(caps)
    t["DF8138"] = "%02X" % c.get("options", DEFAULT_IMPL_OPTIONS)
    t["BF70"] = c.get("bf70", None)
    t["BF71"] = c.get("bf71", None)
    t["DF7F"] = c.get("df7f", None)
    t["9F76"] = c.get("tt76", None)
    return t

def make_info(cid, c):
    aids = c.get("aids", DEFAULT_AIDS)
    options = impl_options(c)
    atol = dict(DEFAULT_ATOL)
    atol.update(c.get("atol", {}))
    atdtol = {}
    if options & 0x10:
        atdtol = {RID_D9: ATDTOL_DEFAULT, RID_D6: ATDTOL_DEFAULT}
        atdtol.update(c.get("atdtol", {}))
    keep_rids = set(a[:10] for a in aids)
    zero_allowed = []
    for a in aids:
        for tt in tt_list(a, c):
            if status_check_default(a, tt):
                zero_allowed.append({"9F06": a, "9C": tt})
    return {
        "Source": "PURE Contactless Reader/Kernel Test Environment v2.0 (15-Dec-20)",
        "ConfigId": "CONFIG " + cid,
        "ReaderOutput": {
            "ATOL": {k: v for k, v in atol.items() if k in keep_rids},
            "ATDTOL": {k: v for k, v in atdtol.items() if k in keep_rids},
        },
        "ZeroAmountAllowed": zero_allowed,
        "PosTimeoutLongTapMs": 1000,
        "PosTimeoutTransactionResultMs": 1000,
        "Autorun": bool(c.get("autorun", False)),
        "TransactionTypeForApplicationAuthentication": "90" if (options & 0x10) else None,
    }

outcfg = os.path.join(OUT, "Config")
outcapk = os.path.join(OUT, "CAPK")
outrev = os.path.join(OUT, "Revocation_CAPK")
for d in (outcfg, outcapk, outrev):
    os.makedirs(d, exist_ok=True)

for cid in expected_ids:
    c = CONFIGS[cid]
    doc = {"AIDParam": make_rows(c), "TermParam": make_term(c), "PureTestInfo": make_info(cid, c)}
    with open(os.path.join(outcfg, "CONFIG %s.json" % cid), "w", encoding="utf-8", newline="\n") as f:
        json.dump(doc, f, indent=4, ensure_ascii=False)
        f.write("\n")

# --------------------------------------------------------------------------
# 6. CA Public Keys (section 1.9) - parse the three tables from the PDF
# --------------------------------------------------------------------------
def parse_capk():
    pages = {pi: frags(pi) for pi in (33, 34, 35)}
    head36 = None
    for y, x, s in pages[35]:
        if "CA keys for the RID" in s and y < 600 and y > 500:
            head36 = y
    events = []
    for pi in (33, 34, 35):
        for y, x, s in pages[pi]:
            if x < 110 and 100 < y < 730 and re.fullmatch(r"\d\d", s):
                rid = "D666666666" if (pi == 35 and y < head36) else "D999999999"
                events.append((pi, y, s, rid))
    events.sort(key=lambda e: (e[0], -e[1]))
    keys = [{"rid": rid, "index": idx, "mod": "", "len": "", "exp": "", "chk": ""} for _, _, idx, rid in events]
    for pi in (33, 34, 35):
        ev_page = [(j, e) for j, e in enumerate(events) if e[0] == pi]
        prev_idx = None
        for j, e in enumerate(events):
            if e[0] < pi:
                prev_idx = j
        for y, x, s in sorted(pages[pi], key=lambda t: (-t[0], t[1])):
            if pi == 35 and (y < 130 or 555 < y < 610):
                continue
            t = re.sub(r"\s+", "", s)
            if not t or not all(ch in HEX for ch in t) or x < 110 or y < 75 or y > 770:
                continue
            if x < 260:
                col = "mod"
            elif x < 310:
                col = "len"
            elif x < 375:
                col = "exp"
            elif x >= 375:
                col = "chk"
            else:
                continue
            cands = [(e[1], j) for j, e in ev_page if e[1] >= y - 3.0]
            j = min(cands)[1] if cands else prev_idx
            if j is None:
                continue
            keys[j][col] += t
    out = []
    for k in keys:
        mod = bytes.fromhex(k["mod"]); exp = bytes.fromhex(k["exp"]); chk = bytes.fromhex(k["chk"])
        assert len(mod) == int(k["len"]), (k["rid"], k["index"], len(mod), k["len"])
        sha = hashlib.sha1(bytes.fromhex(k["rid"]) + bytes.fromhex(k["index"]) + mod + exp).digest()
        assert sha == chk, (k["rid"], k["index"], sha.hex(), k["chk"])
        out.append(k)
    assert len(out) == 8, len(out)
    return out

capks = parse_capk()
capk_param = []
for k in capks:
    capk_param.append({
        "9F06": k["rid"], "9F22": k["index"], "DF04": k["exp"].upper(), "DF02": k["mod"].upper(),
        "DF03": k["chk"].upper(), "DF05": "301231", "DF06": "01", "DF07": "00",
    })
with open(os.path.join(outcapk, "PURE_CAPK.json"), "w", encoding="utf-8", newline="\n") as f:
    json.dump({"CAPKParam": capk_param}, f, indent=4, ensure_ascii=False); f.write("\n")

# --------------------------------------------------------------------------
# 7. Revocation list (section 1.10)
# --------------------------------------------------------------------------
def parse_revocation():
    text = reader.pages[36].extract_text() or ""
    rows = []
    for line in text.splitlines():
        m = re.match(r"\s*D9\s+99\s+99\s+99\s+99\s+01\s+((?:[0-9A-Fa-f]{2}\s*){3})\s*$", line)
        if m:
            rows.append((m.group(1).replace(" ", "").upper()))
    assert len(rows) == 29, len(rows)
    return rows

rev = [{"9F06": "D999999999", "8F": "01", "DF8105": sn} for sn in parse_revocation()]
with open(os.path.join(outrev, "PURE_Revokey.json"), "w", encoding="utf-8", newline="\n") as f:
    json.dump({"RevoPKParam": rev}, f, indent=4, ensure_ascii=False); f.write("\n")

print("generated %d config files, %d CAPKs, %d revocations" % (len(expected_ids), len(capk_param), len(rev)))

