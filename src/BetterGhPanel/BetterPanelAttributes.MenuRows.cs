using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using BetterGhPanel.Core;
using BetterGhPanel.UI;
using Grasshopper.GUI.Canvas;

#pragma warning disable CA1416
namespace BetterGhPanel
{
    // One row builder per menu kind. Rows read the panel as it is now, so paint,
    // clicks, keys and tooltips refresh them first and all see the same rows.
    internal sealed partial class BetterPanelAttributes
    {
        private bool ShowValuesHasSourceMenu => PanelOwner.PairedInputPresent() || PanelOwner.LabelSource >= PanelLabelSource.Paired;

        private void RefreshMenuRows()
        {
            if (_menu.Kind == CanvasMenuKind.None) return;
            var options = PanelOwner.Session.Options;
            if (_menu.Kind == CanvasMenuKind.Branch) { _menu.SetRows(index => BranchMenuRow(index, options)); return; }
            _menu.SetRows(_menu.Kind switch
            {
                CanvasMenuKind.Type => TypeMenuRows(options),
                CanvasMenuKind.Sort => SortMenuRows(options),
                CanvasMenuKind.HeaderSort => HeaderSortMenuRows(options),
                CanvasMenuKind.Units => UnitMenuRows(),
                CanvasMenuKind.SearchMode => SearchModeMenuRows(options),
                CanvasMenuKind.Comparison => ComparisonMenuRows(options),
                CanvasMenuKind.Preview => PreviewMenuRows(options),
                CanvasMenuKind.NoMatchStyle => NoMatchStyleMenuRows(),
                CanvasMenuKind.ShowValues => ShowValuesMenuRows(),
                CanvasMenuKind.DotPlacement => PreviewChoiceRows(PanelOwner.DotPlacement, PanelPreviewValues.PlacementLabel, PanelOwner.SetDotPlacement, section: true),
                CanvasMenuKind.DotSize => PreviewChoiceRows(PanelOwner.DotSize, size => size.ToString(), PanelOwner.SetDotSize),
                CanvasMenuKind.PreviewLimit => PreviewLimitMenuRows(),
                CanvasMenuKind.ValuePalette => ValuePaletteMenuRows(),
                CanvasMenuKind.BranchStats => BranchStatsMenuRows(options),
                CanvasMenuKind.CreateSet => CreateSetMenuRows(options),
                _ => new List<CanvasMenuRow>()
            });
        }

        // Most choices close the menu first, then act on the panel.
        private Action<GH_Canvas> CloseMenuAnd(Action<GH_Canvas> act) => canvas =>
        {
            _menu.Close();
            act(canvas);
            canvas.Invalidate();
        };

        private void OpenMenuPage(CanvasMenuKind page, GH_Canvas canvas)
        {
            _menu.Close();
            OpenMenu(page, canvas);
            canvas.Invalidate();
        }

        // Preview toggles keep their page open, with the same hover and scroll.
        private Action<GH_Canvas> KeepMenuOpen(Action act) => canvas =>
        {
            act();
            _menu.InvalidatePaint();
            canvas.Invalidate();
        };

        // An F row that F cannot serve stays visible, greyed, and says why.
        private static CanvasMenuRow PairedRow(CanvasMenuRow row, string? unavailable)
        {
            row.CheckWhenDisabled = true;
            if (unavailable == null) return row;
            row.Enabled = false;
            row.TooltipTitle = "F unavailable";
            row.TooltipDescription = unavailable;
            return row;
        }

        private IEnumerable<(Guid Id, string Title, bool Available)> AnalysisInputs()
        {
            string data = PanelOwner.TableHeaderTitle(0);
            yield return (Guid.Empty, data == "D" ? data : "D · " + data, true);
            foreach (var column in PanelOwner.TableColumns)
            {
                string name = PanelOwner.HeaderTitleForInput(column.Input);
                yield return (column.Input.InstanceGuid, name == column.Symbol ? name : column.Symbol + " · " + name,
                    column.Pair != null && column.Error == null);
            }
        }

