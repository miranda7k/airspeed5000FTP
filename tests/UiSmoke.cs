using System;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using AirSpeed;
// Runs in a dedicated process. Uses synthetic localhost fixtures, never real servers.
class UiSmoke {
 static object Field(object owner,string name){return owner.GetType().GetField(name,BindingFlags.NonPublic|BindingFlags.Instance).GetValue(owner);}
 static object Call(object owner,string name,params object[] args){return owner.GetType().GetMethod(name,BindingFlags.NonPublic|BindingFlags.Instance).Invoke(owner,args);}
 [STAThread]static void Main(string[] args){Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);MainForm form=new MainForm();TabControl tabs=(TabControl)Field(form,"tabs");bool integration=args.Length>0;TransferJob job=null,bad=null,after=null,conflict=null;DateTime deadline=DateTime.UtcNow.AddSeconds(25);
  if(integration)for(int i=0;i<2;i++){Profile profile=new Profile();profile.Name="Fixture "+i;profile.Host="127.0.0.1";profile.Port=21210;profile.ApiPort=59452;profile.User="anonymous";profile.FtpPath="/";Call(form,"Connect",profile);}if(integration)tabs.SelectedIndex=0;
  Timer timer=new Timer();timer.Interval=100;timer.Tick+=delegate{try{
   if(DateTime.UtcNow>deadline)throw new Exception("Timeout UI smoke");
   if(!integration){Console.WriteLine("UI smoke: janela principal abriu");Environment.Exit(0);}
   if(tabs.TabCount!=2)throw new Exception("Esperadas duas abas");ServerView view=(ServerView)tabs.TabPages[0].Controls[0];if(view.Busy)return;
   if(job==null){ListView list=(ListView)Field(view,"files");bool metadata=false;foreach(ListViewItem item in list.Items)if(((ClipRow)item.Tag).Clip!=null){item.Selected=true;metadata=true;break;}if(!metadata)throw new Exception("Sem metadados da fixture");bool correctName=false;foreach(ListViewItem item in list.Items){ClipRow data=(ClipRow)item.Tag;if(data.File!=null&&data.File.Name=="0_88.mxf")correctName=item.SubItems[0].Text=="Jornal da noite 0_88"&&item.SubItems[1].Text=="VIDEO0_88"&&item.SubItems[4].Text=="MXF · IMX-50";}if(!correctName)throw new Exception("Nome/ID/tipo incorretos quando GetClipList falha");job=new TransferJob{Remote="/0_88.mxf",Local=Path.Combine(Path.GetTempPath(),"airspeed-ui-"+Guid.NewGuid()+".mxf"),Expected=500000};bad=new TransferJob{Remote="/missing.mxf",Local=Path.Combine(Path.GetTempPath(),"airspeed-ui-"+Guid.NewGuid()+".mxf")};after=new TransferJob{Remote="/0_88.mxf",Local=Path.Combine(Path.GetTempPath(),"airspeed-ui-"+Guid.NewGuid()+".mxf")};conflict=new TransferJob{Remote="/0_88.mxf",Local=Path.Combine(Path.GetTempPath(),"airspeed-ui-"+Guid.NewGuid()+".mxf")};File.WriteAllText(conflict.Local,"preservar");Call(view,"AddJob",job);Call(view,"AddJob",bad);Call(view,"AddJob",conflict);Call(view,"AddJob",after);Call(view,"NextJob");return;}
   if(job.Row.SubItems[2].Text!="Concluído"||job.Percent!=100||job.Bytes!=1048576||job.Seconds<=0)throw new Exception("Monitor de transferência não concluiu corretamente");
   ServerView other=(ServerView)tabs.TabPages[1].Controls[0];if(other.Busy)return;if(((ListView)Field(other,"files")).Items.Count<2)throw new Exception("Segunda aba sem listagem");if(((ListView)Field(view,"details")).Items.Count<5)throw new Exception("Painel de detalhes não preencheu");if(!bad.Row.SubItems[2].Text.StartsWith("Falhou:")||File.Exists(bad.Local)||after.Row.SubItems[2].Text!="Concluído"||after.Bytes!=1048576)throw new Exception("Fila não se recuperou da falha ou total desconhecido");if(!conflict.Row.SubItems[2].Text.StartsWith("Falhou:")||File.ReadAllText(conflict.Local)!="preservar")throw new Exception("Arquivo local sobrescrito sem autorização");File.Delete(conflict.Local);File.Delete(job.Local);File.Delete(after.Local);Console.WriteLine("UI smoke: 2 abas, metadados, detalhes, download e monitor aprovados");Environment.Exit(0);
  }catch(Exception ex){Console.Error.WriteLine(ex);Environment.Exit(1);}};timer.Start();Application.Run(form);
 }
}
