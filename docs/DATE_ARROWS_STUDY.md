# Date-field keyboard arrows — comparison and build

Owner directive (Man, 2026-12-02 08:09): "The arrows in keyboard
controls date at the windows when I move the pointer to date field
I can use keyboard arrows to control it." In Al-Ameen, when focus
is in a date field, the keyboard arrows control the date.

## Evidence

- Al-Ameen journal voucher photo (Man, 2026-12-02 08:06,
  workspace/user/files/c884060d..._64): the date field sits in a
  compact header (date, currency, equivalence, statement) with
  navigation arrows beside the voucher number; the date itself is
  a plain segmented text field (2-12-2026) the user drives from
  the keyboard.
- Al-Ameen help text (~/workspace/research/al-ameen-help-utf8.txt)
  describes date fields as typed segmented fields; arrow-key
  segment stepping is the established pattern in that generation
  of accounting software.

## Standard segmented-date pattern (the best-pattern reference)

The widely used segmented date edit (Windows common controls,
HTML date inputs, ERP date fields):

- The date is shown as day/month/year segments in the user's
  format order.
- Up/Down change the focused segment by one, with natural
  rollover (31 Jan + 1 day = 1 Feb) and clamping (31 Jan + 1
  month = 28/29 Feb).
- Left/Right move between segments; in RTL the visual direction
  mirrors (Left moves to the visually-left segment).
- Typing digits edits the segment as text; the calendar popup
  remains available for picking.

Sources reviewed 2026-12-02 (patterns adapted, no code copied):

- Microsoft Learn, DatePicker styles and templates: the WPF
  DatePicker's text surface is PART_TextBox (a DatePickerTextBox);
  typing sets Text and invalid text raises DateValidationError,
  so segment stepping must commit through SelectedDate, not by
  rewriting text alone.
  https://learn.microsoft.com/en-us/dotnet/desktop/wpf/controls/datepicker-styles-and-templates?view=netframeworkdesktop-4.8
- Telerik/Kendo DateInput accessibility: Up increases the
  highlighted segment, Down decreases it, Left/Right move
  between segments — the standard `input date` behaviour.
  https://www.telerik.com/design-system/docs/components/dateinput/accessibility/
- Navius DateInput: segments are spinbuttons ordered by
  culture; Left/Right mirror under RTL; an empty field seeds
  from today on the first arrow key.
  https://docs.naviusui.dev/components/date-input/

Rejected alternatives: replacing DatePicker with a custom
segmented control (would fork the central Win11 style and every
window's bindings for no gain); per-window key handlers (the
class-handler registration covers all windows by type and
matches the app's existing global-handler pattern).

## ShouTech today (before this branch)

- Every date field is a WPF DatePicker styled centrally
  (Win11DatePickerStyle in app/Themes/VisuId.xaml, applied by
  BaseWin and by the implicit style). Typing works; the calendar
  popup works; arrow keys do nothing useful in the text part.
- Window Language is pinned to en-US (Western digits policy,
  Localization.ApplyToWindow), so the picker renders its text
  with the en-US short pattern. The Options → Numbers date
  format (UsrPref.DateFormat, installed as NumFmt.Current)
  governs reports/prints. Segment order therefore follows the
  pattern the picker actually rendered with, so arrows always
  match what the user sees; the four Options formats
  (dd/MM/yyyy, yyyy-MM-dd, MM/dd/yyyy, dd.MM.yyyy) are all
  handled by the same token-order logic.

## Build (ShouTech's own)

- Pure core `ShouTech.Domain.DateSeg` (src/Dom/DateSeg.cs):
  token-order parsing, caret→segment mapping, segment stepping
  with rollover/clamp, RTL-aware segment movement. No WPF, so
  the harness proves it headlessly.
- Central glue `app/Services/DateArw.cs`, registered once in
  App.OnStartup as a DatePicker PreviewKeyDown class handler —
  every date field in every window inherits it, including
  startup dialogs and grid date editors. The schedule behavior
  yields arrow keys to a focused date editor (same contract as
  an open ComboBox drop-down).
- Plain arrows only: Ctrl/Alt combinations and Shift+arrows
  (text selection) keep their meanings. An open calendar popup
  keeps its own arrow handling. Empty field + Up/Down starts
  from today. Digits and the popup are untouched.

## Census

DatePicker fields are created in XAML and in code across the
window set; the class handler covers all of them by type, so
coverage does not depend on per-window wiring. Census at build
time: 8 XAML DatePicker elements and 70 code construction sites
(65 typed fields + 5 explicit creations) across 37 view files,
plus report-filter and definition-manager date inputs created
through the same type. DateHarness section F recounts these
sites and asserts the central registration exists.

## Owed on Windows

Keyboard feel (segment highlight visibility, RTL arrow sense,
grid-editor interaction) needs Man's Windows run; headless
proof covers the segment arithmetic and movement rules.
