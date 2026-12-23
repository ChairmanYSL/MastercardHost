# PURE card group configuration

This folder is the `PURE` card group of L2 Test Host.

The existing `Config/Config`, `Config/CAPK` and `Config/Revocation_CAPK`
directories remain the `Mastercard` card group. The PURE group is kept
separate below `Config/PURE` so that switching the card group in the UI
cannot mix files from the two schemes.

```
Config/
  Config/ ... CAPK/ ... Revocation_CAPK/ ...     Mastercard (unchanged)
  PURE/
    Config/CONFIG 001.json ... CONFIG 071.json   62 files
    CAPK/PURE_CAPK.json                          8 CA public keys
    Revocation_CAPK/PURE_Revokey.json            29 revoked certificates
```

## Source

Generated from
`E:\Work\SVN Project\emv_doc\卡组织规范\PURE\PURE_Contactless_Reader_Test_Environment_v2.0.pdf`
(Version 2.0, aligned with VTP 1.5, 15-Dec-2020):

* Section 1.6.1 - 1.6.62: `CONFIG 001` .. `CONFIG 071` (the document does not
  define 002, 006, 008, 010, 012, 014, 016, 018 and 033; 62 data sets remain).
* Section 1.7: Contactless application capabilities (DF8308, 5 bytes).
* Section 1.8: Reader limits (DF19 / DF20 / DF21 and 9F1B per AID/TT).
* Section 1.9: CA public keys for RID `D999999999` (indices 01..06) and
  `D666666666` (indices 05, 06).
* Section 1.10: Revocation list for RID `D999999999`, index 01.

The files are reproducible with

```
python Tools/generate_pure_configs.py "<path to PURE_Contactless_Reader_Test_Environment_v2.0.pdf>" Config/PURE
```

(the generator needs `pypdf`; all checksum SHA-1 values are recomputed and
checked against the PDF text during generation).

## JSON layout

The top-level shape follows the existing Mastercard files:

```json
{
    "AIDParam": [ { "9F06": "...", "9C": "00", ... } ],
    "TermParam": { "9F01": "...", ... },
    "PureTestInfo": { ... }
}
```

`AIDParam` rows are per `{AID, transaction type}` exactly like the Mastercard
group (EntryPoint selects an AID row by `9F06` and `9C`):

| JSON key | Tag | Meaning |
|---|---|---|
| `9F06` | 9F06 | AID |
| `9C` | 9C | Transaction type (`00` purchase, `01` cash, `09` cashback, `20` refund, `78` GET DATA, `79` PUT DATA, `90` Application Authentication Transaction) |
| `9F09` | 9F09 | Terminal application version `0001` |
| `9F1B` | 9F1B | Terminal floor limit, **4-byte binary** (e.g. `60.00` -> `00001770`) |
| `9F35` | 9F35 | Terminal type (`22`) |
| `DF11` | DF11 | TAC-Default (5 bytes) |
| `DF12` | DF12 | TAC-Online (5 bytes) |
| `DF13` | DF13 | TAC-Denial (5 bytes) |
| `DF19` | DF19 | Reader contactless floor limit, 6-byte BCD numeric |
| `DF20` | DF20 | Reader contactless transaction limit, 6-byte BCD numeric |
| `DF21` | DF21 | Reader CVM required limit, 6-byte BCD numeric |
| `1F02` | 1F02 | Status check supported flag for this AID/TT (`01`/`00`) |
| `DF14` | DF14 | Default DDOL (`9F3704`) |
| `DF830B` | DF830B | MTOL, **3-byte big-endian tag entries** (the encoding read by `kernels/pure/src/emv_read_application_data.c`) |
| `9F33` / `9F40` | 9F33 / 9F40 | Terminal capabilities / additional terminal capabilities (also sent as terminal parameters) |

`TermParam` keys:

