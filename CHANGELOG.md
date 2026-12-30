# Changelog

## 0.12.0-beta

- Choose any paired input for search, type and path filters, even with the table closed. Each filter can use a different input.
- Choose **Condition · compare inputs** to combine comparisons. For example, `C1 > C2 AND F = "Wall"` keeps rows where C1 exceeds C2 and F says Wall.
- **Create set** can group by any paired input. In **Σ**, choose the values and grouping key separately to sum C3 for each distinct C2 value, for example.

## 0.11.0-beta

- Inspect a referenced Rhino object's name, state, colour and layer in the row tooltip. Filter by object or layer properties, including visibility and lock status.
- Choose a cast for each input, such as **Number** or **Arc**. Hover over a failed cast to see why it failed. **Invalid only** isolates those rows, and the original Rhino references stay available.
- Right-click rows and choose **Add to Rhino selection…** to select the original objects alongside your current selection. Unhiding objects, unlocking them, showing layers and unlocking layers are all optional. Layer changes can affect other objects and can be undone in Rhino.

## 0.10.0-beta

- Choose **Σ → F stats · per D value** to total F by the labels in D. D sends the statistics and F sends the original partners on matching paths.
- With Create set active and F paired, changing a statistic in Σ keeps the key and summarizes the other input. The menu names both inputs in each grouping option.

## 0.9.1-beta

- Wrapped rows grow with their contents. Scroll through taller values inside the panel. Removed the separate full-value window.
- Click the triangle on any sortable column to cycle sorting. Click the title to search.

## 0.9.0-beta

- Click a table header to search its column, including inputs added with **+**. Shift-click cycles sorting.
- Right-click a header to apply Absolute value, Negate, Square root or a custom formula to that column.
- Choose **Wrap text in all rows** for a three-line preview. Drag panels and columns wider, up to 4,096 canvas units before table scaling.
- Right-click selected rows to **Bake to current layer** in Rhino. With selected-only preview, deselecting Panel+ hides highlights and reselecting it restores them.

## 0.8.1-beta

- **Panels stay filled when model units change.** Changing the model units or tolerance twice in a row could empty a panel showing geometry, with the message "Input kept changing during capture". The panel now measures again each time.
- **Validation.** `npm run check` and the native tests in Rhino 8 on Windows passed. The native tests do not cover mouse, menu or window behaviour. **Not tried on Mac.** If something looks wrong, go back with `yak install panel-plus 0.8.0-beta`.

## 0.8.0-beta

- **Selected rows preview with "selected only" on.** When Grasshopper previews only selected components, clicking a row in Panel+ now shows it in Rhino. Before, nothing appeared.
- **Add inputs with +.** A small **+** sits below the last input while you hover over or select the panel. The other inputs stay put as you add more. In files that already have added inputs, the dots move once to the new spacing.
- **Every input shows its name.** Input and output names sit level with their dot and move above the wire once something is connected.
- **The table follows your wires.** Wiring an added input opens the table, and the panel fits its columns until you resize it by hand. Long values end in "…" instead of being cut off mid-text, and sorting or filtering no longer changes column widths. **← / →** or **Shift + wheel** moves one column. A table with nothing wired beside **D** shows as the plain panel.
- **Faster with big lists.** Panel+ takes less than half as long to process 100k to 1M numbers. Regex searches and number sorts on 100k rows no longer make downstream components solve twice. The first text search or copy after new data is slower, about 1 s on a million rows.
- **Less canvas redrawing.** Panel+ no longer redraws the canvas when nothing changes, and hovering redraws only the rows involved.
- **Right-dragging a row pans the canvas.** Row menus open when you release the button. **Delete** no longer removes another selected component while a panel has focus.
- **Validation.** `npm run check` passed. Row preview and table columns were checked in Rhino 8 on Windows, before the last changes to input names and table scrolling. **Not tried on Mac.** If something looks wrong, go back with `yak install panel-plus 0.7.0-beta`.

## 0.7.0-beta

