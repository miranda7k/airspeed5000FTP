using System;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace AirSpeed {
 // Read only the export directory from MmIe.Core.Config.Configuracao.
 [DataContract]
 public sealed class ExplorerExports {
  [DataMember(Name="UltimaPasta")] string folder;
  public static string ReadFolder(string file){
   using(FileStream input=File.OpenRead(file)){
    if(input.Length>1024*1024)throw new InvalidDataException("Configuração maior que 1 MiB.");
    using(StreamReader reader=new StreamReader(input,Encoding.UTF8,true))
    using(MemoryStream data=new MemoryStream(Encoding.UTF8.GetBytes(reader.ReadToEnd()))){
     ExplorerExports settings=(ExplorerExports)new DataContractJsonSerializer(typeof(ExplorerExports)).ReadObject(data);
     string path=settings==null?null:settings.folder;
     if(String.IsNullOrWhiteSpace(path))throw new InvalidDataException("Defina a pasta de exportação no Interplay Explorer primeiro.");
     if(!System.Text.RegularExpressions.Regex.IsMatch(path,@"\A(?:[a-zA-Z]:\\|\\\\[^\\?\.][^\\]*\\[^\\]+(?:\\|$))")||
        path.IndexOfAny(new char[]{'\0','\r','\n','"','*','?','<','>','|'})>=0)
      throw new InvalidDataException("A pasta de exportação precisa ser um caminho local absoluto ou UNC.");
     return path;
    }
   }
  }
 }
}
