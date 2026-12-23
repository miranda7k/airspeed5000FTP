using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace MmIe.Core.Interplay
{
    public sealed class ErroInterplay
    {
        public ErroInterplay(string codigo, string mensagem, string detalhes, string interplayUri)
        {
            Codigo = codigo;
            Mensagem = mensagem;
            Detalhes = detalhes;
            InterplayUri = interplayUri;
        }

        public string Codigo { get; private set; }
        public string Mensagem { get; private set; }
        public string Detalhes { get; private set; }
        public string InterplayUri { get; private set; }
    }

    public sealed class RespostaSoap
    {
        RespostaSoap(XElement corpo, IList<ErroInterplay> erros)
        {
            Corpo = corpo;
            Erros = erros;
        }

        /// <summary>O elemento *Response dentro do Body.</summary>
        public XElement Corpo { get; private set; }
        public IList<ErroInterplay> Erros { get; private set; }

        public static RespostaSoap Ler(string xml)
        {
            XDocument doc;
            try
            {
                using(var reader=XmlReader.Create(new System.IO.StringReader(xml),new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=4*1024*1024}))doc = XDocument.Load(reader);
            }
            catch (XmlException ex)
            {
                throw new FormatException("A resposta do Interplay não é um XML válido ou excede o limite local.", ex);
            }

            var body = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "Body");
            var primeiro = body == null ? null : body.Elements().FirstOrDefault();
            if (primeiro == null) throw new FormatException("A resposta do Interplay não tem corpo SOAP.");

            if (primeiro.Name.LocalName == "Fault")
            {
                throw LerFault(primeiro);
            }

            var erros = new List<ErroInterplay>();
            var lista = primeiro.Elements().FirstOrDefault(e => e.Name.LocalName == "Errors");
            if (lista != null)
            {
                foreach (var e in lista.Elements().Where(x => x.Name.LocalName == "Error"))
                {
                    erros.Add(new ErroInterplay(
                        (string)e.Attribute("Code"),
                        Texto(e, "Message"),
                        Texto(e, "Details"),
                        Texto(e, "InterplayURI")));
                }
            }
            return new RespostaSoap(primeiro, erros);
        }

        static InterplayException LerFault(XElement fault)
        {
            var texto = Texto(fault, "faultstring");
            var detalhe = fault.Elements().FirstOrDefault(e => e.Name.LocalName == "detail");
            string codigo = null;
            string detalhes = null;
            if (detalhe != null)
            {
                var tipo = detalhe.Elements().FirstOrDefault();
                if (tipo != null)
                {
                    codigo = (string)tipo.Attribute("Code");
                    detalhes = Texto(tipo, "Details");
                }
            }
            return new InterplayException(string.IsNullOrEmpty(codigo) ? "SOAP_FAULT" : codigo, texto ?? "Falha SOAP do Interplay.", detalhes);
        }

        static string Texto(XElement pai, string nomeLocal)
        {
            var e = pai.Elements().FirstOrDefault(x => x.Name.LocalName == nomeLocal);
            return e == null ? null : e.Value;
        }
    }
}
