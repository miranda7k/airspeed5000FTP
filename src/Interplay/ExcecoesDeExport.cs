using System;
using System.Collections.Generic;
using MmIe.Core.Modelo;

namespace MmIe.Core.Export
{
    /// <summary>Export recusado antes de rodar (motivo em português, pronto para a janela).</summary>
    public class ExportRecusadoException : Exception
    {
        public ExportRecusadoException(string mensagem) : base(mensagem) { }
    }

    /// <summary>O ffmpeg falhou; UltimasLinhas guarda o fim da saída dele.</summary>
    public class ExportFalhouException : Exception
    {
        public readonly IList<string> UltimasLinhas;

        public ExportFalhouException(string mensagem, IList<string> ultimasLinhas) : base(mensagem)
        {
            UltimasLinhas = ultimasLinhas ?? new List<string>();
        }
    }

    /// <summary>Descobre os arquivos de mídia (vídeo e áudios) de um asset. Implementado na Tarefa 6.</summary>
    public interface IResolvedorDeFontes
    {
        FontesDeMidia Resolver(Asset asset);
    }
}
