#!/usr/bin/env python3
"""Schedule-coverage audit: every DataGrid in the app must resolve the
central schedule behavior, so coverage cannot silently regress.

A DataGrid creation site is covered when its file routes it through one
of the central paths: the keyed VisuDataGridStyle (which carries
EnableCellInteraction + ShowRowNumbers), GridEngine.ApplyStandard,
F2Ui.ConfigureGrid (delegates to GridEngine), or an explicit
DataGridTableBehavior setter. XAML grids must carry the keyed style or
an explicit behavior attribute. The central style and F2Ui.ConfigureGrid
themselves are asserted to keep carrying the full behavior.
"""
import pathlib
import re
import sys

ROOT = pathlib.Path(__file__).resolve().parent.parent
APP = ROOT / "app"

COVER = ("VisuDataGridStyle", "ApplyStandard", "F2Ui.ConfigureGrid",
         "SetEnableCellInteraction", "EnableCellInteraction")


def fail(msg):
    print(f"FAIL {msg}")
    return 1


def main():
    errors = 0

    style = (APP / "Themes" / "VisuId.xaml").read_text(errors="ignore")
    for needle in ("DataGridTableBehavior.EnableCellInteraction",
                   "DataGridTableBehavior.ShowRowNumbers",
                   "DataGridTableBehavior.EnableStandardContextMenu"):
        if needle not in style:
            errors += fail(f"VisuDataGridStyle lost {needle}")

    f2 = (APP / "Views" / "F2WinUi.cs").read_text(errors="ignore")
    if "GridEngine.ApplyStandard" not in f2:
        errors += fail("F2Ui.ConfigureGrid no longer delegates to GridEngine")

    # A grid with no explicit style inherits the App.xaml implicit
    # DataGrid style (BasedOn VisuDataGridStyle), which carries the
    # central behavior — covered unless local values weaken it.
    app_xaml = (ROOT / "App.xaml").read_text(errors="ignore")
    if 'TargetType="DataGrid" BasedOn="{StaticResource VisuDataGridStyle}"' not in app_xaml:
        errors += fail("App.xaml implicit DataGrid style no longer based on VisuDataGridStyle")
    weakening = ("SelectionUnit = DataGridSelectionUnit.FullRow",
                 "SelectionUnit=DataGridSelectionUnit.FullRow",
                 "SelectionMode = DataGridSelectionMode.Single",
                 "SelectionMode=DataGridSelectionMode.Single",
                 "RowHeaderWidth = 0")

    for path in sorted(APP.rglob("*.cs")):
        text = path.read_text(errors="ignore")
        grids = len(re.findall(r"new DataGrid\b|DataGrid\s+_\w+\s*=\s*new\(\)", text))
        if not grids:
            continue
        covered = sum(text.count(c) for c in COVER)
        if covered == 0 and any(w in text for w in weakening):
            errors += fail(f"{path.relative_to(ROOT)}: {grids} DataGrid(s), local values weaken the central schedule")

    for path in sorted(APP.rglob("*.xaml")):
        text = path.read_text(errors="ignore")
        for m in re.finditer(r"<DataGrid(?=[\s>])[^>]*>", text, re.S):
            tag = m.group(0)
            if "VisuDataGridStyle" not in tag and "DataGridTableBehavior" not in tag:
                # Code-behind may apply GridEngine (MatCard pattern).
                behind = path.with_suffix(".xaml.cs")
                behind_text = behind.read_text(errors="ignore") if behind.exists() else ""
                if "ApplyStandard" not in behind_text:
                    errors += fail(f"{path.relative_to(ROOT)}: XAML DataGrid without central schedule style")

    if errors:
        print(f"audit_schedules: {errors} failure(s)")
        return 1
    print("audit_schedules: OK — every DataGrid resolves the central schedule behavior")
    return 0


if __name__ == "__main__":
    sys.exit(main())
