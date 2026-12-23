using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Linq;

namespace MmIe.Core.Interplay
{
    /// <summary>Responde com os XML de mock/soap conforme o catálogo; guarda os pedidos recebidos.</summary>
    public sealed class TransporteMock : ITransporteSoap
    {
        sealed class Regra
        {
            public string Servico, Operacao, Arquivo;
            public IList<KeyValuePair<string, string>> Quando = new List<KeyValuePair<string, string>>();
        }

        readonly string _pastaSoap;
        readonly List<Regra> _regras = new List<Regra>();
        readonly List<PedidoRegistrado> _pedidos = new List<PedidoRegistrado>();

        public TransporteMock(string pastaMock)
        {
            _pastaSoap = Path.Combine(pastaMock, "soap");
            var json = File.ReadAllText(Path.Combine(_pastaSoap, "catalogo.json"), Encoding.UTF8);
            var raiz = JsonMinimo.Ler(json) as Dictionary<string, object>;
            object lista;
            if (raiz == null || !raiz.TryGetValue("regras", out lista) || !(lista is List<object>))
                throw new FormatException("catalogo.json sem a lista 'regras'.");
            foreach (var item in (List<object>)lista)
            {
                var o = (Dictionary<string, object>)item;
                var r = new Regra { Servico = Campo(o, "servico"), Operacao = Campo(o, "operacao"), Arquivo = Campo(o, "arquivo") };
                object q;
                if (o.TryGetValue("quando", out q) && q is Dictionary<string, object>)
                {
                    foreach (var par in (Dictionary<string, object>)q)
                        r.Quando.Add(new KeyValuePair<string, string>(par.Key, par.Value as string ?? string.Empty));
                }
                if (string.IsNullOrEmpty(r.Arquivo))
                    throw new InvalidOperationException("catalogo.json: regra sem 'arquivo' (servico=" + r.Servico + ", operacao=" + r.Operacao + ").");
                _regras.Add(r);
            }
        }

        public IList<PedidoRegistrado> Pedidos { get { return _pedidos; } }

        static string Campo(Dictionary<string, object> o, string nome)
        {
            object v;
            return o.TryGetValue(nome, out v) ? v as string : null;
        }

        public string Enviar(string servico, string operacao, string envelopeXml)
        {
            lock (_pedidos)
            {
                _pedidos.Add(new PedidoRegistrado(servico, operacao, EnvelopeSoap.Mascarar(envelopeXml)));
            }
            var elementos = XDocument.Parse(envelopeXml).Descendants().ToList();
            foreach (var r in _regras)
            {
                if (r.Servico != "*" && r.Servico != servico) continue;
                if (r.Operacao != "*" && r.Operacao != operacao) continue;
                if (!r.Quando.All(par => elementos.Any(e => e.Name.LocalName == par.Key && e.Value == par.Value))) continue;
                return File.ReadAllText(Path.Combine(_pastaSoap, r.Arquivo.Replace('/', Path.DirectorySeparatorChar)), Encoding.UTF8);
            }
            var uri = elementos.Where(e => e.Name.LocalName == "InterplayURI" || e.Name.LocalName == "InterplayPathURI").Select(e => e.Value).FirstOrDefault();
            throw new InvalidOperationException("Pedido não previsto no mock: " + servico + "/" + operacao + " InterplayURI=" + uri);
        }
    }
}
