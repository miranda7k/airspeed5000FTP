using System;
using System.Collections.Generic;
using System.Globalization;
using MmIe.Core.Modelo;

namespace MmIe.Core.Lista
{
    public enum AlinhamentoDaColuna { Esquerda, Direita }

    /// <summary>Uma coluna da lista de assets.</summary>
    public sealed class ColunaDaLista
    {
        public ColunaDaLista(string chave, string titulo, int largura, AlinhamentoDaColuna alinhamento)
        {
            Chave = chave;
            Titulo = titulo;
            LarguraPadrao = largura;
            Alinhamento = alinhamento;
        }

        public string Chave { get; private set; }
        public string Titulo { get; private set; }
        public int LarguraPadrao { get; private set; }
        public AlinhamentoDaColuna Alinhamento { get; private set; }
    }

    /// <summary>Colunas da lista, formatação dos valores, comparação para ordenar e normalização da ordem salva.</summary>
    public static class ColunasDaLista
    {
        public const string FormatoDeData = "dd/MM/yyyy HH:mm";

        /// <summary>Todas as colunas, na ordem do export do Access, mais o Video ID.</summary>
        public static readonly IList<ColunaDaLista> Padrao = new List<ColunaDaLista>
        {
            new ColunaDaLista("Media Status", "Media Status", 90, AlinhamentoDaColuna.Esquerda),
            new ColunaDaLista("Type", "Type", 80, AlinhamentoDaColuna.Esquerda),
            new ColunaDaLista("Name", "Name", 260, AlinhamentoDaColuna.Esquerda),
            new ColunaDaLista("Tracks", "Tracks", 110, AlinhamentoDaColuna.Esquerda),
            new ColunaDaLista("Duration", "Duration", 90, AlinhamentoDaColuna.Direita),
            new ColunaDaLista("Workspace", "Workspace", 110, AlinhamentoDaColuna.Esquerda),
            new ColunaDaLista("Created By", "Created By", 100, AlinhamentoDaColuna.Esquerda),
            new ColunaDaLista("Media Size", "Media Size", 90, AlinhamentoDaColuna.Direita),
            new ColunaDaLista("Disk Label", "Disk Label", 100, AlinhamentoDaColuna.Esquerda),
            new ColunaDaLista("Tape", "Tape", 120, AlinhamentoDaColuna.Esquerda),
            new ColunaDaLista("Original Machine Name", "Original Machine Name", 120, AlinhamentoDaColuna.Esquerda),
            new ColunaDaLista("Path", "Path", 300, AlinhamentoDaColuna.Esquerda),
            new ColunaDaLista("Original Project", "Original Project", 120, AlinhamentoDaColuna.Esquerda),
            new ColunaDaLista("Original Bin", "Original Bin", 120, AlinhamentoDaColuna.Esquerda),
            new ColunaDaLista("Initial Checkin Date", "Initial Checkin Date", 120, AlinhamentoDaColuna.Esquerda),
            new ColunaDaLista("Creation Date", "Creation Date", 120, AlinhamentoDaColuna.Esquerda),
            new ColunaDaLista("Modified Date", "Modified Date", 120, AlinhamentoDaColuna.Esquerda),
            new ColunaDaLista("Current Video Resolution", "Current Video Resolution", 160, AlinhamentoDaColuna.Esquerda),
            new ColunaDaLista("Video ID", "MOS", 100, AlinhamentoDaColuna.Esquerda),
        };

        public static ColunaDaLista Achar(string chave)
        {
            foreach (var c in Padrao)
            {
                if (string.Equals(c.Chave, chave, StringComparison.OrdinalIgnoreCase)) return c;
            }
            return null;
        }

        /// <summary>Texto da célula para a coluna. Chave desconhecida devolve vazio.</summary>
        public static string ValorDe(Asset a, string chave)
        {
            if (a == null) return string.Empty;
            switch (chave)
            {
                case "Media Status": return Inicial(a.MediaStatus);
                case "Name": return a.Nome ?? string.Empty;
                case "Duration": return a.Duracao ?? string.Empty;
                case "Tracks": return a.Tracks ?? string.Empty;
                case "Workspace": return a.Workspace ?? string.Empty;
                case "Creation Date": return Data(a.CriadoEm);
                case "Modified Date": return Data(a.ModificadoEm);
                case "Video ID": return a.VideoId ?? string.Empty;
                case "Created By": return a.CriadoPor ?? string.Empty;
                case "Type": return a.TipoBruto ?? (a.Tipo == TipoAsset.Pasta ? "folder" : string.Empty);
                case "Path": return a.Caminho ?? string.Empty;
                case "Initial Checkin Date": return Data(Leitura.Data(a.Atributo(chave)));
                default: return Achar(chave) == null ? string.Empty : (a.Atributo(chave) ?? string.Empty);
            }
        }

