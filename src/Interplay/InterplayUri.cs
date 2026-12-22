using System;
using System.Linq;

namespace MmIe.Core.Interplay
{
    public sealed class InterplayUri
    {
        public string Value { get; private set; }
        public string Workgroup { get; private set; }
        public bool IsPath { get; private set; }
        public static InterplayUri Parse(string value)
        {
            const string prefix="interplay://";
            if(string.IsNullOrEmpty(value)||!value.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)||value.Any(char.IsControl)||value.Contains("\\")||value.Contains("#"))
                throw new ArgumentException("URI Interplay inválida.");
            string tail=value.Substring(prefix.Length);int end=tail.IndexOfAny(new[]{'/', '?'});
            if(end<=0)throw new ArgumentException("Informe workgroup e caminho ou identificador.");
            string wg=tail.Substring(0,end);
            if(wg.Any(c=>char.IsWhiteSpace(c)||c=='@'||c==':'||c=='%'))throw new ArgumentException("Workgroup inválido.");
            string rest=tail.Substring(end);bool path=rest[0]=='/';
            if(path)
            {
                if(rest.Contains("//"))throw new ArgumentException("Caminho contém segmento vazio.");
                if(rest.Contains("?"))throw new ArgumentException("Pasta não aceita identificador na URI.");
                foreach(string part in rest.Substring(1).Split('/'))
                {
                    string decoded=Uri.UnescapeDataString(part);
                    if(decoded=="."||decoded==".."||decoded.Contains("/")||decoded.Contains("\\")||decoded.Any(char.IsControl))throw new ArgumentException("Segmento inválido no caminho.");
                    for(int i=0;i<part.Length;i++)if(part[i]=='%'&&(i+2>=part.Length||!Uri.IsHexDigit(part[i+1])||!Uri.IsHexDigit(part[i+2])))throw new ArgumentException("Escape inválido na URI.");
                }
            }
            else if(!(rest.StartsWith("?moniker=",StringComparison.OrdinalIgnoreCase)||rest.StartsWith("?mobid=",StringComparison.OrdinalIgnoreCase))||rest.IndexOf('=')==rest.Length-1||rest.Contains("&"))throw new ArgumentException("Identificador Interplay inválido.");
            return new InterplayUri {Value=value,Workgroup=wg,IsPath=path};
        }
    }
}
