# Contributing

```text
npm run check
```

Runs the core tests and packaging checks, builds and stages both Rhino runtimes, flags unused private members, usings and parameters (not unused internal or public members), and checks that C# source is UTF-8. On Windows with Rhino 8 installed it also compiles and style-checks the native smoke host (skipped otherwise), so don't run it while a native run is in progress. It never launches Rhino. Run it before opening or merging a PR; GitHub Actions CI is disabled.

To build a Yak package, run `dotnet build BetterGhPanel.sln -c Release` then `node scripts/package.mjs`. Run the native Rhino fixtures (`tests/BetterGhPanel.RhinoSmoke/run.ps1`) for capture, preview or host changes and for releases. See the [validation instructions](#validation) for commands. See also:

- [Build, packaging and release validation](docs/packaging.md)
- [Current architecture](docs/architecture.md)
- [Geometry measurement](docs/geometry-measurement-safety.md) and [preview](docs/geometry-preview-safety.md) safety


## Tests

Keep the suite small. Add a test only when it guards a contract that is hard to check by reading the code and costly to break silently:

- the presented-number pipeline (unit conversion, formula, round-up factor, decimals) and its agreement across display, filters, statistics and outputs on net48 and net8.0;
- query semantics (search, comparisons, regex, branch paths, sort stability, cancellation) and saved-setting compatibility;
- the measurement queue lifecycle (cancellation, replacement, disposal) and the preview memory budget;
- Rhino-hosted safety: capture must not mutate or hang on hostile input, and preview must release native resources;
- sharing the Grasshopper canvas with other plugins: which one gets a click, key or wheel turn, and the private host handlers Panel+ reroutes.

Do not keep tests that only pinned a bug fix, a layout, a menu, a label or a performance counter once the change has shipped. Do not add test-only hooks to production code.

## Validation

Core.Tests runs without Rhino on net8.0 and, on Windows, net48. `tests/BetterGhPanel.RhinoSmoke` has four native fixtures, one windowless Rhino process each: `capture-safety` (managed and native capture on hostile, grouped and cyclic input, and saved settings), `preview-safety` (preview mutation, budgets, actions, native resources and drawing), `standalone-compatibility` (real Grasshopper solves through capture, measurement and outputs) and `input-routing` (window messages through Grasshopper's canvas, with stand-ins for Conduit+ cards and an active HopperDraw tool). Native Mac runtime validation remains a coverage gap.

```powershell
tests/BetterGhPanel.RhinoSmoke/run.ps1                      # build the plugin, then run all fixtures
tests/BetterGhPanel.RhinoSmoke/run.ps1 -Fixture preview-safety

# Release validation, against the plugin extracted from the final Yak archive:
tests/BetterGhPanel.RhinoSmoke/run.ps1 -PluginPath <extracted-plugin-path>
```

Each fixture must exit cleanly and end with its `PASSED` line within `-TimeoutSeconds` (default 60). Logs are under `bin/Release/net7.0-windows/runs`. `--tree-only <plugin-path>` on the host executable runs the managed capture safety and group-cycle checks without starting Rhino.

Rhino starts without a window, so a licence notice cannot block it. A windowless Rhino raises no idle event, runs `InvokeOnUiThread` callbacks on the calling thread and cannot draw a viewport directly, so the host raises idle itself, sends those callbacks to the main thread and draws through `ViewCapture`. `input-routing` sends its messages to a hidden, unactivated editor. Check how windows, menus and dragging look and feel by hand in a normal Rhino.

Run the native fixtures from one worktree at a time: they share the Windows clipboard. If Rhino does not start, check for a startup dialog or Windows Application Error, then rerun. Do not change installed runtimes, plug-ins or user settings solely because startup failed.

## Release

Follow [build, staging, Yak and installation](docs/packaging.md).
