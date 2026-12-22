using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;

namespace MmIe.Core.Modelo
{
    /// <summary>Um item do Interplay: pasta, master clip, sequência ou outro.</summary>
    public sealed class Asset
    {
        public string Uri;            // InterplayURI como veio (pasta: caminho; Avid: ?mobid=)
        public string Nome;           // USER:Display Name
        public TipoAsset Tipo;
        public string MediaStatus;    // "online", "offline", "partial"... minúsculas
        public bool Online { get { return MediaStatus == "online"; } }
        public string Duracao;        // TC como veio, ex. "00:01:30;00"
        public string Start;          // TC inicial, ex. "01:00:00;00"
        public string Tracks;         // "V1 A1-4 TC1"
        public string Cfps;           // "29.97"
        public DateTime? CriadoEm;
        public DateTime? ModificadoEm;
        public string CriadoPor;      // "Created By"
        public string VideoId;        // USER:Video ID
        public string MobId;          // SYSTEM:MOB ID
        public string Caminho;        // SYSTEM:Path ou DbPath
        public string Workspace = string.Empty; // atributo Workspace do Interplay; sem ele, o resolvedor tira do caminho do MXF
        public string TipoBruto;
        public string Servidor;       // de qual servidor veio
        public IDictionary<string, string> Atributos = new Dictionary<string, string>();

        /// <summary>Lê um AssetDescription (namespace-agnóstico).</summary>
        public static Asset DeXml(XElement assetDescription)
        {
            if (assetDescription == null) throw new ArgumentNullException("assetDescription");

            var atributos = new Dictionary<string, string>();
            foreach (var attr in Leitura.Filhos(assetDescription, "Attributes").SelectMany(a => Leitura.Filhos(a, "Attribute")))
            {
                var nome = (string)attr.Attribute("Name");
                if (string.IsNullOrEmpty(nome)) continue;
                var grupo = (string)attr.Attribute("Group") ?? string.Empty;
                atributos[grupo + ":" + nome] = attr.Value;
            }

            var tipo = Leitura.Valor(atributos, "Type") ?? Leitura.Valor(atributos, "Asset Type");
            var uri = Leitura.FilhoTexto(assetDescription, "InterplayURI");
            var tipoAsset = TipoDe(tipo);
            // O Interplay real manda "project" (ou nada) como Type de pasta. Pasta é endereçada pelo caminho;
            // material, por ?mobid= (guia 3.1.3). Nem master clip nem sequence, sem mobid e sem MOB ID: pasta.
            if (tipoAsset == TipoAsset.Outro && uri != null
                && uri.IndexOf("?mobid=", StringComparison.OrdinalIgnoreCase) < 0
                && string.IsNullOrEmpty(Leitura.Valor(atributos, "MOB ID")))
                tipoAsset = TipoAsset.Pasta;
            return new Asset
            {
                Uri = uri,
                Nome = Leitura.Valor(atributos, "Display Name"),
                Tipo = tipoAsset,
                MediaStatus = Minusculas(Leitura.Valor(atributos, "Media Status") ?? Leitura.Valor(atributos, "Status")),
                Duracao = Leitura.Valor(atributos, "Duration"),
                Start = Leitura.Valor(atributos, "Start"),
                Tracks = Leitura.Valor(atributos, "Tracks"),
                Cfps = Leitura.Valor(atributos, "CFPS"),
                CriadoEm = Leitura.Data(Leitura.Valor(atributos, "Creation Date")),
                // Pasta usa "Modification Date"; o resto usa "Modified Date".
                ModificadoEm = Leitura.Data(Leitura.Valor(atributos, "Modified Date") ?? Leitura.Valor(atributos, "Modification Date")),
                CriadoPor = Leitura.Valor(atributos, "Created By"),
                VideoId = Leitura.Valor(atributos, "Video ID"),
                MobId = Leitura.Valor(atributos, "MOB ID"),
                Caminho = Leitura.Valor(atributos, "Path") ?? Leitura.Valor(atributos, "DbPath"),
                Workspace = Leitura.Valor(atributos, "Workspace") ?? string.Empty,
                TipoBruto = tipo,
                Atributos = atributos
            };
        }

