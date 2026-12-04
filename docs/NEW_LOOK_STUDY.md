# New look study — ShouTech full-window visual refresh

Date: 2026-12-02. Base: `origin/reduce` a2aec9f8. Directive (Man):
"New look for my app", then "Full windows" — the new look must cover
ALL windows fully, with a coverage census proving no window keeps the
old look. Man's ≤50% first-open size rule for ribbon/child windows is
unchanged. Formula: power like Al-Ameen (simple, strong windows),
complete like Phenix (fields/options/tools), flexible like Sahli Soft
(outputs) — ShouTech's own original design; benchmark evidence governs
function and simplicity, never copied window form (IP rule).

This study is committed before the build commit (phase-gate rule:
compare first, then choose the best).

## Comparison: current look vs the formula

Evidence: current central files (`Themes/VisuId.xaml`, `App.xaml`,
`Views/BaseWin.cs`, `Services/VisuId.cs`, `Services/Win11Chrome.cs`),
`docs/UI_UPGRADE_STUDY.md`, `docs/VISUAL_PASS.md`,
`docs/FIELDS_TIGHTER_STUDY.md`, Man's Al-Ameen invoice/menu photos
(2026-12-02), and the Al-Ameen help text (logic/fields, classic
generation).

| Dimension | Al-Ameen / Win11 reference | ShouTech today | Verdict |
|---|---|---|---|
| Window form | Al-Ameen: compact header, schedule dominant, few visible controls, totals set apart. Win11: Mica, rounded corners, slim title/status bars | Compact 18px fields, 9/12 type scale, schedule-dominant entry windows, bottom bars ≤6 + More, Mica + rounded corners | Form discipline already matches; the identity values (selection orange, teal schedule header, heavier shell grays) predate the slate identity |
| Coverage | Every window same family look | BaseWin windows get central content styles + DWM chrome, but the central window template (`VisuWindowStyle`) reaches only windows whose constructors call `VisuId.ApplyWindow`; plain `new Window` dialogs get direction + content styles only | **Gap**: chrome coverage is partial — exactly what "Full windows" targets |
| Schedules | Al-Ameen: zebra rows, per-type tint, dark totals | Zebra + per-window tints + schedule fill; header teal `#556F7A`; selection/focus orange `#F39A16` | Trails on identity coherence — orange selection fights the slate accent |
| Shell | Win11 Explorer: light command bar, nav pane, slim status bar | Shell brushes palette-valued but Neutral200-heavy (command/status bars read gray) | Trails on lightness — shell should sit on the lightest neutral step |
| Fields/buttons | Win11: subtle hover fills, accent focus | Focus ring + accent focus border exist; fields have no hover state; buttons fade via opacity | Trails on state polish |
| Tabs | Win11: compact tabs, accent indicator | Tab padding 14,8 at 9px type — tabs read tall against compact fields | Trails on density harmony |

## Chosen new look (central files only)

Identity: blue-gray slate (Man's default accent, unchanged) on a
cleaner blue-cast neutral ramp; schedule selection/focus in slate,
not orange; schedule header in slate-dark; shell command/status bars
on the lightest neutral step; every window carries the same central
window template with a slate accent rule under the title.

Token changes (`Themes/VisuId.xaml`, `VisualIdentityVersion` 2026.5):

- Neutral ramp re-valued one step cleaner/cooler at unchanged
  luminance order (canvas, hover, borders, text).
- `TableHeaderBrush` → slate-dark; `TableSelectedBrush` /
  `TableSelectedBorderBrush` → slate wash / slate accent;
  `TableHoverBrush` → hover neutral; header border → neutral token.
- Shell brushes: command bar and status bar backgrounds →
  Neutral100; chrome hover/pressed/border → neutral tokens (no
  hard-coded hex).
- New semantic tokens consumed by existing central styles:
  `HeaderBandBrush`, `HeaderBandBorderBrush`, `ActionBarBrush`,
  `ActionBarBorderBrush`, `ScheduleFrameBrush`.
- Metrics unchanged (Man's rules): fields 18px, app font 9, titles
  12, schedule rows 18px, buttons 32px, label column 88.

Style changes (central only):

- `VisuWindowStyle`: slate accent rule under the title; maximize /
  restore buttons collapse for `NoResize` / `CanMinimize` windows.
- Buttons: hover/pressed via subtle fills with gentler opacity;
  `IsDefault` carries an accent border.
- TextBox/PasswordBox: hover border state (focus still wins).
- Tabs: compact padding, 2px accent indicator.
- StatusBar: shell status-bar token (light, slim).
- `App.xaml`: list-item padding follows `PaddingListItem`.

Coverage mechanism (the "Full windows" build):

- `BaseWin` applies `VisuId.ApplyWindow(this)` centrally, so every
  BaseWin/RptBase window receives the central window template,
  chrome commands, compact-field pass and DWM chrome from one place.
- `VisuId.ApplyWindowStyle` sets `VisuWindowStyle` whenever the
  window's Style is not a local (XAML/code-set) style — local styles
  (ComWin, LogWin) are respected and still resolve central tokens.
- `VisuId` registers one global `Window.Loaded` class handler that
  applies the same coverage to plain `new Window` dialogs, skipping
  transparent windows (splash/toasts) and the RibbonWindow shell
  (MWin keeps its own template, central shell tokens apply).
- Named exceptions, unchanged: SplWin transparent splash (central
  tokens, no chrome template by design); POS touch sizing; ComWin
  button placement; saved window geometry wins over the 50% cap.

## Coverage census

`tools/audit_new_look.py` enumerates every window class and every
plain `new Window` dialog site, assigns each a coverage route
(BaseWin central pass / VisuId.ApplyWindow / shell tokens / splash
exception / global Loaded coverage), scans window XAML for hard-coded
color pins, verifies the new-look tokens, and runs the XAML resource
type-consistency sweep (Double vs GridLength vs Thickness vs
CornerRadius vs Brush) across all XAML. Output:
`docs/new_look_coverage.tsv`. The audit fails on any window without
a coverage route.

## Gates

.NET 10 build 0 errors / 0 warnings; Kern.Tests builds; audits pass
(new-look census, RTL 0 pins, button minimum, schedules, screenfit,
window context, error reporting); XAML type sweep clean. Visual
proof — Arabic RTL + English LTR on Windows — remains owed and is
listed in the final report; headless success is never presented as
visual readiness.

## Proof (build commit)

- Census (`tools/audit_new_look.py`, output
  `docs/new_look_coverage.tsv`): 212 windows censused — 188
  BaseWin/RptBase windows on the BaseWin central pass, 4 startup
  windows on VisuId.ApplyWindow, 16 plain dialog sites on global
  Loaded coverage, MWin shell on central shell tokens, SplWin
  splash exception, 2 transparent toast exceptions. No window
  without a coverage route. One recorded pin remains
  (`MWin.xaml` `#555555` shell-local border, outside the
  central-only scope of this branch).
- XAML type sweep: no type mismatches; one code-defined resource
  (`ShellAccentColor`, a Color set by the accent service) reported
  as unresolved-in-XAML by design.
- Builds: app and Kern.Tests 0 errors / 0 warnings (.NET 10).
- Audits: new-look census pass; RTL 196 windows, 0 pins; button
  minimum pass; schedules pass; screenfit pass; window-context
  pass; error-reporting pass.
- Still owed on Windows: visual check of the new look in Arabic
  and English (title accent rule, slate schedule selection, shell
  lightness, compact tabs), Kern.Tests execution.