        static string Inicial(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            return char.ToUpper(s[0], CultureInfo.InvariantCulture) + s.Substring(1);
        }

        static string Data(DateTime? d)
        {
            return d.HasValue ? d.Value.ToString(FormatoDeData, CultureInfo.InvariantCulture) : string.Empty;
        }

        /// <summary>Compara dois assets pela coluna; desc inverte.</summary>
        public static int Comparar(Asset a, Asset b, string chave, bool desc)
        {
            int r;
            switch (chave)
            {
                case "Creation Date":
                    r = Nullable.Compare(a == null ? null : a.CriadoEm, b == null ? null : b.CriadoEm);
                    break;
                case "Modified Date":
                    r = Nullable.Compare(a == null ? null : a.ModificadoEm, b == null ? null : b.ModificadoEm);
                    break;
                case "Duration":
                    r = TcComoNumero(a == null ? null : a.Duracao).CompareTo(TcComoNumero(b == null ? null : b.Duracao));
                    break;
                default:
                    r = string.Compare(ValorDe(a, chave), ValorDe(b, chave), StringComparison.OrdinalIgnoreCase);
                    break;
            }
            return desc ? -r : r;
        }

        public static IComparer<Asset> Comparador(string chave, bool desc)
        {
            return new ComparadorDeAssets(chave, desc);
        }

        sealed class ComparadorDeAssets : IComparer<Asset>
        {
            readonly string _chave;
            readonly bool _desc;
            public ComparadorDeAssets(string chave, bool desc) { _chave = chave; _desc = desc; }
            public int Compare(Asset x, Asset y) { return ColunasDaLista.Comparar(x, y, _chave, _desc); }
        }

        /// <summary>"HH:MM:SS;FF" (ou ':' no lugar de ';') como número comparável, sem depender da taxa. Vazio ou ruim vale -1.</summary>
        static long TcComoNumero(string tc)
        {
            if (string.IsNullOrEmpty(tc)) return -1;
            var partes = tc.Split(':', ';', '.');
            if (partes.Length != 4) return -1;
            long total = 0;
            for (int i = 0; i < 3; i++)
            {
                long v;
                if (!long.TryParse(partes[i], NumberStyles.None, CultureInfo.InvariantCulture, out v)) return -1;
                total = total * 60 + v;
            }
            long f;
            if (!long.TryParse(partes[3], NumberStyles.None, CultureInfo.InvariantCulture, out f)) return -1;
            return total * 1000 + f;
        }

        /// <summary>Colunas visíveis salvas: só as conhecidas, sem repetir; vazio ou nulo = todas. Name sempre aparece.</summary>
        public static IList<string> NormalizarVisiveis(IEnumerable<string> salvas)
        {
            var r = new List<string>();
            if (salvas != null)
            {
                foreach (var nome in salvas)
                {
                    var col = Achar(nome);
                    if (col != null && !r.Contains(col.Chave)) r.Add(col.Chave);
                }
            }
            if (r.Count == 0) foreach (var c in Padrao) r.Add(c.Chave);
            if (!r.Contains("Name")) r.Add("Name");
            return r;
        }

        /// <summary>Ordem salva (pode faltar coluna, ter repetida ou desconhecida) vira ordem válida: conhecidas na ordem salva, depois as que faltam na ordem padrão.</summary>
        public static IList<string> Normalizar(IEnumerable<string> ordemSalva)
        {
            var resultado = new List<string>();
            if (ordemSalva != null)
            {
                foreach (var nome in ordemSalva)
                {
                    var col = Achar(nome);
                    if (col != null && !resultado.Contains(col.Chave)) resultado.Add(col.Chave);
                }
            }
            foreach (var c in Padrao)
            {
                if (!resultado.Contains(c.Chave)) resultado.Add(c.Chave);
            }
            return resultado;
        }
    }
}
