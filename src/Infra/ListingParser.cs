using System;
using System.Globalization;
using System.Text.RegularExpressions;
namespace AirSpeed {
 public static class ListingParser {
  public static FileEntry Parse(string line){
   FileEntry e=new FileEntry(); Match m;
   if(Regex.IsMatch(line,@"^\w+=[^;]*;")){
    int split=line.IndexOf(' ');if(split<0)throw new FormatException("MLSD sem nome");e.Name=line.Substring(split+1);
    foreach(string fact in line.Substring(0,split).Split(';')){int p=fact.IndexOf('=');if(p<1)continue;string k=fact.Substring(0,p).ToLowerInvariant(),v=fact.Substring(p+1);e.Metadata[k]=v;
     if(k=="type"){if(v=="cdir"||v=="pdir")return null;e.Directory=v=="dir";}
     if(k=="size")e.Size=long.Parse(v,CultureInfo.InvariantCulture);
     if(k=="modify"){DateTime date;if(DateTime.TryParseExact(v.Split('.')[0],"yyyyMMddHHmmss",CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal|DateTimeStyles.AdjustToUniversal,out date))e.Modified=date;}
    }
   }else if((m=Regex.Match(line,@"^(?<type>[-dl])[rwxstST-]{9}\s+\d+\s+\S+\s+\S+\s+(?<size>\d+)\s+(?<date>[A-Za-z]{3}\s+\d{1,2}\s+(?:\d{4}|\d{1,2}:\d{2}))\s+(?<name>.+)$")).Success){
    if(m.Groups["type"].Value=="l")throw new FormatException("Link simbólico não suportado: "+line);
    e.Name=m.Groups["name"].Value;e.Directory=m.Groups["type"].Value=="d";e.Size=long.Parse(m.Groups["size"].Value,CultureInfo.InvariantCulture);
    string ds=Regex.Replace(m.Groups["date"].Value,@"\s+"," ");DateTime d;
    if(ds.IndexOf(':')>=0){if(DateTime.TryParseExact(ds+" "+DateTime.Now.Year,"MMM d H:mm yyyy",CultureInfo.InvariantCulture,DateTimeStyles.None,out d)){if(d>DateTime.Now.AddDays(1))d=d.AddYears(-1);e.Metadata["listingDate"]=d.ToString("s");}}
    else if(DateTime.TryParseExact(ds,"MMM d yyyy",CultureInfo.InvariantCulture,DateTimeStyles.None,out d))e.Metadata["listingDate"]=d.ToString("s");
    // LIST has no timezone; do not invent UTC. MDTM supplies Modified when available.
   }else if((m=Regex.Match(line,@"^(?<date>\d{2}-\d{2}-\d{2,4}\s+\d{1,2}:\d{2}[AP]M)\s+(?<size><DIR>|\d+)\s+(?<name>.+)$",RegexOptions.IgnoreCase)).Success){
    e.Name=m.Groups["name"].Value;e.Directory=m.Groups["size"].Value.ToUpperInvariant()=="<DIR>";if(!e.Directory)e.Size=long.Parse(m.Groups["size"].Value,CultureInfo.InvariantCulture);e.Metadata["listingDate"]=m.Groups["date"].Value;
   }else if(line.StartsWith("total ",StringComparison.Ordinal)||String.IsNullOrWhiteSpace(line))return null;
   else throw new FormatException("LIST desconhecido: "+line);
   if(e.Name=="."||e.Name=="..")return null;
   if(e.Name.IndexOfAny(new char[]{'/','\\','\r','\n','\0'})>=0)throw new FormatException("Nome inválido na listagem");return e;
  }
 }
}
