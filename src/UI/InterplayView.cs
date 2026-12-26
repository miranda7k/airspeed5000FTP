using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using MmIe.Core;
using MmIe.Core.Export;
using MmIe.Core.Interplay;
using MmIe.Core.Lista;
using MmIe.Core.Modelo;

namespace AirSpeed {
 // Folders of one Interplay, read when they are opened.
 class FolderTree:TreeView {
  InterplayClient client;public event Action<string> Problem;
  public Func<Func<IList<Asset>>,Action<IList<Asset>,Exception>,BackgroundWorker> Read;
  public FolderTree(){ShowLines=false;HideSelection=false;FullRowSelect=false;BorderStyle=BorderStyle.None;ItemHeight=26;ShowRootLines=true;DrawMode=TreeViewDrawMode.OwnerDrawText;}
  // The system colours for the selected folder are unreadable on the dark theme.
  protected override void OnDrawNode(DrawTreeNodeEventArgs e){
   if(e.Node==null||e.Bounds.Width<=0||e.Bounds.Height<=0)return;bool on=e.Node==SelectedNode;Rectangle box=new Rectangle(e.Bounds.Left,e.Bounds.Top,Math.Max(0,ClientSize.Width-e.Bounds.Left),e.Bounds.Height);
   using(Brush b=new SolidBrush(BackColor))e.Graphics.FillRectangle(b,box);
   if(on){e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;Ink.Fill(e.Graphics,new RectangleF(box.Left,box.Top+2,box.Width-4,box.Height-4),5,Color.FromArgb(37,67,94));}
   TextRenderer.DrawText(e.Graphics,e.Node.Text,Font,new Rectangle(box.Left+5,box.Top,Math.Max(0,box.Width-10),box.Height),on?Theme.Text:Enabled?ForeColor:Theme.Muted,TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
  }
  public void Open(InterplayClient c,string name){
   client=c;Nodes.Clear();if(c==null)return;TreeNode root=Nodes.Add(name);root.Tag=c.UriRaiz;root.Nodes.Add("…");root.Expand();SelectedNode=root;
  }
  public string Uri {get{return SelectedNode==null?null:SelectedNode.Tag as string;}}
  protected override void OnBeforeExpand(TreeViewCancelEventArgs e){base.OnBeforeExpand(e);TreeNode n=e.Node;if(n.Nodes.Count==1&&n.Nodes[0].Tag==null)Fill(n);}
  void Fill(TreeNode node){
   string uri=(string)node.Tag;InterplayClient from=client;node.Nodes[0].Text="Lendo…";node.Nodes[0].Tag="reading";
   Read(delegate{return from.ListarPasta(uri);},delegate(IList<Asset> list,Exception error){
    if(IsDisposed||client!=from||node.TreeView==null)return;
    if(error!=null){node.Collapse();node.Nodes.Clear();node.Nodes.Add("…");if(Problem!=null)Problem(error.Message);return;}
    Folders(node,list);
   });
  }
  // Also used with a listing that was read for another purpose.
  public void Folders(TreeNode node,IList<Asset> list){
   List<Asset> folders=new List<Asset>();foreach(Asset a in list)if(a.Tipo==TipoAsset.Pasta&&a.Uri!=null)folders.Add(a);
   folders.Sort(delegate(Asset a,Asset b){return String.Compare(NameOf(a),NameOf(b),StringComparison.CurrentCultureIgnoreCase);});
   HashSet<string> have=new HashSet<string>(StringComparer.OrdinalIgnoreCase);foreach(TreeNode n in node.Nodes)if(n.Tag is string&&(string)n.Tag!="reading")have.Add((string)n.Tag);
   if(have.Count==folders.Count&&folders.TrueForAll(delegate(Asset a){return have.Contains(a.Uri);}))return;
   BeginUpdate();node.Nodes.Clear();foreach(Asset a in folders){TreeNode n=node.Nodes.Add(NameOf(a));n.Tag=a.Uri;n.Nodes.Add("…");}EndUpdate();
  }
  public static string NameOf(Asset a){if(!String.IsNullOrEmpty(a.Nome))return a.Nome;string u=(a.Uri??"").TrimEnd('/');int i=u.LastIndexOf('/');return i<0?u:System.Uri.UnescapeDataString(u.Substring(i+1));}
 }

 class InterplaySession {public InterplayClient Client;public InterplayServer Server;public string Host;}

 class InterplayView:UserControl {
  sealed class Job {
   public readonly RowEntry Row=new RowEntry();public readonly TransferControl Token=new TransferControl();
   public Action<Job> Work;public Func<string> Done,Left;public volatile string Note="Na fila";public long Now,All=1;public bool Running,Ended;public volatile bool Light,Partial;
  }
  // Raised when there is something to edit; returns a message when it was not possible.
  // The last value says whether to go to the timeline or stay here to pick more.
  public Func<List<SourceMedia>,string,string,int,int,bool,string> Publish;public event Action SessionChanged,ServersChanged;
  internal Func<string,ITransporteSoap> Transport=delegate(string host){return new TransporteHttp(host);};
  internal Func<string,bool> Confirm=delegate(string text){return Theme.Message(text,"Interplay",MessageBoxButtons.YesNo)==DialogResult.Yes;};
  internal Action<string> Tell=delegate(string text){Theme.Message(text,"Conexão com o Interplay",MessageBoxButtons.OK,MessageBoxIcon.Warning);};
  internal InterplaySettings Options;
  internal bool Remember=true;internal Func<string> Decoder=delegate{return Thumbnails.Decoder(new Profile());};
  readonly Diagnostico diagnostics;
  readonly ComboBox server=new FlatCombo{Width=170,Margin=new Padding(4,7,12,0)};
  readonly TextBox user=new TextBox{Width=130,Margin=new Padding(4,8,12,0)},password=new TextBox{Width=130,UseSystemPasswordChar=true,Margin=new Padding(4,8,12,0)},search=new TextBox{Dock=DockStyle.Fill,Margin=new Padding(0,8,8,0)};
  readonly FolderTree tree=new FolderTree{Dock=DockStyle.Fill};readonly ListView list=Ui.List(),media=Ui.List();
  readonly Label state=Text2(),place=Text2(),title=new Label{Dock=DockStyle.Fill,AutoEllipsis=true,Font=new Font("Segoe UI Semibold",11),UseMnemonic=false,TextAlign=ContentAlignment.MiddleLeft,Margin=new Padding(0)},facts=Text2();
  readonly ClipPlayer player=new ClipPlayer{Dock=DockStyle.Fill,Margin=new Padding(0)};readonly RowList tasks=new RowList{Dock=DockStyle.Fill,Empty="Exportações e transferências aparecem aqui."};
  readonly DarkTabs lower=new DarkTabs{Dock=DockStyle.Fill};readonly System.Windows.Forms.Timer clock=new System.Windows.Forms.Timer{Interval=200};
  FlatButton connect,searching,export,edit,collect,transfer;ContextMenuStrip more;
  internal InterplaySession Session {get{return session;}}
  internal Diagnostico Diagnostics {get{return diagnostics;}}
  InterplaySession session;Asset current;TransferControl loading;int reading;string sortKey="Name";bool sortDown,away;
  readonly List<Asset> assets=new List<Asset>();readonly System.Windows.Forms.Timer choose=new System.Windows.Forms.Timer{Interval=280};
  static readonly string[] Columns={"Name","Video ID","Duration","Media Status","Type","Tracks","Creation Date","Created By","Workspace"};
  static readonly string[] Titles={"Nome","MOS","Duração","Mídia","Tipo","Trilhas","Criado em","Criado por","Workspace"};
  static readonly int[] Widths={186,108,88,62,84,96,130,92,100};

