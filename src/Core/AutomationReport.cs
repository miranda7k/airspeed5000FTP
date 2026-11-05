using System;
using System.Collections.Generic;
using System.IO;
namespace AirSpeed {
 public class AutomationDecision {
  public string Rule,Name,VideoId,Remote,State,Reason;public bool Matches;
  public string LogLine {get{return "Regra '"+OneLine(Rule)+"', clipe '"+OneLine(Name)+"', Video ID '"+OneLine(VideoId)+"': "+State+" — "+OneLine(Reason);}}
  static string OneLine(string text){text=(text??"").Replace('\r',' ').Replace('\n',' ');return text.Length>300?text.Substring(0,300)+"…":text;}
 }
 public class AutomationReport {
  public int Matching,Existing,Waiting,Missing,MissingFtp,NoMatch,Done,Retry,Invalid;public List<AutomationDecision> Decisions=new List<AutomationDecision>();
  public string Summary {get{return Matching+" correspondências • "+Existing+" existentes excluídos • "+Waiting+" aguardando estado • "+Missing+" sem API • "+MissingFtp+" sem FTP • "+NoMatch+" fora do padrão • "+Done+" já baixados • "+Retry+" aguardando tentativa • "+Invalid+" destinos inválidos";}}
  static string Status(ClipRow row){return "IngestStatus='"+row.Clip.Get("IngestStatus")+"', TransferStatus='"+row.Clip.Get("TransferStatus")+"'";}
  static AutomationDecision Explain(DownloadRule rule,ClipRow row,AutomationRecord record,DateTime now,HashSet<string> baseline){
   AutomationDecision d=new AutomationDecision{Rule=rule.Label,Name=row.Clip==null?row.File.Name:row.Name,VideoId=row.VideoId,Remote=row.File==null?"":row.File.Path,Matches=rule.Matches(row)};
   if(!rule.Enabled){d.State="Regra desativada";d.Reason="Marque Regra ativa para executar.";}
   else if(row.Clip==null){d.State="Sem API";d.Reason="Não há associação API confiável. Regras por Nome/Video ID não podem avaliar este arquivo. "+row.Association;}
   else if(!d.Matches){d.State="Fora do padrão";d.Reason="Campo "+(rule.Field=="ID"?"Video ID":"Nome")+"='"+row.Clip.Get(rule.Field)+"' não corresponde a '"+rule.Pattern+"'.";}
   else if(row.File==null){d.State="Sem FTP";d.Reason="Clipe encontrado na API, mas sem arquivo associado na pasta FTP configurada.";}
   else if(record!=null&&(record.State=="Concluído"||record.State=="Na fila"||record.State=="Pausado")){d.State=record.State=="Concluído"?"Já baixado":record.State;d.Reason="O histórico deste AirSpeed evita repetir a transferência. Destino: "+record.Local;}
   else if(!rule.IncludeExisting&&(baseline.Contains(AutomationPlanner.Key(row))||baseline.Contains(AutomationPlanner.FileKey(row))||(!rule.Initialized&&!AutomationPlanner.Busy(row)))){d.State="Existente excluído";d.Reason="A regra acompanha apenas novos clipes. Use Incluir existentes nesta regra para baixar o acervo atual.";}
   else if(AutomationPlanner.Busy(row)){d.State="Aguardando gravação";d.Reason=Status(row)+". IngestStatus indica gravação em andamento.";}
   else if(rule.RequireComplete&&!AutomationPlanner.Complete(row)){d.State="Estado não confirmado";d.Reason=Status(row)+". A regra exige indicação reconhecida de gravação concluída; presença no FTP não comprova conclusão.";}
   else if(record!=null&&record.Attempts>=3){d.State="Rearmar falha";d.Reason="Limite de tentativas atingido. "+record.Message+" Corrija a causa e use Rearmar falhas.";}
   else if(record!=null&&record.RetryAfter>now){d.State="Aguardando tentativa";d.Reason="Próxima tentativa após "+record.RetryAfter.ToLocalTime().ToString("HH:mm:ss")+". "+record.Message;}
   else if(String.IsNullOrWhiteSpace(rule.Destination)||!Path.IsPathRooted(rule.Destination)){d.State="Destino inválido";d.Reason="Edite a regra e selecione uma pasta local ou compartilhada válida.";}
   else{d.State="Elegível";d.Reason="Nome/ID corresponde, há arquivo FTP e os critérios da regra permitem o download. Destino: "+rule.Destination;}
   return d;
  }
  public static AutomationReport Build(IList<DownloadRule> rules,IList<AutomationRecord> history,IList<ClipRow> rows,DateTime now){
   AutomationReport report=new AutomationReport();Dictionary<string,AutomationRecord> records=new Dictionary<string,AutomationRecord>();foreach(AutomationRecord record in history)records[record.Key]=record;
   List<AutomationDecision> matched=new List<AutomationDecision>(),missing=new List<AutomationDecision>(),unmatched=new List<AutomationDecision>();
   foreach(DownloadRule rule in rules){HashSet<string> seen=new HashSet<string>(),baseline=new HashSet<string>(rule.Baseline);
    foreach(ClipRow row in rows){if(row.File!=null&&row.File.Directory)continue;string key=row.File==null?row.Clip.Id+"|"+row.Clip.Get("CreationDate"):AutomationPlanner.Key(row);if(!seen.Add(key))continue;
     AutomationRecord record;records.TryGetValue(key,out record);AutomationDecision d=Explain(rule,row,record,now,baseline);
     if(rule.Enabled){if(d.Matches)report.Matching++;switch(d.State){case "Sem API":report.Missing++;break;case "Fora do padrão":report.NoMatch++;break;case "Existente excluído":report.Existing++;break;case "Aguardando gravação":case "Estado não confirmado":report.Waiting++;break;case "Sem FTP":report.MissingFtp++;break;case "Já baixado":report.Done++;break;case "Rearmar falha":case "Aguardando tentativa":report.Retry++;break;case "Destino inválido":report.Invalid++;break;}}
     if(d.Matches){if(matched.Count<500)matched.Add(d);}else if(d.State=="Sem API"){if(missing.Count<100)missing.Add(d);}else if(unmatched.Count<100)unmatched.Add(d);
    }
   }report.Decisions.AddRange(matched);report.Decisions.AddRange(missing);report.Decisions.AddRange(unmatched);return report;
  }
 }
}