- **Faster row clicks.** Clicking rows no longer re-solves components wired to **D**, or to **B** and **F** when they follow Results. Only outputs that change are sent again. **Create set** and **Group by F** no longer read the input again.
- **Faster reading, sorting and colouring.** Large text and True/False inputs are read about 2–3× faster and take about 60% less memory. Sorting, searching and selecting in large trees is faster, and **Colour by value** appears sooner on large scopes.
- **Double-clicking a row no longer opens a window.** It keeps the row selected. Right-click and choose **View full value** to read a long value.
- **The drawer under set rows is gone.** The **N×** badge shows the count, with details in its tooltip.
- **Units, rounding and decimals** briefly show `measuring…` while curves and surfaces are measured again.
- **Wired panels keep their own selection.** If a panel is wired to another panel's **D**, changing only the first panel's selection no longer resets the second.
- **Scripts that edit data in place** without triggering a recompute may leave components after **D** unchanged until the input recomputes.
- **Validation.** `npm run check` passed. This release changes how inputs are read, previews are drawn and outputs are sent, and it **was not run in Rhino**. If something looks wrong, go back with `yak install panel-plus 0.6.9-beta`.

## 0.6.9-beta

- **Search in D / F opens the search box.** With F connected, clicking **D** or **F** next to **Search in** in the Search mode menu now opens the search box (or the comparison list for value modes), so you can type straight away. Before, the click only switched the column and your typing went to Grasshopper.
- **Validation.** `npm run check` passed. This release changes one menu click, and was not run in Rhino.

## 0.6.8-beta