  static Label Text2(){return Theme.Keep(new Label{Dock=DockStyle.Fill,AutoEllipsis=true,ForeColor=Theme.Muted,BackColor=Color.Transparent,TextAlign=ContentAlignment.MiddleLeft,UseMnemonic=false,Margin=new Padding(0)});}
  static TableLayoutPanel Rows(params float[] heights){TableLayoutPanel t=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=heights.Length,Margin=new Padding(0)};t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));foreach(float h in heights)t.RowStyles.Add(h>0?new RowStyle(SizeType.Absolute,h):new RowStyle(SizeType.Percent,100));return t;}
  static Label Caption(string text){return Theme.Keep(new Label{Text=text,AutoSize=true,ForeColor=Theme.Muted,Margin=new Padding(0,11,0,0)});}

  public bool Busy {get{foreach(RowEntry r in tasks.Rows)if(!((Job)r.Tag).Ended)return true;return false;}}

  // Another connection works with the same servers, paths and preferences as the first one.
  public InterplayView(Diagnostico log,InterplayView like){
   diagnostics=log;if(like==null)Options=IngestStore.Load<InterplaySettings>("interplay.xml");else{Options=like.Options;Transport=like.Transport;Confirm=like.Confirm;Tell=like.Tell;Remember=like.Remember;Decoder=like.Decoder;}
   TableLayoutPanel page=Rows(48,0);page.Padding=new Padding(10,6,10,10);Controls.Add(page);
   TableLayoutPanel head=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=3,RowCount=1,Margin=new Padding(0)};head.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));head.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));head.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));head.RowStyles.Add(new RowStyle(SizeType.Percent,100));page.Controls.Add(head,0,0);
   FlowLayoutPanel login=new FlowLayoutPanel{AutoSize=true,WrapContents=false,Margin=new Padding(0)};head.Controls.Add(login,0,0);
   login.Controls.Add(Caption("Servidor"));login.Controls.Add(server);login.Controls.Add(Caption("Usuário"));login.Controls.Add(user);login.Controls.Add(Caption("Senha"));login.Controls.Add(password);
   connect=Ui.Button(login,"Conectar",Connect);head.Controls.Add(state,1,0);state.Padding=new Padding(10,0,0,0);
   FlowLayoutPanel gear=new FlowLayoutPanel{AutoSize=true,WrapContents=false,Margin=new Padding(0)};head.Controls.Add(gear,2,0);
   more=new ContextMenuStrip();more.Items.Add("Servidores do Interplay…",null,delegate{Safe(EditServers);});more.Items.Add("Caminhos da ISIS…",null,delegate{Safe(EditPaths);});more.Items.Add(new ToolStripSeparator());
   more.Items.Add("Salvar a lista em CSV…",null,delegate{Safe(SaveCsv);});more.Items.Add("Salvar o AAF do clipe selecionado…",null,delegate{Safe(SaveAaf);});more.Items.Add("Coletar contratos do servidor (WSDL)…",null,delegate{Safe(CollectContracts);});more.Items.Add("Abrir registro das transferências",null,delegate{Safe(delegate{Directory.CreateDirectory(IsisTransfer.DirectoryPath);System.Diagnostics.Process.Start(IsisTransfer.DirectoryPath);});});
   Control tool=null;tool=Ui.Tool(gear,Glyph.Gear,"Servidores, caminhos e ferramentas",delegate{more.Show(tool,new Point(0,tool.Height));});tool.ContextMenuStrip=more;
   password.KeyDown+=delegate(object s,KeyEventArgs e){if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;connect.PerformClick();}};

   TableLayoutPanel body=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=5,RowCount=1,Margin=new Padding(0)};foreach(float w in new float[]{210,Grip.Thick,0,Grip.Thick,466})body.ColumnStyles.Add(w>0?new ColumnStyle(SizeType.Absolute,w):new ColumnStyle(SizeType.Percent,100));body.RowStyles.Add(new RowStyle(SizeType.Percent,100));page.Controls.Add(body,0,1);
   Card folders=new Card{Title="Pastas",Dock=DockStyle.Fill,Margin=new Padding(0)};folders.Controls.Add(tree);body.Controls.Add(folders,0,0);
   Card found=new Card{Title="Materiais",Dock=DockStyle.Fill,Margin=new Padding(0)};body.Controls.Add(found,2,0);
   TableLayoutPanel middle=Rows(44,0,24);found.Controls.Add(middle);
   TableLayoutPanel find=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=new Padding(0)};find.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));find.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));find.RowStyles.Add(new RowStyle(SizeType.Percent,100));middle.Controls.Add(find,0,0);
   find.Controls.Add(search,0,0);searching=Ui.Button(null,"Buscar",Search,Tone.Info,Glyph.Play);searching.Icon=Glyph.None;find.Controls.Add(searching,1,0);
   Ui.Tips.SetToolTip(search,"Procura no nome e no MOS, em todo o Interplay. Esc volta para a pasta.");search.KeyDown+=delegate(object s,KeyEventArgs e){if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;searching.PerformClick();}else if(e.KeyCode==Keys.Escape){e.SuppressKeyPress=true;search.Text="";if(away)Back();}};
   middle.Controls.Add(list,0,1);list.Margin=new Padding(0);middle.Controls.Add(place,0,2);
   for(int i=0;i<Columns.Length;i++)list.Columns.Add(Titles[i],Widths[i]);list.SmallImageList=Kinds();list.ShowItemToolTips=true;
   list.ColumnClick+=delegate(object s,ColumnClickEventArgs e){string key=Columns[e.Column];sortDown=key==sortKey&&!sortDown;sortKey=key;Render();};
   // Moving through the list with the arrows does not open every material on the way.
   choose.Tick+=delegate{choose.Stop();OpenSelected(false);};list.SelectedIndexChanged+=delegate{choose.Stop();if(list.SelectedItems.Count==1)choose.Start();Buttons();};
   list.DoubleClick+=delegate{Enter2();};

   TableLayoutPanel side=Rows(0,Grip.Thick,130);side.Margin=new Padding(0);body.Controls.Add(side,4,0);
   Grip.Column(body,1,0,130,260,"interplay.pastas");Grip.Column(body,3,4,370,260,"interplay.player");Grip.Row(side,1,2,90,440,"interplay.tarefas");
   Card view=new Card{Dock=DockStyle.Fill,Margin=new Padding(0)};side.Controls.Add(view,0,0);
   TableLayoutPanel v=Rows(24,20,0,44);view.Controls.Add(v);v.Controls.Add(title,0,0);v.Controls.Add(facts,0,1);v.Controls.Add(player,0,2);
   FlowLayoutPanel actions=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=false,Margin=new Padding(0),Padding=new Padding(0,4,0,0)};v.Controls.Add(actions,0,3);
   collect=Ui.Button(actions,"Adicionar à timeline",Collect,Tone.Success,Glyph.Plus);edit=Ui.Button(actions,"Montar e Publicar",SendToEditor,Tone.Primary,Glyph.Send);export=Ui.Button(actions,"Exportar…",Export,Tone.Info,Glyph.Download);transfer=Ui.Button(actions,"Outra ISIS…",Transfer,Tone.Secondary,Glyph.Upload);
   Ui.Tips.SetToolTip(collect,"Coloca o trecho no fim da timeline do AirSpeed aberto e continua aqui, para escolher mais, também de outro Interplay");Ui.Tips.SetToolTip(edit,"Coloca o trecho na timeline do AirSpeed aberto e vai para ela");Ui.Tips.SetToolTip(export,"Grava o trecho em um arquivo MXF ou MP4");Ui.Tips.SetToolTip(transfer,"Copia a mídia original dos materiais selecionados para outro sistema");Fluid.Wrap(actions,v,3);
   side.Controls.Add(lower,0,2);TabPage one=new TabPage("Tarefas"),two=new TabPage("Arquivos de mídia");lower.TabPages.Add(one);lower.TabPages.Add(two);one.Controls.Add(tasks);two.Controls.Add(media);
   media.Columns.Add("Trilha",48);media.Columns.Add("Estado",64);media.Columns.Add("Tamanho",76);media.Columns.Add("Arquivo",240);Ui.FillLast(media,200);media.ShowItemToolTips=true;
   tasks.Removed+=delegate(RowEntry r){Job j=(Job)r.Tag;if(j.Ended){tasks.Rows.Remove(r);tasks.Sync();}else{j.Token.Cancelled=true;if(!j.Running){j.Ended=true;tasks.Rows.Remove(r);tasks.Sync();}}};
   tree.Read=Read;tree.Problem+=delegate(string t){place.Text=t;};tree.AfterSelect+=delegate(object s,TreeViewEventArgs e){if(e.Node.Tag is string&&(string)e.Node.Tag!="reading")OpenFolder((string)e.Node.Tag,e.Node.FullPath.Replace("\\"," › "));};
   // After a search, a click on the folder that is already selected brings its content back.
   tree.NodeMouseClick+=delegate(object s,TreeNodeMouseClickEventArgs e){if(away&&e.Node==tree.SelectedNode)Back();};
   player.Failed+=delegate(string t){facts.ForeColor=Theme.WarningText;facts.Text="Reprodução: "+t;};
   clock.Tick+=delegate{Tick();};clock.Start();
   Disposed+=delegate{clock.Dispose();choose.Dispose();more.Dispose();if(loading!=null)loading.Cancelled=true;foreach(RowEntry r in tasks.Rows)((Job)r.Tag).Token.Cancelled=true;};
   string bad=null;if(like==null)try{Options.Servers=InterplayServer.Merge(InterplayServer.Shared(AppDomain.CurrentDomain.BaseDirectory),Options.Servers);}catch(Exception e){bad=InterplayServer.SharedFile+": "+e.Message;Log.Write(bad);}
   user.Text=Options.LastUser;ShowServers();NothingOpen("Conecte ao Interplay e escolha um material.");
   if(bad!=null){state.ForeColor=Theme.WarningText;state.Text=bad;}else state.Text=Options.Servers.Count==0?"Cadastre os servidores na engrenagem, à direita.":"A senha não é gravada.";
  }
  void Safe(Action action){try{action();}catch(Exception e){Theme.Message(e.Message,"Interplay",MessageBoxButtons.OK,MessageBoxIcon.Warning);}}
  internal void SaveOptions(){if(!Remember)return;try{IngestStore.Save("interplay.xml",Options);}catch(IOException e){Log.Write("Opções do Interplay não salvas: "+e.Message);}}
  internal void ShowServers(){
   string name=server.SelectedItem==null?Options.LastServer:server.SelectedItem.ToString();server.Items.Clear();foreach(InterplayServer s in Options.Servers)server.Items.Add(s);
   server.SelectedIndex=server.Items.Count==0?-1:Math.Max(0,Options.Servers.FindIndex(delegate(InterplayServer s){return s.Name==name;}));
  }
  // Picks the first server that is not open in another tab.
  internal void Suggest(List<string> open){int i=Options.Servers.FindIndex(delegate(InterplayServer s){return !open.Contains(s.Name);});if(open.Count>0&&i>=0)server.SelectedIndex=i;}
  static BackgroundWorker Work(Action work,Action<Exception> done){BackgroundWorker w=new BackgroundWorker();w.DoWork+=delegate{work();};w.RunWorkerCompleted+=delegate(object s,RunWorkerCompletedEventArgs e){w.Dispose();done(e.Error);};w.RunWorkerAsync();return w;}
  BackgroundWorker Read(Func<IList<Asset>> work,Action<IList<Asset>,Exception> done){IList<Asset> r=null;return Work(delegate{r=work();},delegate(Exception e){if(!IsDisposed)done(r,e);});}

  // ---- Connection ------------------------------------------------------------------------------
  // The backup machine answers only when the first one cannot be reached; a refused password is never tried again.
  internal static InterplaySession Enter(InterplayServer s,string name,string secret,Func<string,ITransporteSoap> transport,Diagnostico log){
   Credenciais who=new Credenciais(name,secret);
   try{return new InterplaySession{Client=InterplayClient.Entrar(transport(s.Host),who,log,null,s.Name),Server=s,Host=s.Host};}
   catch(ConexaoException first){
    if(s.Backup=="")throw;
    try{return new InterplaySession{Client=InterplayClient.Entrar(transport(s.Backup),who,log,null,s.Name),Server=s,Host=s.Backup};}
    catch(ConexaoException second){throw new ConexaoException(first.Message+"\n\nReserva: "+second.Message,second);}
   }
  }
  void Connect(){
   if(session!=null){if(Busy)throw new InvalidOperationException("Aguarde as tarefas terminarem.");Disconnect();return;}
   InterplayServer s=server.SelectedItem as InterplayServer;if(s==null){EditServers();return;}
   string name=user.Text.Trim(),secret=password.Text;if(name==""||secret=="")throw new ArgumentException("Digite usuário e senha do Interplay.");
   connect.Enabled=false;state.ForeColor=Theme.Muted;state.Text="Conectando a "+s.Name+"…";InterplaySession made=null;
   Work(delegate{made=Enter(s,name,secret,Transport,diagnostics);},delegate(Exception e){
    if(IsDisposed)return;connect.Enabled=true;password.Text="";
    if(e!=null){state.ForeColor=Theme.DangerText;state.Text=e.Message.Replace("\n\n"," ");password.Focus();
     if(e is ConexaoException)Tell(e.Message+"\n\nConfira na engrenagem, em Servidores do Interplay, as máquinas cadastradas para “"+s.Name+"”: "+s.Host+(s.Backup==""?"":" e "+s.Backup)+". Devem ser os lookups, não o Engine.");
     return;}
    session=made;Options.LastServer=s.Name;Options.LastUser=name;SaveOptions();server.Enabled=user.Enabled=password.Enabled=false;
    connect.Text="Desconectar";connect.Tone=Tone.Danger;connect.Icon=Glyph.Close;state.ForeColor=Theme.GoText;state.Text="Conectado • "+made.Client.Workgroup+(made.Host!=s.Host?" • pela reserva "+made.Host:"");
    tree.Open(made.Client,made.Client.Workgroup);Buttons();if(SessionChanged!=null)SessionChanged();
   });
  }
  void Disconnect(){
   session=null;reading++;tree.Open(null,"");assets.Clear();Render();place.Text="";media.Items.Clear();NothingOpen("Conecte ao Interplay e escolha um material.");server.Enabled=user.Enabled=password.Enabled=true;
   connect.Text="Conectar";connect.Tone=Tone.Success;connect.Icon=Glyph.Play;state.ForeColor=Theme.Muted;state.Text="Desconectado.";Buttons();if(SessionChanged!=null)SessionChanged();
  }
  void NothingOpen(string text){if(loading!=null)loading.Cancelled=true;loading=null;current=null;title.Text="Nenhum material aberto";facts.ForeColor=Theme.Muted;facts.Text="";player.Unload(text);Buttons();}

  // ---- Folders, search and list ----------------------------------------------------------------
  void OpenFolder(string uri,string name){
   if(session==null)return;away=false;int turn=++reading;InterplayClient c=session.Client;TreeNode node=tree.SelectedNode;place.Text="Lendo "+name+"…";
   Read(delegate{return c.ListarPasta(uri);},delegate(IList<Asset> r,Exception e){if(turn!=reading)return;if(e!=null){assets.Clear();Render();place.Text=e.Message;return;}if(node!=null&&(node.Tag as string)==uri)tree.Folders(node,r);Fill(r,name);});
  }
  void Back(){if(tree.SelectedNode!=null)OpenFolder(tree.Uri,tree.SelectedNode.FullPath.Replace("\\"," › "));}
  // Opens a folder, keeping the tree on it, or plays a material.
  void Enter2(){
   choose.Stop();if(list.SelectedItems.Count!=1)return;Asset a=(Asset)list.SelectedItems[0].Tag;if(a.Tipo!=TipoAsset.Pasta){OpenSelected(true);return;}
   if(!away&&tree.SelectedNode!=null)foreach(TreeNode n in tree.SelectedNode.Nodes)if((n.Tag as string)==a.Uri){tree.SelectedNode=n;return;}
   OpenFolder(a.Uri,FolderTree.NameOf(a));away=true;
  }
  // The list keeps the focus after a choice, so the player keys work from it too.
  protected override bool ProcessCmdKey(ref Message m,Keys key){
   if(list.Focused){
    if(key==Keys.Enter){Enter2();return true;}
    if(key==Keys.Back&&session!=null){if(away)Back();else if(tree.SelectedNode!=null&&tree.SelectedNode.Parent!=null)tree.SelectedNode=tree.SelectedNode.Parent;return true;}
    if(list.SelectedItems.Count==1&&list.SelectedItems[0].Tag==current&&player.Command(key))return true;
   }
   return base.ProcessCmdKey(ref m,key);
  }
  static ImageList Kinds(){
   ImageList l=new ImageList{ImageSize=new Size(18,24),ColorDepth=ColorDepth.Depth32Bit};
   foreach(TipoAsset kind in new TipoAsset[]{TipoAsset.Pasta,TipoAsset.MasterClip,TipoAsset.Sequence}){
    Bitmap b=new Bitmap(18,24);using(Graphics g=Graphics.FromImage(b)){
     if(kind==TipoAsset.Pasta)Icons.Draw(g,Glyph.Folder,new RectangleF(1,4,15,15),Theme.AccentText);
     else if(kind==TipoAsset.MasterClip)using(Pen p=new Pen(Theme.Muted,1.4f)){g.DrawRectangle(p,2,7,12,9);g.DrawLine(p,5,7,5,16);g.DrawLine(p,11,7,11,16);}
     else using(Brush k=new SolidBrush(Theme.Muted)){g.FillRectangle(k,2,7,8,3);g.FillRectangle(k,6,11,8,3);g.FillRectangle(k,2,15,10,3);}
    }
    l.Images.Add(kind.ToString(),b);
   }
   return l;
  }
  void Search(){
   if(session==null)throw new InvalidOperationException("Conecte ao Interplay para buscar.");
   string text=search.Text.Trim();if(text==""){Back();return;}
   away=true;int turn=++reading;InterplayClient c=session.Client;place.Text="Buscando “"+text+"”…";string partial="";
   Read(delegate{return Find(c,text,500,delegate(string m){partial=m;});},delegate(IList<Asset> r,Exception e){if(turn!=reading)return;if(e!=null){place.Text=e.Message;return;}Fill(r,"Busca “"+text+"”"+(r.Count>=500?" • limite de 500 por campo, refine o texto":"")+partial);});
  }
  // Name and MOS, without repeating a material found by both.
  internal static IList<Asset> Find(InterplayClient c,string text,int max,Action<string> note){
   List<Asset> all=new List<Asset>();HashSet<string> seen=new HashSet<string>();IList<Asset> byCode=null;
   foreach(Asset a in c.Buscar(c.UriRaiz,text,max))if(seen.Add(a.Uri))all.Add(a);
   try{byCode=c.Buscar(c.UriRaiz,text,max,"Video ID");}catch(InterplayException e){note(" • sem busca por MOS neste servidor ("+e.Codigo+")");}
   if(byCode!=null)foreach(Asset a in byCode)if(seen.Add(a.Uri))all.Insert(0,a);
   return all;
  }
  void Fill(IList<Asset> found,string where){assets.Clear();assets.AddRange(found);Render();int clips=0;foreach(Asset a in assets)if(a.Tipo!=TipoAsset.Pasta)clips++;place.Text=where+" • "+clips+(clips==1?" material":" materiais");}
  static string Cell(Asset a,string key){
   if(key=="Name")return FolderTree.NameOf(a);
   if(key=="Type")return a.Tipo==TipoAsset.Pasta?"Pasta":a.Tipo==TipoAsset.MasterClip?"Master clip":a.Tipo==TipoAsset.Sequence?"Sequence":a.TipoBruto??"";
   if(key=="Media Status")return a.MediaStatus=="online"?"Online":a.MediaStatus=="offline"?"Offline":a.MediaStatus=="partial"?"Parcial":ColunasDaLista.ValorDe(a,key);
   return ColunasDaLista.ValorDe(a,key);
  }
  void Render(){
   IComparer<Asset> by=ColunasDaLista.Comparador(sortKey,sortDown);
   List<Asset> order=new List<Asset>(assets);order.Sort(delegate(Asset a,Asset b){bool x=a.Tipo==TipoAsset.Pasta,y=b.Tipo==TipoAsset.Pasta;return x!=y?(x?-1:1):by.Compare(a,b);});
   List<ListViewItem> items=new List<ListViewItem>();
   foreach(Asset a in order){string[] cells=new string[Columns.Length];for(int i=0;i<cells.Length;i++)cells[i]=Cell(a,Columns[i]);items.Add(new ListViewItem(cells){Tag=a,ImageKey=a.Tipo.ToString(),ToolTipText=a.Caminho??"",ForeColor=a.Tipo==TipoAsset.Pasta||a.MediaStatus=="offline"?Theme.Muted:Theme.Text});}
   for(int i=0;i<Columns.Length;i++)list.Columns[i].Text=Titles[i]+(Columns[i]==sortKey?sortDown?"  ▼":"  ▲":"");
   list.BeginUpdate();list.Items.Clear();list.Items.AddRange(items.ToArray());list.EndUpdate();Buttons();
  }
  void Buttons(){
   if(edit==null||collect==null||export==null||transfer==null)return;int n=0;foreach(ListViewItem i in list.SelectedItems)if(((Asset)i.Tag).Tipo!=TipoAsset.Pasta)n++;
   edit.Enabled=collect.Enabled=export.Enabled=player.Ready;transfer.Enabled=session!=null&&n>0;searching.Enabled=session!=null;
  }

  // ---- Material --------------------------------------------------------------------------------
  string Local(string path){return PathRule.Map(Options.Paths,path);}
  void OpenSelected(bool playNow){
   if(session==null||list.SelectedItems.Count!=1)return;Asset a=(Asset)list.SelectedItems[0].Tag;if(a.Tipo==TipoAsset.Pasta)return;
   if(a==current&&(player.Ready||loading!=null)){if(playNow&&player.Ready&&!player.Playing)player.Toggle();return;}
   NothingOpen("Localizando a mídia…");current=a;title.Text=FolderTree.NameOf(a);facts.Text=(String.IsNullOrEmpty(a.VideoId)?"":"MOS "+a.VideoId+"   ")+(a.Duracao??"")+"   "+(a.Tracks??"");
   InterplayClient c=session.Client;TransferControl token=loading=new TransferControl();List<string> warnings=new List<string>();List<SourceMedia> pieces=null;IList<ArquivoDeMidia> files=null;FontesDeMidia sources=null;bool tone=false;string tool=null;
   Work(delegate{
    if(a.Tipo==TipoAsset.MasterClip)try{files=c.ObterArquivos(a.Uri);}catch(InterplayException){}
    sources=new ResolvedorDeFontes(c).Resolver(a);token.Check();
    tool=Decoder();if(tool==null)throw new FileNotFoundException("FFmpeg não encontrado.");
    FfmpegRenderer r=new FfmpegRenderer(tool);tone=r.CanToneMap(token);pieces=InterplayMedia.Load(sources,FolderTree.NameOf(a),Local,r,token,warnings);
   },delegate(Exception e){
    if(IsDisposed||token.Cancelled||loading!=token)return;loading=null;ShowFiles(files,sources);
    if(e!=null){facts.ForeColor=Theme.WarningText;player.Unload(e.Message);Buttons();return;}
    MmIe.Core.Tempo.Timecode start=sources.Start;MmIe.Core.Tempo.TaxaDeQuadros rate=sources.Taxa;bool drop=sources.DropFrame;
    player.Clock=delegate(double t){return MmIe.Core.Tempo.Timecode.DeQuadros(start.Quadros+(long)Math.Round(t*rate.PorSegundo),rate,drop).ToString();};
    player.Load2(tool,pieces,tone);int gaps=0;foreach(SourceMedia m in pieces)if(m.Black)gaps++;if(pieces.Count>1)facts.Text+="   "+pieces.Count+" cortes"+(gaps==0?"":gaps==1?" • 1 trecho vazio, em preto":" • "+gaps+" trechos vazios, em preto");
    if(warnings.Count>0){facts.ForeColor=Theme.WarningText;facts.Text=String.Join(" ",warnings.ToArray());}Ui.Tips.SetToolTip(facts,facts.Text);
    Buttons();if(playNow)player.Toggle();
   });
  }
  void ShowFiles(IList<ArquivoDeMidia> files,FontesDeMidia sources){
   media.Items.Clear();
   if(files!=null)foreach(ArquivoDeMidia f in files){string p=Local(CaminhoDeRede.ParaWindows(f.Caminho)??"");media.Items.Add(new ListViewItem(new string[]{f.Trilha??"",f.Online?"Online":f.Status??"",Ui.Size(f.Tamanho),p}){ToolTipText=p+"\n"+(f.Formato??""),ForeColor=f.Online?Theme.Text:Theme.WarningText});}
   else if(sources!=null&&sources.ComCortes)foreach(Peca p in sources.PecasDeVideo)media.Items.Add(new ListViewItem(new string[]{"V1","Online","",Local(p.Arquivo)}){ToolTipText=Local(p.Arquivo)});
   else if(sources!=null){media.Items.Add(new ListViewItem(new string[]{"V1","Online","",Local(sources.Video)}));int n=1;foreach(string x in sources.Audios)media.Items.Add(new ListViewItem(new string[]{"A"+n++,"Online","",Local(x)}));}
  }
  // Another tab must not go on playing in the background.
  public void Pause(){player.Pause();}
  void SendToEditor(){Send(true);}
  void Collect(){if(Send(false)){double t=player.To-player.From;state.ForeColor=Theme.GoText;state.Text="Na timeline: “"+FolderTree.NameOf(current)+"” • "+Timecode.Format(t)+". Escolha outro ou abra Montar e Publicar.";}}
  bool Send(bool go){
   if(!player.Ready||current==null||session==null)return false;player.Pause();List<SourceMedia> chosen=player.Selection();foreach(SourceMedia m in chosen)m.Origin="Interplay "+session.Server.Name;
   string problem=Publish==null?"Abra a aba de um AirSpeed.":Publish(chosen,FolderTree.NameOf(current),current.VideoId??"",player.Left2,player.Right2,go);
   if(!String.IsNullOrEmpty(problem))throw new InvalidOperationException(problem);return true;
  }

  // ---- Tasks -----------------------------------------------------------------------------------
  void Enqueue(string name,string sub,Action<Job> work,Func<string> done,Func<string> left=null){Job j=new Job{Work=work,Done=done,Left=left};j.Row.Tag=j;j.Row.Title=name;j.Row.Sub=sub;j.Row.Percent=0;j.Token.Progress=delegate(long d,long t){Interlocked.Exchange(ref j.All,Math.Max(1,t));Interlocked.Exchange(ref j.Now,d);};tasks.Rows.Add(j.Row);lower.SelectedIndex=0;Next();Tick();}
  // One at a time: conversions already use the whole processor, and two copies would share the same network.
  // A transfer that only waits for the destination to index the media does not hold the next one.
  void Next(){
   foreach(RowEntry r in tasks.Rows){Job j=(Job)r.Tag;if(j.Running&&!j.Light)return;}
   foreach(RowEntry r in tasks.Rows){Job j=(Job)r.Tag;if(j.Ended||j.Running)continue;j.Running=true;j.Note="Preparando";
    Work(delegate{j.Token.Check();j.Work(j);},delegate(Exception e){
     j.Running=false;j.Ended=true;if(IsDisposed)return;
     j.Row.Percent=-1;j.Row.Waits=false;j.Row.Mark=e==null?RowMark.Done:e is OperationCanceledException?RowMark.None:RowMark.Failed;if(e==null&&j.Row.Steps!=null)j.Row.Step=j.Row.Steps.Length;bool partial=e==null&&j.Partial;if(partial){j.Row.Mark=RowMark.Warning;j.Row.Step=4;}j.Row.BadgeColor=partial?Theme.Warning:e==null?Theme.Go:e is OperationCanceledException?Theme.Muted:Theme.Danger;j.Row.Badge=partial?"Registrada":e==null?"Concluída":e is OperationCanceledException?"Cancelada":"Falhou";
     j.Row.Note=e==null?j.Done():(e is OperationCanceledException?"":e.Message)+(j.Left==null?"":j.Left());j.Row.NoteColor=partial?Theme.WarningText:e==null?Theme.GoText:Theme.DangerText;Log.Write("Interplay • "+j.Row.Title+": "+j.Row.Badge+" "+j.Row.Note);Ui.Tips.SetToolTip(tasks,e==null||e is OperationCanceledException?"":j.Row.Title+": "+j.Row.Note);tasks.Sync();Next();
    });return;}
  }
  static readonly string[] Steps={"Ler","Copiar","Conferir","Check-in","Online"};
  static int StepOf(string note,int before){return note.StartsWith("Copiando")||note.StartsWith("Comparando")?1:note.StartsWith("Conferindo")||note.StartsWith("Publicando")?2:note.StartsWith("Dando tempo")||note.StartsWith("Lendo AAF")||note.StartsWith("Enviando")?3:note.StartsWith("Aguardando a mídia")?4:before;}
  void Tick(){
   Next();bool any=false;double sum=0;int working=0;
   foreach(RowEntry r in tasks.Rows){Job j=(Job)r.Tag;if(j.Ended)continue;working++;double part=j.Running?Interlocked.Read(ref j.Now)*1.0/Interlocked.Read(ref j.All):0;sum+=j.Light?1:part;if(r.Steps!=null&&j.Running){r.Step=Math.Min(r.Steps.Length-1,StepOf(j.Note,r.Step));r.Part=r.Step==1?Math.Min(1,part*2):r.Step==2?Math.Max(0,part*2-1):0;r.Waits=r.Step==0||r.Step>2;}}
   Taskbar.Report(tasks,working==0?-1:sum/working);
   foreach(RowEntry r in tasks.Rows){Job j=(Job)r.Tag;if(j.Ended)continue;any=true;r.Percent=j.Running?Interlocked.Read(ref j.Now)*100.0/Interlocked.Read(ref j.All):0;r.Badge=j.Running?r.Percent.ToString("0")+"%":"Na fila";r.BadgeColor=Theme.Accent;r.Note=j.Token.Cancelled?"Cancelando":j.Note;r.NoteColor=null;}if(any)tasks.Sync();}

  internal void ExportTo(string output){
   if(!player.Ready)throw new InvalidOperationException("Abra um material.");
   string ext=Path.GetExtension(output).ToLowerInvariant();if(ext!=".mxf"&&ext!=".mp4")throw new ArgumentException("Escolha MXF ou MP4.");
   if(output.IndexOf(IsisTransfer.MediaFolder,StringComparison.OrdinalIgnoreCase)>=0)throw new InvalidOperationException("Não é permitido exportar para dentro de Avid MediaFiles.");
   if(File.Exists(output)||File.Exists(output+".part"))throw new IOException("Já existe um arquivo com este nome. Escolha outro.");
   RenderJob job=new RenderJob{Profile=PublishFiles.DefaultProfile(),VideoId="EXPORT",Left=player.Left2,Right=player.Right2,Inputs=player.Selection()};if(job.Inputs.Count==0)throw new InvalidOperationException("O trecho está vazio.");
   Enqueue(Path.GetFileName(output),Path.GetDirectoryName(output),delegate(Job j){
    FfmpegRenderer r=new FfmpegRenderer(Decoder()){Patient=true};r.Stage=delegate(string t){j.Note=t;};InterplayMedia.Export(r,job,output,ext==".mp4",j.Token);
   },delegate{return Timecode.Format(InterplayMedia.Length(job.Inputs))+" • "+Ui.Size(new FileInfo(output).Length);});
  }
  void Export(){
   using(SaveFileDialog d=new SaveFileDialog{Title="Exportar o trecho entre Entrada e Saída",Filter="MXF XDCAM HD422 50 Mb/s (*.mxf)|*.mxf|MP4 leve 720p (*.mp4)|*.mp4",OverwritePrompt=false,AddExtension=true,FileName=InterplayMedia.FileName(FolderTree.NameOf(current))}){
    d.FilterIndex=Options.ExportFormat=="mp4"?2:1;if(Directory.Exists(Options.ExportFolder))d.InitialDirectory=Options.ExportFolder;
    if(d.ShowDialog(this)!=DialogResult.OK)return;string path=Path.ChangeExtension(d.FileName,d.FilterIndex==2?".mp4":".mxf");
    ExportTo(path);Options.ExportFolder=Path.GetDirectoryName(path);Options.ExportFormat=d.FilterIndex==2?"mp4":"mxf";SaveOptions();
   }
  }

  // Read-only: the AAF that the Interplay itself delivers, to compare with the ones made here.
  void SaveAaf(){
   if(session==null)throw new InvalidOperationException("Conecte no Interplay primeiro.");Asset a=list.SelectedItems.Count==1?(Asset)list.SelectedItems[0].Tag:null;if(a==null||a.Tipo!=TipoAsset.MasterClip)throw new InvalidOperationException("Selecione um master clip na lista.");
   using(SaveFileDialog d=new SaveFileDialog{Title="Salvar o AAF do clipe",Filter="AAF (*.aaf)|*.aaf",FileName=InterplayMedia.FileName(FolderTree.NameOf(a))+".aaf"})if(d.ShowDialog(this)==DialogResult.OK)SaveAafTo(a,d.FileName,delegate(Exception e){if(e!=null)Tell("O AAF não foi salvo. "+e.Message);else Tell("AAF salvo em "+d.FileName+".");});
  }
  internal void SaveAafTo(Asset a,string path,Action<Exception> done){
   InterplayClient client=session.Client;Work(delegate{byte[] aaf=client.CriarGetLatest().Download(a.Uri,CancellationToken.None);using(MemoryStream m=new MemoryStream(aaf))MmIe.Core.Ingest.CheckInAaf.ValidarAssinatura(m);File.WriteAllBytes(path,aaf);},delegate(Exception e){if(!IsDisposed)done(e);});
  }

  // ---- ISIS to ISIS ----------------------------------------------------------------------------
  void Transfer(){
   List<Asset> chosen=new List<Asset>();foreach(ListViewItem i in list.SelectedItems){Asset a=(Asset)i.Tag;if(a.Tipo==TipoAsset.MasterClip||a.Tipo==TipoAsset.Sequence)chosen.Add(a);}
   if(chosen.Count==0)throw new InvalidOperationException("Escolha master clips ou sequences.");
   using(IsisDialog d=new IsisDialog(Options,chosen.Count,session)){d.Transport=Transport;d.Log=diagnostics;if(d.ShowDialog(this)!=DialogResult.OK)return;
    SaveOptions();TransferTo(chosen,d.Root,d.Folder,d.Destination,d.Bin);}
  }
  internal void TransferTo(List<Asset> chosen,string root,string folder,InterplaySession destination,string bin){
   string target=IsisTransfer.Target(root,folder);InterplaySession from=session;
   if(destination!=null&&String.IsNullOrEmpty(bin))throw new ArgumentException("Escolha a pasta do Interplay de destino.");
   if(!Confirm("Copiar a mídia original de "+chosen.Count+(chosen.Count==1?" material":" materiais")+" para:\n"+target+"\n\n"+(destination==null?"O material não será registrado no Interplay de destino.":"Depois da cópia conferida, registrar em "+destination.Client.Workgroup+":\n"+bin)+"\n\nNada é apagado nem substituído. Esta função ainda não foi homologada em um par de sistemas reais: comece por um material de teste.\n\nContinuar?"))return;
   foreach(Asset each in chosen){Asset a=each;IsisRecord record=new IsisRecord{Name=FolderTree.NameOf(a),Mos=a.VideoId??"",SourceUri=a.Uri,SourceServer=from.Server.Name,Target=target,Bin=bin??"",TargetServer=destination==null?"":destination.Server.Name};
    Enqueue(record.Name,"Para "+target,delegate(Job j){
     if(destination!=null){j.Note="Conferindo a pasta do destino";IsisTransfer.Preflight(record,destination.Client);j.Token.Check();}
     IsisTransfer t=new IsisTransfer(j.Token,delegate(string s){j.Note=s;});j.Note="Lendo os arquivos do material";
     record.Files=IsisTransfer.Files(from.Client,a,Local,j.Token);t.Copy(record);
     if(destination!=null){t.Settle(record);t.Register(record,from.Client,destination.Client);j.Light=true;j.Partial=!t.Online(record,destination.Client,300);}
    },delegate{return record.Stage+(record.Detail==""?"":" • "+record.Detail)+" • "+record.Files.Count+" arquivos";},
    // A cancelled or refused transfer says whether the media stayed at the destination.
    delegate{return record.Stage=="Mídia no destino"||record.Stage.StartsWith("Lendo AAF")||record.Stage.Contains("check-in")||record.Stage.Contains("Check-in")?" A mídia já copiada ficou no destino; repetir aproveita a cópia.":"";});
    RowEntry row=tasks.Rows[tasks.Rows.Count-1];row.Steps=destination==null?new string[]{"Ler","Copiar","Conferir"}:Steps;}
  }

  // ---- Tools -----------------------------------------------------------------------------------
  static bool Ask(IWin32Window owner,string caption,string hint,ref string text,Action<string> check){
   string value=text;bool ok=false;
   using(Form f=new Form{Text=caption,ClientSize=new Size(560,330),StartPosition=FormStartPosition.CenterParent,MinimizeBox=false,MaximizeBox=false,Font=new Font("Segoe UI",9)}){
    TextBox box=new TextBox{Text=value,Multiline=true,AcceptsReturn=true,ScrollBars=ScrollBars.Vertical,WordWrap=false,Dock=DockStyle.Fill,Font=new Font("Consolas",10)};
    Label top=Theme.Keep(new Label{Text=hint,Dock=DockStyle.Top,Height=76,ForeColor=Theme.Muted});Panel p=new Panel{Dock=DockStyle.Fill,Padding=new Padding(14,12,14,4)};p.Controls.Add(box);p.Controls.Add(top);f.Controls.Add(p);
    FlowLayoutPanel b=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=50,FlowDirection=FlowDirection.RightToLeft,Padding=new Padding(8,6,8,0)};f.Controls.Add(b);
    f.CancelButton=Ui.Button(b,"Cancelar",delegate{f.DialogResult=DialogResult.Cancel;});Ui.Button(b,"Salvar",delegate{check(box.Text);value=box.Text;ok=true;f.DialogResult=DialogResult.OK;});Theme.Apply(f);f.ShowDialog(owner);
   }
   if(ok)text=value;return ok;
  }
  void EditServers(){
   if(session!=null)throw new InvalidOperationException("Desconecte antes de alterar os servidores.");
   string text=InterplayServer.Text(Options.Servers);
   if(!Ask(this,"Servidores do Interplay","Um servidor por linha: nome; máquina; máquina reserva\n\nO nome é o do Interplay Engine. As máquinas são os lookups, que rodam o Interplay Web Services. A reserva é opcional.",ref text,delegate(string t){InterplayServer.Parse(t);}))return;
   Options.Servers=InterplayServer.Parse(text);SaveOptions();ShowServers();if(ServersChanged!=null)ServersChanged();state.ForeColor=Theme.Muted;state.Text=Options.Servers.Count+" servidor(es) cadastrado(s) neste computador.";
  }
  void EditPaths(){
   string text=PathRule.Text(Options.Paths);
   if(!Ask(this,"Caminhos da ISIS","Preencha só se este computador abre a ISIS por um caminho diferente do que o Interplay informa. Uma troca por linha:\n\n\\\\isis\\workspace = Z:\\",ref text,delegate(string t){PathRule.Parse(t);}))return;
   Options.Paths=PathRule.Parse(text);SaveOptions();
  }
  void SaveCsv(){
   if(assets.Count==0)throw new InvalidOperationException("A lista está vazia.");
   using(SaveFileDialog d=new SaveFileDialog{Filter="CSV (*.csv)|*.csv",FileName="interplay-"+DateTime.Now.ToString("yyyyMMdd-HHmm")+".csv"}){if(d.ShowDialog(this)==DialogResult.OK)File.WriteAllText(d.FileName,Csv(assets),new UTF8Encoding(true));}
  }
  internal static string Csv(IEnumerable<Asset> rows){
   StringBuilder b=new StringBuilder(String.Join(";",Titles)+";Caminho\r\n");
   foreach(Asset a in rows){List<string> cells=new List<string>();foreach(string k in Columns)cells.Add(Cell(a,k));cells.Add(a.Caminho??"");
    for(int i=0;i<cells.Count;i++){string v=cells[i];
     // A leading sign would make a spreadsheet read the text as a formula.
     if(v.Length>0&&"=+-@\t\r".IndexOf(v[0])>=0)v="'"+v;cells[i]=v.IndexOfAny(new char[]{';','"','\n','\r'})>=0?"\""+v.Replace("\"","\"\"")+"\"":v;}
    b.Append(String.Join(";",cells.ToArray())+"\r\n");}
   return b.ToString();
  }
  void CollectContracts(){
   if(session==null)throw new InvalidOperationException("Conecte ao Interplay para coletar os contratos.");string host=session.Host;
   using(FolderBrowserDialog d=new FolderBrowserDialog{Description="Pasta para gravar os contratos do servidor "+host+". Só leitura no Interplay."}){
    if(d.ShowDialog(this)!=DialogResult.OK)return;string folder=d.SelectedPath;List<string> lines=null;state.Text="Lendo contratos de "+host+"…";
    Work(delegate{lines=InterplayMedia.Contracts(host,folder,new TransferControl());},delegate(Exception e){if(IsDisposed)return;state.Text=e==null?"Contratos lidos.":e.Message;Theme.Message(e==null?String.Join("\n",lines.ToArray()):e.Message,"Contratos do Interplay");});
   }
  }
 }

 // Destination of a transfer between systems. Writing is only possible after it is allowed here, each time.
 class IsisDialog:Form {
  readonly InterplaySettings options;readonly TextBox root=new TextBox(),folder=new TextBox{MaxLength=40},user=new TextBox(),password=new TextBox{UseSystemPasswordChar=true};
  readonly ComboBox server=new FlatCombo();readonly FolderTree bins=new FolderTree{Dock=DockStyle.Fill,Enabled=false};readonly CheckBox register=new FlatCheck{Text="Registrar no Interplay do destino (check-in)",AutoSize=true},allow=new FlatCheck{Text="Autorizo gravar mídia nesta ISIS",AutoSize=true};
  readonly Label state=Theme.Keep(new Label{Dock=DockStyle.Fill,ForeColor=Theme.Muted,BackColor=Color.Transparent,AutoEllipsis=true,TextAlign=ContentAlignment.MiddleLeft});FlatButton enter,go;
  public Func<string,ITransporteSoap> Transport;public Diagnostico Log;public InterplaySession Destination;public string Bin="";
  public string Root {get{return IsisTransfer.Split(root.Text,folder.Text)[0];}}
  public string Folder {get{return IsisTransfer.Split(root.Text,folder.Text)[1];}}
  static Label Name2(string t){return Theme.Keep(new Label{Text=t,Dock=DockStyle.Fill,ForeColor=Theme.Muted,BackColor=Color.Transparent,TextAlign=ContentAlignment.MiddleLeft});}
  public IsisDialog(InterplaySettings options,int count,InterplaySession origin){
   this.options=options;Text="Transferir para outra ISIS • "+count+(count==1?" material":" materiais");ClientSize=new Size(600,560);StartPosition=FormStartPosition.CenterParent;MinimizeBox=false;MaximizeBox=false;FormBorderStyle=FormBorderStyle.FixedDialog;Font=new Font("Segoe UI",9);
   TableLayoutPanel t=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=3,RowCount=9,Padding=new Padding(16,12,16,4)};t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,124));t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,116));
   foreach(int h in new int[]{36,36,40,34,34,34})t.RowStyles.Add(new RowStyle(SizeType.Absolute,h));t.RowStyles.Add(new RowStyle(SizeType.Percent,100));t.RowStyles.Add(new RowStyle(SizeType.Absolute,30));t.RowStyles.Add(new RowStyle(SizeType.Absolute,34));Controls.Add(t);
   Action<int,string,Control> line=delegate(int row,string name,Control c){t.Controls.Add(Name2(name),0,row);c.Dock=DockStyle.Fill;c.Margin=new Padding(0,6,6,4);t.Controls.Add(c,1,row);};
   line(0,"Workspace",root);line(1,"Pasta de mídia",folder);root.Text=options.TargetRoot;folder.Text=options.TargetFolder==""?IsisTransfer.DefaultFolder:options.TargetFolder;
   FlatButton browse=Ui.Button(null,"Escolher…",delegate{using(FolderBrowserDialog d=new FolderBrowserDialog{Description="Raiz do workspace na ISIS de destino"})if(d.ShowDialog(this)==DialogResult.OK)root.Text=d.SelectedPath;},Tone.Secondary,Glyph.Folder);t.Controls.Add(browse,2,0);
   Ui.Tips.SetToolTip(folder,"Criada dentro de Avid MediaFiles\\MXF. Use uma pasta só para o MM Central.");
   t.Controls.Add(register,0,2);t.SetColumnSpan(register,3);register.Margin=new Padding(0,10,0,0);
   line(3,"Servidor",server);line(4,"Usuário",user);line(5,"Senha",password);foreach(InterplayServer s in options.Servers)if(origin==null||s!=origin.Server)server.Items.Add(s);
   if(server.Items.Count>0)server.SelectedIndex=Math.Max(0,server.FindStringExact(options.TargetServer));user.Text=options.LastUser;
   enter=Ui.Button(null,"Conectar",Connect);t.Controls.Add(enter,2,5);t.Controls.Add(Name2("Pasta do Interplay"),0,6);t.Controls.Add(bins,1,6);t.SetColumnSpan(bins,2);
   t.Controls.Add(state,0,7);t.SetColumnSpan(state,3);t.Controls.Add(allow,0,8);t.SetColumnSpan(allow,3);
   FlowLayoutPanel b=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=54,FlowDirection=FlowDirection.RightToLeft,Padding=new Padding(10,6,10,0)};Controls.Add(b);
   CancelButton=Ui.Button(b,"Cancelar",delegate{DialogResult=DialogResult.Cancel;});go=Ui.Button(b,"Transferir",Accept,Tone.Success,Glyph.Upload);
   bins.Read=delegate(Func<IList<Asset>> work,Action<IList<Asset>,Exception> done){IList<Asset> r=null;BackgroundWorker w=new BackgroundWorker();w.DoWork+=delegate{r=work();};w.RunWorkerCompleted+=delegate(object s,RunWorkerCompletedEventArgs e){w.Dispose();if(!IsDisposed)done(r,e.Error);};w.RunWorkerAsync();return w;};
   bins.Problem+=delegate(string m){state.Text=m;};bins.AfterSelect+=delegate{state.Text=bins.Uri??"";};
   register.CheckedChanged+=delegate{Fields();};allow.CheckedChanged+=delegate{Fields();};Theme.Apply(this);Fields();state.Text="Sem o registro, a mídia só aparece no destino para quem já tem o material no Interplay de lá.";
  }
  void Fields(){foreach(Control c in new Control[]{server,user,password,enter})c.Enabled=register.Checked&&Destination==null;bins.Enabled=register.Checked&&Destination!=null;go.Enabled=allow.Checked;}
  void Connect(){
   InterplayServer s=server.SelectedItem as InterplayServer;if(s==null)throw new InvalidOperationException("Cadastre o servidor de destino na engrenagem da aba Interplay.");
   string name=user.Text.Trim(),secret=password.Text;if(name==""||secret=="")throw new ArgumentException("Digite usuário e senha do Interplay de destino.");
   enter.Enabled=false;state.Text="Conectando a "+s.Name+"…";InterplaySession made=null;BackgroundWorker w=new BackgroundWorker();w.DoWork+=delegate{made=InterplayView.Enter(s,name,secret,Transport,Log);};
   w.RunWorkerCompleted+=delegate(object x,RunWorkerCompletedEventArgs e){w.Dispose();if(IsDisposed)return;password.Text="";if(e.Error!=null){state.Text=e.Error.Message;Fields();return;}Destination=made;Fields();state.Text="Conectado. Escolha a pasta que recebe o material.";bins.Open(made.Client,made.Client.Workgroup);};w.RunWorkerAsync();
  }
  void Accept(){
   IsisTransfer.Target(Root,Folder);
   if(register.Checked){if(Destination==null)throw new InvalidOperationException("Conecte ao Interplay de destino.");Bin=bins.Uri??"";if(Bin==""||Bin==Destination.Client.UriRaiz)throw new InvalidOperationException("Escolha uma pasta abaixo da raiz do Interplay de destino.");}else Destination=null;
   options.TargetRoot=Root;options.TargetFolder=Folder;if(Destination!=null)options.TargetServer=Destination.Server.Name;DialogResult=DialogResult.OK;
  }
 }
}
