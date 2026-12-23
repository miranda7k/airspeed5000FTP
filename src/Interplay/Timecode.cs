using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace MmIe.Core.Tempo
{
    /// <summary>
    /// Timecode imutável. O número de quadros é a verdade; hh:mm:ss:ff é só a forma de mostrar.
    /// Não há wrap na meia-noite: horas passam de 23 sem problema.
    /// </summary>
    public sealed class Timecode
    {
        public readonly long Quadros;
        public readonly bool DropFrame;
        public readonly TaxaDeQuadros Taxa;

        private static readonly Regex Separado = new Regex(@"^([0-9]{1,2})[:;.,]([0-9]{1,2})[:;.,]([0-9]{1,2})([:;.,])([0-9]{1,2})$");
        private static readonly Regex SoDigitos = new Regex(@"^[0-9]{1,8}$");

        private Timecode(long quadros, TaxaDeQuadros taxa, bool dropFrame)
        {
            Quadros = quadros;
            Taxa = taxa;
            DropFrame = dropFrame;
        }

        /// <summary>Tempo real em segundos (Quadros / taxa).</summary>
        public double Segundos
        {
            get { return Quadros / Taxa.PorSegundo; }
        }

        public Timecode Mais(long quadros)
        {
            return DeQuadros(Quadros + quadros, Taxa, DropFrame);
        }

        /// <summary>
        /// Aceita hh:mm:ss:ff, hh:mm:ss;ff, hh:mm:ss.ff, hh:mm:ss,ff e só dígitos (1 a 8, completa com zeros à esquerda: hhmmssff).
        /// ';' em qualquer posição força drop frame (se a taxa permitir; o guia da Avid usa ';' em todas); os outros usam dropFramePadrao. Fora de 29,97/59,94, DF é sempre false.
        /// Lança FormatException com mensagem em português. Em DF, ff 00 e 01 (0 a 3 em 59,94) não existem no minuto que não é múltiplo de 10: é erro.
        /// </summary>
        public static Timecode Analisar(string texto, TaxaDeQuadros taxa, bool dropFramePadrao)
        {
            Timecode tc;
            string erro = Tentar(texto, taxa, dropFramePadrao, false, out tc);
            if (erro != null) throw new FormatException(erro);
            return tc;
        }

        public static bool TentarAnalisar(string texto, TaxaDeQuadros taxa, bool dropFramePadrao, out Timecode tc)
        {
            return Tentar(texto, taxa, dropFramePadrao, false, out tc) == null;
        }

        /// <summary>
        /// Como Analisar, mas ignora o separador digitado: vale o modo dado (para IN/OUT digitados pelo usuário,
        /// que não podem mudar o modo do asset). Em DF, quadro que não existe no minuto é erro com mensagem clara.
        /// </summary>
        public static Timecode AnalisarNoModo(string texto, TaxaDeQuadros taxa, bool dropFrame)
        {
            Timecode tc;
            string erro = Tentar(texto, taxa, dropFrame, true, out tc);
            if (erro != null) throw new FormatException(erro);
            return tc;
        }

        public static bool TentarAnalisarNoModo(string texto, TaxaDeQuadros taxa, bool dropFrame, out Timecode tc)
        {
            return Tentar(texto, taxa, dropFrame, true, out tc) == null;
        }

        private static string Tentar(string texto, TaxaDeQuadros taxa, bool dropFramePadrao, bool ignorarSeparador, out Timecode tc)
        {
            tc = null;
            if (taxa == null) return "Taxa de quadros não informada.";
            string t = texto == null ? "" : texto.Trim();
            if (t.Length == 0) return "O timecode está vazio.";

            int h, m, s, f;
            bool df = dropFramePadrao;
            Match mt = Separado.Match(t);
            if (mt.Success)
            {
                h = int.Parse(mt.Groups[1].Value, CultureInfo.InvariantCulture);
                m = int.Parse(mt.Groups[2].Value, CultureInfo.InvariantCulture);
                s = int.Parse(mt.Groups[3].Value, CultureInfo.InvariantCulture);
                f = int.Parse(mt.Groups[5].Value, CultureInfo.InvariantCulture);
                if (!ignorarSeparador && t.IndexOf(';') >= 0) df = true;
            }
            else if (SoDigitos.IsMatch(t))
            {
                string d = t.PadLeft(8, '0');
                h = int.Parse(d.Substring(0, 2), CultureInfo.InvariantCulture);
                m = int.Parse(d.Substring(2, 2), CultureInfo.InvariantCulture);
                s = int.Parse(d.Substring(4, 2), CultureInfo.InvariantCulture);
                f = int.Parse(d.Substring(6, 2), CultureInfo.InvariantCulture);
            }
            else
            {
                return "Timecode inválido: \"" + t + "\". Use hh:mm:ss:ff.";
            }

            if (!taxa.AceitaDropFrame) df = false;
            if (m > 59) return "Timecode inválido: \"" + t + "\" (minutos acima de 59).";
            if (s > 59) return "Timecode inválido: \"" + t + "\" (segundos acima de 59).";
            if (f >= taxa.QuadrosNominais)
                return "Timecode inválido: \"" + t + "\" (quadros acima de " + (taxa.QuadrosNominais - 1) + ").";

            long minutosTotais = h * 60L + m;
            long q = (minutosTotais * 60 + s) * taxa.QuadrosNominais + f;
            if (df)
            {
                int pulo = taxa.QuadrosPulados;
                if (s == 0 && f < pulo && m % 10 != 0)
                    return "Em drop frame o quadro " + f.ToString("00", CultureInfo.InvariantCulture) + " não existe no minuto "
                        + m.ToString("00", CultureInfo.InvariantCulture) + " (\"" + t + "\"); use ;" + pulo.ToString("00", CultureInfo.InvariantCulture) + ".";
                q -= pulo * (minutosTotais - minutosTotais / 10);
            }
            tc = new Timecode(q, taxa, df);
            return null;
        }

        /// <summary>
        /// Duração de um asset do Interplay, em quadros, no modo do start.
        /// Prefere End − Start (os dois são TCs de verdade). Sem End, lê Duration no modo do asset;
        /// se Duration for uma contagem que não existe como TC drop frame (ex.: "00:01:00;00"), lê como não drop.
        /// </summary>
        public static Timecode DuracaoDoAsset(Timecode start, string duration, string end)
        {
            if (start == null) throw new ArgumentNullException("start");
            Timecode fim;
            if (!string.IsNullOrEmpty(end) && TentarAnalisar(end, start.Taxa, start.DropFrame, out fim) && fim.Quadros >= start.Quadros)
            {
                return new Timecode(fim.Quadros - start.Quadros, start.Taxa, start.DropFrame);
            }
            Timecode dur;
            if (TentarAnalisar(duration, start.Taxa, start.DropFrame, out dur)
                || (duration != null && TentarAnalisar(duration.Replace(';', ':'), start.Taxa, false, out dur)))
            {
                return new Timecode(dur.Quadros, start.Taxa, start.DropFrame);
            }
            throw new FormatException("Duração do material ilegível: \"" + duration + "\".");
        }

        /// <summary>Inverso exato de Analisar.</summary>
        public static Timecode DeQuadros(long quadros, TaxaDeQuadros taxa, bool dropFrame)
        {
            if (taxa == null) throw new ArgumentNullException("taxa");
            if (quadros < 0) throw new ArgumentOutOfRangeException("quadros", "O timecode não pode ser negativo.");
            bool df = dropFrame && taxa.AceitaDropFrame;
            return new Timecode(quadros, taxa, df);
        }

        public override string ToString()
        {
            int nom = Taxa.QuadrosNominais;
            long q = Quadros;
            if (DropFrame)
            {
                int pulo = Taxa.QuadrosPulados;
                long porMinuto = nom * 60L - pulo;
                long por10 = nom * 600L - 9 * pulo;
                long dez = q / por10;
                long resto = q % por10;
                q += 9 * pulo * dez;
                if (resto >= pulo) q += pulo * ((resto - pulo) / porMinuto);
            }
            long ff = q % nom;
            long totalS = q / nom;
            long ss = totalS % 60;
            long mm = (totalS / 60) % 60;
            long hh = totalS / 3600;
            return string.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00}:{2:00}{3}{4:00}",
                hh, mm, ss, DropFrame ? ";" : ":", ff);
        }

        public override bool Equals(object obj)
        {
            Timecode o = obj as Timecode;
            return o != null && o.Quadros == Quadros && o.DropFrame == DropFrame;
        }

        public override int GetHashCode()
        {
            return Quadros.GetHashCode() ^ (DropFrame ? 1 : 0);
        }
    }
}
