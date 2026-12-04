# Demo trial study — 15-day empty demo (feat/demo-trial-15)

Owner directive (2026-12-02): the demo starts **empty** (no seeded
business data), works **fully for 15 days**, then turns off; keep
hackers away as far as a desktop program honestly can.

## Comparison (compare-first rule)

- **Al-Ameen** (owner-supplied help text,
  `~/workspace/research/al-ameen-help-utf8.txt`): a trial version
  (النسخة التجريبية) exists; backup is disabled in the trial
  ("لا يمكن القيام بعملية النسخ الاحتياطي في حال استخدام النسخة
  التجريبية للبرنامج"). ShouTech deliberately differs on that one
  point: backup *creation* stays allowed (telemetry study §7.4 —
  data safety outranks trial restriction); backup *restore* stays
  gated like every other write.
- **Phenix v10**: repo evidence (`docs/PHENIX_V10_EVIDENCE.md`)
  documents no trial mechanism; no behavior is claimed.
- **ERPNext / Odoo**: trials are server-side (hosted trial sites /
  expiring trial databases), where the vendor clock is
  authoritative. A desktop program has no authoritative clock, so
  ShouTech's trial must defend its own time locally — the design
  below is the desktop equivalent: signed start, device binding,
  redundant records, rollback-proof effective time.
- **Chosen pattern** (owner's spec): full features, empty start,
  hard stop at day 15 into the existing view-only demo state with
  an activation offer; data preserved untouched; a real license
  revives the same data. No feature crippling during the trial.

## Close comparison — Phenix & Al-Ameen activation (2026-12-02)

Evidence searched: `docs/PHENIX_V10_EVIDENCE.md`, the Phenix
research notes, and the full Al-Ameen help text
(`~/workspace/research/al-ameen-help-utf8.txt`).

**Al-Ameen (verified from its help text):**

- Protection is a hardware circuit (دارة الحماية — the dongle).
  The circuit type gates modules: a POS-only or restaurants-only
  circuit hides the other modules' options and buttons
  (help, POS/restaurant fixes list).
- Circuit upgrades are file-based: a new circuit programming
  (v7.4.310) hides much of the program on an old circuit; the
  customer runs the KeyViewer utility from the CD and applies a
  file obtained by contacting SyrianSoft. That is the
  vendor-file activation pattern: request the vendor, receive a
  file, apply it locally.
- Online registration exists (تسجيل البرنامج): a window
  registers the using company at SyrianSoft's site.
- The About window shows the protection-circuit number and the
  license; in the trial it shows "Demo Version", and a key press
  (S) shows detailed protection-circuit information — trial
  identity is displayed openly, not hidden.
- The trial version (النسخة التجريبية) disables backup.
- EULA: license is per storage device, no concurrent use,
  limited-feature licenses exist (the license may include only
  some features), one permanent transfer allowed.

**Phenix v10:** repo evidence documents no dongle, activation
file, registration, or trial behavior (the only "protection"
hit is the POS protection screen, شاشة الحماية — a till-lock
screen, not licensing). **Phenix activation: unverified** — no
behavior claimed.

**Adopted / kept, per item:**

- Activation file: Al-Ameen's vendor-file pattern, improved —
  the request and the import live inside LicenseWin (no
  separate KeyViewer-style utility), the request is signed and
  allowlist-only, and the returned file is verified (signature
  + fingerprint) before it applies.
- Online registration: matched by the online activation seam —
  the same signed request goes to the server when one is
  configured and the signed activation returns automatically.
- Trial identity display: adopted — LicenseWin shows trial
  start, end, and days left; the shell status carries the
  countdown (Al-Ameen's About-window openness, in the shell).
- Module gating: Al-Ameen hides unlicensed modules; ShouTech
  keeps its owner-settled pattern (window opens view-only with
  a LIC-8002 notice) — discoverability plus never bricking the
  customer's own data outranks hiding.
- Trial backup: Al-Ameen disables it; ShouTech keeps backup
  creation allowed (data safety, telemetry study §7.4) and
  gates restore like every write. Recorded difference, kept
  deliberately.

## Design

- `TrialProvider` joins the entitlement chain after Online and
  before DevMode (Dongle → LicenseFile → Online → Trial →
  DevMode). A present license file always outranks the trial, so
  an expired real license never restarts a trial.
- The trial record is an RSA-PSS-signed envelope (same shape as a
  license) signed with the per-installation key
  (`InstallationKeyStore`, DPAPI-protected on Windows). Payload:
  trial id, device fingerprint component hashes, start, expiry
  (start + 15 days), last-seen UTC, sequence.
- Three redundant copies: DPAPI-protected store
  (`Security/trial.dat`), app-data copy (`cfg/trial.json`), and
  the company database (`trial_state`, migration 127, synced
  when a company is bound). Evaluation merges every readable
  copy: the earliest signed start wins, the latest last-seen
  wins, and all copies are rewritten converged — deleting one
  copy restarts nothing.
- Clock rollback: effective time is `max(now, lastSeen)`, so
  turning the clock back never extends the trial; last-seen only
  moves forward.
- Fail-safe: a present copy that fails signature verification
  with no valid copy beside it yields the expired state
  (LIC-8011), never a fresh trial. A record bound to another
  device yields LIC-8006. Zero copies anywhere is the genuine
  first run and starts the trial — full deletion of every copy
  including the company database is indistinguishable from a
  first install, and the study records that limit honestly.
- Expiry: day 16 yields an expired snapshot (LIC-8010); the
  service-layer demo gate refuses writes; login presents the
  expired screen offering license activation; the shell shows
  remaining days during the trial. Activating a real license
  (LicenseFile/Online outrank Trial) restores full work on the
  same data.
- Online seam: when a check-in server is configured, the
  existing signed check-in cycle already reports the snapshot
  (trial included) and can apply verdicts; no new network path.

## Honest limit

A desktop program cannot be made uncrackable: whoever controls
the machine can patch the binary or re-sign with a fresh
installation key. The goal here is the licensing build's stated
one — signed, device-bound, tamper-evident records that make
casual resetting (delete a file, turn the clock back, copy the
trial to another machine, edit a date) fail, and make real
cracking deliberate, skilled work.
