using System;
using System.Collections.Generic;
using System.IO;
namespace AirSpeed {
 public class DownloadRule {
  public string Id=Guid.NewGuid().ToString("N"), Label="Nova regra", Field="ID", Pattern="SH*EXIB", Destination="";
  public bool Enabled=false, IncludeExisting=false, RequireComplete=true, Initialized=false;
  public List<string> Baseline=new List<string>();
  public bool Matches(ClipRow row){return row.Clip!=null&&Wildcard(row.Clip.Get(Field),Pattern);}
  // Bounded wildcard matching. No regex or executable expressions in persisted rules.
  public static bool Wildcard(string value,string pattern){
   if(String.IsNullOrWhiteSpace(value)||String.IsNullOrWhiteSpace(pattern)||pattern.Length>256||value.Length>4096)return false;
   int v=0,p=0,star=-1,retry=0;while(v<value.Length){
    if(p<pattern.Length&&(pattern[p]=='?'||Char.ToUpperInvariant(pattern[p])==Char.ToUpperInvariant(value[v]))){v++;p++;}
    else if(p<pattern.Length&&pattern[p]=='*'){star=p++;retry=v;}
    else if(star>=0){p=star+1;v=++retry;}else return false;
   }while(p<pattern.Length&&pattern[p]=='*')p++;return p==pattern.Length;
  }
  public override string ToString(){return Label;}
 }
 public class AutomationRecord {
  public string Id=Guid.NewGuid().ToString("N"), Key="", RuleId="", Local="", State="", Message="";
  public bool Named;public int Attempts;public DateTime RetryAfter;
 }
 public class AutomaticDownload {public DownloadRule Rule;public AutomationRecord Record;public ClipRow Row;}
 public static class AutomationPlanner {
  public static string Key(ClipRow row){return row.Clip==null?"ftp:"+row.File.Path:row.Clip.Id+"|"+row.Clip.Get("CreationDate");}
  public static string FileKey(ClipRow row){return "ftp:"+row.File.Path+"|"+(row.File.Modified.HasValue?row.File.Modified.Value.Ticks.ToString():"unknown");}
  public static bool Busy(ClipRow row){if(row.Clip==null)return false;string value=row.Clip.Get("IngestStatus")+" "+row.Clip.Get("TransferStatus");foreach(string busy in new string[]{"recording","ingesting","transferring","inprogress","in progress","capturing"})if(value.IndexOf(busy,StringComparison.OrdinalIgnoreCase)>=0)return true;return false;}
  public static bool Complete(ClipRow row){if(row.Clip==null||Busy(row))return false;string status=row.Clip.Get("IngestStatus").Trim();foreach(string ready in new string[]{"Complete","Completed","Finished","Idle","Ready","Stopped"})if(String.Equals(status,ready,StringComparison.OrdinalIgnoreCase))return true;return false;}
  public static List<AutomaticDownload> Plan(IList<DownloadRule> rules,IList<AutomationRecord> history,IList<ClipRow> rows,DateTime now,out int waiting){
   List<ClipRow> ordered=new List<ClipRow>(rows);ordered.Sort(delegate(ClipRow a,ClipRow b){int ar=a.Association=="ID interno"?0:a.Association=="Video ID"?1:2;int br=b.Association=="ID interno"?0:b.Association=="Video ID"?1:2;int rank=ar.CompareTo(br);return rank!=0?rank:String.Compare(a.File==null?"":a.File.Path,b.File==null?"":b.File.Path,StringComparison.Ordinal);});
   waiting=0;List<AutomaticDownload> plans=new List<AutomaticDownload>();HashSet<string> reserved=new HashSet<string>();Dictionary<string,AutomationRecord> byKey=new Dictionary<string,AutomationRecord>();
   foreach(AutomationRecord record in history){byKey[record.Key]=record;if(record.State=="Concluído"||record.State=="Na fila")reserved.Add(record.Key);}
   foreach(DownloadRule rule in rules){if(!rule.Enabled)continue;
    if(!rule.Initialized){if(!rule.IncludeExisting)foreach(ClipRow row in rows)if(row.File!=null&&!row.File.Directory&&!Busy(row)){rule.Baseline.Add(Key(row));if(row.Clip==null)rule.Baseline.Add(FileKey(row));}rule.Initialized=true;}
    HashSet<string> baseline=new HashSet<string>(rule.Baseline);
    foreach(ClipRow row in ordered){if(row.File==null||row.File.Directory||!rule.Matches(row))continue;string key=Key(row);
     if((!rule.IncludeExisting&&(baseline.Contains(key)||baseline.Contains(FileKey(row))))||reserved.Contains(key))continue;
     if(Busy(row)||(rule.RequireComplete&&!Complete(row))){waiting++;continue;}
     AutomationRecord record;byKey.TryGetValue(key,out record);
     if(record!=null&&(record.Attempts>=3||record.RetryAfter>now))continue;
     if(String.IsNullOrWhiteSpace(rule.Destination)||!Path.IsPathRooted(rule.Destination))continue;
     if(record==null){record=new AutomationRecord{Key=key,RuleId=rule.Id,Local=""};history.Add(record);byKey[key]=record;}
     if(!record.Named||String.IsNullOrEmpty(record.Local)||!String.Equals(Path.GetDirectoryName(record.Local),rule.Destination,StringComparison.OrdinalIgnoreCase)){List<string> reservedNames=new List<string>();foreach(AutomationRecord other in history)if(other!=record&&!String.IsNullOrEmpty(other.Local))reservedNames.Add(other.Local);record.Local=DownloadNames.Destination(rule.Destination,row,reservedNames);record.Named=true;}record.RuleId=rule.Id;record.State="Na fila";record.Message="";record.Attempts++;reserved.Add(key);plans.Add(new AutomaticDownload{Rule=rule,Record=record,Row=row});
    }
   }return plans;
  }
  public static void Finish(AutomationRecord record,Exception error,DateTime now){record.State=error==null?"Concluído":error is OperationCanceledException?"Cancelado":"Falhou";record.Message=error==null?"":FtpDiagnostics.Describe(error);record.RetryAfter=now.AddMinutes(Math.Min(10,record.Attempts));}
 }
}