        private CanvasMenuRow FilterInputRow(Guid id, string title, bool enabled, bool path, PanelQueryOptions options) =>
            new CanvasMenuRow((path ? "Paths in · " : "Types in · ") + title, id == (path ? options.PathColumn : options.TypeColumn), canvas =>
            {
                var next = PanelOwner.Session.Options;
                if (path) { next.PathColumn = id; next.BranchPath = null; next.BranchPrefix = false; }
                else { next.TypeColumn = id; next.TypeName = null; next.OnlyInvalid = false; }
                if (PanelQueryPolicy.SameQuery(options, next)) return;
                PanelOwner.RecordQueryUndo("Panel+ filter input", options, next);
                PanelOwner.UpdateSearchTarget(next);
                PanelOwner.OnPingDocument()?.Modified();
                OpenMenuPage(path ? CanvasMenuKind.Branch : CanvasMenuKind.Type, canvas);
            }) { Enabled = enabled };

        private Action<GH_Canvas> ChangeQuery(string undoName, Action<PanelQueryOptions> change) => canvas =>
        {
            _menu.Close();
            var options = PanelOwner.Session.Options;
            var oldOptions = options.Clone();
            change(options);
            if (PanelQueryPolicy.SameQuery(oldOptions, options)) { canvas.Invalidate(); return; }
            PanelOwner.RecordUndoEvent(undoName);
            PanelOwner.Session.UpdateQuery(options);
            PanelOwner.OnPingDocument()?.Modified();
            canvas.Invalidate();
        };

        private List<CanvasMenuRow> TypeMenuRows(PanelQueryOptions options)
        {
            var rows = new List<CanvasMenuRow>
            {
                new CanvasMenuRow("All types", options.TypeName == null && !options.OnlyInvalid,
                    ChangeQuery("Panel+ type filter", query => { query.TypeName = null; query.OnlyInvalid = false; })),
                new CanvasMenuRow("Invalid only", options.OnlyInvalid, ChangeQuery("Panel+ type filter", query => query.OnlyInvalid = !query.OnlyInvalid))
            };
            if (PanelOwner.TableColumns.Count > 0 || options.TypeColumn != Guid.Empty)
                rows.InsertRange(0, AnalysisInputs().Select(input => FilterInputRow(input.Id, input.Title, input.Available, false, options)));
            foreach (var name in _menu.Types)
            {
                string hint = CanvasMenu.ShortTypeName(name);
                rows.Add(new CanvasMenuRow(hint == name ? name : hint + " · " + name, name == options.TypeName,
                    ChangeQuery("Panel+ type filter", query => query.TypeName = name)));
            }
            AddCastRows(rows, options.TypeColumn);
            return rows;
        }

        private void AddCastRows(List<CanvasMenuRow> rows, Guid id)
        {
            var active = PanelOwner.InputType(id);
            foreach (PanelInputType target in Enum.GetValues(typeof(PanelInputType)))
            {
                bool automatic = target == PanelInputType.Automatic;
                rows.Add(new CanvasMenuRow(automatic ? "Cast off" : "Cast to " + target, target == active,
                    CloseMenuAnd(canvas => PanelOwner.SetInputType(id, target)))
                {
                    Section = automatic,
                    TooltipTitle = automatic ? "Keep input types" : "Cast to " + target,
                    TooltipDescription = automatic ? "Use the original input data." : id == Guid.Empty
                        ? "Convert D before filtering. Failed casts are marked invalid and send null items."
                        : "Convert this column for display and filtering. Failed casts are marked invalid. F output stays original."
                });
            }
        }

        private List<CanvasMenuRow> SortMenuRows(PanelQueryOptions options)
        {
            var rows = new List<CanvasMenuRow>();
            foreach (var choice in CanvasMenu.SortChoices)
                rows.Add(new CanvasMenuRow(choice.Label, choice.Value == options.SortMode, ChangeQuery("Panel+ Sort", query =>
                {
                    query.SortMode = choice.Value;
                    query.SortColumn = Guid.Empty;
                    query.ColumnSortKeys = null;
                })));
            return rows;
        }

