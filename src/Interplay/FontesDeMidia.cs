using System;
using System.Collections.Generic;
using MmIe.Core.Tempo;

namespace MmIe.Core.Export
{
    /// <summary>O que entra no ffmpeg: vídeo, áudios e dados de tempo.</summary>
    public sealed class FontesDeMidia
    {
        public string Video;                              // caminho Windows do MXF de vídeo
        public IList<string> Audios = new List<string>(); // A1..An em ordem (o chamador corta em 8)
        public string Formato;                            // Format do V1 ("XDCAM HD 50"...)
        public TaxaDeQuadros Taxa;
        public bool DropFrame;
        public Timecode Start;
        public Timecode Duracao;
        public IList<string> Avisos = new List<string>(); // o que o usuário precisa saber (áudio ignorado, corte em 8...)

        /// <summary>Sequence com cortes (ou que usa só parte do clipe): os pedaços de V1 e de cada áudio, em ordem.
        /// Nulo nos casos simples (master clip, mixdown inteiro), que usam Video e Audios direto.</summary>
        public IList<Peca> PecasDeVideo;
        public IList<IList<Peca>> PecasDeAudio;

        /// <summary>Duração da sequence em quadros, até onde vai a trilha mais longa. Onde não há peça é preto ou silêncio.</summary>
        public long QuadrosDaSequence;

        public bool ComCortes { get { return PecasDeVideo != null; } }

        public bool EXdcamHd50
        {
            get
            {
                return Formato != null
                    && Formato.IndexOf("XDCAM", StringComparison.OrdinalIgnoreCase) >= 0
                    && Formato.IndexOf("50", StringComparison.Ordinal) >= 0;
            }
        }
    }
}
