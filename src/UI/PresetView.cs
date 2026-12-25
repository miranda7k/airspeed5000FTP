using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace AirSpeed {
 // The list of presets with its two buttons, the same in the Ingest tab and in the check-in window. Each place fills its own half.
 class PresetBar:TableLayoutPanel {
  readonly ComboBox list=new FlatCombo{Dock=DockStyle.Fill,Margin=new Padding(0,5,4,0)};readonly FlatButton save,remove;readonly IngestSettings options;bool filling;
  public event Action<IngestPreset> Chosen;public Action<IngestPreset> Fill;public Func<string,bool> Confirm;public Func<string,string> AskName;
  public PresetBar(IngestSettings options,string saving){
   this.options=options;ColumnCount=3;RowCount=1;Margin=new Padding(0);ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));for(int i=0;i<2;i++)ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,36));RowStyles.Add(new RowStyle(SizeType.Percent,100));
   Confirm=delegate(string t){return Theme.Message(t,"Presets de ingest",MessageBoxButtons.YesNo)==DialogResult.Yes;};AskName=Name2;
   Controls.Add(list,0,0);save=Ui.Tool(null,Glyph.Plus,saving,Save);remove=Ui.Tool(null,Glyph.Remove,"Excluir o preset escolhido",Delete);save.Margin=remove.Margin=new Padding(1,0,1,0);Controls.Add(save,1,0);Controls.Add(remove,2,0);
   list.SelectedIndexChanged+=delegate{if(filling)return;options.Preset=Current==null?"":Current.Name;Buttons();if(Chosen!=null)Chosen(Current);};Reload();
  }
  public IngestPreset Current {get{return list.SelectedItem as IngestPreset;}}
  void Buttons(){remove.Enabled=Current!=null;}
  public void Reload(){
   filling=true;list.Items.Clear();list.Items.Add("Sem preset");foreach(IngestPreset p in options.Presets)list.Items.Add(p);
   int at=options.Presets.FindIndex(delegate(IngestPreset p){return p.Name==options.Preset;});list.SelectedIndex=at+1;filling=false;Buttons();
  }
  void Save(){
   string name=AskName(Current==null?"":Current.Name);if(name==null)return;name=IngestPreset.Clean(name);
   IngestPreset old=options.Find(name);if(old!=null&&!Confirm("Atualizar o preset “"+old.Name+"” com o que está na tela?"))return;
   IngestPreset p=old??new IngestPreset{Name=name};Fill(p);if(old==null){options.Presets.Add(p);options.Presets.Sort(delegate(IngestPreset a,IngestPreset b){return String.Compare(a.Name,b.Name,StringComparison.CurrentCultureIgnoreCase);});}
   options.Preset=p.Name;IngestStore.Save(options);Reload();if(Chosen!=null)Chosen(p);
  }
  void Delete(){IngestPreset p=Current;if(p==null||!Confirm("Excluir o preset “"+p.Name+"”?\n\nOs campos da tela ficam como estão."))return;options.Presets.Remove(p);options.Preset="";IngestStore.Save(options);Reload();if(Chosen!=null)Chosen(null);}
  string Name2(string text){
   string value=null;
   using(Form f=new Form{Text="Salvar preset",ClientSize=new Size(420,142),StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MinimizeBox=false,MaximizeBox=false,Font=new Font("Segoe UI",9)}){
    TextBox box=new TextBox{Text=text,MaxLength=60,Dock=DockStyle.Top};Label top=Theme.Keep(new Label{Text="Nome do preset. Um nome que já existe é atualizado.",Dock=DockStyle.Top,Height=28,ForeColor=Theme.Muted});
    Panel p=new Panel{Dock=DockStyle.Fill,Padding=new Padding(16,14,16,4)};p.Controls.Add(box);p.Controls.Add(top);f.Controls.Add(p);FlowLayoutPanel b=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=50,FlowDirection=FlowDirection.RightToLeft,Padding=new Padding(8,6,8,0)};f.Controls.Add(b);
    f.CancelButton=Ui.Button(b,"Cancelar",delegate{f.DialogResult=DialogResult.Cancel;});f.AcceptButton=Ui.Button(b,"Salvar",delegate{IngestPreset.Clean(box.Text);value=box.Text;f.DialogResult=DialogResult.OK;});Theme.Apply(f);f.Shown+=delegate{box.Focus();box.SelectAll();};f.ShowDialog(this);
   }
   return value;
  }
 }
}
