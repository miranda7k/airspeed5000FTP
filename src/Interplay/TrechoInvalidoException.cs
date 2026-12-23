using System;

namespace MmIe.Core.Tempo
{
    /// <summary>IN/OUT incoerente. A mensagem está pronta para mostrar na janela.</summary>
    public class TrechoInvalidoException : Exception
    {
        public TrechoInvalidoException(string mensagem) : base(mensagem) { }
    }
}