        private List<CanvasMenuRow> HeaderSortMenuRows(PanelQueryOptions options)
        {
            bool enabled = HeaderSortEnabled;
            var current = options.SortColumn == _headerSortColumn ? options.SortMode : PanelSortMode.SourceOrder;
            var rows = new List<CanvasMenuRow>();
            var id = _headerSortColumn;
            var column = PanelOwner.TableColumns.FirstOrDefault(c => c.Input.InstanceGuid == id);
            bool targeted = options.SearchPaired ? column != null && column == PanelOwner.SearchTarget : id == Guid.Empty;
            rows.Add(new CanvasMenuRow("Search this column…", targeted, CloseMenuAnd(canvas => SearchHeader(canvas, id))) { Enabled = enabled });
            AddMathRows(rows, id, id == Guid.Empty ? PanelOwner.Formula : column?.Formula, enabled);
            rows.Add(new CanvasMenuRow("Wrap text in all rows", PanelOwner.Multiline,
                CloseMenuAnd(canvas => PanelOwner.SetMultiline(!PanelOwner.Multiline))) { Section = true });
            foreach (var choice in CanvasMenu.HeaderSortChoices)
                rows.Add(new CanvasMenuRow(choice.Label, choice.Value == current,
                    CloseMenuAnd(canvas => PanelOwner.SetColumnSort(_headerSortColumn, choice.Value))) { Enabled = enabled });
            AddCastRows(rows, id);
            return rows;
        }

        private void AddMathRows(List<CanvasMenuRow> rows, Guid id, PanelFormula? active, bool enabled)
        {
            void Preset(string label, string expression)
            {
                rows.Add(new CanvasMenuRow(label, active?.Text == expression, CloseMenuAnd(canvas =>
                {
                    if (PanelFormula.TryCompile(expression, out var operation, out _))
                        PanelOwner.SetColumnFormula(id, operation);
                })) { Enabled = enabled, Section = expression == "abs(x)" });
            }
            Preset("Absolute value", "abs(x)");
            Preset("Negate", "-x");
            Preset("Square root", "sqrt(x)");
            rows.Add(new CanvasMenuRow("Formula…" + (active == null ? "" : "  " + active.Pretty),
                active != null && active.Text != "abs(x)" && active.Text != "-x" && active.Text != "sqrt(x)",
                CloseMenuAnd(canvas =>
                {
                    if (id == Guid.Empty) { EditFormula(canvas); return; }
                    var anchor = _headerMenuAnchor;
                    anchor.Width = Math.Max(anchor.Width, 160);
                    anchor.X = Math.Min(anchor.X, _layout.Panel.Right - anchor.Width - 8);
                    CanvasTextInput.Show(canvas, PanelOwner, anchor, active?.Text ?? "x", text =>
                    {
                        if (PanelFormula.TryCompile(text, out var parsed, out _)) PanelOwner.SetColumnFormula(id, parsed);
                    }, valid: text => PanelFormula.TryCompile(text, out _, out _));
                })) { Enabled = enabled });
            rows.Add(new CanvasMenuRow("Formula off", active == null, CloseMenuAnd(canvas =>
            {
                if (id == Guid.Empty) PanelOwner.ClearFormula();
                else PanelOwner.SetColumnFormula(id, null);
            })) { Enabled = enabled && active != null });
        }

        private CanvasMenuRow BranchMenuRow(int index, PanelQueryOptions options)
        {
            if (index == 0) return new CanvasMenuRow("All branches", options.BranchPath == null, CloseMenuAnd(canvas => SetBranchFilter(null)));
            if (index == 1) return new CanvasMenuRow(_menu.BranchLabel(index), choose: canvas =>
            {
                // Digits typed into the open menu jump straight to that path.
                string typed = _menu.BranchFilter;
                _menu.Close();
                if (typed.Length > 0) SetBranchFilter(typed);
                else ShowQueryEditor(canvas, _layout.Branch, PanelOwner.Session.Options.BranchPath ?? "{0}", value => SetBranchFilter(value), valid: text =>
                {
                    var query = PanelOwner.Session.Options;
                    query.BranchPath = text;
                    return PanelQueryEngine.IsValidSearch(query);
                });
                canvas.Invalidate();
            });
            if (index < 2 + _menu.PathInputs)
            {
                var input = AnalysisInputs().ElementAt(index - 2);
                return FilterInputRow(input.Id, input.Title, input.Available, true, options);
            }
            string path = _menu.BranchPathAt(index);
            return new CanvasMenuRow(_menu.BranchLabel(index), path == options.BranchPath, CloseMenuAnd(canvas => SetBranchFilter(path)));
        }