| JSON key | Tag | Meaning |
|---|---|---|
| `9F01` | 9F01 | Acquirer identifier `112233445566` |
| `9F1A` | 9F1A | Terminal country code `0056` |
| `9F15` | 9F15 | Merchant category code `1122` |
| `9F4E` | 9F4E | Merchant name and location (`FIME`, ASCII text in JSON) |
| `5F2A` / `5F36` | 5F2A / 5F36 | Transaction currency code / exponent |
| `9F33` / `9F35` / `9F40` | 9F33 / 9F35 / 9F40 | Terminal capabilities / type / additional capabilities |
| `1F01` | 1F01 | ICS (7 bytes) |
| `DF8138` | DF8138 | Contactless POS implementation options (Table 40, 1 byte) |
| `DF8308` | DF8308 | Contactless application/kernel capabilities (5 bytes) |
| `BF70` | BF70 | Memory Slot Update Template |
| `BF71` | BF71 | Memory Slot Read Template |
| `DF7F` | DF7F | Candidate AID restriction prefix |
| `9F76` | 9F76 | Terminal Transaction Data (CONFIG 050/053); carried in the existing `TermParam.unProtectEnvelope2` protobuf field because 9F76 is already bound to that field for the Mastercard group |

### PureTestInfo (reader / test-harness data not carried by the protobuf)

The PURE test environment also defines reader-level values which have no
numeric tag and no field in the existing `ConfigProtocol`:

* `ReaderOutput.ATOL` / `ReaderOutput.ATDTOL` per 5-byte RID (hex tag lists)
* `ZeroAmountAllowed` (list of `{9F06, 9C}` rows where the flag is supported)
* `PosTimeoutLongTapMs` = 1000, `PosTimeoutTransactionResultMs` = 1000
* `Autorun` (true only in CONFIG 036)
* `TransactionTypeForApplicationAuthentication` = `90`

They are recorded for the test-tool/reader side but are **not** transmitted in
`ConfigProtocol`; the host does not send ATOL/ATDTOL/ZeroAmount flags.

## Mapping decisions

The test environment leaves some items implementation-defined. The following
values were chosen for this project (all changes dictated by a CONFIG are
applied on top of them):

* **Contactless application capabilities** (DF8308) default: `26 00 60 43 F9`
  * Byte 1 = `26`: EMV contactless mode (b6) + Online PIN (b3) + Signature (b2);
    b5 (EMV contact) = 0 (contactless-only reader), b4 (offline-only reader) = 0
    (online-capable).
  * Byte 3 = `60`: Consumer Device CVM (b7) + Recovery (b6, option 8 is
    implemented); Online Tap (b8) and Long Tap (b5) default off.
  * Byte 4 = `43`: Application Authentication (b7, option 4 implemented) +
    stop on declined CCID (b2) + offline CAM (b1).
  * Byte 5 = `F9`: Reliability TIP, SDA, DDA, EMV CVM, TRM, CDA (b8..b4, b1).
  * CONFIG 037 additionally sets the RFU bits requested by the document.
* **Contactless POS implementation options** (DF8138) default `FF`: options
  1..8 are all implemented and selected (the Entrypoint PURE port implements
  options 1-8; bit7..bit0 = IO1..IO8). CONFIG 030 clears its upper nibble
  (`0F`).
* Terminal type `22` (attended, online), terminal capabilities `E0F8C8`,
  additional terminal capabilities `0000000000`, IFD serial `IFD00001`, ICS
  `F4F0F0FCAFFEBC` (the PURE kernel default). The test environment only says
  "type of terminal" / "3 bytes of data" for 9F35/9F33.
* `DF14` default DDOL is present for every row with `9F3704` while
  IO_Option4 is supported (DF8138 bit `0x10`). CONFIG 030 clears that option
  bit, so it has no `DF14` rows and its `PureTestInfo.ReaderOutput.ATDTOL` is
  empty.
* The Entrypoint PURE kernel additionally uses the special transaction types
  `78` (GET DATA), `79` (PUT DATA) and `90` (Application Authentication), see
  `kernels/pure/inc/pure_types.h`. AID rows for them are emitted whenever the
  corresponding DF8138 option is enabled (`0x80`, `0x40`, `0x10`); they reuse
  the AID's purchase (`00`) limits/TACs. This is how "Transaction type value
  for AAT = 90 if IO_Option4 supported" from CONFIG 001 is applied to the
  EntryPoint AID-selection table.
