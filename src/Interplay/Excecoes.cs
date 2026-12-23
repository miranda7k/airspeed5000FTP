using System;

namespace MmIe.Core.Interplay
{
    /// <summary>Erro devolvido pelo Interplay (fault ou erro de aplicação).</summary>
    public class InterplayException : Exception
    {
        public InterplayException(string codigo, string mensagem, string detalhes = null)
            : base(mensagem)
        {
            Codigo = codigo;
            Detalhes = detalhes;
        }

        public string Codigo { get; private set; }
        public string Detalhes { get; private set; }
    }

    /// <summary>Não foi possível falar com o servidor (rede, recusa, timeout).</summary>
    public class ConexaoException : Exception
    {
        public ConexaoException(string mensagem) : base(mensagem) { }
        public ConexaoException(string mensagem, Exception interna) : base(mensagem, interna) { }
    }
}
