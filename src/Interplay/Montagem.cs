using System;
using System.Collections.Generic;

namespace MmIe.Core.Export
{
    /// <summary>Um pedaço de uma trilha da sequence: quadros [MarkIn, MarkIn+Quadros) do arquivo, colocados em Posicao.</summary>
    public sealed class Peca
    {
        public string Arquivo;   // caminho do MXF
        public long MarkIn;      // primeiro quadro usado, contado do começo do clipe (e do arquivo)
        public long Quadros;     // quantos quadros
        public long Posicao;     // onde entra na sequence (quadros desde o começo dela)
    }

    /// <summary>Sequence com cortes: recorta as trilhas no trecho pedido.</summary>
    public static class Montagem
    {
        /// <summary>Os pedaços que caem em [inicio, fim) da sequence, já aparados, em ordem. As peças vêm contíguas e ordenadas.</summary>
        public static IList<Peca> Recortar(IList<Peca> pecas, long inicio, long fim)
        {
            var r = new List<Peca>();
            foreach (var p in pecas)
            {
                long ini = Math.Max(inicio, p.Posicao);
                long fi = Math.Min(fim, p.Posicao + p.Quadros);
                if (fi <= ini) continue;
                r.Add(new Peca { Arquivo = p.Arquivo, MarkIn = p.MarkIn + (ini - p.Posicao), Quadros = fi - ini, Posicao = ini });
            }
            return r;
        }

        /// <summary>Quadro em que a trilha termina, contando os espaços vazios do meio.</summary>
        public static long Fim(IList<Peca> pecas)
        {
            long f = 0;
            foreach (var p in pecas) f = Math.Max(f, p.Posicao + p.Quadros);
            return f;
        }

        /// <summary>Total de quadros de uma trilha contígua.</summary>
        public static long Total(IList<Peca> pecas)
        {
            long t = 0;
            foreach (var p in pecas) t += p.Quadros;
            return t;
        }
    }
}
