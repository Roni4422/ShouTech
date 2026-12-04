# Invoice schedule study — Al-Ameen invoice vs ShouTech invoice

Owner evidence (2026-12-01): `inv.png` (Al-Ameen sales invoice) beside
`inv2.png` (ShouTech sales invoice). This study compares the two
windows field by field and records what ShouTech adopts from the
pattern. ShouTech's form stays its own (IP rule): functional pattern
yes, copied window form no. The owner's invoice header spec (his
image, 2026-12-01) is unchanged.

## Header

| Aspect | Al-Ameen (photo) | ShouTech (photo) | Verdict |
|---|---|---|---|
| Fields | Customer, currency + equivalence, date, statement, warehouse, customer account, secrecy degree, document number with navigation arrows | Date + invoice number (row 1), customer code/name, payment, currency, equivalence, sales rep, warehouse, tax, cost center, account, goods account, statement, plus receipt/reference strip | ShouTech carries more header fields; all are database-sourced per the owner's spec. Keep — no field removed. |
| Header share of window | Compact: ~3 rows, about a quarter of the window | About 40% of the window; the schedule is squeezed below it | Adopt the proportion, not the fields: header band shrinks to 2.2* and scrolls internally; the schedule takes the dominant share. |
| Document number | Number with first/previous/next/last arrows both sides | Number with 3 arrows each side (step 1, step 10, first/last) — arrows were invisible in the photo (fixed on `fix/schedule-rows`: chevron fill referenced a nonexistent brush) | Already fixed; ShouTech's 3+3 navigation is richer. Keep. |
| Field height/spacing | Standard rows | Fields rendered ~22px with ~2px gaps in the owner's earlier photo (fixed on `fix/schedule-rows`: central style now reaches composite lookup fields; standard 32px) | Already fixed. Keep. |

## Lines schedule

| Aspect | Al-Ameen (photo) | ShouTech (photo) | Verdict |
|---|---|---|---|
| Visible rows | 8 numbered, banded rows at once; row numbers 1–8 on the start side | One row over a blank void | Fixed in two steps: `fix/schedule-rows` paints ruled banded row space across the grid area and appends a trailing blank row as lines fill; this branch gives the schedule the dominant window share (4.6*) so its rows present at once. |
| Columns | المادة (wide), الكمية, الوحدة, الإفرادي, الإجمالي | المادة, الوحدة, الكمية, الإفرادي, الإجمالي, بيان السطر (six default columns per owner spec) + column chooser | Keep ShouTech's six defaults incl. بيان السطر and the chooser; Al-Ameen's five are a subset. |
| Behavior | Cell entry grid | Excel behaviors: range selection, copy/paste blocks, fill-down, Enter-horizontal, per-window tint, column chooser | Keep; ShouTech exceeds the photo's visible behavior. |
| Row numbers | Start side (right in Arabic) | Start side | Same. Keep. |

## Second account schedule (discount/addition lines)

Al-Ameen shows a small second schedule under the lines:
الحساب / الحسم / الإضافة with numbered account rows
(e.g. `43-الخصم المسموح به`, `601-إيرادات أخرى`) — invoice-level
discounts and additions are entered as account lines.

ShouTech today: invoice-level discount and extra are two scalar
amounts (`discount_amount`, `extra_amount` on the document), folded
into the stored grand total at posting. There is no per-account
charge-line data.

**Gap (recorded, not faked):** presenting an account schedule
requires pillars that do not exist yet:

1. A charge-lines table (document, account, kind discount/addition,
   amount) in both SQLite and PostgreSQL migrations.
2. Account lookup per line from the chart of accounts, persisted.
3. Posting legs per charge line through the single GL posting
   engine (discount/addition accounts), keeping the stored-total
   integrity check.
4. Return/reversal behavior for charge lines (proportional or
   mirrored), matching the existing returns rules.
5. Reports reading charge lines where discount/extra totals are
   shown today.

Until those pillars are built, the discount/extra fields stay as
fields. Building the pillars is a separate gated phase; this study
records the exact missing pieces.

## Totals

| Aspect | Al-Ameen | ShouTech | Verdict |
|---|---|---|---|
| Totals | Two highlighted totals: المجموع (sum) and النهائي (final) | Nine totals fields; only the net had the grand-total treatment | Adopt the pair: lines total and net both take the central grand-total style, pinned in the totals band directly under the schedule. The remaining totals (paid, remaining, margin…) stay — they carry real data. |

## Buttons

Al-Ameen: إضافة, جديد, تعديل, سند, مزيد…, حذف, معاينة, طباعة, إغلاق —
a bottom bar of about nine buttons. ShouTech's photo shows more
buttons than the current standard allows; the button-minimum
standard (≤6 visible actions + one More menu, bottom bar) already
governs this window on current main. Keep ShouTech's standard —
it is stricter than the photo's.

## What changed on this branch

- Window proportions: header 2.2* / schedule 4.6* / totals 1.7* —
  the schedule dominates; header and totals bands scroll internally
  when squeezed, nothing clipped, no header field removed.
- Lines total joins the net in the central grand-total treatment.
- The account-lines schedule is recorded above as a gap with its
  exact missing pillars; no fake schedule was built over the two
  scalar amounts.

## Kept unchanged

Excel schedule behaviors, Enter-horizontal, per-window tint, column
chooser, six default columns incl. بيان السطر, RTL whole-window
mirroring, 32px fields, visible doc-number arrows, button minimum,
the owner's header spec, and all posting rules (stock entry/exit
documents keep no journal voucher).

## Windows-owed

Man's Windows run confirms the visual result: schedule rows filling
the window middle in Arabic and English, header still fully
reachable, highlighted totals under the schedule.
