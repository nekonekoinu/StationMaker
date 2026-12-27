using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace StationStudio
{
    /// <summary>A small reader for JSON files, with // comments. Gives Dictionary, List, string, double, bool or null.</summary>
    public sealed class Json
    {
        readonly string _s; int _i;
        Json(string s) { _s = s; }

        public static object Read(string text)
        {
            var j = new Json(text.TrimStart('\uFEFF')); object v = j.Value(0); j.Space(); if (j._i < j._s.Length) throw j.Wrong("something after the end"); return v;
        }

        InvalidDataException Wrong(string what) { int line = 1; for (int k = 0; k < _i && k < _s.Length; k++) if (_s[k] == '\n') line++; return new InvalidDataException($"line {line}: {what}"); }

        void Space()
        {
            while (_i < _s.Length)
            {
                if (char.IsWhiteSpace(_s[_i])) _i++;
                else if (_s[_i] == '/' && _i + 1 < _s.Length && _s[_i + 1] == '/') while (_i < _s.Length && _s[_i] != '\n') _i++;
                else break;
            }
        }

        char Next() { Space(); if (_i >= _s.Length) throw Wrong("the file ends too early"); return _s[_i]; }
        void Expect(char c) { if (Next() != c) throw Wrong($"'{c}' expected, found '{_s[_i]}'"); _i++; }

        object Value(int depth)
        {
            if (depth > 30) throw Wrong("too deep");
            char c = Next();
            if (c == '{')
            {
                _i++; var d = new Dictionary<string, object>(); if (Next() == '}') { _i++; return d; }
                while (true)
                {
                    if (Next() != '"') throw Wrong("a name in quotation marks expected");
                    string key = Text(); Expect(':'); if (d.ContainsKey(key)) throw Wrong($"\"{key}\" is there twice"); d.Add(key, Value(depth + 1));
                    if (Next() == ',') { _i++; if (Next() == '}') { _i++; return d; } continue; }
                    Expect('}'); return d;
                }
            }
            if (c == '[')
            {
                _i++; var l = new List<object>(); if (Next() == ']') { _i++; return l; }
                while (true)
                {
                    l.Add(Value(depth + 1)); if (Next() == ',') { _i++; if (Next() == ']') { _i++; return l; } continue; }
                    Expect(']'); return l;
                }
            }
            if (c == '"') return Text();
            int from = _i; while (_i < _s.Length && (char.IsLetterOrDigit(_s[_i]) || _s[_i] == '-' || _s[_i] == '+' || _s[_i] == '.')) _i++;
            string w = _s.Substring(from, _i - from);
            if (w == "true") return true; if (w == "false") return false; if (w == "null") return null;
            if (double.TryParse(w, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && !double.IsNaN(v) && !double.IsInfinity(v)) return v;
            _i = from; throw Wrong($"not understood: {(w.Length > 0 ? w : c.ToString())}");
        }

        string Text()
        {
            _i++; var b = new StringBuilder();
            while (true)
            {
                if (_i >= _s.Length || _s[_i] == '\n') throw Wrong("a text without its closing quotation mark");
                char c = _s[_i++]; if (c == '"') return b.ToString(); if (c != '\\') { b.Append(c); continue; }
                if (_i >= _s.Length) throw Wrong("a text without its closing quotation mark");
                c = _s[_i++];
                switch (c)
                {
                    case '"': case '\\': case '/': b.Append(c); break;
                    case 'n': b.Append('\n'); break; case 't': b.Append('\t'); break; case 'r': case 'b': case 'f': break;
                    case 'u': if (_i + 4 > _s.Length || !ushort.TryParse(_s.Substring(_i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ushort u)) throw Wrong("\\u needs four digits"); b.Append((char)u); _i += 4; break;
                    default: throw Wrong($"\\{c} is not known");
                }
            }
        }
    }
}
