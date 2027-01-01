using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using System.Drawing;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;

class Dashboard:Form {
 static Color Ink=Color.FromArgb(22,40,59), Teal=Color.FromArgb(0,110,105), Paper=Color.FromArgb(242,246,249);
 Label phase,detail,one,two,summary,warning;
 readonly string[] kinds={"JPEG","RAW","VIDEO","REVIEW"};
 readonly Label[] titles=new Label[4],counts=new Label[4];
 readonly ProgressBar[] meters=new ProgressBar[4];
 readonly int[] totals=new int[4],stored=new int[4],verified=new int[4];
 void UpdateCounts(int i){
 titles[i].Text=(i==3?"OTHER":kinds[i])+"    "+verified[i]+" / "+totals[i];
 counts[i].Text=stored[i]+" processed  ·  "+verified[i]+" verified";
 meters[i].Value=totals[i]==0?0:verified[i]*100/totals[i];
 }
 void ResetCounts(){
 for(int i=0;i<4;i++){totals[i]=stored[i]=verified[i]=0;UpdateCounts(i);}
 }
 ProgressBar bar=new ProgressBar();
 ListView grid=new ListView();
 Dictionary<string,ListViewItem> rows=new Dictionary<string,ListViewItem>();
 NotifyIcon tray;
 volatile bool exit,retry;
 long tick;
 long lastWrite;
 long usbProgress;
 void WatchUsb(){
 while(!exit){
 Thread.Sleep(5000);
 long last=Interlocked.Read(ref usbProgress);
 if(exit||last==0||DateTime.UtcNow.Ticks-last<TimeSpan.TicksPerSecond*120)continue;
 if(Interlocked.CompareExchange(ref usbProgress,0,last)!=last)continue;
 // A blocked WPD call can outlive Cancel. Isolate recovery to this app,
 // only while waiting for USB. No storage write is active in this state.
 try{
 File.WriteAllText(Path.Combine(statePath,"current.txt"),"USB timeout. Restarting the camera connection.");
 Process.Start(Application.ExecutablePath,"/recover");
 Environment.Exit(1);
 }catch(Exception){UI(()=>warning.Text="USB timeout. Restart the app and reconnect the camera.");}
 }}
 string statePath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"XT6Import");
 static Label Box(string s,int size,bool bold=false){
 return new Label{Text=s,Font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular),Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true,ForeColor=Ink};}
 static Button ButtonOf(string s,Action act){
 var b=new Button{Text=s,FlatStyle=FlatStyle.Flat,ForeColor=Color.White,BackColor=Teal,AutoSize=true,Padding=new Padding(10,3,10,3),Cursor=Cursors.Hand};b.FlatAppearance.BorderSize=0;b.Click+=(o,e)=>act();return b;}
 public Dashboard(){
 Text="X-T6 Import Manager";AutoScaleMode=AutoScaleMode.Dpi;Font=new Font("Segoe UI",10);BackColor=Paper;
 StartPosition=FormStartPosition.CenterScreen;Size=new Size(1080,760);MinimumSize=new Size(820,620);
 var pane=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=11,Padding=new Padding(24,14,24,14)};
 pane.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
 foreach(int h in new[]{50,46,41,12,32,80,32,0,48,50,24})pane.RowStyles.Add(h==0?new RowStyle(SizeType.Percent,100):new RowStyle(SizeType.Absolute,h));
 Controls.Add(pane);
 var title=Box("X-T6   /   Import Manager",19,true);pane.Controls.Add(title);
 var cards=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=Padding.Empty};
 for(int i=0;i<2;i++)cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
 one=Box("Slot 1    —",11,true);two=Box("Slot 2    —",11,true);
 foreach(var box in new[]{one,two}){box.BackColor=Color.White;box.Padding=new Padding(10,0,0,0);cards.Controls.Add(box);}
 pane.Controls.Add(cards);
 phase=Box("Waiting for X-T6",14,true);phase.ForeColor=Teal;pane.Controls.Add(phase);
 bar.Dock=DockStyle.Fill;pane.Controls.Add(bar);
 detail=Box("Connect your camera in USB CARD READER mode.",10);pane.Controls.Add(detail);
 var metersRow=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=4,RowCount=1,Margin=Padding.Empty};
 for(int i=0;i<4;i++){
 metersRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,25));
 var block=new TableLayoutPanel{BackColor=Color.White,Dock=DockStyle.Fill,RowCount=3,ColumnCount=1,Padding=new Padding(6,2,6,3)};
 block.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
 foreach(int h in new[]{29,25,12})block.RowStyles.Add(new RowStyle(SizeType.Absolute,h));
 titles[i]=Box("",11,true);titles[i].ForeColor=Teal;
 counts[i]=Box("",9);meters[i]=new ProgressBar{Dock=DockStyle.Fill};
 block.Controls.Add(titles[i]);block.Controls.Add(counts[i]);block.Controls.Add(meters[i]);metersRow.Controls.Add(block);
 }
 pane.Controls.Add(metersRow);ResetCounts();
 summary=Box("Current import",10,true);pane.Controls.Add(summary);
 grid.View=View.Details;grid.FullRowSelect=true;grid.Dock=DockStyle.Fill;grid.BorderStyle=BorderStyle.None;
 grid.Columns.Add("Card",75);grid.Columns.Add("Original",210);grid.Columns.Add("Size",95);grid.Columns.Add("Status",165);grid.Columns.Add("storage destination",410);
 grid.ShowItemToolTips=true;grid.Resize+=(o,e)=>grid.Columns[4].Width=Math.Max(250,grid.ClientSize.Width-570);pane.Controls.Add(grid);
 warning=Box("Formatting locked   /   Waiting for a complete inventory of both cards.",10,true);
 warning.ForeColor=Color.FromArgb(132,72,4);pane.Controls.Add(warning);
 var tools=new FlowLayoutPanel{Dock=DockStyle.Fill};
 tools.Controls.Add(ButtonOf("Open destination",()=>{try{Process.Start("explorer.exe",Import.Share);}catch(Exception ex){MessageBox.Show(ex.Message);}}));
 tools.Controls.Add(ButtonOf("Rescan when idle",()=>retry=true));
 tools.Controls.Add(ButtonOf("Minimise to tray",()=>Hide()));
 pane.Controls.Add(tools);pane.Controls.Add(Box(Import.Share,9));
 tray=new NotifyIcon{Text=Text,Visible=true,Icon=SystemIcons.Application};
 tray.DoubleClick+=(o,e)=>Reveal();var menu=new ContextMenuStrip();
 menu.Items.Add("Show dashboard",null,(o,e)=>Reveal());menu.Items.Add("Exit importer",null,(o,e)=>Close());tray.ContextMenuStrip=menu;
 FormClosing+=(o,e)=>{exit=true;tray.Visible=false;tray.Dispose();};
 Shown+=(o,e)=>{if(Environment.GetCommandLineArgs().Contains("/tray"))Hide();
 new Thread(Watch){IsBackground=true}.Start();};
 }
 void Reveal(){Show();WindowState=FormWindowState.Normal;Activate();}
 void UI(Action a){if(!exit&&IsHandleCreated)BeginInvoke(a);}
 void Progress(string p,string msg,int value){
 if(p!="Camera read stalled")
 Interlocked.Exchange(ref usbProgress,p=="Scanning cards"||p=="Reconciling"||p=="Opening camera file"||p=="Reading camera"?DateTime.UtcNow.Ticks:0);
 if((p=="Reading camera"||p=="Verifying storage")&&value>0&&DateTime.UtcNow.Ticks-tick<2000000)return;
 tick=DateTime.UtcNow.Ticks;
 if(p=="Opening camera file"||p=="Camera read stalled"||tick-lastWrite>20000000||p=="USB files verified"||p=="Verification incomplete"||p=="Import interrupted"){
 lastWrite=tick;try{Directory.CreateDirectory(statePath);File.WriteAllText(Path.Combine(statePath,"current.txt"),p+" "+value+"% "+msg);}catch(IOException){} }
 bool transfer=p=="Opening camera file"||p=="Reading camera"||p=="Copying to storage";
 string title=transfer?"1 of 3    Importing camera files":p=="Verifying storage"?"2 of 3    Verifying unique bytes on storage":p=="Reconciling"?"3 of 3    Checking both card inventories":p;
 UI(()=>{phase.Text=title+(value<0?"":"    "+value+"%");detail.Text=transfer?p+"   ·   "+msg:msg;bar.Style=value<0?ProgressBarStyle.Marquee:ProgressBarStyle.Continuous;bar.Value=Math.Min(100,Math.Max(0,value));});
 }

 static string Card(List<Entry> all,string slot){
 var items=all.Where(x=>x.Slot==slot).ToList();
 return slot+"    /    "+items.Count+" files     "+(items.Sum(x=>Math.Max(0L,x.Size))/1073741824.0).ToString("0.00")+" GiB";}
 void UpdateRow(Entry e,string status,string path){
 UI(()=>{ListViewItem l;
 int idx=Array.IndexOf(kinds,Stamp.Kind(e.Name));
 if(status=="Copied"||status=="Pending verification"||status=="Already stored")stored[idx]++;
 if(status.StartsWith("Verified"))verified[idx]++;
 UpdateCounts(idx);
 if(!rows.TryGetValue(e.Identity,out l)){
 l=new ListViewItem(new[]{e.Slot,e.Name,(e.Size/1048576.0).ToString("0.0")+" MB","",""});rows[e.Identity]=l;grid.Items.Add(l);}
 l.SubItems[3].Text=status;l.SubItems[4].Text=path.Replace(Import.Share+@"\","");
 l.ToolTipText=e.Path+Environment.NewLine+path;
 l.ForeColor=status.StartsWith("Verified")?Teal:status=="Blocked"||status=="Mismatch"?Color.Firebrick:Ink;
 if(status=="Reading")l.EnsureVisible();});
 }
 void ProcessCamera(string id){
 using(var c=new Camera(id)){
 var job=new Import{Device=id};
 c.Stalled=()=>Progress("Camera read stalled","Turn the X-T6 off, reconnect it and turn it on. Import will resume.",0);
 bool initial=true;
 job.Inventory=()=>{
 var files=new List<Entry>();foreach(var x in c.Scan()){files.Add(x);if(files.Count%50==0)Progress(initial?"Scanning cards":"Reconciling",files.Count+" entries",-1);}
 if(initial){UI(()=>{one.Text=Card(files,"Slot 1");two.Text=Card(files,"Slot 2");
 ResetCounts();foreach(var file in files)totals[Array.IndexOf(kinds,Stamp.Kind(file.Name))]++;
 for(int i=0;i<4;i++)UpdateCounts(i);
 summary.Text=files.Count+" camera entries   ·   Verified counts include matching files from both slots";
 grid.BeginUpdate();});foreach(var e in files)UpdateRow(e,"Queued","");UI(()=>grid.EndUpdate());initial=false;}
 return files;};
 job.Status=Progress;job.Row=UpdateRow;job.Read=c.Read;
 job.Check=()=>{if(exit)throw new OperationCanceledException();};
 job.Run();
 // X-T6 WPD exposes one logical store. Its listing cannot prove physical card coverage.
 UI(()=>{warning.Text="Formatting locked   /   USB cannot establish full card coverage. Keep both cards intact.";
 tray.ShowBalloonTip(5000,Text,job.Verified+" files verified. Card coverage unconfirmed. Keep both cards.",ToolTipIcon.Warning);});
 }}
 void Watch(){
 new Thread(WatchUsb){IsBackground=true}.Start();
 string last=null;bool done=false;DateTime next=DateTime.MinValue;
 Progress("Waiting for X-T6","Connect your camera in USB CARD READER mode.",0);
 while(!exit){
 try{
 string id=Camera.Find();
 if(id==null){
 if(last!=null||retry){Progress("Waiting for X-T6","Reconnect the camera to scan both slots again.",0);
 UI(()=>warning.Text="Camera disconnected. Formatting locked.");}
 last=null;done=false;retry=false;
 }else if(id!=last||retry||(!done&&DateTime.UtcNow>=next)){
 bool open=id!=last||retry;last=id;done=false;retry=false;
 UI(()=>{if(open)Reveal();grid.Items.Clear();rows.Clear();ResetCounts();one.Text="Slot 1    Scanning";two.Text="Slot 2    Scanning";
 summary.Text="Checking camera";warning.Text="Formatting locked   /   Keep the camera connected.";});
 Progress("Scanning cards","Reading X-T6 via USB",-1);
 ProcessCamera(id);done=true;
 }
 }catch(Exception e){
 if(exit)return;
 next=DateTime.UtcNow.AddSeconds(8);done=false;
 Progress("Import interrupted",e.Message+"   ·   Automatic retry in 8 seconds",0);
 UI(()=>warning.Text="Verification incomplete. Keep both cards intact.");
 }
 Thread.Sleep(2000);
 }}
 [STAThread]static void Main(){
 if(Environment.GetCommandLineArgs().Contains("/recover"))Thread.Sleep(5000);
 bool first;
 using(var mutex=new Mutex(true,@"Local\XT6ImportManagerV1",out first)){
 if(!first){if(!Environment.GetCommandLineArgs().Contains("/tray"))MessageBox.Show("X-T6 Import Manager is running. Double-click its system tray icon.");return;}
 Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);Application.Run(new Dashboard());
 GC.KeepAlive(mutex);}
 }
}
