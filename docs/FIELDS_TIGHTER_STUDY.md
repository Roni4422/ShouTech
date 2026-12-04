# Fields tighter — comparison and chosen metrics

Owner report (2026-12-02): "Fields in the app not good because it's too
big look at al Ameen invoice how it look like narrow and tight to each
other", followed by "Let font in the app be like 9 but the titles 12."

## Comparison: Al-Ameen invoice photo vs ShouTech (before this fix)

Reference: the owner's Al-Ameen sales-invoice photo
(`inv.png`, supplied 2026-12-01).

| Aspect | Al-Ameen photo | ShouTech before |
| --- | --- | --- |
| Field height | ~19 px, rows touch each other | 22 px token, but several windows' local styles still set 32 px (`ControlHeight`) or 24 px, so fields rendered tall |
| Label column | Narrow (~45–70 px), label sits against its field | 120 px fixed label column — fields start far from their labels and rows read wide |
| Font | Small (~9–11 px) | 13 px application font; schedule cells 11 px |
| Inside padding | Minimal; text fills the field | 5 px sides, 8 px in some local styles |
| Field widths (non-grid) | Short, content-sized | 80/120/180/240/400 px classes |
| Statement field | Single-line height | 64 px multi-line block in the invoice header |
| Schedule header | ~18 px | 34 px |
| Buttons | Tall bottom strip | 32 px — kept, per the owner's standing rule |

Why fields still looked big despite the earlier 22 px pass:

1. The 22 px height lived in the central styles, but window-local
   styles (e.g. MatCard's `FieldBox`/`FieldCombo`, the startup
   windows' login/wizard styles) still set `ControlHeight` (32) or
   `SmallControlHeight` (24). The BaseWin pass cleared only local
   Height values, never style setters, so those fields stayed tall.
2. The 120 px label column made every form row wide; with star-sized
   field columns, fields stretched across the window instead of
   sitting narrow and tight like Al-Ameen's.
3. The 13 px font forced the taller field; at the owner's 9 px
   content size an 18 px field keeps text fully inside.

## Chosen metrics (central tokens only)

Applied in `app/Themes/VisuId.xaml`, `app/Views/BaseWin.cs` and
`app/Services/VisuId.cs` — no per-window edits.

- Type scale (owner, 2026-12-02): content 9 (`ContentFontSize`,
  `FieldFontSize`, `ApplicationFontSize`, `TableFontSize`,
  `CompactFontSize`), titles/headings 12 (`TitleFontSize`: title,
  section-title, heading, subheading, display, chrome title,
  schedule column headers, grand-total fields). This supersedes the
  earlier schedule font 11. Buttons keep their 32 px height; their
  text follows the 9 px content size.
- `FieldHeight` 22 → 18 (aliases `AppTextInputHeight` /
  `AppComboBoxHeight` follow). At 9 px the text line (~12–14 px
  including Arabic glyphs) stays fully inside the 18 px field.
- `FormLabelWidth` 120 → 88 (and its GridLength twin).
- Field width classes: 80/120/180/240/400 → 56/84/128/176/288.
- `MultilineFieldHeight` 64 → 36 (three 9 px lines).
- `TableHeaderHeight` 34 → 20; schedule rows stay 18 px, now at
  9 px.
- Inside padding 5,0 → 3,0 (DatePicker 3,0,1,0; calendar button
  30 → 22 px wide; combo chevron inset 10 → 5 px).
- Enforcement: BaseWin's compact-field pass now sets the height as
  a resource reference on each field itself (multi-line fields get
  `MultilineFieldHeight`), plus `FieldFontSize` and the tight
  padding, so window-local styles can no longer escape the compact
  height. `VisuId` runs the same pass at Loaded for the startup
  windows that do not derive from BaseWin (LogWin, StpWiz, ComWin,
  Lang). Plain text outside schedules is normalized to the type
  scale (content 9, headings 12); symbol/icon fonts are untouched.
- Code-built windows: `VisuId.ResolveFontSize` resolves content
  requests to 9 and heading requests to 12; the stored historic
  font-size default (13) is treated as "no explicit choice" so the
  9 px token governs, while a size the user actually picked in
  Options still applies.
- Named exception: the POS touch surface (`PosWin`,
  `PosCheckoutWin`) keeps its readable touch sizing and fonts.

## Proof

Headless gates on this branch: .NET 10 build, migrator fresh +
idempotent, audits (RTL, screen-fit, button-minimum, window-context),
error-catalog parity, harnesses, Kern.Tests builds. The visual
result — fields narrow and tight in Arabic and English, text fully
inside at 9 px — still needs the owner's Windows run.