* Default MTOL is `8C 57` for every AID; CONFIG 043/051/068 override it per
  RID. `DF830B` entries are always 3-byte big-endian tag numbers.
* Limits: only the single-currency (EUR `0978`) rows of Table 5/1.6.33 are
  emitted. The optional multi-currency rows for currency `0056` are not
  modelled because `ConfigProtocol` has one terminal `5F2A`. CONFIG 062 sets
  `5F2A=0840` (USD) and CONFIG 060 omits `5F2A`; numeric limits are otherwise
  unchanged.
* Table 5/1.6.33 explicitly lists 01/09/20 only for `D9999999991010`; those
  transaction types are emitted only for that AID. Purchase (`00`) is emitted
  for all supported AIDs. CONFIG 057's new 16-byte AID and CONFIG 058's
  `D888888888` use the purchase profile of the closest existing AID
  (`D666666666` and `D9999999991010` respectively); they are candidate-AID
  restriction cases.
* `9F1B` is written as 4-byte binary (PURE kernel expects 4 bytes, EntryPoint
  accepts 4 or 6). `DF19/DF20/DF21` remain 6-byte BCD because EntryPoint's
  PURE preprocessing uses `emv_bcd2dec`.
* CA key expiry date is not printed in the test environment. `DF05` is set to
  `301231` (same convention as the Mastercard test keys), hash index `01`
  (SHA-1) and arithmetic index `00` (plain RSA). Checksums were verified
  against `SHA1(RID || index || modulus || exponent)`.
* The revocation table contains 29 serial numbers (the sequence omits
  `010110`); all 29 rows are included.

## Host integration status

L2 Test Host sends the PURE values in the protobuf fields documented above
and switches directories / CAPK batches by card group. The terminal-side
receiver of `ConfigProtocol` (not part of this repository) still has to map
the new PURE protobuf fields to the corresponding application-data tags
`1F01`, `1F02`, `DF14`, `DF8138`, `BF70`, `BF71`, `DF7F`, `DF830B`, `9F76`,
`9F33`, `9F35`, `9F40` before the PURE kernel can consume them. In particular
DF8308 (capabilities) currently arrives in the existing `emptyTagList` field,
and 9F76 in `unProtectEnvelope2`.

### Protobuf contract additions

| message | field | number | tag |
|---|---|---:|---|
| AID | `pureStatusCheckSupport` | 30 | 1F02 |
| AID | `pureDefaultDdol` | 31 | DF14 |
| AID | `pureMtol` | 32 | DF830B |
| TermParam | `pureIcs` | 52 | 1F01 |
| TermParam | `pureImplementationOptions` | 53 | DF8138 |
| TermParam | `pureMemorySlotUpdate` | 54 | BF70 |
| TermParam | `pureMemorySlotRead` | 55 | BF71 |
| TermParam | `pureCandidateAid` | 56 | DF7F |
| TermParam | `pureTermType` | 58 | 9F35 |
| TermParam | `pureTermCap` | 59 | 9F33 |
| TermParam | `pureAddTermCap` | 60 | 9F40 |

The other PURE fields reuse the existing protobuf members:
`AID.termFloorLmt` (9F1B), `AID.clFloorLmt` (DF19), `AID.clTransLmt` (DF20),
`AID.cvmLmt` (DF21), `AID.tacDefault/tacOnline/tacDeny` (DF11/12/13),
`AID.termType` (9F35), `AID.termCap` (9F33), `AID.addTermCap` (9F40),
`TermParam.acquirerID` (9F01), `TermParam.ifdSN` (9F1E),
`TermParam.merchanCateCode` (9F15), `TermParam.merchanName` (9F4E),
`TermParam.termCountryCode` (9F1A), `TermParam.transCurrCode` (5F2A),
`TermParam.transCurrExp` (5F36), `TermParam.emptyTagList` (DF8308) and
`TermParam.unProtectEnvelope2` (9F76).

For backward compatibility the new TermParam mappings for 9F33/9F35/9F40 are
only populated while the PURE card group is active (the Mastercard configs
contain those keys at TermParam level too, where they were ignored before).
