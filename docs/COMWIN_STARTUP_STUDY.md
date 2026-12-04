# Startup company selection — comparison and decision (2026-12-01)

Owner rule applied: compare first, then choose the best. Owner
decision (fixed): the company window stays at startup so the user
chooses his company; opening the last company automatically is an
explicit choice only (Options checkbox, and the same choice on the
login window beside "Hide username field next time").

## Comparison

| System | Purpose / workflow | Fields | Buttons / actions |
|---|---|---|---|
| Al-Ameen (help text, "Files window") | The files window appears every time the program opens. The user clicks a company name, confirms, then enters username/password. Without choosing a company only four menus are active. No auto-open of the last company. | Company file list | OK (open selected; double-click also opens), Browse, New, Cancel, Tools (Delete, Index) |
| Phenix v10 (repo evidence) | Startup company-selection behavior is not documented in `docs/PHENIX_V10_EVIDENCE.md`; only new-company creation is evidenced. No behavior claimed. | — | — |
| ERPNext | One database/site, login first. Company is an in-session context: a global/user/session default company is suggested on records; switching happens inside the app. No pre-login company picker. | Default Company (global/user/session) | Company selection inside the desk/session |
| Odoo | One database, login first. Each user has Allowed Companies and a Default Company that is active at login; a top-bar switcher changes the active company. The default is an explicit per-user setting, not a silent behavior. | Allowed Companies, Default Company | Top-bar company switcher |
| ShouTech (separate database per company, desktop) | Pre-login company window is the Al-Ameen-matching pattern for this architecture: the company database must be chosen before login can bind to it. | Company list (recent first, most recent pre-selected) | Continue (Enter / double-click opens the selection), Create Company, Restore, Cancel; management actions in management mode |

## Chosen pattern

- The company window stays at startup (Al-Ameen pattern; owner
  decision). The most recent company is pre-selected (recent-first
  order) so Enter or double-click opens it in one action — the
  pick is explicit but never slow.
- Auto-open is an explicit stored choice only (Odoo's explicit
  per-user default principle): the Options checkbox and the login
  window checkbox write the same `UsrPref.AutoOpenLastCompany`
  setting. When enabled, startup goes splash -> login for the most
  recent company without ever showing the company window.
- Legacy preference files stored the old default (on) on every
  save; they migrate to off once (`UsrPref.PrefsVersion`), so
  existing machines get the staying window without touching
  Options. Choices saved after the migration are honored.
