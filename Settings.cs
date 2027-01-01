using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using System.Collections.Generic;

class Settings : Form {
 readonly List<Profile> profiles=Profile.Load();
 readonly ComboBox picker=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Width=285};
 readonly TextBox alias=new TextBox{Width=190};
 readonly CheckBox dual=new CheckBox{Text="Require both X-T6 slots",AutoSize=true};
 readonly CheckBox staging=new CheckBox{Text="Local staging",AutoSize=true};
 readonly CheckBox incremental=new CheckBox{Text="Incremental imports",AutoSize=true};
 readonly Label modeNote=new Label{AutoSize=true,Margin=new Padding(10,5,0,0)};
 readonly TextBox[] folders=new TextBox[5];
 readonly ComboBox[] patterns=new ComboBox[5];
 readonly Label[] previews=new Label[5];
 readonly string[] ext={".JPG",".RAF",".MOV",".JPG",".BIN"};
 readonly Button remove=new Button{Text="Remove",AutoSize=true};
 int current=-1;
 bool loading;
 static Label LabelOf(string value){return new Label{Text=value,AutoSize=true,Margin=new Padding(4,8,4,4)};}
 static Button Cmd(string title,Action action){
  var b=new Button{Text=title,AutoSize=true};
  b.Click+=(o,e)=>{try{action();}catch(Exception ex){MessageBox.Show(ex.Message,"Camera settings");}};return b;
 }
 public Settings(string key){
  Text="Camera profiles  /  Destinations and filenames";Font=new Font("Segoe UI",10);
  StartPosition=FormStartPosition.CenterParent;AutoScaleMode=AutoScaleMode.Dpi;
  ClientSize=new Size(970,656);MinimumSize=new Size(935,660);
  var page=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(14),ColumnCount=1,RowCount=7};
  page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
  foreach(int h in new[]{44,44,40,0,55,32,46})page.RowStyles.Add(h==0?new RowStyle(SizeType.Percent,100):new RowStyle(SizeType.Absolute,h));
  Controls.Add(page);
  var top=new FlowLayoutPanel{Dock=DockStyle.Fill};
  top.Controls.AddRange(new Control[]{LabelOf("Profile"),picker,Cmd("Add connected camera…",AddDevice),remove});
  page.Controls.Add(top);
  var line=new FlowLayoutPanel{Dock=DockStyle.Fill};
  line.Controls.AddRange(new Control[]{LabelOf("Camera name"),alias,dual,Cmd("Choose base folder…",BaseFolder)});
  page.Controls.Add(line);
  var mode=new FlowLayoutPanel{Dock=DockStyle.Fill};
  mode.Controls.AddRange(new Control[]{staging,incremental,modeNote});
  staging.CheckedChanged+=(o,e)=>ShowMode();
  incremental.CheckedChanged+=(o,e)=>ShowMode();
  page.Controls.Add(mode);
  var table=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=4,RowCount=11};
  table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,153));table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,55));
  table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,54));table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,45));
  table.RowStyles.Add(new RowStyle(SizeType.Absolute,33));
  table.Controls.Add(LabelOf("Media"),0,0);table.Controls.Add(LabelOf("Destination folder"),1,0);table.Controls.Add(LabelOf("Filename without extension"),3,0);
  for(int i=0;i<5;i++){
   int index=i,row=1+2*i;
   table.RowStyles.Add(new RowStyle(SizeType.Percent,10));table.RowStyles.Add(new RowStyle(SizeType.Percent,10));
   folders[i]=new TextBox{Dock=DockStyle.Fill};
   patterns[i]=new ComboBox{Dock=DockStyle.Fill};
   patterns[i].Items.Add("{original}");patterns[i].Items.Add("{camera}_{original}");
   if(i<3)patterns[i].Items.AddRange(new object[]{Profile.DefaultPattern,"{yyyy}{MM}{dd}_{HH}{mm}{ss}_{original}","{camera}_{yyyy}-{MM}-{dd}_{HH}-{mm}-{ss}"});
   patterns[i].TextChanged+=(o,e)=>Preview();folders[i].TextChanged+=(o,e)=>Preview();
   previews[i]=new Label{Dock=DockStyle.Fill,AutoEllipsis=true};
   table.Controls.Add(LabelOf(Profile.Labels[i]),0,row);table.Controls.Add(folders[i],1,row);
   table.Controls.Add(Cmd("…",()=>Browse(index)),2,row);table.Controls.Add(patterns[i],3,row);
   table.Controls.Add(previews[i],1,row+1);table.SetColumnSpan(previews[i],3);
  }
  page.Controls.Add(table);
  page.Controls.Add(new Label{Dock=DockStyle.Fill,Text="Tokens    {camera}    {original}    {yyyy}    {yy}    {MM}    {dd}    {HH}    {mm}    {ss}\r\nThe app adds the extension and numbers collisions. Use the same pattern for JPEG and RAW to keep pairs together."});
  page.Controls.Add(LabelOf("Save applies to new imports. Existing files and queued transfers keep their destinations."));
  var footer=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.RightToLeft};
  footer.Controls.Add(Cmd("Save profiles",()=>{CaptureFields();Profile.Save(profiles);DialogResult=DialogResult.OK;}));
  footer.Controls.Add(Cmd("Cancel",()=>DialogResult=DialogResult.Cancel));
  page.Controls.Add(footer);
  remove.Click+=(o,e)=>{if(current>0){profiles.RemoveAt(current);current=-1;Populate(0);}};
  picker.SelectedIndexChanged+=(o,e)=>{if(!loading){CaptureFields();SelectProfile(picker.SelectedIndex);}};
  alias.TextChanged+=(o,e)=>Preview();
  Populate(Math.Max(0,profiles.FindIndex(p=>p.Key==key)));
 }
 void ShowMode(){
  modeNote.Text=(staging.Checked?"Stage to SSD":"Direct transfer")+(incremental.Checked?"   ·   Rescan before formatting if any camera reads were skipped.":"   ·   Read every camera file.");
 }
 void CaptureFields(){
  if(current<0||loading)return;
  var p=profiles[current];p.Name=alias.Text.Trim();p.TwoSlots=dual.Checked;
  p.LocalStaging=staging.Checked;
  p.Incremental=incremental.Checked;
  for(int i=0;i<5;i++){p.Folders[i]=folders[i].Text.Trim();p.Patterns[i]=patterns[i].Text;}
 }
 void Populate(int i){
  loading=true;picker.Items.Clear();picker.Items.AddRange(profiles.ToArray());picker.SelectedIndex=i;SelectProfile(i);
 }
 void SelectProfile(int i){
  loading=true;current=i;var p=profiles[i];alias.Text=p.Name;dual.Checked=p.TwoSlots;
  staging.Checked=p.LocalStaging;incremental.Checked=p.Incremental;ShowMode();
  remove.Enabled=i!=0;
  for(int j=0;j<5;j++){folders[j].Text=p.Folders[j];patterns[j].Text=p.Patterns[j];}
  loading=false;Preview();
 }
 void Preview(){
  if(loading||current<0)return;CaptureFields();var p=profiles[current];
  for(int i=0;i<5;i++){
   try{previews[i].Text="Preview    "+p.Stem(i,"2027-01-01-14h32m05","DSCF0123")+ext[i];previews[i].ForeColor=Color.Teal;}
   catch(Exception ex){previews[i].Text=ex.Message;previews[i].ForeColor=Color.Firebrick;}
  }
 }
 void Browse(int i){
  using(var d=new FolderBrowserDialog{Description="Select "+Profile.Labels[i]+" destination",SelectedPath=folders[i].Text})
   if(d.ShowDialog(this)==DialogResult.OK)folders[i].Text=d.SelectedPath;
 }
 void BaseFolder(){
  using(var d=new FolderBrowserDialog{Description="Create the five default destination paths below this folder"})
   if(d.ShowDialog(this)==DialogResult.OK){var p=Profile.Default(d.SelectedPath);for(int i=0;i<5;i++)folders[i].Text=p.Folders[i];}
 }
 void AddDevice(){
  CaptureFields();var devices=Camera.Devices();
  if(devices.Count==0)throw new InvalidOperationException("Connect a camera in USB file transfer mode first.");
  var menu=new ContextMenuStrip();
  foreach(var d in devices){
   string key=Profile.DeviceKey(d.Key),name=Profile.Clean(d.Value);
   bool xt=Camera.IsXT(d.Value);
   menu.Items.Add(d.Value+"  ·  "+key.Substring(0,8),null,(o,e)=>{
    var existing=profiles.FindIndex(p=>p.Key==key);
    if(existing<0){
     if(name.Length==0||name.Length>45)name="Camera";
     var p=Profile.Default(xt?Import.Share:Path.Combine(Path.GetDirectoryName(Import.Share),name));
     p.Key=key;p.Name=name;p.TwoSlots=xt;
     if(!xt)p.Patterns[1]="{original}";profiles.Add(p);existing=profiles.Count-1;
    }
    Populate(existing);
   });
  }
  menu.Show(Cursor.Position);
 }
}
