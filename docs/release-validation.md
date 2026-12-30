# Release validation records

## 0.12.0-beta

[PR #139](https://github.com/tsoumdoa/better-gh-panel/pull/139) adds cross-input conditions and independent choices for filters, set keys and statistics. The plugin and core library in both runtime folders report `0.12.0-beta+d2a65a8fe155f711348ee79891a2abb77092718a`. The archive `panel-plus-0.12.0-beta-rh8_0-any.yak` has SHA-256 `6c7d19cae02e31cecfd2cda463052f74dd7fe343898275b71eb7cdde620473af`.

`npm run check` passed with 127 tests each on net48 and net8.0, the packaging test, both builds and the smoke host. The extracted net7.0 plugin passed managed capture checks and all three windowless Rhino 8.36 fixtures on Windows. Capture safety passed 23 checks, preview safety 55 and standalone compatibility 73.

The checks cover filtering across renamed and hidden inputs, missing partners, cancelling a condition preview, grouped totals, table copy and set membership. Interactive menus, installation through Yak, Mac and the Windows .NET Framework host remain untested.

## 0.11.0-beta

[PR #137](https://github.com/tsoumdoa/better-gh-panel/pull/137) adds Rhino reference inspection and selection, optional object and layer edits, and per-input casts. Both packaged assemblies report `0.11.0-beta+e6fa750e84660079613172ce445c3e3a00694924`. The archive `panel-plus-0.11.0-beta-rh8_0-any.yak` has SHA-256 `7278374ade0094769c85e0f6721fe94d6dd6632bd31175535b2f08d36af1e759`.

`npm run check` passed with 100 tests each on net48 and net8.0, the packaging test, both builds and the smoke host. The extracted net7.0 plugin passed managed capture checks and all three windowless Rhino 8.36 fixtures on Windows. Capture safety passed 20 checks, preview safety 55 and standalone compatibility 59.

The checks cover reference metadata, casts after parameter IDs change, invalid rows, selection of existing objects, nested layer changes, preservation of layer styles and Rhino Undo. The host calls the refresh handler directly for attribute and layer changes. Desktop event delivery, mouse interaction, installation through Yak, Mac and the Windows .NET Framework host remain untested.

## 0.10.0-beta

[PR #136](https://github.com/tsoumdoa/better-gh-panel/pull/136) adds F statistics grouped by displayed D keys. Both packaged assemblies report `0.10.0-beta+2df6147904ae2f9b9a564342d032ea4cdb91d73f`. The archive `panel-plus-0.10.0-beta-rh8_0-any.yak` has SHA-256 `2439478f06cbffc3e819c0bf1f4d2322bee4c653f1e846c055a99b17732ccbb1`.

`npm run check` passed with 98 tests each on net48 and net8.0, the packaging test, both builds and the smoke host. The extracted net7.0 plugin passed managed capture checks and all three windowless Rhino 8.36 fixtures on Windows. Capture safety passed 18 checks, preview safety 55 and standalone compatibility 33.

The checks cover save and reload, generated path copy to the clipboard, grouped D and F outputs, table copy with an added column, F curve measurements with the table closed and empty F branches in both grouping directions. Interactive mouse and menu behavior, installation through Yak, Mac and the Windows .NET Framework host remain untested.

## 0.9.1-beta

[PR #134](https://github.com/tsoumdoa/better-gh-panel/pull/134) expanded wrapped rows, removed the full-value window and restored sorting triangles. The release branch passed `npm run check` with 95 tests on each of net48 and net8.0, the packaging test, both runtime builds and the smoke host build. Both packaged assemblies report `0.9.1-beta+90d9ba568b38c6635fd14d2566ec91da5ef688f7`.

The extracted net7.0 plugin passed managed capture checks and all three windowless Rhino 8.36 fixtures on Windows. Capture safety passed 18 checks, preview safety 54 and standalone compatibility 27. Drawing checks covered six explicit lines, continuation pages and automatic wrapping. Interactive mouse and menu behavior, installation through Yak, Mac and the Windows .NET Framework host remain untested.

Yak lists the public prerelease. A fresh [GitHub prerelease](https://github.com/tsoumdoa/better-gh-panel/releases/tag/v0.9.1-beta) download of `panel-plus-0.9.1-beta-rh8_0-any.yak` matched the validated archive SHA-256 `4eabf193f86671164dcbd16342c4d981e00daa570680dff6525fff17801d22ea`.

## 0.8.1-beta

Fixes panels that emptied when the model units or tolerance changed twice with no new input (#130). It also ships the test cleanup (#127, #128), which removed plugin code only the tests used. A second model reviewed the cleanup and its findings were fixed. The units fix was not reviewed by a second model.

`npm run check` passed on the release branch: 93 managed tests on each of net48 and net8.0, the packaging test, both runtime builds and the native smoke host compile. The extracted net7.0 and net48 assemblies report `0.8.1-beta+9db06c9b676b95c4fc34e35d2ec0568242a38031`.

**Validated in Rhino 8.36 on Windows, without a window.** The plugin extracted from the final archive passed the full native inventory: **capture-safety** 18, **preview-safety** 39 and **standalone-compatibility** 27 checks. The managed capture checks (`--tree-only`) also passed on it. The units check fails without the fix and passes with it. The counts are lower than for earlier releases because #128 combined many checks.

Not exercised: windows, mouse and menus, the final archive installed through Yak, Mac, and the Windows .NET Framework host.

Artifact source commit: `9db06c9b676b95c4fc34e35d2ec0568242a38031`. Archive: `panel-plus-0.8.1-beta-rh8_0-any.yak`. SHA-256: `4c44a09aa0470b0ef14d9daa167d2cf3d03389a3ec86e0f677ef02319af4310e`. GitHub prerelease and public Yak publication succeeded, and a fresh GitHub asset download matches the archive SHA-256.

## 0.8.0-beta

Ships #120, #121 and #123: selected rows draw when Grasshopper previews selected components only, idle and hover repaints are gone or limited to what changed, a **+** adds inputs, every input is named, tables fit their columns, and big lists cost less to solve. A second model reviewed the stack and asked for one fix (a name's click area reached the wire area of the input above), which is in this release. The fix itself was not reviewed again.

`npm run check` passed on the merged source commit: 73 managed tests on each of net48 and net8.0, the packaging test, both runtime builds and the native smoke host compile. The managed capture checks (`--tree-only`, Grasshopper libraries without a Rhino process) passed 155 checks against the plugin extracted from the final archive. The same plugin passed 41 checks of wiring, name clicks and the **+** button on Grasshopper's own canvas outside Rhino. The extracted net7.0 and net48 assemblies report `0.8.0-beta+828933a1d1f1196ec4e4d733d499b946c64aabf4`.

**Rhino validation covers an earlier build, not the final archive.** Before the last four commits of #121 (how names are drawn and clicked, and scrollbar paging), the stack ran in Rhino 8 on Windows without a window:
- The full native inventory, from a scratch copy that starts Rhino without a window and continues after a failure, gave the same results as 0.7.0-beta: 489 passed and the same 6 failed. Five look like outdated tests (#124). The sixth, "actual viewport drawing uses the newly admitted selected geometry", is not explained.
- With "selected only" on, a clicked row drew the same picture as with the filter off, for Brep, curve, mesh and point rows. Table columns of volumes, lengths and meshes showed the right values, and arrow keys and Delete respected panel focus.

Not exercised: the final archive in Rhino, right-drag panning inside Rhino, other display modes, columns still measuring when the table fits, Mac, and the Windows .NET Framework host.

Artifact source commit: `828933a1d1f1196ec4e4d733d499b946c64aabf4`. Archive: `panel-plus-0.8.0-beta-rh8_0-any.yak`. SHA-256: `d15bb04d2a36b215cddedf85ef692190ecd692cfd422443dbd56d21a705a30e8`. GitHub prerelease and public Yak publication succeeded, and a fresh GitHub asset download matches the archive SHA-256.

## 0.7.0-beta

Ships the simplification and speed series (#105–#110, #112, #114, #116, #117): the set-occurrence drawer, the double-click full-value window and measurement retention are removed; row clicks expire only the outputs they change; capture, sorting, search, selection, colour by value and menus do less work. Each PR was reviewed by a second model and its findings were fixed or recorded.

`npm run check` passed on the release branch: 73 managed tests on each of net48 and net8.0, the packaging test, both runtime builds and the native smoke host compile. The managed capture checks (`--tree-only`, Grasshopper libraries without a Rhino process) passed 155 checks. The extracted net7.0 and net48 assemblies report `0.7.0-beta+1eb28a7cd0c42111ae15db5c5bb5c2f94fda10b2`.

**No Rhino validation.** **capture-safety** was attempted on the merged code before release and timed out at host startup, because the Windows session was disconnected. No native fixture or live Rhino session was run. Not exercised: downstream refresh after row clicks and after Esc, native geometry capture and measurement, preview drawing and colour by value, every menu, Mac, and the Windows .NET Framework host. The live checks are listed in the PR descriptions.

Artifact source commit: `1eb28a7cd0c42111ae15db5c5bb5c2f94fda10b2`. Archive: `panel-plus-0.7.0-beta-rh8_0-any.yak`. SHA-256: `4b409c46a8a2eb01ab63fa3472bed9e0144c8f7d7f8e053c6a9b0d7f7e9ece27`. GitHub prerelease and public Yak publication succeeded, and a fresh GitHub asset download matches the archive SHA-256.

## 0.6.9-beta

With F connected, clicking **D** or **F** next to **Search in** in the Search mode menu now opens the search box, or the comparison list for value modes (#102). Before, the click only switched the target (or did nothing when it was already picked), so the keys typed next went to Grasshopper. The trigger was a user report.

`npm run check` passed on the release branch: 74 managed tests on each of net48 and net8.0, the packaging test, both runtime builds and the native smoke host compile. The extracted net7.0 and net48 assemblies report `0.6.9-beta+03b75223bc79c946e154774cf1bcf061085cb88c`.

**No Rhino validation.** Neither the native fixtures nor a live Rhino session were run. Not exercised: the click-then-type flow itself, keyboard focus handing over to the search box on Windows and Mac, and the Windows .NET Framework host.

Artifact source commit: `03b75223bc79c946e154774cf1bcf061085cb88c`. Archive: `panel-plus-0.6.9-beta-rh8_0-any.yak`. SHA-256: `db2505f43c7a1163aa326a4a8bfc4746d8580d8a308e34d5f60581c1226431be`. GitHub prerelease and public Yak publication succeeded. Yak search lists `0.6.9-beta`, and a fresh GitHub asset download matches the archive SHA-256.

## 0.6.8-beta

Removes unused geometry-copy hooks, a forwarding method, and unread preview mesh counters (#100, #101).

`npm run check` passed 74 managed tests on each of net48 and net8.0, the package test, both runtime builds, and native smoke-host compilation.

The extracted release archive passed **capture-safety** (195 assertions) and **standalone-compatibility** (47 assertions) on Windows with Rhino 8.36 and .NET 8. The default host timed out at startup. A separate safe-mode scheme with explicit registration of built-in Grasshopper objects ran the same fixtures against the archived binaries. **Preview-safety** failed at the oversized geometry budget assertion. The published 0.6.7-beta archive reproduced the same result under the same host (zero preview objects and 3,835,616 retained bytes). Subsequent preview assertions, Mac runtime, and Windows .NET Framework runtime were outside this validation.

Artifact source commit: `ae6424b87416470b19d2b49133335739785a1504`. Archive: `panel-plus-0.6.8-beta-rh8_0-any.yak`. SHA-256: `e604540052058bd63eff15704ae3de0dba073107482b35067d228a6d87f51d21`. Public Yak and GitHub publication succeeded. The downloaded GitHub asset matches the archive SHA-256.

## 0.6.7-beta

Adds scope details to the Preview menu (#97): **Selection** shows the selected row count (`none selected` at zero), and **Results** shows `all` when no search, type, invalid-only or path filter is active, or `filtered` otherwise. When Selection has nothing selected, the Preview tooltip points to Results. The trigger was a user report that Show values → F value drew nothing, because the default Selection scope had nothing selected. Also ships the test pruning from #96, which changes no product code.

`npm run check` passed on the release branch: 74 managed tests on each of net48 and net8.0, the packaging test, both runtime builds and the native smoke host compile. The extracted net7.0 and net48 assemblies report `0.6.7-beta+ed9c74dcf3e5a998d5fe20f23b28b73019256c23`.

**No Rhino validation.** The change is menu and tooltip text only. Neither the native fixtures nor a live Rhino session were run. Not exercised: whether the new trailing text fits the Preview menu at 100% and 150% DPI, Mac, and the Windows .NET Framework host.

Artifact source commit: `ed9c74dcf3e5a998d5fe20f23b28b73019256c23`. Archive: `panel-plus-0.6.7-beta-rh8_0-any.yak`. SHA-256: `a8fe2f43d6c2fe6841e577d89b04bcf546b455e91d9f6fa050bdcc9b0b68c8e6`. GitHub prerelease and public Yak publication succeeded. Yak search lists `0.6.7-beta`, and a fresh GitHub asset download matches the archive SHA-256.

## 0.6.6-beta

Fixes preview failures and raises the preview limits (#93).
- Coloured fills and selected wires were pushed 0.1–1% of the view depth toward the camera. That hid nearby geometry and made Hide dots behind objects hide each dot behind its own fill. They now use Rhino's coplanar bias plus a 1/100,000 distance pull, and dot occlusion compensates for the pull.
- A Match / No match legend with no palette indexed the palette at −32 inside the shared foreground conduit, removing other panels' dots. That is fixed, and each panel now draws in isolation.
- Limits: one 4 GiB budget shared by all panels (was 64 MiB per panel); Brep collections 256 → 65,536; meshes 8,192 → 2,000,000; clouds and polylines 32,768 → 1,048,576; generated meshes 16,384 → 1,000,000 faces. Fine mesh settings are coarsened instead of rejected.

Fable investigated the failures. Sol and Opus adversarial reviews followed, and their findings were applied: shared-budget wake-up and fairness, cloud draw batching, single-charge copy scans, and fixture fixes.

`npm run check` passed on the release branch: 476 managed tests on each of net48 and net8.0, plus the coordinator, packaging, build and style checks. The extracted net7.0 and net48 assemblies report `0.6.6-beta+b9f0672a9565c2eaa67138aadd41bf94450dfb45`.

**Native validation in a live Rhino 8.36 session, not the isolated host.** The RhinoSmoke host timed out before `RhinoCore` started, even with the Windows session Active. Each fixture was instead run in its own normal `Rhino.exe` (`/runscript`), with the build loaded before Grasshopper's libraries and the legacy limits applied.
- **Branch build (#93 head):** all 26 fixtures ran. 17 passed, including the new `preview-large-geometry` with 33 assertions. Those 33 covered large Brep and mesh admission, the shared-budget wait and wake, and coloured fills and selected wires against Rhino objects 0.01 units in front and coplanar, in Top, perspective at 50 and 500 units, and an 80° grazing view.
- **The 9 that failed** also failed identically on `main` in the same session, at the same assertion with the same counts: `preview-safety`, `preview-additional-geometry`, `capture-transaction`, `property-inspection`, `ui-ux`, `table-columns`, `wysiwyg-values`, `branch-pairing` and `pairing-wysiwyg`. The causes are canvas sizing, screenshot paths under Program Files, and live-host timing. They are host differences, not regressions.
- **Plugin extracted from the final archive:** `preview-large-geometry` (33), `preview-geometry` (89), `preview-additional-draw` (19) and `row-selection` (84) passed.

Not exercised: the isolated-host inventory, the user's own models, 150% DPI, Mac, and the Windows .NET Framework host.

Artifact source commit: `b9f0672a9565c2eaa67138aadd41bf94450dfb45`. Archive: `panel-plus-0.6.6-beta-rh8_0-any.yak`. SHA-256: `b6cb1acaa65e854c03f533f1db7640a063ae22c8b26a9d78fd9c5dfc21739fcc`. GitHub prerelease and public Yak publication succeeded. Yak search lists `0.6.6-beta`, and a fresh GitHub asset download matches the archive SHA-256.

## 0.6.5-beta

Renames the Pass / Fail preview to Match / No match, adds a style for non-matches (grey by default, red, or ghosted: see-through with no dots) and puts counts and percentages in the legend (#90). Built from an approved mock. Sol and Opus adversarial reviews and a Sol + Opus re-check found two drawing-order problems, both fixed: ghosts wrote depth, and ghost wires drew before opaque fills in Shaded mode. A decompile of Grasshopper 8 confirmed that `DrawViewportMeshes` runs whenever the document preview is Shaded, whatever the Rhino display mode, so ghost wires drawn in that pass reach every viewport.

`npm run check` passed on the release branch: 476 managed tests on each of net48 and net8.0, 17 coordinator tests, one packaging test, 12 headless branch-stats assertions, both runtime builds, source encoding/style checks and the native smoke host compile. The extracted assemblies report `0.6.5-beta+866e0c09bee26b2a2d62cc0cb09083a81bdac03d`.

**No Rhino validation.** At the user's request, this release shipped without the native fixture inventory or a live Rhino session. The Windows session was disconnected. Not exercised: ghosted transparency in Rhino display modes, Undo of a style pick, opening 0.6.4 files saved in Pass / Fail, 150% DPI, Mac and the Windows .NET Framework host. Known limit: geometry from other components that Grasshopper draws after Panel+ can paint over a ghost in front of it.

Artifact source commit: `866e0c09bee26b2a2d62cc0cb09083a81bdac03d`. Archive: `panel-plus-0.6.5-beta-rh8_0-any.yak`. SHA-256: `bea94716b1f330ed7a549532c6e0f164982e7c790dcb6a86bf702f01fa901c19`. GitHub prerelease and public Yak publication succeeded. Yak search lists `0.6.5-beta`, and a fresh GitHub asset download matches the archive SHA-256.

## 0.6.4-beta

Uses D and its paired F input as a key/value pair (#87): Search in D / F, F labels and F colours in the viewport (numeric palette or text categories), a Pass / Fail preview, and grouping Create set and Σ by F. Adds the Clean tree tool for empty branches. Adds Show all dots (#86), which turns off occlusion hiding and crowding for every preview dot. Both were built from approved mocks with a Sol first review and Sol and Opus adversarial rounds. #87 had three fix rounds and a final Opus re-check.

`npm run check` passed on the release branch: 474 managed tests on each of net48 and net8.0, 17 coordinator tests, one packaging test, 12 headless branch-stats assertions, both runtime builds, source encoding/style checks and the native smoke host compile. The extracted assemblies report `0.6.4-beta+af36bb77c8193ddad285911472a3e21f0ee6ed2a`.

**No Rhino validation.** At the user's request, this release shipped without the native fixture inventory or a live Rhino session. The Windows session was disconnected. Not exercised: the Pass / Fail and F category viewport drawing, Show all dots with a large selection, opening files saved by earlier versions, 150% DPI, Mac and the Windows .NET Framework host.

Artifact source commit: `af36bb77c8193ddad285911472a3e21f0ee6ed2a`. Archive: `panel-plus-0.6.4-beta-rh8_0-any.yak`. SHA-256: `91b87cacf6520575f7afc4bf17907ed74ed321d8016a5d4d040a2b6748d9fc6c`. GitHub prerelease and public Yak publication succeeded. Yak search lists `0.6.4-beta`, and a fresh GitHub asset download matches the archive SHA-256.

## 0.6.3-beta

Fixes crowded viewport dots giving way before they actually touched (#83). The layout box was 24 px tall, but Rhino draws a 14 pt text dot 18 px tall: a 4-character Medium dot is 41 × 18 px at 100% scale. Two stacked dots with a visible gap therefore exceeded the 15% overlap allowance. The box is now `(characters × 7.5 + 11) × 18` px, scaled by DPI and Dot size.

`npm run check` passed on the release branch: 459 managed tests on each of net48 and net8.0, 17 coordinator tests, one packaging test, 12 headless branch-stats assertions, both runtime builds, source encoding/style checks and the native smoke host compile. The extracted assemblies report `0.6.3-beta+51e926cead9b8b6b071724f27881a73cac8de0af`.

**Live Rhino captures.** These used a desktop Rhino 8.36 session with a 3,136-point terrain of value dots and a real Grasshopper document drawing its own default (alpha 100) box previews. They compared 0.6.1-beta, the #83 branch and the plugin extracted from the final archive. With hiding off, the fixed builds keep many more labels at full size, and neighbours touch without covering each other. The archive build matches the branch build exactly. The same captures showed that "Hide dots behind objects" already hides dots behind Grasshopper's semi-transparent previews in Shaded, Rendered, Arctic, Technical, Ghosted, Pen, Monochrome and Raytraced, so no occlusion change was made.

**The full native fixture inventory did not run.** The inactive-desktop test host timed out at Rhino startup, and the hidden host crashed in `CaptureToBitmap`.

**Not exercised:** 150% DPI, Small and Large dot sizes, Mac and the Windows .NET Framework host.

Artifact source commit: `51e926cead9b8b6b071724f27881a73cac8de0af`. Archive: `panel-plus-0.6.3-beta-rh8_0-any.yak`. SHA-256: `1b37d1fb495bd2f67cd171a4b0cd5a295eb5d2685c18c6c4ab77d1b595b2646d`. GitHub prerelease and public Yak publication succeeded. Yak search lists `0.6.3-beta`, and a fresh GitHub asset download matches the archive SHA-256.

## 0.6.1-beta

Viewport value labels now spread across the visible range (selected items, then the lowest and highest visible values, then an even spread over value bands, with labels that still fit kept stable while navigating). Text dots conflict only when they share more than 15% of the smaller dot's area, and colour dots no longer block text. New Preview option "Hide dots behind objects" (on by default; Windows, OpenGL display modes) reads the viewport depth buffer and skips dots hidden by any drawn geometry. Also fixes all dots vanishing during perspective mouse-wheel zoom (stale near/far planes). Built in #79 from an approved mock, with a Sol first review, Sol and Opus adversarial rounds and two Opus re-checks.

`npm run check` passed on the release branch: 459 managed tests on each of net48 and net8.0, 17 coordinator tests, one packaging test, 12 headless branch-stats assertions, both runtime builds, source encoding/style checks and the native smoke host compile. Layout timing for 20,000 labels on net48 Release, pinned to one core, back to back with 0.6.0: 3.09 ms vs 4.59 ms when every value differs, 3.61 ms vs 2.52 ms when neighbours share values. Depth readback at 4K: 1.9 ms full, 0.4 ms cropped. The extracted assemblies report `0.6.1-beta+7f987d887fa1c17cda7899297e43dea11ba11142`.

**Targeted native checks passed** on the #79 branch in a desktop Rhino 8 session: 32 assertions covering dot layout, the zoom fix, depth precision near 1e6 and at 1e9 coordinates, solids and planar surfaces not hiding their own dots, and dots behind objects hidden.

**The full native fixture inventory did not run.** Another Rhino instance was open in the user's session, so the hidden test host could not start; the user chose to release without it.

**Not exercised in a live Rhino:** the new layout and hiding while navigating real models, 150% DPI, orbit frame time with 5,000 and 20,000 real curves and meshes, non-OpenGL display modes, Mac and the Windows .NET Framework host.

Artifact source commit: `7f987d887fa1c17cda7899297e43dea11ba11142`. Archive: `panel-plus-0.6.1-beta-rh8_0-any.yak`. SHA-256: `f54dd78225e9c7577c8241685f3297fed3fbbfe1577c0189077c8e5872a14aaf`. GitHub prerelease and public Yak publication succeeded. Yak search lists `0.6.1-beta`, and a fresh GitHub asset download matches the archive SHA-256.

## 0.6.0-beta

Crowded viewport value dots no longer disappear: their text shrinks, then they become small colour dots, and nearby dots with the same shown text share one label. Preview gains Dot size (Small / Medium / Large) and Preview limit (1,000 / 5,000 / 20,000 items, default 5,000; previously fixed at 1,024). Built in #76 from an approved mock, with a Sol first review, Sol and Opus adversarial rounds and an Opus re-check.

`npm run check` passed on the release branch: 459 managed tests on each of net48 and net8.0, 17 coordinator tests, one packaging test, 12 headless branch-stats assertions, both runtime builds, source encoding/style checks and the native smoke host compile. Layout timing for 20,000 labels on net48 Release: 4.26 ms median when dense, 3.44 ms when zoomed far out. The extracted assemblies report `0.6.0-beta+f70fc5a7cdb8c680126eded2fa6c9943a2259909`.

**Automated native fixtures did not run.** The user's Windows session was disconnected. The updated preview admission, value and mutation-safety native checks have compiled but never run.

**Not exercised in a live Rhino:** viewport text size and halo at 150% DPI, orbit frame time in Results mode with 5,000 and 20,000 real curves and meshes, value text appearing while the rest of the scope loads, the Dot size and Preview limit menus with Undo and save/reopen, Mac and the Windows .NET Framework host.

Artifact source commit: `f70fc5a7cdb8c680126eded2fa6c9943a2259909`. Archive: `panel-plus-0.6.0-beta-rh8_0-any.yak`. SHA-256: `e167aaed4fd7cdc81ab4a4e46408a4f60444c92aa244c8ff20958460ab125684`. GitHub prerelease and public Yak publication succeeded. Yak search lists `0.6.0-beta`, and a fresh GitHub asset download matches the archive SHA-256.

## 0.5.0-beta

The footer Stats popup is replaced by the Σ tree tool: each branch's rows become the ticked stats (Count, Sum, Avg, Median, Min, Max, Range, Std dev), D sends exactly those numbers per branch, and Flatten gives stats across all branches. Table columns show the same stats for their own numbers. Built in #73 with a Sol first review, then Sol and Opus adversarial rounds and re-checks.

`npm run check` passed on the release commit: 446 managed tests on each of net48 and net8.0, 17 coordinator tests, one packaging test, 12 headless branch-stats assertions, both runtime builds, source encoding/style checks and the native smoke host compile. The extracted assemblies report `0.5.0-beta+8fab400141ce5650cd8290b7b8ecc0814de372b9`.

**Automated native fixtures did not run.** The hidden host has hung at RhinoCore startup since 0.4.0-beta, so the fixtures were not attempted for this release.

**Not exercised in a live Rhino:** Σ on large trees, the picker, clicking Min/Max to select, table column stats while measuring, Ctrl+C, Undo, save and reopen, Mac and the Windows .NET Framework host.

Artifact source commit: `8fab400141ce5650cd8290b7b8ecc0814de372b9`. Archive: `panel-plus-0.5.0-beta-rh8_0-any.yak`. SHA-256: `8c928d1e7397e759d0facfefa3dd2262b81e1eaedc134f7e04d4a3f49313fd87`. GitHub prerelease and public Yak publication succeeded. Yak search lists `0.5.0-beta`, and a fresh GitHub asset download matches the archive SHA-256.

## 0.4.1-beta

Units → Formula… applies a formula in `x` (for example `x*2` or `x-50`) after unit conversion and before rounding, with a live panel-only preview while typing. Vector X/Y/Z value dots now follow the rows' units, formula and rounding, and cancelling Search releases a pending output. Built in #70 with a Sol first review, then Sol and Opus adversarial rounds and re-checks.

`npm run check` passed on the release commit: 432 managed tests on each of net48 and net8.0, 17 coordinator tests, one packaging test, both runtime builds, source encoding/style checks and the native smoke host compile. The extracted assemblies report `0.4.1-beta+f18d797959eeadd33ad9a7fe272b3aa05431ca5d`.

**Automated native fixtures did not run.** The user's Windows session was disconnected, and the hidden host also hung at RhinoCore startup for 0.4.0-beta with the session Active. The new formula native checks (cancel with a pending output, integer identity, bare `x` as off) have compiled but never run.

**Not exercised in a live Rhino:** typing a formula and its solve count, Enter/Esc, Undo, copy and duplicate of a component with a formula, save and reopen, the D ƒ table header, vector value dots with a formula, Mac and the Windows .NET Framework host.

Artifact source commit: `f18d797959eeadd33ad9a7fe272b3aa05431ca5d`. Archive: `panel-plus-0.4.1-beta-rh8_0-any.yak`. SHA-256: `c4ba69bb3dc6b6bc4cc13cc26ae5a11a954d2b5cd8f7438622f7a55421f1a6a6`. GitHub prerelease and public Yak publication succeeded. A fresh GitHub asset download matches the archive SHA-256.

## 0.4.0-beta

Preview gains Show values, Dot placement and Colour by value with a viewport legend. Preview memory now charges generated meshes at their actual size against a 64 MiB limit, and value previews stay visible across a re-solve. Built in #67 with Sol and Opus adversarial review rounds.

`npm run check` passed on the release commit: 367 managed tests on each of net48 and net8.0, 17 coordinator tests, one packaging test, both runtime builds, source encoding/style checks and the native smoke host compile. Three desktop-launcher tests passed. Managed capture checks against the final extracted archive passed with 225 PASS records without starting Rhino. The extracted assemblies report `0.4.0-beta+db83bc7ba196c97c09946bac82c2dd5a584fd782`.

**Automated native fixtures did not execute.** Against the plugin extracted from the final archive, run `run-2QtUql` stopped when `capture-safety` timed out in hidden-host startup after 45 seconds, with the user session Active and no interactive Rhino running: 0 of 25 fixtures passed, 24 were not run and no assertions executed. A disconnected session is therefore not the only cause of this hang. The new `PreviewValueChecks` fixture has compiled but never run.

**Tested by hand in Rhino 8 on Windows (.NET mode), by computer use, on development builds up to `16577dd`:** value dots on curves, circle, surfaces, Breps and meshes; 48 solids all coloured with no partial preview; L-shape and closed-box anchors; Box top and bottom alignment; millimetres and metres; stacked legends; selection ring and mesh rim; colours matching dots with upstream preview on; real objects occluding gradient geometry; stable colours in Selection scope; Off baseline; Undo of the four settings; save and reopen.

**Not exercised:** the two later commits that clear a retained preview after an aborted solve, resume admission on large previews and detach expired input; dragging a slider frame by frame; the far-zoom colour comparison; trees of thousands of items; Mac and the Windows .NET Framework host.

Artifact source commit: `db83bc7ba196c97c09946bac82c2dd5a584fd782`. Archive: `panel-plus-0.4.0-beta-rh8_0-any.yak`. SHA-256: `cd930f94595b61fbe790d87f444b6692b9ded155618c468cd99b8a7680ea22ba`. GitHub prerelease and public Yak publication succeeded. A fresh GitHub asset download matches the archive SHA-256.

## 0.3.2-beta

Geometry sorts by its measured number, selected previews are thicker and always drawn in front, the footer explains a hidden preview, a plain click narrows a multi-selection, and a sort keeps the selected row in view. Committed directly to main at the maintainer's direction, without a PR or review round. The maintainer chose to release before anyone had seen the preview changes in Rhino.

`npm run check` passed on the release commit: 354 managed tests on each of net48 and net8.0, 17 coordinator tests, one packaging test, both runtime builds, source encoding/style checks and the native smoke host compile. Three desktop-launcher tests passed. Managed capture checks against the final extracted archive passed with 225 PASS records without starting Rhino. The extracted assemblies contain no local checkout paths. A new managed test failed before the sort fix and passes with it.

Temporary harnesses ran the real code from the extracted archive without starting Rhino: the 13 F-against-B cases from 0.3.1-beta, and 5 cases driving the panel's query-completion path for scrolling after a sort. All passed.

**Automated native fixtures did not execute.** Against the plugin extracted from the final archive, run `run-BmkLuz` stopped when `row-selection` timed out in hidden-host startup after 180 seconds, with the user session disconnected: 0 of 2 selected fixtures passed, one was not run and no assertions executed. The new `row-selection` click check has compiled but never run.

**Not exercised:** how the thicker, depth-biased selection looks in a live viewport, the hidden-preview footer messages, the plain-click narrowing gesture, Mac and the Windows .NET Framework host.

Artifact source commit: `b2f157f3363ea9173365420fe2b1efbee9d67371`. Archive: `panel-plus-0.3.2-beta-rh8_0-any.yak`. SHA-256: `346c66180c3de3d678f8894673f9eb2bc94139539fb9cd181eab02535e0b6578`. GitHub prerelease and public Yak publication succeeded. A fresh GitHub asset download matches the archive SHA-256.

## 0.3.1-beta

F now follows B item by item on branches where D and F differ in length. Committed directly to main at the maintainer's direction, without a PR or review round.

`npm run check` passed on the release commit: 353 managed tests on each of net48 and net8.0, 17 coordinator tests, one packaging test, both runtime builds, source encoding/style checks and the native smoke host compile. Three desktop-launcher tests passed. Managed capture checks against the final extracted archive passed with 225 PASS records without starting Rhino. The extracted assemblies contain no local checkout paths.

A temporary harness ran the real pairing code from the extracted archive without starting Rhino and compared F with B across 13 cases: filters on unequal and equal branches, Reverse, Flatten, selection, Create set, and empty D branches. All 13 passed; an earlier build failed 9 of them.

**Automated native fixtures did not execute.** Against the plugin extracted from the final archive, run `run-T9VAZi` stopped when `branch-pairing` timed out in hidden-host startup after 180 seconds, with the user session disconnected: 0 of 2 selected fixtures passed, one was not run and no assertions executed. The updated `branch-pairing` and `pairing-wysiwyg` expectations have compiled but never run. Not tested in a live Rhino session, on Mac or on the Windows .NET Framework host.

Artifact source commit: `406bb157a24f68b0620f799fdfcf9c4fb99eca44`. Archive: `panel-plus-0.3.1-beta-rh8_0-any.yak`. SHA-256: `628c84b5ee5b82e90545af651618a17b075719eac75f670fef3c0c323b82e892`. GitHub prerelease and public Yak publication succeeded. Yak search lists `0.3.1-beta`, and a fresh GitHub asset download matches the archive SHA-256.

## 0.3.0-beta

Table columns PRs [#63](https://github.com/tsoumdoa/better-gh-panel/pull/63) and [#64](https://github.com/tsoumdoa/better-gh-panel/pull/64) and the release preparation [#65](https://github.com/tsoumdoa/better-gh-panel/pull/65) were squash-merged into main. This is a minor version with the beta flag because D|F becomes the Table and files saved with added columns need this version.

`npm run check` passed on the release commit: 353 managed tests on each of net48 and net8.0, 17 coordinator tests, one packaging test, both runtime builds, source encoding/style checks and the native smoke host compile. Three desktop-launcher tests passed. Managed capture checks against the final extracted archive passed with 225 PASS records without starting Rhino. The extracted assemblies contain no local checkout paths.

**Automated native fixtures did not execute.** Against the plugin extracted from the final archive, run `run-GfJab8` stopped when `capture-safety` timed out in hidden-host startup after 180 seconds: 0 of 25 fixtures passed, 24 were not run and no assertions executed. An interactive Rhino was open during that run. Earlier runs on the same machine with Rhino closed stopped the same way, on the feature branch (`run-CphnjB`) and on main at `c493c59` (`run-Wj7Hzw`), so the hang is not attributed to this release. The new `table-columns` fixture has compiled but never run. The maintainer directed the release knowing the fixtures could not run.

**Live desktop test.** An agent drove Rhino 8 and Grasshopper on Windows (.NET 7) on candidate `ceaf28f`, with real curves, surfaces and closed Breps. Passed: adding and removing columns, Undo/Redo of Remove column, the Table chip, header sorting and its menu, column resize and auto-fit, the horizontal scrollbar with D frozen, mismatch states, real geometry measurements with units, mixed-kind cells, Create set and List length with columns, save and reopen including H and its wire, copy-paste duplicates, clipboard TSV and the H title slots. It found one bug: Table off/on re-fitted a manual width. That was fixed in `aea7178`, which passed the build and Core tests but was not re-run live.

Not exercised: Ctrl/Shift-click, Shift+wheel and Alt-drag (the desktop tool cannot hold modifiers), opening a saved D|F file, explicit decimal places, copy or column replacement while measuring, curved NURBS, exhaustive output parity in a live host, paste into Excel, Mac and the Windows .NET Framework host.

Artifact source commit: `2a76f6d1de77b45522bdb5787f6bd7b42b7b6ba5`. Archive: `panel-plus-0.3.0-beta-rh8_0-any.yak`. SHA-256: `ccdf87c2b4f92933c37c2059e140bcf27a6b1ccbc73e387b0c0ab46a9307cdf5`. GitHub prerelease and public Yak publication succeeded. Yak search lists `0.3.0-beta`, and a fresh GitHub asset download matches the archive SHA-256.

## 0.2.8-beta

UI polish PRs [#58](https://github.com/tsoumdoa/better-gh-panel/pull/58), [#60](https://github.com/tsoumdoa/better-gh-panel/pull/60) and [#59](https://github.com/tsoumdoa/better-gh-panel/pull/59), the native fixture refresh [#61](https://github.com/tsoumdoa/better-gh-panel/pull/61) and the release preparation [#62](https://github.com/tsoumdoa/better-gh-panel/pull/62) were squash-merged into main as `071df2d`, `6e0633f`, `0cab34d`, `3cd08f8` and `d080f04`. Each UI PR had independent GPT-6.1 Sol and Claude Opus review rounds (two adversarial rounds for #59, whose menu routing was verified against the decompiled Grasshopper 8.36 dispatch) plus maintainer review; #59 and #62 also had native screenshot review of the new chrome. The green CodeRabbit statuses represented skipped reviews, not approvals.

`npm run check` passed on the release commit: 313 managed tests on each of net48 and net8.0, 17 coordinator tests, one packaging test, both runtime builds, source encoding/style checks and the native smoke host compile. Three desktop-launcher tests passed. Managed capture checks against the final extracted archive passed with 225 PASS records without starting Rhino. All 25 checked relative documentation links resolved. Packaged binaries are byte-identical to staging and report `0.2.8-beta+d080f04`; the archive contains no detected local workspace paths (Yak re-serializes the manifest with identical content).

**Native Rhino validation ran for the first time since 0.2.5-beta** (0.2.6 and 0.2.7 were waived). Against the plugin extracted from the final archive (loaded `net7.0/BetterGhPanel.gha` SHA-256 `7c2431c7330793d1a2d233fed4487c3159cb1060e91a76c3479c4bc41b87b21c`, host Windows .NET 7.0.20), the full 24-fixture run `run-osLs6H` passed 22 fixtures; `preview-geometry` and `pairing-wysiwyg` failed one clipboard assertion each and then passed alone against the same archive (`run-fGkUxs`, 89 assertions; `run-d0zB4F`, 17 assertions), consistent with the known shared-clipboard flake recorded for 0.2.5-beta. The final passing result per fixture totals 1,853 assertions. Before #61, the first full run on main showed four stale fixture expectations left by the waived releases (a Create set query that never enabled the tool, the Items fallback and selection re-bind from 0.2.6, and the narrower Units chip from #60); #61 refreshed them with no product change, and the pre-release full run on its head passed 24/24 (`run-QoUL2Y`, 1,854 assertions).

Artifact source commit: `d080f048ce95cf6d63e277867befb642760a5cf1`. Archive: `panel-plus-0.2.8-beta-rh8_0-any.yak`. SHA-256: `eeb3fbea2b683fa916032e56d4491af5eb48a15717137808fdaaf464026e52e6`. Manual interactive use, Mac and Windows .NET Framework host execution remain unvalidated.

## 0.2.7-beta

Maintenance PRs [#52](https://github.com/tsoumdoa/better-gh-panel/pull/52), [#53](https://github.com/tsoumdoa/better-gh-panel/pull/53), [#54](https://github.com/tsoumdoa/better-gh-panel/pull/54), [#55](https://github.com/tsoumdoa/better-gh-panel/pull/55), [#56](https://github.com/tsoumdoa/better-gh-panel/pull/56) and [#57](https://github.com/tsoumdoa/better-gh-panel/pull/57) were squash-merged into main as `740f2f0`, `d02a63d`, `90fdebc`, `5926765`, `496df6f` and `f3c1f67`. Each stack update preserved the reviewed changes, and the final merged tree exactly matches the locally validated integration. There were no unresolved GitHub review threads or change requests. The green CodeRabbit statuses on the stacked PRs represented skipped reviews, not approvals.

`npm run check` passed on that integration: 314 managed tests on each of net48 and net8.0, 17 coordinator tests, one packaging test, both runtime builds, source encoding/style checks and the native smoke host compile. Three desktop-launcher tests also passed. The release was rebuilt from main; managed capture checks against the final extracted archive passed with 225 PASS records without starting Rhino. All 42 checked relative documentation links resolved. Packaged binaries match staging, report version `0.2.7-beta`, and contain no detected local workspace paths.

**Native Rhino validation was explicitly waived by the maintainer for this release.** Before the waiver, the candidate's targeted `ui-ux,row-selection` run (`run-8dfQ1A`) timed out in `ui-ux` host startup after 45 seconds and skipped `row-selection`. Its full 24-fixture run (`run-tD5ijO`) timed out in `capture-safety` startup after the normal 180 seconds and skipped the other 23 fixtures. Neither run reached fixture assertions; the host reported Windows .NET 7.0.20. No corresponding Windows Application error was found after the first attempt. Native fixtures, manual interactive use, Mac and Windows .NET Framework host execution remain unvalidated.

Artifact source commit: `ccf4993c2744acdc223cb63d710ae18465347eb4`. Archive: `panel-plus-0.2.7-beta-rh8_0-any.yak`. SHA-256: `834581899c50519a3c874cb398a5e2856de4a78a8aa4227e58f7a3e3d3228380`. GitHub prerelease and public Yak publication succeeded. Yak search lists `0.2.7-beta`, and a fresh GitHub asset download matches the archive SHA-256.

Release `0.2.6-beta` validation passed 136 managed tests on both net48 and net8.0, 17 coordinator checks, one packaging check, both runtime builds, unused-code/style/UTF-8 source diagnostics and the native smoke host compile. **Native Rhino fixtures were not run for this release:** the hidden test host could not start on the validation machine, and the maintainer approved publishing without them. The archive contains no embedded local workspace paths. [PR #48](https://github.com/tsoumdoa/better-gh-panel/pull/48) (dead code, undo consolidation, check coverage), [PR #49](https://github.com/tsoumdoa/better-gh-panel/pull/49) (selection, outputs, resets, wording), [PR #50](https://github.com/tsoumdoa/better-gh-panel/pull/50) (factor and decimal rounding, Stats) and [PR #51](https://github.com/tsoumdoa/better-gh-panel/pull/51) (search, inline editors, wording) each had a first-pass Sol review, maintainer review, and adversarial Sol and Opus rounds with re-checks. The rounding change was also fuzzed against the previous release. They were squash-merged as `8628f4d`, `37aeed3`, `9f105a2` and `95ef034`. Artifact source commit: `24d81cd4d2b44724ca6ecd121c31c585a96914ff`. Archive SHA-256: `0392ce77c61feddb6d11cb278340f666d5de8c4e081d50f5da78c1ea60166ced`. GitHub pre-release and public Yak publication succeeded; Yak search lists `0.2.6-beta`, and a fresh GitHub asset download matches the archive SHA-256. Manual interactive use, native fixtures, Mac and Windows .NET Framework host execution remain unvalidated.

Release `0.2.5-beta` validation passed 97 managed tests on both net48 and net8.0, 17 coordinator checks, one packaging check, both runtime builds and unused-code/style/UTF-8 source diagnostics, and all 24 isolated Windows Rhino 8 .NET 7 fixtures against the extracted final Yak archive (1,781 fixture assertions). In the full run (`run-HzZJAm`), 23 fixtures passed; `pairing-wysiwyg` failed one clipboard TSV assertion, then passed alone three times against the same archive (`run-yRzRY8`, `run-RC8swL`, `run-C5afqE`), consistent with the known shared-clipboard flake. The archive contains no embedded local workspace paths. [PR #47](https://github.com/tsoumdoa/better-gh-panel/pull/47) (Text Dot and stock data types, one stock-type catalog) had maintainer UI review and three adversarial Sol and Opus rounds, and was squash-merged as `d8c03bf`. Artifact source commit: `c1392f66b235b2ca73a2d0751862eafc50419b43`. Archive SHA-256: `84fc4f8119e941001ae8eba0a0be87c029c282fd42ae9d732856629319b60f69`. GitHub pre-release and public Yak publication succeeded; Yak search lists `0.2.5-beta`, and a fresh GitHub asset download matches the archive SHA-256. Manual interactive use, Mac and Windows .NET Framework host execution remain unvalidated.

Release `0.2.4-beta` validation passed 94 managed tests on both net48 and net8.0, 17 coordinator checks, one packaging check, both runtime builds and unused-code/style/UTF-8 source diagnostics, and all 23 isolated Windows Rhino 8 .NET 7 fixtures against the extracted final Yak archive (`run-FXB1ek`, 1,726 fixture assertions). The archive contains no embedded local workspace paths. [PR #45](https://github.com/tsoumdoa/better-gh-panel/pull/45) (D | F branch pairing) and [PR #46](https://github.com/tsoumdoa/better-gh-panel/pull/46) (presented values, branch addresses, data warnings) each had a first-pass Sol review, maintainer UI review, an adversarial Sol and Opus round and follow-up re-checks; they were squash-merged as `8067651` and `871f963`. Artifact source commit: `049f9103319ce5d0443c6bbfdadb24a592ba5451`. Archive SHA-256: `b04e21387e340948b0cfd5494c57b29654461c9562c757e472f4e8e47abed699`. GitHub pre-release and public Yak publication succeeded; Yak search lists `0.2.4-beta`, and a fresh GitHub asset download matches the archive SHA-256. Manual interactive use, Mac and Windows .NET Framework host execution remain unvalidated.

Release `0.2.3-beta` validation passed 64 managed tests, 17 coordinator checks, one packaging check, both runtime builds, unused-code/style and UTF-8 source diagnostics, and all 20 isolated Windows Rhino 8.36 .NET 7 fixtures against the extracted final Yak archive (`run-d5W0xw`, 1,530 fixture assertions). The archive contains no embedded local workspace paths. [PR #43](https://github.com/tsoumdoa/better-gh-panel/pull/43) had two adversarial Sol review rounds plus maintainer UI review and was squash-merged as `f388fd0`. [PR #44](https://github.com/tsoumdoa/better-gh-panel/pull/44) updated three native fixtures for grouped set output and was squash-merged as `bb9d98a`. Artifact source commit: `32d272da486802b0e0c4939ce71c9f43c3371e35`. Archive SHA-256: `5abb961d3202a18bdfbc645366b922e20a6c45baefe05406517c63baebc07a46`. GitHub pre-release and public Yak publication succeeded; Yak search lists `0.2.3-beta`, and a fresh GitHub asset download matches the archive SHA-256. Manual interactive use, Mac and Windows .NET Framework host execution remain unvalidated.

Release `0.2.2-beta` validation passed 61 managed tests, 29 coordinator checks, one packaging check, both runtime builds, unused-code and UTF-8 source diagnostics, and all 21 isolated Windows Rhino 8.36 .NET 7 fixtures against the extracted final Yak archive (`run-9smA7b`, 1,582 fixture assertions). The archive contains no embedded local workspace paths. [PR #42](https://github.com/tsoumdoa/better-gh-panel/pull/42) had one adversarial review round, which fixed four issues, and was squash-merged as `ff8045d`. Artifact source commit: `4b73f7f`. Archive SHA-256: `e3afee7e4571f053a5d49070cc06715abb31943c80d113c71fe4dab8b16039e5`. Manual interactive use, Mac and Windows .NET Framework host execution remain unvalidated.

Release `0.2.1-beta` validation passed 61 managed tests, 29 coordinator checks, one packaging check, both runtime builds, unused-code and UTF-8 source diagnostics, and all 21 isolated Windows Rhino 8.36 .NET 7 fixtures against the extracted final Yak archive (`run-Tgp4E3`, 1,582 fixture assertions), including the new `row-selection` fixture and the split-view interactions in `ui-ux`. The archive contains no embedded local workspace paths. Nine adversarial review rounds on [PR #41](https://github.com/tsoumdoa/better-gh-panel/pull/41) ended with an approval; it was squash-merged as `f6dfc1a`. Artifact source commit: `f8a3c68eb23f043f07c9b4f3ee4de9d2b1f457db`. Archive SHA-256: `f919bb7ad67b2145a6ff089362e6945d462039a4a8d2e993ad6b10d42bda7a08`. Manual interactive use, Mac and Windows .NET Framework host execution remain unvalidated.

Release `0.1.26-beta` validation passed 58 managed tests, 29 coordinator checks, one packaging check, both runtime builds, unused-code diagnostics, managed capture checks, and all 20 isolated Windows Rhino 8.36 .NET 7 fixtures against the extracted final Yak archive (`run-99EvY6`, 1,488 fixture assertions). The new UI/UX fixture drives debounced host textbox input, native canvas clicks and the panel keyboard handler, covering synchronous/asynchronous preview cancellation, selection and scroll restoration, Undo/Redo, committed-query serialization, footer sizing and wrapped geometry availability. All payload identities matched the archive, and the archive contains no embedded local workspace paths. PR #40 was squash-merged as `942f8a2`; artifact source commit: `6ec8ca597233a2b8eb8d6ec4f2d6d6a32f581b2a`. Subsequent changes are documentation only. Archive SHA-256: `5e2bd1933ac8e54889ff083067d9bb6876c6561782a16add062c92bcde7fcb46`. CodeRabbit supplied a summary; its latest review attempt was rate-limited. Manual visual appearance, end-to-end editor wheel/key routing, Mac and Windows .NET Framework host execution remain unvalidated.

Release `0.1.25-beta` validation passed 57 managed tests, 29 coordinator checks, one packaging check, both runtime builds, unused-code diagnostics, managed capture checks, and all 19 isolated Windows Rhino 8.36 .NET 7 fixtures against the extracted final Yak archive (`run-npki4E`, 1,459 fixture assertions). The adversarial review fixed valid stock transforms becoming unverified when the native determinant runtime is unavailable; matrix entries and validity now remain usable while that optional property reports unavailable. Sorting reuses set keys and avoids building unused summary keys. Existing checks were extended for property sorting in both directions, sorted sets and managed transform capture. CodeRabbit supplied a summary, not a line-by-line review. Artifact source commit: `aa861d7`. Archive SHA-256: `1887d2b9571583f8d9a6dbae98ecde9ba73c4a66daad2c100bd98bdb6e63a9a0`. Mac and Windows .NET Framework host execution remain unvalidated.

Release `0.1.24-beta` validation passed 51 managed tests, 29 coordinator tests, one packaging test, both runtime builds, unused-code diagnostics, managed capture checks, and all 18 retained Windows Rhino 8.36 .NET 7 fixtures against the extracted final Yak archive (`run-mkKzmI`, 1,310 fixture assertions). A temporary local Rhino validation run (28 assertions; no added repository tests) confirmed open/closed mesh area, closed mesh/Brep volume and surface area, square-unit conversion of secondary area, signed XYZ comparisons/display and Create set, rounded D output, save/load and Reset, and the owned-copy mesh measurement queue. The adversarial review found and fixed tiny-positive/huge-factor rounding underflow; the re-review simplified rounding to decimal remainder with a double fallback, removed string allocation and consolidated mesh property reads. CodeRabbit was rate-limited and did not provide an independent review. Build commit: `1a7031361c793f0470111c178bc8b9aabfd5d9b3`. Archive SHA-256: `7586a6ea68bf610a2f193bd0d1c1efd7f019cee2612029d0630c453d0ea40d7f`. Mac and Windows .NET Framework host execution remain unvalidated.

Release `0.1.23-beta` passed 51 managed tests, 29 coordinator tests, one packaging test, both runtime builds, unused-code checks and all 18 retained isolated Windows Rhino 8.36 .NET fixtures against the extracted final Yak archive (`run-mRRpM3`, 1,310 fixture assertions), with matching payload identities and clean exits. The release/build commit is `68cb02906de1c76470c2ee84373a95b180e021c7`; archive SHA-256 is `3cec00bacbe21f53bc8f2e8a131903a123818e2aaa7930afd4996597b16d444f`. Fresh Yak and GitHub downloads matched. Application source is unchanged from `0.1.22-beta`. Routine native smoke/UI fixtures and obsolete diagnostics were removed from the repository; startup failures now stop further test launches and preserve clearer evidence. These maintenance changes do not establish the causes of the earlier intermittent Rhino startup or clipboard failures.

Release `0.1.22-beta` passed 51 managed tests, 28 coordinator tests, one packaging test, both runtime builds, unused-code diagnostics, managed Grasshopper tree checks, and all 66 isolated Windows Rhino fixtures against its new extracted archive (`run-8Lux5v`, 3,036 fixture assertions). The release/build commit is `8501653040b32f210a9564caac99225d5265f3e8`; archive SHA-256 is `1d18385dd8a29291607b760a149af320b780bea98b07e912041efe45fc7f169c`. Fresh Yak and GitHub downloads matched. Application code is unchanged from `0.1.21-beta`; the earlier unresolved clipboard failures and host coverage gaps below remain documented.

Release `0.1.21-beta` passed both runtime builds, 51 managed tests, 28 coordinator tests, one packaging test, unused-code diagnostics, managed Grasshopper tree checks, and all 66 isolated Windows Rhino 8.36 .NET 7 fixtures against the exact extracted Yak package (`run-oPOAFs`, 3,036 fixture assertions). The published archive SHA-256 is `6c9da4552e08a8f853f64936f4015968179ddbc6503045a679467a182ff74a07`; fresh downloads from both Yak and GitHub matched it. The archive was built at `14d08245`, whose complete source tree matches squash-merge release commit `190888a4`. The preceding 65/66 run failed at a metadata Paste command; an isolated diagnostic then failed a cancellation/clipboard-preservation assertion. Both causes remain unresolved. Expanded diagnostics and the complete unmodified repeat passed; these do not establish the earlier causes or demonstrate a fix. Full evidence and limitations remain in the [release notes](https://github.com/tsoumdoa/better-gh-panel/releases/tag/v0.1.21-beta) and [PR #37](https://github.com/tsoumdoa/better-gh-panel/pull/37). Filter checks cover downstream typed output, whitespace-only regex patterns, internalised preview exclusion, disabled-state cancellation and recovery, numeric and geometry comparisons, full-precision converted thresholds, offscreen measurement, cancellation, bounded regex execution, compact menu entry, error recovery and saved modes. Highlight checks cover actual viewport rendering over upstream previews, native selected colors, Selected/Filtered results/Off scopes, offscreen matches, empty and failed queries, custom internalised preview, selection without camera movement, explicit framing, saved preview modes, undo/redo and document lifecycle. Row-action checks cover multi-row query-order selection, active camera framing and locked views, numeric-only converted values, offscreen measurement batches, cancellation and stale-copy rejection, dropdown/display double-click guards, pre-commit clipboard preservation, source/output invariance, and actual Rhino Paste of multiple geometry types including surfaces and SubD. Native geometry copying supports Windows with standard model units; Mac geometry clipboard and custom units are unsupported. Geometry checks cover automatic visible-row requests, deferred UI preparation, background computation on owned copies, viewport queue replacement, offscreen and partially visible panels, canvas panning and cached resumption, bounded concurrency, successful/failed caching, trimmed area and solid volume, dimension/source-unit guards, mm³ ↔ m³, witnessed metric retention across unit changes, preserved raw values, unchanged geometry output, decimal formatting without a solution when no displayed-text filter is active, invalid text labels and reasons, obsolete views and disposal. Display checks cover Full ↔ Half, undo/redo, serialization and migration of previously Collapsed panels to Full. Those routine behavior checks belonged to the historical suite and have since been removed. Mac and Windows .NET Framework host validation remain pending.

### 0.1.20-beta.7

These historical records cite host modes that no longer exist.

Validation: `npm run check`, managed `--tree-only`, and focused `--sets-only`, `--outputs-only`, and `--filters-only` against the final extracted Yak archive. The set host checks numeric and converted geometry outputs, equal displayed lengths, empty branches, list counts before grouping, precision changes, filters, source masks/pairs, selection, persistence, Undo/Redo, occurrence tables and Full/Half canvas rendering. Both runtime payloads build; host execution uses Windows .NET 7 and Rhino 8.36. The existing full viewport capture crash described below still limits full-suite validation.

### 0.1.20-beta.6

For beta.6, run `npm run check`, then the managed tree checks and focused `--filters-only` and `--outputs-only` host modes against the extracted final Yak package. The full hidden-host suite on Rhino 8.36.26293.11001 hits a native `CRhinoDisplayPipeline_DrawShadedMeshes` access violation in the viewport overlap capture; the previously published beta.5 GitHub package reproduces the same failure. Full native viewport validation is therefore incomplete on this host. Focused filter/UI checks include all display-value interactions, asynchronous measurements, converted circumference, empty branches, persistence and Undo/Redo. Mac and Windows .NET Framework host execution remain untested.

### 0.1.20-beta.5

Validation includes 64 tree-tool combinations, typed/null/duplicate and internalized paired values, empty and mismatched trees, cached output reuse, unchanged-selection scheduling, stale queries, archive diagnostics, and native grip/control dispatch. Validation builds both runtimes and runs both Windows Rhino suites against the extracted final Yak archive.

### 0.1.20-beta.2

Native regressions cover actual downstream membership and precision, empty branches, tree-tool/type composition, copied values, compact menus, path errors, saved modes and stale-result cleanup. Core checks also cover candidate pruning so sorted numeric predicates never measure excluded geometry. Release validation runs 24 core test groups, packaging/style checks, both runtime builds, managed trees and both hidden Rhino suites against the extracted final Yak package.

### 0.1.20-beta.1

Managed checks cover exact provenance across 32 tree-tool combinations, mixed-depth/empty branches, typed equality, null/unsupported data, and 100,000-item repeated and all-unique branches. Native checks cover badge interaction, paging, source updates, filters, selection/output/camera invariance and minimum Half layout. Release validation runs 24 core test groups, packaging/style checks, both runtime builds, managed tree checks, and both hidden Rhino suites against the final Yak archive.

### 0.1.19-beta.3

Managed tree checks cover exact numeric/text/primitive equality, stable first occurrences, nulls, invalid and unsupported data, empty branches, combinations with other tools and a 100,000-item list. Native checks cover typed output, branch filters, save/load, legacy defaults, Undo/Redo, Reset, and Full/minimum Half controls. Release validation runs both hidden Rhino host suites against the plugin extracted from the final Yak archive.

### 0.1.19-beta.2

Native checks cover duplicate branch indices, filtering and sorting without renumbering, transformed-tree indices, offscreen selection, stale/disabled/failed query guards, Full/Half/capsule interactions, and unchanged output and camera.

### 0.1.19-beta.1

Validation includes the local checks, both runtime builds, managed Grasshopper tree checks, and both hidden Rhino host suites against the plugin extracted from the final Yak archive.

### 0.1.19-beta

Managed checks cover distinct indices, short/empty branches, sorting, filter scope, range anchors and new-input cleanup. Windows host checks cover actual pointer dispatch and Alt state, offscreen geometry preview, unchanged camera and output, multi-index expansion, minimum Half menu bounds, trailing double-clicks and stale/disabled actions. The full suite runs against the plugin extracted from the final Yak archive; Mac and Windows .NET Framework host validation remain pending.

### 0.1.18-beta

Host checks cover native pointer dispatch, minimum Half menus, filtered statistics, presentation-only undo/redo, capsule restoration, saved settings, stale-result cleanup and viewport label visibility. At that time, the full behavior suite and the order-label capture ran in separate hidden Rhino processes because running both capture fixtures in the same hidden host crashed the Rhino 8.35 display pipeline. Both processes had to pass assertions and exit normally. Release validation uses the plug-in extracted from the final Yak archive, passed with `-PluginPath`.

### 0.1.17-beta

Host checks cover sort directions, selection retention, row jumps beyond the viewport, filtered numbering, fixed gutter capacity, source order, output invariance and the minimum Half layout.