        static string Minusculas(string s) { return s == null ? null : s.ToLowerInvariant(); }

        /// <summary>Valor de um atributo pelo nome, de qualquer grupo (SYSTEM antes de USER); null se não veio.</summary>
        public string Atributo(string nome)
        {
            return Leitura.Valor(Atributos, nome);
        }

        /// <summary>Conta os canais de áudio pelo Tracks: "A1-4" → 4, "A1-2 A5" → 3, sem A → 0.</summary>
        public int CanaisDeAudio()
        {
            if (string.IsNullOrWhiteSpace(Tracks)) return 0;

            var total = 0;
            foreach (var token in Tracks.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (token.Length < 2 || char.ToUpperInvariant(token[0]) != 'A') continue;

                var partes = token.Substring(1).Split('-');
                int inicio;
                if (!int.TryParse(partes[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out inicio)) continue;

                if (partes.Length == 1)
                {
                    total += 1;
                }
                else if (partes.Length == 2)
                {
                    int fim;
                    // "A1-4" ou "A1-A4" (o guia usa as duas formas)
                    var fimTexto = partes[1].TrimStart('A', 'a');
                    if (int.TryParse(fimTexto, NumberStyles.Integer, CultureInfo.InvariantCulture, out fim) && fim >= inicio)
                        total += fim - inicio + 1;
                }
            }
            return total;
        }

        private static TipoAsset TipoDe(string texto)
        {
            if (string.Equals(texto, "folder", StringComparison.OrdinalIgnoreCase)) return TipoAsset.Pasta;
            if (string.Equals(texto, "masterclip", StringComparison.OrdinalIgnoreCase)) return TipoAsset.MasterClip;
            if (string.Equals(texto, "sequence", StringComparison.OrdinalIgnoreCase)) return TipoAsset.Sequence;
            return TipoAsset.Outro;
        }
    }

    /// <summary>Funções de leitura de XML tolerantes a elemento ou atributo ausente (não lançam).</summary>
    internal static class Leitura
    {
        public static IEnumerable<XElement> Filhos(XElement el, string nome)
        {
            return el.Elements().Where(e => e.Name.LocalName == nome);
        }

        public static string FilhoTexto(XElement el, string nome)
        {
            return Texto(Filhos(el, nome).Select(e => e.Value).FirstOrDefault());
        }

        /// <summary>Valor do atributo pelo nome, de qualquer grupo (SYSTEM antes de USER).</summary>
        public static string Valor(IDictionary<string, string> atributos, string nome)
        {
            // Último recurso: atributo que veio sem Group (chave ":Nome").
            foreach (var grupo in new[] { "SYSTEM", "USER", "" })
            {
                string valor;
                if (atributos.TryGetValue(grupo + ":" + nome, out valor))
                {
                    var t = Texto(valor);
                    if (t != null) return t;
                }
            }
            return null;
        }

        /// <summary>Texto sem espaços nas pontas; vazio vira null.</summary>
        public static string Texto(string valor)
        {
            return string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();
        }

        public static long Long(string valor)
        {
            long n;
            var t = Texto(valor);
            return t != null && long.TryParse(t, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) ? n : 0;
        }

        /// <summary>Data ISO com fuso ("2026-11-09T14:01:48.000-0300") → hora local. Inválida → null.</summary>
        public static DateTime? Data(string valor)
        {
            var t = Texto(valor);
            if (t == null) return null;

            // "-0300" → "-03:00", que o DateTimeOffset aceita
            if (t.Length >= 5 && (t[t.Length - 5] == '+' || t[t.Length - 5] == '-') &&
                t.Substring(t.Length - 4).All(c => char.IsDigit(c)))
            {
                t = t.Insert(t.Length - 2, ":");
            }

            DateTimeOffset data;
            return DateTimeOffset.TryParse(t, CultureInfo.InvariantCulture, DateTimeStyles.None, out data)
                ? (DateTime?)data.LocalDateTime
                : null;
        }
    }
}
