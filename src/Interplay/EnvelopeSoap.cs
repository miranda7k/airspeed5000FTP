using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace MmIe.Core.Interplay
{
    public static class EnvelopeSoap
    {
        public const string NsSoap = "http://schemas.xmlsoap.org/soap/envelope/";
        public const string NsAssets = "http://avid.com/interplay/ws/assets/types";
        public const string NsTransfer = "http://avid.com/interplay/ws/transfer/types";
        public const string NsInfra = "http://avid.com/interplay/ws/infrastructure/types";

        sealed class EscritorUtf8 : StringWriter
        {
            public override Encoding Encoding { get { return new UTF8Encoding(false); } }
        }

        /// <summary>Envelope SOAP 1.1 com credenciais no Header (cred nulo = Header vazio) e o corpo no Body.</summary>
        public static string Montar(string nsTipos, Credenciais cred, XElement corpo)
        {
            XNamespace soap = NsSoap;
            XNamespace typ = nsTipos;
            var header = new XElement(soap + "Header");
            if (cred != null)
            {
                header.Add(new XElement(typ + "UserCredentials",
                    new XElement(typ + "Username", cred.Usuario),
                    new XElement(typ + "Password", cred.Senha)));
            }
            var envelope = new XElement(soap + "Envelope",
                new XAttribute(XNamespace.Xmlns + "soapenv", NsSoap),
                new XAttribute(XNamespace.Xmlns + "typ", nsTipos),
                header,
                new XElement(soap + "Body", corpo));
            return Serializar(new XDocument(new XDeclaration("1.0", "utf-8", null), envelope));
        }

        /// <summary>Mesmo envelope com a senha trocada por "***" (para diagnóstico).</summary>
        public static string Mascarar(string envelopeXml)
        {
            if (string.IsNullOrEmpty(envelopeXml)) return envelopeXml;
            try
            {
                var doc = XDocument.Parse(envelopeXml);
                foreach (var e in doc.Descendants().Where(x => x.Name.LocalName == "Password"))
                {
                    e.Value = "***";
                }
                return Serializar(doc);
            }
            catch (XmlException)
            {
                return Regex.Replace(envelopeXml, @"(<(?:\w+:)?Password>).*?(</(?:\w+:)?Password>)", "$1***$2", RegexOptions.Singleline);
            }
        }

        static string Serializar(XDocument doc)
        {
            using (var w = new EscritorUtf8())
            {
                // Sem indentação: no XOP o Include precisa ser o único conteúdo do elemento. Com uma quebra de linha
                // em volta dele, o servidor lê o texto em branco no lugar do anexo e recebe um arquivo vazio.
                doc.Save(w, SaveOptions.DisableFormatting);
                return w.ToString();
            }
        }
    }
}
