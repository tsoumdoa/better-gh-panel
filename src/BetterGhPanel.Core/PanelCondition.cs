using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace BetterGhPanel.Core
{
    // Parse a small, bounded predicate language once per scan. No scripting or live GH objects.
    internal sealed class PanelCondition
    {
        internal readonly struct Input
        {
            internal readonly PanelPairedQuerySource Source;
            internal readonly PanelFormula? Formula;
            internal Input(PanelPairedQuerySource source, PanelFormula? formula)
            { Source = source; Formula = formula; }
        }

        private readonly struct Value
        {
            internal readonly double? Number;
            internal readonly string? Text;
            internal readonly bool? Boolean;
            internal Value(double number) { Number = number; Text = null; Boolean = null; }
            internal Value(string text) { Number = null; Text = text; Boolean = null; }
            internal Value(bool flag) { Number = null; Text = null; Boolean = flag; }
        }

        private readonly struct Row
        {
            private readonly PanelSnapshot _data;
            private readonly PanelQueryOptions _options;
            private readonly int _position;
            private readonly PanelGeometryInfo? _measured;
            internal Row(PanelSnapshot data, PanelQueryOptions options, int position, PanelGeometryInfo? measured)
            { _data = data; _options = options; _position = position; _measured = measured; }

            internal Value Read(string symbol)
            {
                var row = _data.Rows[_position];
                var geometry = _measured ?? row.GeometryInfo;
                var formula = _options.Formula;
                if (symbol != "D")
                {
                    if (_options.ConditionInputs == null || !_options.ConditionInputs.TryGetValue(symbol, out var input) ||
                        input.Source.RowAt(_position) is not PanelRow partner) return default;
                    row = partner;
                    geometry = input.Source.GeometryAt(_position) ?? row.GeometryInfo;
                    formula = input.Formula;
                }
                if (!row.IsValid || row.IsNull) return default;
                if (row.Properties.TryGetValue(PanelSearchMode.BooleanValue, out var flag) && flag != null)
                    return new Value(flag.Number != 0);
                double number;
                if (row.NumericValue.HasValue && row.RawNumericValue is double scalar)
                    number = symbol == "D" ? scalar : PanelUnits.Convert(scalar, _data.UnitConversion);
                else if (geometry?.Value is double metric && metric >= 0 && geometry.MetricName.Length > 0)
                    number = PanelUnits.ConvertGeometry(metric, geometry.Power, geometry.Units, _data.UnitConversion);
                else return row.StringValue is string text ? new Value(text) : default;
                number = PanelUnits.Transform(number, PanelUnitConversion.None, _options.RoundUpFactor, _options.DecimalPlaces, formula);
                return double.IsInfinity(number) || double.IsNaN(number) ? default : new Value(number);
            }
        }

        private static readonly Regex Token = new Regex(
            @"\G\s*(C[1-9][0-9]*|TRUE|FALSE|D|F|AND|OR|&&|\|\||<=|>=|!=|==|[()=<>]|[+-]?(?:[0-9]+(?:\.[0-9]*)?|\.[0-9]+)(?:[eE][+-]?[0-9]+)?|""(?:[^""]|"""")*"")",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private readonly List<string> _tokens = new List<string>();
        private int _index;
        private readonly Func<Row, bool> _predicate;
        internal HashSet<string> Symbols { get; } = new HashSet<string>();
        internal bool Matches(PanelSnapshot data, PanelQueryOptions options, int position, PanelGeometryInfo? measured) =>
            _predicate(new Row(data, options, position, measured));

        internal static PanelCondition Parse(string expression) => new PanelCondition(expression.Trim());
        private static ArgumentException Syntax() => new ArgumentException("Use comparisons such as C1 > F AND (D <= 5 OR C2 = \"A\").");
        private PanelCondition(string expression)
        {
            if (expression.Length > 4096) throw Syntax();
            for (int offset = 0; offset < expression.Length;)
            {
                var match = Token.Match(expression, offset);
                if (!match.Success || _tokens.Count >= 256) throw Syntax();
                string token = match.Groups[1].Value;
                _tokens.Add(token[0] == '"' ? token : token.ToUpperInvariant());
                offset += match.Length;
            }
            _predicate = Or(0);
            if (_index != _tokens.Count || Symbols.Count == 0) throw Syntax();
        }

        private string Next() => _index < _tokens.Count ? _tokens[_index++] : throw Syntax();
        private bool Take(string token)
        {
            if (_index >= _tokens.Count || _tokens[_index] != token) return false;
            _index++;
            return true;
        }
        private Func<Row, bool> Or(int depth)
        {
            var predicate = And(depth);
            while (Take("OR") || Take("||"))
            {
                var left = predicate;
                var right = And(depth);
                predicate = row => left(row) || right(row);
            }
            return predicate;
        }
        private Func<Row, bool> And(int depth)
        {
            var predicate = Comparison(depth);
            while (Take("AND") || Take("&&"))
            {
                var left = predicate;
                var right = Comparison(depth);
                predicate = row => left(row) && right(row);
            }
            return predicate;
        }
        private Func<Row, bool> Comparison(int depth)
        {
            if (depth > 24) throw Syntax();
            if (Take("("))
            {
                var inner = Or(depth + 1);
                if (!Take(")")) throw Syntax();
                return inner;
            }
            var left = Operand();
            string op = Next();
            if (op is not ("=" or "==" or "!=" or ">" or "<" or ">=" or "<=")) throw Syntax();
            var right = Operand();
            return row =>
            {
                var a = left(row);
                var b = right(row);
                int order;
                if (a.Number.HasValue && b.Number.HasValue) order = a.Number.Value.CompareTo(b.Number.Value);
                else if (a.Boolean.HasValue && b.Boolean.HasValue) order = a.Boolean.Value.CompareTo(b.Boolean.Value);
                else if (a.Text != null && b.Text != null) order = string.CompareOrdinal(a.Text, b.Text);
                else return false;
                return op switch
                {
                    "=" or "==" => order == 0, "!=" => order != 0, ">" => order > 0,
                    "<" => order < 0, ">=" => order >= 0, _ => order <= 0
                };
            };
        }
        private Func<Row, Value> Operand()
        {
            string token = Next();
            if (token == "TRUE" || token == "FALSE") return _ => new Value(token == "TRUE");
            if (token == "D" || token == "F" || token[0] == 'C')
            {
                Symbols.Add(token);
                return row => row.Read(token);
            }
            if (token[0] == '"')
            {
                var text = new Value(token.Substring(1, token.Length - 2).Replace("\"\"", "\""));
                return _ => text;
            }
            if (!double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out double n) ||
                double.IsNaN(n) || double.IsInfinity(n)) throw Syntax();
            return _ => new Value(n);
        }
    }
}