- Remove unused geometry-copy hooks and preview counters, and simplify the native smoke fixture entry point (#100, #101).

## 0.6.7-beta

- **The Preview menu says what each scope will draw.** **Selection** shows how many rows are selected (`none selected` at zero), and **Results** shows **all** when nothing is filtered or **filtered** otherwise. Turning on **Show values** with nothing selected no longer looks like a broken preview: choose **Results** to label every item. The Preview tooltip says the same.
- **Validation.** `npm run check` passed. This release changes menu and tooltip text only, and was not run in Rhino.

## 0.6.6-beta

- **Coloured previews no longer hide nearby geometry.** Colour by value and Match / No match colours, and selected rows' wires, no longer cover curves, surfaces or Rhino objects in front of them. They still win over the same geometry's own upstream preview or referenced Rhino object.
- **Dots stay visible on coloured surfaces.** With colouring on, **Hide dots behind objects** could hide every dot behind its own colour, most often on flat surfaces in Top or elevation views and when zoomed out.
- **Fixed dots disappearing from every Panel+** when one panel used Match / No match with Show values on and Colour by value off.
- **Much larger previews.** All Panel+ components share one 4 GiB preview budget (was 64 MiB per panel). Detailed Breps (up to about 16,000 faces), meshes up to 2 million faces, and point clouds and polylines up to a million points now preview. Very fine mesh settings on very large geometry are coarsened instead of dropping the colour. Hidden panels don't use up the budget, and a panel waiting for memory fills in as soon as another frees it.
- **Validation.** In a live Rhino 8.36 session, a new native fixture passed 33 checks covering large geometry, the shared budget, and coloured fills and selected wires against nearby and coplanar Rhino objects in Top, perspective and grazing views. The other 25 native fixtures gave the same results as 0.6.5 in that session.

## 0.6.5-beta

- **Pass / Fail is now Match / No match**, a calmer name for items that meet the search and filters or not. Files saved with Pass / Fail open in the new mode.
- **Choose how non-matches look:** grey (the new default), red, or ghosted (see-through, with no dots). Click **Match / No match** in the Preview menu to pick a style.
- **Legend percentages.** The legend shows counts and percentages for all items after the tree tools, for example `Match 5 · 63%   No match 3 · 37%`.
- **Validation.** The Core tests cover the percentages and saved styles. The automated Rhino fixtures could not run, and the ghosted drawing has not yet been tried in a live Rhino session.

## 0.6.4-beta

- **Search in D / F.** The Search mode menu can test D or its paired F input. With F picked, D's rows and geometry follow F's matches. F offers the same modes as D, including its own geometry properties; Types and Paths still filter D.
- **Viewport values from F.** Show values can label D, F or both (`Wall · 4.20 m`). Colour by value can use F: numbers use the palette, and text gets category colours with counts in the legend.
- **Pass / Fail preview.** Matching items keep their value colour (green when colouring is off) and failures draw red, with pass and fail counts in the legend.
- **Group by F.** Create set and Σ can group D items by their F value.
- **Clean** (first tree tool) removes empty branches from the rows and D. Nulls stay, and B keeps the original shape.
- **Show all dots** (Preview menu) keeps full text on every dot, even behind objects or overlapping. The preview limit and memory cap still apply.
- **Validation.** The Core tests cover these features. The automated Rhino fixtures could not run, and these features have not yet been tried in a live Rhino session.

## 0.6.3-beta

- Fixed crowded viewport dots giving way before they actually touched. The overlap check now uses the size Rhino draws, so more labels keep their text.
- **Validation.** Before/after captures in a live Rhino 8 session confirmed the fix. The full automated Rhino fixture suite could not run.

## 0.6.2-beta

- Package and Grasshopper author set to aectooling by tomoS, and the Grasshopper library label to Panel+. The Yak manifest now carries the library GUID for Package Restore.

## 0.6.1-beta

- **Viewport labels spread across the visible range.** Selected items, then the lowest and highest visible values, get priority. Labels that still fit stay put as you navigate, and small colour dots leave room for labels.
- **Hide dots behind objects** (Windows, OpenGL display modes). On by default in the Preview menu, saved with the panel and supported by Undo.
- Fixed viewport dots disappearing while zooming in a perspective view.
- **Validation.** Targeted Rhino checks for the new layout, the zoom fix and hidden dots passed. The full automated Rhino fixture suite could not run, and these changes have not yet been tried in a live Rhino session.

## 0.6.0-beta

- **Crowded viewport dots stay visible.** As dots crowd, their text shrinks and they then become small colour dots instead of disappearing. Nearby dots with the same value share one label; selected items keep their text longest and keep their selection ring.
- **Dot size and Preview limit** (Preview menu). Dot size: Small / Medium / Large. Preview limit: 1,000 / 5,000 / 20,000 items (default 5,000; previously fixed at 1,024). Both save with the file and support Undo.
- **Validation.** The automated Rhino fixtures could not run for this release, and the new dot layout has not yet been tried in a live Rhino session. Core tests cover the layout, grouping and settings.

## 0.5.0-beta

- **Branch stats (Σ).** A new tree tool beside Create set. Each branch's rows become its stats (Count, Sum, Avg, Median, Min, Max, Range, Std dev; you tick which), and D sends exactly those numbers per branch. Add Flatten for stats across all branches.
- Stats use the numbers the rows show, after filters, units, formula and rounding. Skipped items and mixed metrics are explained in the branch heading; branches without numbers keep null slots so every branch has the same length.
- Click Min or Max to select the item it came from. Table columns show the same stats for their own numbers, and Ctrl+C copies the stats.
- **Removed:** the footer Stats button and its popup. Create set covers unique values with counts, and the Check line covers null and invalid counts.
- **Validation.** The automated Rhino fixtures could not run for this release, and Σ has not yet been tried in a live Rhino session. Core tests cover the stats, the D output and the table columns.

## 0.4.1-beta

- **Value formula.** Units → Formula… applies a formula such as `x*2` or `x-50` after unit conversion and before rounding. Rows update while typing, with an example or a clear error above the footer; Esc restores. Saved with the component, with Undo.
- Rows, Stats, comparisons, sorting, sets, numeric outputs, copy and viewport values share the result. Negative results work; unavailable results send null on Values. Table formulas apply to D only, marked ƒ; other columns retain units and rounding.
- **Units menu order.** Formula sits between conversions and Round up by factor. Decimal controls now follow rounding, matching the order they apply.
- **Vector value dots match rows.** Vector X/Y/Z dots and Colour by value now include unit conversion, formula and rounding, like rows, Values and Stats.
- **Cancelling Search no longer holds back output.** If an output update was waiting while the Search editor was open, Esc now sends it downstream.
- **Validation.** The automated Rhino fixtures could not run for this release, and the formula has not yet been tried in a live Rhino session. Core tests cover the parser, the number pipeline and the outputs.

## 0.4.0-beta

- **Values in Rhino.** Preview's **Show values** adds the chosen numeric Search value or each row's usual measurement. Circles show radius in other Search modes. Units and rounding match the rows, and values can appear beside item-order numbers.
- **Choose dot position and colour.** **Dot placement** offers Centre, Box top and Box bottom. Closed solids and meshes keep their centre; open surfaces stay on the material. **Colour by value** colours dots and geometry, with selection halos and a compact viewport legend.
- **Preview settings stay with the file.** The new settings support Undo and survive Reset all. Values and colouring start off. D/S/B/F are unchanged.
- **Many more solids in Preview: Results.** Panel+ now counts each mesh's real size, so Results shows far more Breps and surfaces than the previous limit of about 7. An item that doesn't fit keeps its wires, dot and colour, and the footer says **Preview partial**.
- **Values stay up while Grasshopper solves.** With values or colouring on, the preview stays visible during a re-solve and updates when the new result arrives.
- **Behaviour change: item-order dots moved.** At the default Centre placement they now sit on the curve or material instead of at the bounding-box centre.
- **Validation.** The automated Rhino fixtures could not run for this release. Panel+ was tested by hand in Rhino 8 on Windows instead. Dragging a slider frame by frame, very large trees and Mac were not checked.

## 0.3.2-beta

- **Sorting geometry by number.** Lines and other geometry sorted as text, so a length of 100 came before 9. They now sort by their measured value. The Length, Area, Volume and X/Y/Z value displays sort by the value shown.
- **Selected rows are easier to see in Rhino.** Selected geometry is drawn at least 2 pixels thicker and in front of its upstream preview, including when Panel+ is selected on the canvas. Brep and mesh edges thicken too.
- **The footer says why a preview is hidden.** It reports when Grasshopper preview is off, this component's preview is off, or Grasshopper only previews selected components.
- **A plain click narrows a multi-selection.** Clicking one of several selected rows now selects only that row. Right-click still keeps the group.
- **Sorting keeps your place.** After a sort the list scrolls to the last-clicked selected row. With nothing selected it goes to the top.
- **Validation.** The automated Rhino fixtures could not run for this release, and the preview changes have not been seen in a live Rhino viewport.

## 0.3.1-beta

- **F now matches B item by item.** When a D branch and its F branch had different lengths, a filter or selection sent the whole F branch. F now sends only the partners of the items B marks True, on equal and unequal branches alike.
- **Behaviour change on unequal branches.** F items beyond D's length are sent only when no item filter, Create set or selection narrows D. A True D row with no F partner sends nothing but keeps its path. Each Create set group gets only its own members' partners. Under an item filter the table no longer shows the muted "paired with hidden D rows" lines, so it matches the output.
- **Validation.** The automated Rhino fixtures could not run for this release. F was checked against B on the released build outside Rhino.

## 0.3.0-beta

- **Breaking: D|F is now the Table.** The **D|F** chip is replaced by **Table**, and the two side-by-side panes by one list with D frozen on the left. Linked and independent scrolling are gone. Files saved with D|F on open as a table with F as its first column. F's input and output are unchanged.
- **Breaking: copying and display with the table on.** Ctrl/Cmd+C and **Copy as table** copy whole rows with a header row, every visible column included. Units, rounding and decimal places now also change how F's numbers are shown; the F output stays raw. Turning the table on widens the panel to fit its columns once, instead of always doubling it.
- **Files saved with added columns need this version.** Opening one in an older Panel+ keeps D and F but drops the added inputs and the column titles input.
- **Table columns.** Right-click the component → **Add column** to show any number of named, view-only columns beside D; each header is its input's name. Click a header to sort (▲ / ▼ / off), drag its border to resize, and scroll sideways with D frozen. Columns pair with D like F does: missing cells show "—", branch headings show "9 of 10" or "+1 extra", and a column with a different branch count gets an amber header. D, S, B and F outputs are unchanged.
- **Geometry in columns.** Geometry is measured in the background, like D. A column with one kind of measurement shows just the numbers, with the metric and unit in its header (`Edges · L · mm`) and shape details in the tooltip; mixed columns show `Crv L 4.20 m`. Sorting uses the shown value, and copying waits for measurements still in progress.
- **Column titles input.** Tick **Column titles input** in the component menu for an optional H input, always last. Item 0 titles D, item 1 titles F (even when F is unwired), and the rest title the added columns. Empty items keep the input's name, and port names don't change.
- **Validation.** Tested live in Rhino 8 on Windows with real geometry. The automated Rhino fixtures could not run for this release because their hidden host would not start on the validation machine.


## 0.2.8-beta

- **Controls that say what they do.** The search field starts with a mode chip (Text, Length, Vertex count, …) that opens the mode menu; the footer range ("1–15/40") opens Jump to row (also Ctrl/Cmd+G); the footer reads "D = input", "D: 2 filters", "D: tools" or "D: values", with a × beside it that clears the filters; the Trim icon shows its depth; Reset all (↺) sits in the footer beside the tools and Units it resets.
- **Menus that fit.** Dropdowns, Stats, Units and the row menu extend beyond the panel, flip away from the edge of the view, and draw above neighbouring components. Dropdowns page the choices beyond twelve rows; the row menu never pages and scrolls under the wheel when it is taller than the view.
- **Double-click a row to view its full value.** Esc or a double-click on empty list space clears the selection.
- **Clearer feedback.** Selected rows get an accent bar, the active Units chip is readable ("→m ↑0.25 2dp"), the Paths placeholder matches the other dropdowns, tooltips are shorter, every undo step is named "Panel+ …", and disabled text follows the dark canvas theme.
- **Behaviour changes:** double-clicking a row no longer clears the selection; Jump to row and Reset all moved from the header to the footer; the right-click menu is no longer paged.
- **Validated natively again.** All 24 Rhino fixtures run and pass; expectations left stale by the waived 0.2.6 and 0.2.7 validations were refreshed, and the harness can save review screenshots on request.


## 0.2.7-beta

- **Maintenance release.** Shared model helpers, component responsibilities and canvas controls are organized for easier maintenance, with no intended change to controls, saved settings or data outputs.
- **Clearer regression coverage.** Core checks run as individual xUnit tests, and native preview checks are grouped by fixture with shared reflection helpers.
- **Easier contributor navigation.** Subsystem architecture, build instructions, release history and validation records now have dedicated documents.


## 0.2.6-beta

- **Your selection sticks.** S keeps the selected rows when an upstream change leaves the same paths and branch lengths (with Create set off), and clicking blank canvas or empty panel space no longer clears it.
- **Search in fewer steps.** Picking a comparison mode opens the editor straight away, one × clears the search, and clicking away applies what you typed (Esc cancels). Ctrl+C copies selected rows in every view.
- **Clearer controls.** Two resets, **Clear filters** and **Reset all** (header ↻), and one vocabulary: Preview and **B + F follow** choose **Results** or **Selection**.
- **Rounding that never rounds down.** With Round up by factor, Decimal places also rounds up, and Stats show the same numbers as the rows.
- **Behaviour changes:** Out Items | Values falls back to Items whenever the switch is hidden. The **·S** port suffix is gone. "Reset panel view" and "Reset tree tools" are replaced by Clear filters. Clicking away from any inline editor now applies a changed, valid value instead of discarding it. Inputs whose full-precision digits sit above a step (such as 0.1+0.2) still round up to the next step.

## 0.2.5-beta

- **Text Dots are fully supported.** Rows show the dot's text; X/Y/Z, font size and font face work as properties; selected dots preview, highlight, frame and copy in Rhino.
- **More types show real values.** Text entities, leaders, dimensions (`4.00 mm`, `90.00 °`), hatches, blocks, detail views, culture, location (`22.30° N, 114.17° E`), path, matrix, complex numbers, SubD, extrusions, point clouds, transforms and mesh faces now show values and properties instead of just their type name, following Units and Decimal places.
- **Behaviour changes:** SubD, Extrusion, Point Cloud, Transform, Complex and Mesh Face rows show summaries instead of `<SubD>`-style names, so a saved text filter like `<SubD>` stops matching. With values shown, text and true/false values are left-aligned.

## 0.2.4-beta

- **What you see is what you send.** Round up and Decimal places now apply to every number the panel shows, including Length, Area, Volume, properties and X/Y/Z. D and S send exactly those numbers, and filters and Stats use them too. Hover a rounded value to see the raw one.
- **D | F pairs by branch.** F only needs the same number of branches as D; item counts may differ. Missing and extra F items are marked in the pane.
- **Copy branch addresses.** Hover a branch heading to copy `{0;2;52}`, or right-click a row for `{0;2;52}(3)` or a table for Excel.
- **Data checks.** A short strip flags nulls, invalid items and branches whose length differs from the rest; click it to filter to them.
- **Behaviour changes:** Decimal places now rounds what D and S send, and numbers always use `.` as the decimal separator.

## 0.2.3-beta

- **Send items or values.** When the panel shows a value (Length, Area, Validity, …) or a set, the new **Out Items | Values** switch next to **Select all** chooses what D and S send: the original data, for example the curves you filtered by length, or the values you see.
- **One branch per set value.** With Create set and **Items**, every matching item goes to `{path;k}`, and set rows are numbered by that **k**. Selecting a set row sends, previews and frames all of its members.

## 0.2.2-beta

Makes picking a filter mode show its values immediately, with filtering as an optional second step from the search field, and replaces typed Validity and Boolean comparisons with one-click value choices (Valid/Invalid/Unverified/Null, True/False). Clear (×) removes the filter first, then the displayed values. Saved query formats are unchanged.

## 0.2.1-beta

Adds the D | F split view and fixes rows that could ignore clicks at fractional canvas zoom.


## 0.2.0-beta

Renames the Yak package to `panel-plus` and introduces the green P+ icon. Component and assembly identities remain compatible. Remove the old package before installing the renamed one.


## 0.1.26-beta

Adds focused keyboard/wheel navigation, safe live search, clearer controls and responsive styling.


## 0.1.25-beta

Adds selectable inspection properties.


## 0.1.24-beta

Adds mesh area and closed-mesh volume, point/vector X/Y/Z properties, solid-Brep surface area, and saved upward rounding of numeric output by a positive factor after unit conversion. Geometry measurements use the existing owned-copy background queue. Rounding affects numeric inputs; geometry coordinates and measured properties retain their precision.


## 0.1.23-beta

Updates repository validation and startup diagnostics. Application code and behavior are unchanged from 0.1.22-beta.


## 0.1.22-beta

Repackages 0.1.21-beta under a new version. Application code and behavior are unchanged.


## 0.1.21-beta

Adds input-aware search choices, named geometry-group summaries and a scrollable View full value window. Empty text and unverified validity are clearer. Selection, capture, measurement, preview, framing and copying handle stale data and native resources more robustly.


## 0.1.20-beta.7

Makes Create set operate after filters, units and decimal formatting, and materializes displayed numbers/text on D/S. Displayed list lengths become unique counts across branches, including selectable zero values from empty branches. Original source addresses drive occurrence details and B/F; selected pairs respect item filters. Changing precision republishes the set, and offscreen geometry is measured before grouping.

## 0.1.20-beta.6

Adds **Display value** beside the comparison operators. List length shows one count per branch, including empty branches, after tree tools. Numeric and geometry modes show their metric with the current units and decimals; circle length uses circumference. No comparison is applied, while type/invalid/Paths restrictions remain active. The option saves with the definition and supports Undo/Redo, reset and minimum Half layout. Per-item metric copies use the displayed numeric formatting without unit labels; typed outputs retain their data.

## 0.1.20-beta.5

Adds selected data (S), an original-input Boolean mask (B), and optional paired data (F), while D keeps all filter matches. B/F default to Filtered scope and can follow Selected rows instead; the saved scope supports Undo/Redo. Strict pairing includes empty branches, retains the primary Create set representative, and preserves paired values without unit conversion. Legacy archives retain D identities and load without false corruption errors

## 0.1.20-beta.4

Consolidates unit-conversion definitions, shares query scope with measurement preparation, and gives row-menu actions stable named identities. Existing settings and behavior are preserved.


## 0.1.20-beta.3

Keeps Asc/Desc sorting inside each branch and retains tree-order branch groups. Sorted views show branch headings and preserve global row numbers for jumping. Copy order matches the grouped view; output remains in transformed tree order. It also releases closed-menu and expired-render caches, includes the MIT license in Yak packages, rejects stray staged files, and corrects the English/Japanese demo explanations.

## 0.1.20-beta.2

Adds per-branch list-length comparisons and branch input with optional braces. Text/regex filters and nonnumeric sorting share the canvas's converted, decimal-formatted presentation, including offscreen geometry and stable measurement failures. Decimal changes refresh text-filter output without rounding wire values. Copy uses displayed coordinates and invalid markers; numeric and metric copies retain unit-free invariant formatting. Invalid numeric conversion preserves validity

## 0.1.20-beta.1

Adds per-branch occurrence badges and expandable original input locations. Short tables omit pagination; hidden, disabled and stale views cannot expose old controls

## 0.1.20-beta

Republishes the Create set feature with the next beta version; behavior is unchanged from `0.1.19-beta.3`.

## 0.1.19-beta.3

Adds a Create set tree tool beside Reverse

## 0.1.19-beta.2

Uses zero-based item-order labels within each branch and adds a visible Select all button for all current matching rows

## 0.1.19-beta.1

Removes the unused inline-path column from grouped source-order rows and shrinks their numbering gutter to the original index alone. Sorted rows keep their view numbers and addresses; compact panels retain inline paths when branch headings do not fit

## 0.1.19-beta

Adds selection of the same zero-based item indices across branches through the row menu or Alt/Option-click

## 0.1.18-beta

Adds row deselection by double-click or empty-space click, padded panel move/resize handles, item/branch counts, exact unique numeric/text frequencies, compact capsule minimization and optional viewport item-order labels.


## 0.1.17-beta

Adds automatic one-based row positions in Asc/Desc beside smaller original item indices.


## 0.1.16-beta

Adds Selected (default), Filtered results and Off preview modes, keeps the camera still on selection, and provides explicit Frame selection. It also fixes custom preview framing, pending copy status on document switches and row actions against disabled or stale results.

## 0.1.15-beta

Adds current-result loading states, a resumable 120 ms query budget, and filtered typed output after tree tools and unit conversion. It also fixes whitespace-regex output, internalised preview filtering and disabled-state animation.

## 0.1.14-beta

A version-only update of `0.1.13-beta.1`, with no behaviour changes.

## 0.1.13-beta.1

Refreshes the tree-tool icons and aligns the footer.

## 0.1.12-beta.1

Adds selected geometry highlighting, branch framing and measurement/regex filters.


## 0.1.11-beta.1

Adds row selection and explicit value or geometry copying for Rhino Paste. At this release, selecting geometry frames it and double-click copies values. Copies follow displayed order and finish pending measurements before replacing clipboard contents.


## 0.1.10-beta.1

Measures visible geometry automatically in the background, retaining shape metadata. Queued work follows canvas visibility and rejects obsolete results. Replaces the display cycle with Full/Half; saved Collapsed panels reopen in Full.


## 0.1.9-beta.1

Replaces hover measurement with an explicit Measure action for one selected row. Adds cubic-unit conversion, cached-metric formatting and visible invalid labels with reasons.


## 0.1.8-beta.1

Adds compact geometry metadata and cached hover measurements for length, trimmed area and solid volume in model units.


## 0.1.7-beta.1

Makes Reset restore incoming data and default tools, filters, units and decimals in one Undo. Improves dropdown spacing, highlights and paging.


## 0.1.6-beta.1

Adds Full, Half and Collapsed modes with fixed wire positions, saved dimensions and Undo. Half resizing keeps its corner under the pointer.


## 0.1.5-beta.1

Corrects tool order to Simplify → Trim → Flatten → Reverse → unit conversion. Definitions using Simplify and Trim recompute with trimmed simplified paths while preserving upstream data.


## 0.1.4-beta.1

Gives the default table more room with one filter strip and footer tree-tool icons. Adds compact type hints and readable Trim and Jump editors at small zoom levels.