        private List<CanvasMenuRow> UnitMenuRows()
        {
            var rows = new List<CanvasMenuRow>();
            foreach (var conversion in CanvasMenu.UnitConversions)
                rows.Add(new CanvasMenuRow(PanelUnits.Label(conversion), conversion == PanelOwner.UnitConversion,
                    CloseMenuAnd(canvas => PanelOwner.SetUnits(conversion, PanelOwner.DecimalPlaces))));
            var formula = PanelOwner.Formula;
            double factor = PanelOwner.RoundUpFactor;
            int decimals = PanelOwner.DecimalPlaces;
            if (!EffectiveTableVisible) AddMathRows(rows, Guid.Empty, formula, true);
            rows.Add(new CanvasMenuRow("Rounding: off", factor == 0,
                CloseMenuAnd(canvas => PanelOwner.SetUnits(PanelOwner.UnitConversion, PanelOwner.DecimalPlaces, 0))) { Section = true });
            rows.Add(new CanvasMenuRow("Round up by factor…" + (factor > 0 ? " (" + PanelUnits.FormatFactor(factor, "G6") + ")" : ""), factor > 0,
                CloseMenuAnd(EditRoundingFactor)));
            rows.Add(new CanvasMenuRow("Decimals: automatic", decimals < 0,
                CloseMenuAnd(canvas => PanelOwner.SetUnits(PanelOwner.UnitConversion, PanelUnits.AutomaticDecimals))) { Section = true });
            rows.Add(new CanvasMenuRow("Decimal places…" + (decimals >= 0 ? " (" + decimals + ")" : ""), decimals >= 0, CloseMenuAnd(EditDecimalPlaces)));
            return rows;
        }

