# Chart of accounts + account card in one window — study

Owner directive (2026-12-02): "شجرة الحسابات او دليل الحسابات مع بطاقة الحساب نافذة واحدة" — the chart of accounts / account directory with the account card in one window; plus "دليل الحسابات لوحده من قائمة عرض" — the account directory alone from the View menu. Evidence: Phenix photos transcribed in `~/workspace/research/phenix-coa-photo-2026-12-02.md` (functional scope only; ShouTech's form is its own).

## Comparison

| Aspect | Phenix (photo) | ShouTech before | ShouTech after this build |
|---|---|---|---|
| Chart + card | One window: tree + card side by side | CoaWin tree opened AccCard as a separate modal dialog for view/edit/new-child | CoaWin hosts the card panel beside the tree; selecting a node loads its card in the same window; no AccCard dialog from CoaWin |
| Tree-only directory | Standalone tree window from the View menu (search + folder tree) | View → Account tree opened the same CoaWin (tree only, card behind dialog) | View → Account tree opens CoaWin in directory mode: search + tree only; double-click/Enter opens the account in the one-window chart |
| Account picker | Directory doubles as search | CoaWin ShowPicker (modal, leaf-only accept) | Unchanged; picker shows the card read-only and never edits |
| Card fields | Type, code, name, Latin name, note, parent, closing account, default currency, account side, inactive flag, secrecy degree, warning side + limit, debit/credit/none, account-for | AccCard fields (migration 118 set): code, status, risk, names, parent, posting mode, cost-center mode/required, reconcile, taxable, foreign currency, budget, default, tax rate, closing account, warning side, account side, estimated budget, currency, exchange parity, reconciliation date, description | Same persisted field set, now in the shared AccCardPanel used by both CoaWin and the standalone AccCard window |
| Balances | Debit / credit / balance totals in the card, aggregated for group accounts | AccCard showed the account's own posted-line totals (groups showed 0) | CoaWin card aggregates the selected account + descendants from real posted journal lines; standalone card keeps own-account totals |
| Actions | New, Edit, Delete, Print, Close, Ledger at the bottom | CoaWin bottom: Close, Export, Import, Refresh; card actions lived in the dialog | CoaWin bottom: Close + New, Edit, Save, Delete, Statement (ledger), Print, with Disable/Export/Import/Refresh in the central More overflow (≤6 visible) |
| Delete | Delete button | AccCard delete → AccRepo.Delete (soft delete to recycle bin, lifecycle guard) | Same path from the CoaWin card panel |
| Unsaved edits | n/a (single window) | Dialog isolation | Selecting another node with unsaved card edits asks before discarding |

## Built

- `AccCardPanel` (new shared UserControl): the full card body — fields, validation, lifecycle guards, persistence through `AccRepo.Save/Delete/CheckLifecycle`. Every shown field persists; balances derive from posted journal lines via AccRepo.
- `CoaWin`: tree + card side by side (tree at the start side in Arabic and English), selection loads the card, group balances aggregate descendants, bottom actions New/Edit/Save/Delete/Statement/Print (+ More overflow), dirty-selection guard, directory mode for View.
- `AccCard` standalone window remains for direct card callers (main-window account-card entry), now hosting the same panel with its record navigation.
- `RibbonNav`: `View.ChartOfAccounts` opens the tree-only directory; the Accounts-tab chart button still opens the one-window chart + card.

## Gaps recorded (not built as dead fields)

- **Secrecy degree (درجة السرية)**: Phenix carries a per-account secrecy degree; ShouTech has no document/account secrecy concept to govern. Recorded as a gap, consistent with the invoice secrecy-degree gap.
- **Warning limit amount**: Phenix pairs the warning side with a limit amount (الحد الأعلى). ShouTech stores `warning_side` (migration 118) but has no limit column and no posting consumer for it; adding the amount without a governed posting warning would be a dead field. Gap until a warning consumer is built.
- **Account-for (الحساب خاص بـ...)**: Phenix scopes an account to a party/branch; ShouTech has no such scoping concept on accounts. Gap.
- **Record navigator position indicator**: the standalone card keeps its navigator; the one-window card navigates by tree selection instead (the tree is the navigator).

## Verification

- App build 0 errors / 0 warnings; Kern.Tests builds 0/0 (execution is Windows-only, owed).
- No migration: every card field already exists in `chart_of_accounts` (migration 118 set); balances were already computed from posted lines.
- RTL/screenfit/new-look/window-context audits pass; FILE_INDEX regenerated.
- Windows Arabic/English visual check owed: tree/card layout, directory mode, picker mode, group balance totals.
