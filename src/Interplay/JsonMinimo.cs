using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace MmIe.Core.Interplay
{
    /// <summary>Leitor mínimo de JSON: objeto vira Dictionary, lista vira List, texto vira string, o resto vira string crua.</summary>
    internal sealed class JsonMinimo
    {
        readonly string _t;
        int _i;

        JsonMinimo(string texto) { _t = texto; }

        public static object Ler(string texto)
        {
            var p = new JsonMinimo(texto);
            var v = p.Valor();
            p.Espaco();
            if (p._i != p._t.Length) throw new FormatException("JSON com texto sobrando na posição " + p._i);
            return v;
        }

        void Espaco()
        {
            while (_i < _t.Length && char.IsWhiteSpace(_t[_i])) _i++;
        }

        object Valor()
        {
            Espaco();
            if (_i >= _t.Length) throw new FormatException("JSON incompleto");
            var c = _t[_i];
            if (c == '{') return Objeto();
            if (c == '[') return Lista();
            if (c == '"') return Texto();
            var ini = _i;
            while (_i < _t.Length && ",}] \t\r\n".IndexOf(_t[_i]) < 0) _i++;
            return _t.Substring(ini, _i - ini);
        }

        Dictionary<string, object> Objeto()
        {
            var d = new Dictionary<string, object>();
            _i++;
            Espaco();
            if (_i < _t.Length && _t[_i] == '}') { _i++; return d; }
            while (true)
            {
                Espaco();
                var chave = Texto();
                Espaco();
                Esperar(':');
                d[chave] = Valor();
                Espaco();
                if (_i < _t.Length && _t[_i] == ',') { _i++; continue; }
                Esperar('}');
                return d;
            }
        }

        List<object> Lista()
        {
            var l = new List<object>();
            _i++;
            Espaco();
            if (_i < _t.Length && _t[_i] == ']') { _i++; return l; }
            while (true)
            {
                l.Add(Valor());
                Espaco();
                if (_i < _t.Length && _t[_i] == ',') { _i++; continue; }
                Esperar(']');
                return l;
            }
        }

        void Esperar(char c)
        {
            if (_i >= _t.Length || _t[_i] != c) throw new FormatException("JSON: esperado '" + c + "' na posição " + _i);
            _i++;
        }

        string Texto()
        {
            Esperar('"');
            var sb = new StringBuilder();
            while (_i < _t.Length && _t[_i] != '"')
            {
                var c = _t[_i++];
                if (c != '\\') { sb.Append(c); continue; }
                if (_i >= _t.Length) throw new FormatException("JSON: escape truncado");
                var e = _t[_i++];
                switch (e)
                {
                    case 'n': sb.Append('\n'); break;
                    case 't': sb.Append('\t'); break;
                    case 'r': sb.Append('\r'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'u':
                        if (_i + 4 > _t.Length) throw new FormatException("JSON: escape \\u truncado");
                        sb.Append((char)int.Parse(_t.Substring(_i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                        _i += 4;
                        break;
                    default: sb.Append(e); break;
                }
            }
            Esperar('"');
            return sb.ToString();
        }
    }
}
