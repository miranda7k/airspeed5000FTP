using System.Text;

namespace MmIe.Core.Tempo
{
    /// <summary>
    /// Máscara do IN/OUT em hh:mm:ss (sem quadros). O analista digita só os números,
    /// os ':' aparecem sozinhos, e digitar no meio sobrescreve dali para a frente.
    /// </summary>
    public static class MascaraDeTc
    {
        public const string Dica = "hh:mm:ss";
        public const int MaximoDeDigitos = 6;
        public const int Tamanho = 8; // "hh:mm:ss"

        /// <summary>"0100" → "01:00"; "010010" → "01:00:10". Ignora o que não for dígito; no máximo 6 dígitos.</summary>
        /// <summary>"01:00:10;12" → "01:00:10": o que a tela mostra ("não interessa o frame").
        /// Texto que não é TC volta como veio.</summary>
        public static string SemQuadro(string tc)
        {
            if (string.IsNullOrEmpty(tc)) return tc;
            // Qualquer separador (01:00:10;12, 01;00;10;12, 01.00.10.12); a tela sai sempre com ":".
            var m = System.Text.RegularExpressions.Regex.Match(tc.Trim(), @"^(\d{1,2})[:;.,](\d{2})[:;.,](\d{2})(?:[:;.,]\d{2,3})?$");
            return m.Success ? m.Groups[1].Value.PadLeft(2, '0') + ":" + m.Groups[2].Value + ":" + m.Groups[3].Value : tc;
        }

        public static string Formatar(string texto)
        {
            var digitos = new StringBuilder();
            foreach (var c in texto ?? string.Empty)
            {
                if (c >= '0' && c <= '9' && digitos.Length < MaximoDeDigitos) digitos.Append(c);
            }
            var r = new StringBuilder();
            for (int i = 0; i < digitos.Length; i++)
            {
                if (i > 0 && i % 2 == 0) r.Append(':');
                r.Append(digitos[i]);
            }
            return r.ToString();
        }

        /// <summary>Quantos dígitos há antes da posição do cursor.</summary>
        public static int DigitosAntes(string texto, int posicao)
        {
            int n = 0;
            for (int i = 0; i < posicao && i < (texto ?? string.Empty).Length; i++) if (char.IsDigit(texto[i])) n++;
            return n;
        }

        /// <summary>Posição do cursor logo depois do n-ésimo dígito do texto formatado.</summary>
        public static int PosicaoDepoisDe(string formatado, int digitos)
        {
            if (digitos <= 0) return 0;
            int n = 0;
            for (int i = 0; i < formatado.Length; i++)
            {
                if (char.IsDigit(formatado[i]) && ++n == digitos) return i + 1;
            }
            return formatado.Length;
        }

        /// <summary>
        /// Digita um número com o cursor em posicao: no meio, sobrescreve o dígito seguinte (pulando o ':');
        /// no fim, acrescenta. Devolve o texto novo e onde o cursor fica.
        /// </summary>
        public static string Digitar(string texto, int posicao, char digito, out int novaPosicao)
        {
            texto = Formatar(texto);
            if (posicao < 0) posicao = 0;
            if (posicao < texto.Length)
            {
                if (texto[posicao] == ':') posicao++;
                var sb = new StringBuilder(texto);
                sb[posicao] = digito;
                novaPosicao = posicao + 1;
                if (novaPosicao < sb.Length && sb[novaPosicao] == ':') novaPosicao++;
                return sb.ToString();
            }
            var novo = Formatar(texto + digito);
            novaPosicao = novo.Length;
            return novo;
        }
    }
}
