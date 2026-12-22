using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace MmIe.Core
{
    /// <summary>Registro de diagnóstico (dados\diagnostico.txt). Falha de I/O nunca derruba o programa.</summary>
    public sealed class Diagnostico
    {
        private const long LimiteDeBytes = 5L * 1024 * 1024;
        private readonly string _arquivo;
        private readonly object _trava = new object();

        /// <summary>arquivo null = não grava nada.</summary>
        public Diagnostico(string arquivo)
        {
            _arquivo = arquivo;
        }

        public void Registrar(string linha)
        {
            if (_arquivo == null)
            {
                return;
            }
            try
            {
                // Uma linha por registro: quebras de linha viram espaço.
                var uma = (linha ?? "").Replace('\r', ' ').Replace('\n', ' ');
                lock (_trava)
                {
                    try
                    {
                        Girar();
                    }
                    catch (Exception)
                    {
                        // Sem girar, o registro continua sendo gravado.
                    }
                    var pasta = Path.GetDirectoryName(_arquivo);
                    if (!string.IsNullOrEmpty(pasta))
                    {
                        Directory.CreateDirectory(pasta);
                    }
                    var carimbo = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                    File.AppendAllText(_arquivo, carimbo + "  " + uma + Environment.NewLine, Encoding.UTF8);
                }
            }
            catch (Exception)
            {
                // Diagnóstico nunca derruba o programa.
            }
        }

        /// <summary>Registra o comando como: $ exe arg1 "arg com espaço".</summary>
        public void RegistrarComando(string exe, IList<string> args)
        {
            var sb = new StringBuilder("$ ");
            sb.Append(Citar(exe));
            if (args != null)
            {
                foreach (var a in args)
                {
                    sb.Append(' ').Append(Citar(a));
                }
            }
            Registrar(sb.ToString());
        }

        private void Girar()
        {
            var info = new FileInfo(_arquivo);
            if (!info.Exists || info.Length <= LimiteDeBytes)
            {
                return;
            }
            var antigo = _arquivo + ".1";
            if (File.Exists(antigo))
            {
                File.Delete(antigo);
            }
            File.Move(_arquivo, antigo);
        }

        private static string Citar(string texto)
        {
            if (string.IsNullOrEmpty(texto))
            {
                return "\"\"";
            }
            if (texto.IndexOfAny(new[] { ' ', '\t', '"' }) < 0)
            {
                return texto;
            }
            return "\"" + texto.Replace("\"", "\\\"") + "\"";
        }
    }
}
