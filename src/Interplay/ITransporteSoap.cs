namespace MmIe.Core.Interplay
{
    public interface ITransporteSoap
    {
        /// <summary>servico: "Assets" ou "Infrastructure". Devolve o XML da resposta (mesmo em erro de aplicação).</summary>
        string Enviar(string servico, string operacao, string envelopeXml);
    }

    public sealed class PedidoRegistrado
    {
        public PedidoRegistrado(string servico, string operacao, string envelopeXml)
        {
            Servico = servico;
            Operacao = operacao;
            EnvelopeXml = envelopeXml;
        }

        public string Servico { get; private set; }
        public string Operacao { get; private set; }
        public string EnvelopeXml { get; private set; }
    }
}
