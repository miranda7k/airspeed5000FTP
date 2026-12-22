using System;
using System.Globalization;
using System.Xml.Linq;

namespace MmIe.Core.Modelo
{
    /// <summary>Um FileLocation do GetFileDetails: um arquivo de mídia (MXF) de uma trilha.</summary>
    public sealed class ArquivoDeMidia
    {
        public string Uri, Nome, Trilha, Status, Caminho, Tipo, CriadoPor, Formato;
        public long Tamanho;
        public bool Online { get { return string.Equals(Status, "online", StringComparison.OrdinalIgnoreCase); } }
        public bool EVideo { get { return Trilha != null && Trilha.StartsWith("V", StringComparison.Ordinal); } }
        public int NumeroDaTrilha;    // "A3" → 3, "V1" → 1, texto estranho → 0

        public static ArquivoDeMidia DeXml(XElement fileLocation)
        {
            if (fileLocation == null) throw new ArgumentNullException("fileLocation");

            var arquivo = new ArquivoDeMidia
            {
                Uri = Leitura.FilhoTexto(fileLocation, "InterplayURI"),
                Nome = Leitura.FilhoTexto(fileLocation, "Name"),
                Trilha = Leitura.FilhoTexto(fileLocation, "Track"),
                Status = Leitura.FilhoTexto(fileLocation, "Status"),
                Caminho = Leitura.FilhoTexto(fileLocation, "FilePath"),
                Tipo = Leitura.FilhoTexto(fileLocation, "Type"),
                CriadoPor = Leitura.FilhoTexto(fileLocation, "CreatedBy"),
                Formato = Leitura.FilhoTexto(fileLocation, "Format"),
                Tamanho = Leitura.Long(Leitura.FilhoTexto(fileLocation, "Size")),
            };
            arquivo.NumeroDaTrilha = NumeroDaTrilhaDe(arquivo.Trilha);
            return arquivo;
        }

        /// <summary>Lê o número depois da letra da trilha: "A3" → 3. Sem dígitos → 0.</summary>
        private static int NumeroDaTrilhaDe(string trilha)
        {
            var t = Leitura.Texto(trilha);
            if (t == null || t.Length < 2) return 0;

            var fim = 1;
            while (fim < t.Length && char.IsDigit(t[fim])) fim++;
            if (fim == 1) return 0;

            int numero;
            return int.TryParse(t.Substring(1, fim - 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out numero)
                ? numero
                : 0;
        }
    }
}