        private void EditRoundingFactor(GH_Canvas canvas) =>
            CanvasTextInput.Show(canvas, PanelOwner, _layout.Units,
                PanelUnits.FormatFactor(PanelOwner.RoundUpFactor > 0 ? PanelOwner.RoundUpFactor : 1, "R"), text =>
            {
                if (double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double factor) &&
                    PanelUnits.IsRoundingFactor(factor))
                    PanelOwner.SetUnits(PanelOwner.UnitConversion, PanelOwner.DecimalPlaces, factor);
                else ShowNotice(canvas, "Rounding factor must be a positive number, using . for decimals (for example 5 or 0.25)");
            }, valid: text => double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double factor) && PanelUnits.IsRoundingFactor(factor));

        private void EditDecimalPlaces(GH_Canvas canvas) =>
            CanvasTextInput.Show(canvas, PanelOwner, _layout.Units, Math.Max(0, PanelOwner.DecimalPlaces).ToString(), text =>
            {
                if (int.TryParse(text.Trim(), out var decimals) && decimals >= 0 && decimals <= PanelUnits.MaximumDecimals)
                    PanelOwner.SetUnits(PanelOwner.UnitConversion, decimals);
                else ShowNotice(canvas, $"Decimal places must be a whole number from 0 to {PanelUnits.MaximumDecimals}");
            }, valid: text => int.TryParse(text.Trim(), out int decimals) && decimals >= 0 && decimals <= PanelUnits.MaximumDecimals);

        private List<CanvasMenuRow> SearchModeMenuRows(PanelQueryOptions options)
        {
            var rows = new List<CanvasMenuRow>();
            if (_menu.SearchTargetRows > 0)
                foreach (var input in AnalysisInputs())
                {
                    bool paired = input.Id != Guid.Empty;
                    var column = PanelOwner.Column(input.Id);
                    var id = column == PanelOwner.PairedColumn ? Guid.Empty : input.Id;
                    rows.Add(new CanvasMenuRow("Search in · " + input.Title,
                        options.SearchMode != PanelSearchMode.Condition && options.SearchPaired == paired && options.SearchColumn == id,
                        CloseMenuAnd(canvas => SetSearchTarget(canvas, paired, id,
                            paired ? PanelOwner.ColumnSnapshot(column) : PanelOwner.Session.Snapshot)))
                        { Enabled = !paired || column?.HasPairedItems == true });
                }
            foreach (var choice in _menu.SearchChoicesShown)
            {
                var row = new CanvasMenuRow(choice.Label, choice.Value == options.SearchMode, CloseMenuAnd(canvas => ChooseSearchMode(canvas, choice.Value)));
                if (choice.Value == PanelSearchMode.Condition)
                {
                    row.TooltipTitle = "Compare inputs";
                    row.TooltipText = "C1 > F AND (D <= 5 OR C2 = \"A\")";
                    row.TooltipDescription = "Use the port names shown here. AND runs before OR. Missing partners fail that comparison.";
                    rows.Insert(0, row);
                }
                else rows.Add(row);
            }
            return rows;
        }

        private void ChooseSearchMode(GH_Canvas canvas, PanelSearchMode mode)
        {
            var options = PanelOwner.Session.Options;
            if (CanvasMenu.IsComparisonMode(mode))
            {
                if (options.SearchMode == mode && (options.DisplayFilterValue || !string.IsNullOrEmpty(options.Search)))
                { EditSearch(canvas); return; }
                SetSearch(canvas, mode, string.Empty, true);
                EditSearch(canvas);
            }
            else EditSearch(canvas, mode, options.SearchMode == mode ? options.Search : string.Empty);
        }

        // The menu applies to the mode it was opened for, even if an undo changed it since.
        private List<CanvasMenuRow> ComparisonMenuRows(PanelQueryOptions options)
        {
            var rows = new List<CanvasMenuRow>();
            foreach (var value in _menu.ComparisonValues)
                rows.Add(new CanvasMenuRow(value, CanvasMenu.ComparisonSelected(options, _menu.ComparisonMode, value),
                    CloseMenuAnd(canvas => SetSearch(canvas, _editingSearchMode, "= " + value, false))));
            rows.Add(new CanvasMenuRow("Show values · no filter", options.DisplayFilterValue,
                CloseMenuAnd(canvas => SetSearch(canvas, _editingSearchMode, string.Empty, true))) { Section = true });
            return rows;
        }

        private List<CanvasMenuRow> PreviewMenuRows(PanelQueryOptions options)
        {
            var mode = PanelOwner.PreviewMode;
            var palette = PanelOwner.ActiveValuePalette;
            var source = PanelOwner.LabelSource;
            bool order = PanelOwner.ShowItemOrder, values = PanelOwner.ShowValues, allDots = PanelOwner.ShowAllDots, dots = order || values;
            var rows = new List<CanvasMenuRow>();
            foreach (var scope in CanvasMenu.PreviewScopes)
                rows.Add(new CanvasMenuRow(scope.Label, scope.Value == mode, canvas => { PanelOwner.SetPreviewMode(scope.Value); _menu.Close(); canvas.Invalidate(); }));
            // Say what each scope draws right now, so an empty Selection doesn't look like a broken preview.
            rows[0].Tail = _selection.Count == 0 ? "none selected" : _selection.Count.ToString("N0", CultureInfo.InvariantCulture) + " selected";
            rows[1].Tail = PanelQueryEngine.HasItemFilter(options) || options.BranchPath != null ? "filtered" : "all";
            rows[2].Tail = PanelOwner.NoMatchStyle + "…";
            rows[2].TooltipTitle = rows[2].Label;
            rows[2].TooltipDescription = "Items that meet the search and filters keep their value colour (green when colouring is off), and other items use the chosen style. The legend shows counts and percentages.";
            rows[2].Choose = canvas => OpenMenuPage(CanvasMenuKind.NoMatchStyle, canvas);
            rows.Add(new CanvasMenuRow("Show all dots", allDots, KeepMenuOpen(() => PanelOwner.SetShowAllDots(!PanelOwner.ShowAllDots)))
            {
                Section = true, Enabled = dots && mode != PanelPreviewMode.Off, TooltipTitle = "Show all dots",
                TooltipDescription = "Shows every dot with full text, even behind objects or overlapping. The preview limit still applies; many dots can slow the viewport."
            });
            rows.Add(new CanvasMenuRow("Preview limit", choose: canvas => OpenMenuPage(CanvasMenuKind.PreviewLimit, canvas))
            {
                Tail = PanelOwner.PreviewLimit.ToString("N0", CultureInfo.InvariantCulture) + "…", TooltipTitle = "Preview limit",
                TooltipDescription = "Most items previewed and labelled; higher limits can slow the viewport. All panels share a 4 GiB preview budget."
            });
            rows.Add(new CanvasMenuRow("Show item order", order, KeepMenuOpen(() => PanelOwner.SetShowItemOrder(!PanelOwner.ShowItemOrder)))
            {
                Section = true, TooltipTitle = "Show item order", TooltipText = order ? "On" : "Off", TooltipDescription = CanvasMenu.ItemOrderDescription
            });
            rows.Add(new CanvasMenuRow("Show values", values, canvas =>
            {
                if (ShowValuesHasSourceMenu) OpenMenuPage(CanvasMenuKind.ShowValues, canvas);
                else KeepMenuOpen(() => PanelOwner.SetShowValues(!PanelOwner.ShowValues))(canvas);
            })
            {
                Tail = !ShowValuesHasSourceMenu ? "" : (source == PanelLabelSource.Paired ? "F value" : source == PanelLabelSource.PairedAndData ? "F · D" :
                    source == PanelLabelSource.Data ? "D value" : "Off") + "…"
            });
            rows.Add(new CanvasMenuRow("Dot placement", choose: canvas => OpenMenuPage(CanvasMenuKind.DotPlacement, canvas))
            { Section = true, Enabled = dots, Tail = PanelPreviewValues.PlacementLabel(PanelOwner.DotPlacement) + "…" });
            rows.Add(new CanvasMenuRow("Colour by value", palette != PanelValuePalette.Off, canvas => OpenMenuPage(CanvasMenuKind.ValuePalette, canvas))
            { Tail = (_menu.CategoricalColours && palette != PanelValuePalette.Off ? "Categories" : PanelPreviewValues.PaletteLabel(palette)) + "…" });
            rows.Add(new CanvasMenuRow("Dot size", choose: canvas => OpenMenuPage(CanvasMenuKind.DotSize, canvas)) { Enabled = dots, Tail = PanelOwner.DotSize + "…" });
            rows.Add(new CanvasMenuRow("Hide dots behind objects", PanelOwner.HideOccludedDots && !allDots,
                KeepMenuOpen(() => PanelOwner.SetHideOccludedDots(!PanelOwner.HideOccludedDots)))
            {
                Enabled = dots && mode != PanelPreviewMode.Off && !allDots, TooltipTitle = "Hide dots behind objects",
                TooltipDescription = allDots ? "Off while Show all dots is on." :
                    "Dots whose point is hidden by geometry in this view aren't drawn, so nearby visible dots have room for text."
            });
            return rows;
        }

        private List<CanvasMenuRow> PreviewPage() =>
            new List<CanvasMenuRow> { new CanvasMenuRow("‹ Preview", choose: canvas => OpenMenuPage(CanvasMenuKind.Preview, canvas)) };

        // A sub-page of Preview: pick one value and return to Preview.
        private List<CanvasMenuRow> PreviewChoiceRows<T>(T current, Func<T, string> label, Action<T> set, bool section = false) where T : struct, Enum
        {
            var rows = PreviewPage();
            foreach (T value in Enum.GetValues(typeof(T)))
                rows.Add(new CanvasMenuRow(label(value), value.Equals(current), canvas => { set(value); OpenMenuPage(CanvasMenuKind.Preview, canvas); })
                { Section = section && rows.Count == 1 });
            return rows;
        }

        private List<CanvasMenuRow> PreviewLimitMenuRows()
        {
            var rows = PreviewPage();
            for (int i = 0; i < 3; i++)
            {
                int limit = PanelDotSettings.LimitAt(i);
                rows.Add(new CanvasMenuRow(limit.ToString("N0", CultureInfo.InvariantCulture) + " items", limit == PanelOwner.PreviewLimit,
                    canvas => { PanelOwner.SetPreviewLimit(limit); OpenMenuPage(CanvasMenuKind.Preview, canvas); }));
            }
            return rows;
        }

        private List<CanvasMenuRow> NoMatchStyleMenuRows()
        {
            var rows = PreviewPage();
            foreach (PanelNoMatchStyle style in Enum.GetValues(typeof(PanelNoMatchStyle)))
            {
                string label = style == PanelNoMatchStyle.Ghosted ? "No match ghosted" : "No match in " + style.ToString().ToLowerInvariant();
                rows.Add(new CanvasMenuRow(label, style == PanelOwner.NoMatchStyle, canvas => { PanelOwner.SetNoMatchStyle(style); _menu.Close(); canvas.Invalidate(); })
                {
                    Section = rows.Count == 1, TooltipTitle = label,
                    TooltipDescription = style == PanelNoMatchStyle.Red ? "Items that don't match draw red." :
                        style == PanelNoMatchStyle.Grey ? "Items that don't match draw grey and keep their dots." : "Items that don't match are see-through with no dots."
                });
            }
            return rows;
        }

        private List<CanvasMenuRow> ShowValuesMenuRows()
        {
            var source = PanelOwner.LabelSource;
            CanvasMenuRow Choice(string label, PanelLabelSource value) => new CanvasMenuRow(label, source == value,
                canvas => { PanelOwner.SetLabelSource(value); OpenMenuPage(CanvasMenuKind.Preview, canvas); }) { Section = value == PanelLabelSource.Off };
            var rows = PreviewPage();
            rows.Add(Choice("Off", PanelLabelSource.Off));
            rows.Add(Choice("D value", PanelLabelSource.Data));
            if (!_menu.GroupingChoices) return rows;
            rows.Add(PairedRow(Choice("F value", PanelLabelSource.Paired), PanelOwner.PairedUnavailableReason));
            rows.Add(PairedRow(Choice("F · D", PanelLabelSource.PairedAndData), PanelOwner.PairedUnavailableReason));
            return rows;
        }

        private List<CanvasMenuRow> ValuePaletteMenuRows()
        {
            var palette = PanelOwner.ActiveValuePalette;
            bool grouping = _menu.GroupingChoices;
            var rows = PreviewPage();
            if (grouping)
            {
                // The source changes which palettes apply, so the page opens again.
                Action<GH_Canvas> Source(bool paired) => canvas => { PanelOwner.SetColourByPaired(paired); _menu.Close(); OpenMenu(CanvasMenuKind.ValuePalette, canvas); };
                rows.Add(new CanvasMenuRow("Source · D value", !PanelOwner.ColourByPaired, Source(false)) { Section = true });
                rows.Add(PairedRow(new CanvasMenuRow("Source · F value", PanelOwner.ColourByPaired, Source(true)), PanelOwner.PairedUnavailableReason));
            }
            if (_menu.CategoricalColours)
            {
                rows.Add(new CanvasMenuRow(PanelPreviewValues.PaletteLabel(PanelValuePalette.Off), palette == PanelValuePalette.Off,
                    KeepMenuOpen(() => PanelOwner.SetPairedCategoriesEnabled(false))) { Section = true, StrongSection = grouping });
                rows.Add(new CanvasMenuRow("Categories", palette != PanelValuePalette.Off, KeepMenuOpen(() => PanelOwner.SetPairedCategoriesEnabled(true))));
                return rows;
            }
            foreach (PanelValuePalette value in Enum.GetValues(typeof(PanelValuePalette)))
                rows.Add(new CanvasMenuRow(PanelPreviewValues.PaletteLabel(value), palette == value, KeepMenuOpen(() => PanelOwner.SetValuePalette(value)))
                { Section = value == PanelValuePalette.Off, StrongSection = value == PanelValuePalette.Off && grouping, Swatch = value });
            rows.Add(new CanvasMenuRow("Reverse", PanelOwner.ReversePalette, KeepMenuOpen(() => PanelOwner.SetReversePalette(!PanelOwner.ReversePalette)))
            { Section = true, Enabled = palette != PanelValuePalette.Off });
            return rows;
        }

        // Stats stay open while picks change; only Turn off closes the menu.
        private List<CanvasMenuRow> BranchStatsMenuRows(PanelQueryOptions options)
        {
            bool grouping = _menu.GroupingChoices;
            var rows = new List<CanvasMenuRow> { new CanvasMenuRow("Turn off", choose: CloseMenuAnd(canvas => PanelOwner.SetBranchStats(false))) };
            Guid? key = options.CreateSet && !options.ShowsDataListLength ? options.GroupColumn : PanelOwner.StatsKey;
            var values = options.StatsColumn;
            if (grouping)
            {
                var inputs = AnalysisInputs().ToArray();
                if (options.CreateSet && key == Guid.Empty)
                    values = inputs.FirstOrDefault(input => input.Id != Guid.Empty && input.Available).Id;
                rows.Add(new CanvasMenuRow("Calculate stats on") { Section = true, Heading = true, Enabled = false });
                foreach (var input in inputs)
                    rows.Add(new CanvasMenuRow(input.Title, options.BranchStats && values == input.Id,
                        KeepMenuOpen(() => PanelOwner.SetAnalysis(true, null, input.Id, key))) { Enabled = input.Available });
                rows.Add(new CanvasMenuRow("Group by") { Section = true, Heading = true, Enabled = false });
                rows.Add(new CanvasMenuRow(_menu.Flattened ? "All items" : "Branch", options.BranchStats && !key.HasValue,
                    KeepMenuOpen(() => PanelOwner.SetAnalysis(true, null, values, null))));
                foreach (var input in inputs)
                    rows.Add(new CanvasMenuRow(input.Title + " value", options.BranchStats && key == input.Id,
                        KeepMenuOpen(() => PanelOwner.SetAnalysis(true, null, values, input.Id)))
                        { Enabled = input.Available && !options.ShowsDataListLength });
            }
            rows.Add(new CanvasMenuRow(grouping ? "Rows in this order" : "Rows per branch, in this order") { Section = true, Heading = true, Enabled = false });
            for (int bit = 0; bit < 8; bit++)
            {
                var stat = (PanelStatKinds)(1 << bit);
                rows.Add(new CanvasMenuRow(PanelBranchStats.Name(stat), (options.StatKinds & stat) != 0, canvas =>
                {
                    var picks = PanelOwner.StatKinds ^ stat;
                    if (picks == 0) ShowNotice(canvas, "Keep at least one stat, or use Turn off");
                    else PanelOwner.SetAnalysis(true, picks, values, key);
                    canvas.Invalidate();
                }) { Tail = bit == 6 ? "max − min" : bit == 7 ? "population" : "" });
            }
            if (!_menu.Flattened) rows.Add(new CanvasMenuRow("Flatten for stats across all branches") { Heading = true, Enabled = false });
            return rows;
        }

        private List<CanvasMenuRow> CreateSetMenuRows(PanelQueryOptions options)
        {
            Action<GH_Canvas> Set(bool on, Guid id) => CloseMenuAnd(canvas => PanelOwner.SetTreeTools(PanelOwner.TrimDepth, PanelOwner.FlattenTree,
                PanelOwner.ReverseTree, PanelOwner.SimplifyTree, on, PanelOwner.CleanTree, id != Guid.Empty, id));
            var rows = new List<CanvasMenuRow> { new CanvasMenuRow("Turn off", choose: Set(false, Guid.Empty)) };
            foreach (var input in AnalysisInputs())
                rows.Add(new CanvasMenuRow("Group by · " + input.Title + " value",
                    options.CreateSet && options.GroupColumn == input.Id, Set(true, input.Id))
                {
                    Section = input.Id == Guid.Empty,
                    Enabled = input.Available && (input.Id == Guid.Empty || !options.ShowsDataListLength)
                });
            return rows;
        }
    }
}
#pragma warning restore CA1416
