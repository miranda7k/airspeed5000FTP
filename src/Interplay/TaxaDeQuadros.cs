using System;
using System.Globalization;

namespace MmIe.Core.Tempo
{
    /// <summary>Taxa de quadros de um vídeo (ex.: 30000/1001 = 29,97).</summary>
    public sealed class TaxaDeQuadros
    {
        public int Numerador, Denominador;
        /// <summary>Quadros por segundo usados para contar o TC (30 para 29,97; 60 para 59,94).</summary>
        public int QuadrosNominais;
        public double PorSegundo;

        public TaxaDeQuadros(int numerador, int denominador, int quadrosNominais)
        {
            Numerador = numerador;
            Denominador = denominador;
            QuadrosNominais = quadrosNominais;
            PorSegundo = (double)numerador / denominador;
        }

        /// <summary>Só 29,97 e 59,94 têm drop frame.</summary>
        public bool AceitaDropFrame
        {
            get { return Denominador == 1001 && (QuadrosNominais == 30 || QuadrosNominais == 60); }
        }

        /// <summary>Quadros pulados por minuto em drop frame (2 em 29,97; 4 em 59,94).</summary>
        public int QuadrosPulados
        {
            get { return QuadrosNominais / 30 * 2; }
        }

        /// <summary>"29.97" → 30000/1001; "25.00" → 25; vazio/null → 29,97. Aceita vírgula ou ponto.</summary>
        public static TaxaDeQuadros DeCfps(string cfps)
        {
            if (cfps == null || cfps.Trim().Length == 0) return new TaxaDeQuadros(30000, 1001, 30);
            double v;
            string t = cfps.Trim().Replace(',', '.');
            if (!double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out v))
                throw new FormatException("Taxa de quadros inválida: \"" + cfps + "\".");
            if (Perto(v, 23.976)) return new TaxaDeQuadros(24000, 1001, 24);
            if (Perto(v, 24)) return new TaxaDeQuadros(24, 1, 24);
            if (Perto(v, 25)) return new TaxaDeQuadros(25, 1, 25);
            if (Perto(v, 29.97)) return new TaxaDeQuadros(30000, 1001, 30);
            if (Perto(v, 30)) return new TaxaDeQuadros(30, 1, 30);
            if (Perto(v, 50)) return new TaxaDeQuadros(50, 1, 50);
            if (Perto(v, 59.94)) return new TaxaDeQuadros(60000, 1001, 60);
            if (Perto(v, 60)) return new TaxaDeQuadros(60, 1, 60);
            throw new FormatException("Taxa de quadros não suportada: \"" + cfps + "\".");
        }

        private static bool Perto(double a, double b) { return Math.Abs(a - b) < 0.005; }

        public override string ToString()
        {
            return PorSegundo.ToString("0.###", CultureInfo.InvariantCulture);
        }
    }
}
