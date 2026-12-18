using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
namespace AirSpeed {
 partial class ServerView {
  readonly PictureBox thumbnail=new PictureBox{Dock=DockStyle.Fill,SizeMode=PictureBoxSizeMode.Zoom};
  readonly Label thumbnailStatus=new Label{Dock=DockStyle.Fill,Text="Selecione um clipe para visualizar.",AutoEllipsis=true};
  readonly ImageList thumbnailIcons=new ImageList{ImageSize=new Size(48,27),ColorDepth=ColorDepth.Depth32Bit};
  readonly TabControl clipDetailsTabs=new DarkTabs{Dock=DockStyle.Fill};
  string selectedThumbnailKey;TransferControl thumbnailControl;
  Control BuildThumbnailDetails(){
   TableLayoutPanel panel=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=2};panel.RowStyles.Add(new RowStyle(SizeType.Absolute,36));panel.RowStyles.Add(new RowStyle(SizeType.Percent,100));
   FlowLayoutPanel buttons=new FlowLayoutPanel{Dock=DockStyle.Fill};panel.Controls.Add(buttons);Ui.Button(buttons,"Prévia FTP",LoadThumbnail);Ui.Button(buttons,"Decodificador…",ConfigureDecoder);
   TabPage preview=new TabPage("Prévia"),data=new TabPage("Dados");Panel previewPanel=new Panel{Dock=DockStyle.Fill};thumbnailStatus.Dock=DockStyle.Bottom;thumbnailStatus.Height=46;previewPanel.Controls.Add(thumbnail);previewPanel.Controls.Add(thumbnailStatus);preview.Controls.Add(previewPanel);data.Controls.Add(details);clipDetailsTabs.TabPages.Add(preview);clipDetailsTabs.TabPages.Add(data);clipDetailsTabs.SelectedIndex=1;panel.Controls.Add(clipDetailsTabs);
   Disposed+=delegate{if(thumbnailControl!=null)thumbnailControl.Cancelled=true;if(thumbnail.Image!=null)thumbnail.Image.Dispose();thumbnailIcons.Dispose();};return panel;
  }
  ClipRow SelectedClip(){return files.SelectedItems.Count==0?null:files.SelectedItems[0].Tag as ClipRow;}
  void ShowThumbnail(){
   ClipRow row=SelectedClip();string key=row==null||row.File==null||row.File.Directory?null:Thumbnails.Key(Profile,row);if(key==selectedThumbnailKey)return;selectedThumbnailKey=key;if(thumbnailControl!=null)thumbnailControl.Cancelled=true;
   Image previous=thumbnail.Image;thumbnail.Image=null;if(previous!=null)previous.Dispose();
   thumbnailStatus.Text=key==null?"Selecione um arquivo disponível no FTP.":"Prévia FTP lê até 8 MB, sem baixar o clipe inteiro.";if(key==null)return;string cached=Thumbnails.Cached(key);if(cached!=null)DisplayThumbnail(key,cached);
  }
  void DisplayThumbnail(string key,string path){try{using(Image image=Image.FromFile(path)){if(key==selectedThumbnailKey){clipDetailsTabs.SelectedIndex=0;Image previous=thumbnail.Image;thumbnail.Image=new Bitmap(image);if(previous!=null)previous.Dispose();thumbnailStatus.Text="Prévia do trecho inicial • armazenada em cache.";}if(!thumbnailIcons.Images.ContainsKey(key)){thumbnailIcons.Images.Add(key,new Bitmap(image));files.SmallImageList=thumbnailIcons;}}foreach(ListViewItem item in files.Items){ClipRow row=(ClipRow)item.Tag;if(row.File!=null&&!row.File.Directory&&Thumbnails.Key(Profile,row)==key)item.ImageKey=key;}}catch(Exception ex){if(!(ex is IOException)&&!(ex is ArgumentException)&&!(ex is OutOfMemoryException))throw;if(key==selectedThumbnailKey)thumbnailStatus.Text="Cache de prévia inválido; tente gerar novamente.";try{File.Delete(path);}catch(IOException){}}}
  void LoadThumbnail(){
   ClipRow row=SelectedClip();if(row==null||row.File==null||row.File.Directory)return;
   if(worker!=null||inventoryWorker!=null){thumbnailStatus.Text="Aguarde a consulta atual e clique em Prévia FTP.";return;}
   if(!MediaTools.Included&&Thumbnails.Decoder(Profile)==null){ConfigureDecoder();if(Thumbnails.Decoder(Profile)==null)return;}
   string key=Thumbnails.Key(Profile,row),cached=Thumbnails.Cached(key);selectedThumbnailKey=key;if(cached!=null){DisplayThumbnail(key,cached);return;}
   clipDetailsTabs.SelectedIndex=0;thumbnailStatus.Text="Lendo trecho do FTP e gerando prévia…";string result=null;
   Start(delegate(BackgroundWorker w,TransferControl token){result=Thumbnails.Generate(Profile,row,token);},delegate(Exception error){thumbnailControl=null;if(error==null){DisplayThumbnail(key,result);Write("Prévia gerada para "+row.File.Name+" com trecho de até 8 MB.");}else{PauseOnLoginFailure(error);if(key==selectedThumbnailKey)thumbnailStatus.Text=error is OperationCanceledException?"Prévia cancelada ou tempo de leitura excedido.":"Prévia indisponível: "+error.Message;Write("Prévia "+row.File.Name+": "+(error is OperationCanceledException?"cancelada/tempo limite":error.Message));}});thumbnailControl=control;
  }
  void ConfigureDecoder(){
   using(Form form=new Form{Text="Thumbnails • FFmpeg portátil",Size=new Size(640,330),StartPosition=FormStartPosition.CenterParent,Font=new Font("Segoe UI",9)}){
    Label help=new Label{Text=MediaTools.Included?"FFmpeg e ffprobe já estão integrados. Não é necessário baixar nada.\n\nA primeira prévia ou montagem prepara as ferramentas em sua pasta de usuário. Você também pode escolher uma versão externa.":"Para extrair quadros MXF, use o FFmpeg portátil (sem instalador).\n\nBaixe o ZIP e extraia bin/ffmpeg.exe para a pasta do AirSpeed FTP,\nou selecione um ffmpeg.exe que você já tenha.\n\nA prévia consulta apenas um trecho do FTP. Alguns MXF não permitem\ngerar imagem assim; nesse caso o clipe inteiro não será baixado.",Dock=DockStyle.Fill,Padding=new Padding(16)};FlowLayoutPanel buttons=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=50,Padding=new Padding(10)};form.Controls.Add(help);form.Controls.Add(buttons);
    Label checkLabel=new Label{Dock=DockStyle.Top,Height=50,Padding=new Padding(12)};
    form.Controls.Add(checkLabel);form.Shown+=delegate{CheckMediaPair(checkLabel);};
    if(MediaTools.Included)Ui.Button(buttons,"Usar integrados",delegate{Profile.ThumbnailDecoder="";save();form.Close();});
    else Ui.Button(buttons,"Baixar ZIP portátil",delegate{try{Process.Start(Thumbnails.PortableUrl);}catch(Exception ex){Theme.Message("Abra este endereço no navegador:\n"+Thumbnails.PortableUrl+"\n"+ex.Message);}});
    Ui.Button(buttons,"Escolher ffmpeg.exe",delegate{using(OpenFileDialog dialog=new OpenFileDialog{Title="Selecionar FFmpeg portátil",Filter="FFmpeg (ffmpeg.exe)|ffmpeg.exe|Executável|*.*",CheckFileExists=true}){if(dialog.ShowDialog(form)!=DialogResult.OK)return;if(!MediaTools.HasPair(dialog.FileName)&&Theme.Message("Falta ffprobe.exe na pasta de ffmpeg.exe. Usar esta seleção apenas para prévias?","Decodificador",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;Profile.ThumbnailDecoder=dialog.FileName;try{save();form.Close();}catch(Exception ex){Theme.Message(ex.Message);}}});Ui.Button(buttons,"Fechar",delegate{form.Close();});Theme.Apply(form);form.ShowDialog(this);
   }
  }
 }
}
