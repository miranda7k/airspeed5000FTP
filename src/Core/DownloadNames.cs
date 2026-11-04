using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
namespace AirSpeed {
 public static class DownloadNames {
  public static string Clean(string value){StringBuilder result=new StringBuilder();foreach(char c in value??"")result.Append(c<32||"<>:\"/\\|?*".IndexOf(c)>=0?'_':c);string name=result.ToString().Trim().TrimEnd('.',' ');if(name.Length>120){name=name.Substring(0,120);if(Char.IsHighSurrogate(name[name.Length-1]))name=name.Substring(0,name.Length-1);name=name.TrimEnd('.',' ');}string stem=name.Split('.')[0].ToUpperInvariant();if(stem=="CON"||stem=="PRN"||stem=="AUX"||stem=="NUL"||(stem.Length==4&&(stem.StartsWith("COM")||stem.StartsWith("LPT"))&&"123456789¹²³".IndexOf(stem[3])>=0))name="_"+name;return name.Length==0?"Clipe":name;}
  public static string FileName(ClipRow row){string remote=row.File==null?"":row.File.Name;string extension=Path.GetExtension(remote);string name=row.Clip==null?"":row.Clip.Get("Name");if(String.IsNullOrWhiteSpace(name))name=Path.GetFileNameWithoutExtension(remote);if(extension.Length>0&&name.EndsWith(extension,StringComparison.OrdinalIgnoreCase))name=name.Substring(0,name.Length-extension.Length);return Clean(name)+extension;}
  public static string Destination(string folder,ClipRow row,IEnumerable<string> reserved){HashSet<string> taken=new HashSet<string>(reserved,StringComparer.OrdinalIgnoreCase);string name=FileName(row),stem=Path.GetFileNameWithoutExtension(name),extension=Path.GetExtension(name),candidate=Path.Combine(folder,name);int n=2;while(taken.Contains(candidate))candidate=Path.Combine(folder,stem+" ("+(n++)+")"+extension);return candidate;}
 }
}
