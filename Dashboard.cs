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
 readonly int[] totals=new int[4],stored=new int[4],verified=new int[4],rechecked=new int[4];
 void UpdateCounts(int i){
 int done=verified[i]+rechecked[i];
 titles[i].Text=(i==3?"OTHER":kinds[i])+"    "+done+" / "+totals[i];
 counts[i].Text=rechecked[i]>0?verified[i]+" verified  ·  "+rechecked[i]+" rechecked":
  stored[i]+(active.LocalStaging?" staged  ·  ":" copied  ·  ")+verified[i]+" verified";
 meters[i].Value=totals[i]==0?0:done*100/totals[i];
 }
 void ResetCounts(){
 for(int i=0;i<4;i++){totals[i]=stored[i]=verified[i]=rechecked[i]=0;UpdateCounts(i);}
 }
 ProgressBar bar=new ProgressBar();
 ListView grid=new ListView();
 Dictionary<string,ListViewItem> rows=new Dictionary<string,ListViewItem>();
 Button format;
 CardFormat eligible,requested;
 volatile bool formatting;
 void LockFormat(){eligible=null;format.Enabled=false;}
 Profile active=Profile.Default(Import.Share);
 Label title,footer;
 volatile bool editing,busy;
 void SetProfile(Profile p){
  active=p;title.Text="Camera Import Manager    /    "+p.Name;
  footer.Text=(p.LocalStaging?"Local staging on":"Direct transfer")+"     ·     JPEG    "+p.Folders[0]+"      ·      RAW    "+p.Folders[1];
 }
 void Configure(){
  if(formatting)return;
  editing=true;
  try{
   using(var form=new Settings(active.Key)){
    if(form.ShowDialog(this)==DialogResult.OK&&!busy){
     var profiles=Profile.Load();
     SetProfile(profiles.Find(p=>p.Key==active.Key)??profiles[0]);
     LockFormat();
     warning.Text="Settings saved. Reconnect or rescan to use them.";
    }
   }
  }catch(Exception ex){MessageBox.Show(ex.Message,"Camera profiles");}
  finally{editing=false;}
 }
 void OpenFolder(){
  var menu=new ContextMenuStrip();
  for(int i=0;i<5;i++){
   string d=active.Folders[i];
   menu.Items.Add(Profile.Labels[i]+"    "+d,null,(o,e)=>{
    try{if(!Directory.Exists(d))throw new IOException("Folder unavailable: "+d);
     Process.Start("explorer.exe","\""+d+"\"");}catch(Exception ex){MessageBox.Show(ex.Message);}
   });
  }
  menu.Show(Cursor.Position);
 }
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
 // only while waiting for USB. Partial writes are retried from the SSD checkpoint.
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
 Icon=new Icon(typeof(Dashboard),"Camera.ico");
 Text="Camera Import Manager";AutoScaleMode=AutoScaleMode.Dpi;Font=new Font("Segoe UI",10);BackColor=Paper;
 StartPosition=FormStartPosition.CenterScreen;Size=new Size(1140,770);MinimumSize=new Size(900,650);
 var pane=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=11,Padding=new Padding(24,14,24,14)};
 pane.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
 foreach(int h in new[]{50,46,41,12,32,80,32,0,48,50,24})pane.RowStyles.Add(h==0?new RowStyle(SizeType.Percent,100):new RowStyle(SizeType.Absolute,h));
 Controls.Add(pane);
 var head=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1};
 head.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));head.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,175));
 title=Box("Camera Import Manager",19,true);head.Controls.Add(title);
 head.Controls.Add(ButtonOf("Camera settings",Configure));pane.Controls.Add(head);
 var cards=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=Padding.Empty};
 for(int i=0;i<2;i++)cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
 one=Box("Slot 1    —",11,true);two=Box("Slot 2    —",11,true);
 foreach(var box in new[]{one,two}){box.BackColor=Color.White;box.Padding=new Padding(10,0,0,0);cards.Controls.Add(box);}
 pane.Controls.Add(cards);
 phase=Box("Waiting for camera",14,true);phase.ForeColor=Teal;pane.Controls.Add(phase);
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
 grid.Columns.Add("Card",75);grid.Columns.Add("Original",210);grid.Columns.Add("Size",95);grid.Columns.Add("Status",165);grid.Columns.Add("Destination",410);
 grid.ShowItemToolTips=true;grid.Resize+=(o,e)=>grid.Columns[4].Width=Math.Max(250,grid.ClientSize.Width-570);pane.Controls.Add(grid);
 warning=Box("Formatting locked   /   Waiting for a complete inventory of both cards.",10,true);
 warning.ForeColor=Color.FromArgb(132,72,4);pane.Controls.Add(warning);
 var tools=new FlowLayoutPanel{Dock=DockStyle.Fill};

 tools.Controls.Add(ButtonOf("Folders",OpenFolder));
 tools.Controls.Add(ButtonOf("Full rescan",()=>{if(!busy&&!formatting){LockFormat();retry=true;}}));
 format=ButtonOf("Format cards on camera…",RequestFormat);
 format.EnabledChanged+=(o,e)=>format.BackColor=format.Enabled?Color.FromArgb(151,43,36):Color.FromArgb(215,224,231);
 format.Enabled=false;tools.Controls.Add(format);
 tools.Controls.Add(ButtonOf("Minimise to tray",()=>Hide()));
 pane.Controls.Add(tools);footer=Box("",9);pane.Controls.Add(footer);SetProfile(active);
 var smallIcon=new Icon(Icon,SystemInformation.SmallIconSize);
 tray=new NotifyIcon{Text=Text,Icon=smallIcon,Visible=true};
 tray.DoubleClick+=(o,e)=>Reveal();var menu=new ContextMenuStrip();
 menu.Items.Add("Show dashboard",null,(o,e)=>Reveal());menu.Items.Add("Exit importer",null,(o,e)=>Close());tray.ContextMenuStrip=menu;
 FormClosing+=(o,e)=>{
  if(formatting&&e.CloseReason==CloseReason.UserClosing){e.Cancel=true;return;}
  exit=true;tray.Visible=false;tray.Dispose();smallIcon.Dispose();
 };
 Shown+=(o,e)=>{
 if(!File.Exists(Profile.FilePath)){
  Configure();
  if(!File.Exists(Profile.FilePath)){Close();return;}
 }
 if(Environment.GetCommandLineArgs().Contains("/tray"))Hide();
 new Thread(Watch){IsBackground=true}.Start();};
 }
 void Reveal(){Show();WindowState=FormWindowState.Normal;Activate();}
 void UI(Action a){if(!exit&&IsHandleCreated)BeginInvoke(a);}
 void Progress(string p,string msg,int value){
 if(p!="Camera read stalled")
 Interlocked.Exchange(ref usbProgress,p=="Scanning cards"||p=="Reconciling"||p=="Opening camera file"||p=="Reading camera"?DateTime.UtcNow.Ticks:0);
 if((p=="Reading camera"||p=="Checking SSD")&&DateTime.UtcNow.Ticks-tick<2000000)return;
 tick=DateTime.UtcNow.Ticks;
 if(p=="Camera finished"||p=="Storage verification"||p=="Opening camera file"||p=="Camera read stalled"||tick-lastWrite>20000000||p=="USB files verified"||p=="Incremental complete"||p=="Verification incomplete"||p=="Import interrupted"){
 lastWrite=tick;try{Directory.CreateDirectory(statePath);File.WriteAllText(Path.Combine(statePath,"current.txt"),p+" "+value+"% "+msg);}catch(IOException){} }
 bool transfer=p=="Opening camera file"||p=="Reading camera"||p=="Saving destination";
 string title=transfer?(active.LocalStaging?"Camera to SSD":"Camera to destination"):p=="Verifying Storage"?"2 of 3    Verifying unique bytes on Storage":p=="Reconciling"?"Checking USB inventory":p;
 UI(()=>{phase.Text=title+(value<0?"":"    "+value+"%");detail.Text=transfer?p+"   ·   "+msg:msg;bar.Style=value<0?ProgressBarStyle.Marquee:ProgressBarStyle.Continuous;bar.Value=Math.Min(100,Math.Max(0,value));});
 }

 static string Card(List<Entry> all,string slot){
 var items=all.Where(x=>x.Slot==slot).ToList();
 return slot+"    /    "+items.Count+" files     "+(items.Sum(x=>Math.Max(0L,x.Size))/1073741824.0).ToString("0.00")+" GiB";}
 void UpdateRow(Entry e,string status,string path){
 UI(()=>{ListViewItem l;
 int idx=Array.IndexOf(kinds,Stamp.Kind(e.Name));
 if(status=="On SSD"||status=="Transferred")stored[idx]++;
 if(status.StartsWith("Verified"))verified[idx]++;
 if(status=="Rechecked")rechecked[idx]++;
 if(status=="Mismatch"&&rows.TryGetValue(e.Identity,out l)&&l.SubItems[3].Text=="Rechecked")rechecked[idx]--;
 if(status=="Mismatch"&&rows.TryGetValue(e.Identity,out l)&&l.SubItems[3].Text.StartsWith("Verified"))verified[idx]--;
 UpdateCounts(idx);
 if(!rows.TryGetValue(e.Identity,out l)){
 l=new ListViewItem(new[]{e.Slot,e.Name,(e.Size/1048576.0).ToString("0.0")+" MB","",""});rows[e.Identity]=l;grid.Items.Add(l);}
 l.SubItems[3].Text=status;l.SubItems[4].Text=path;
 l.ToolTipText=e.Path+Environment.NewLine+path;
 l.ForeColor=status.StartsWith("Verified")?Teal:status=="Blocked"||status=="Mismatch"?Color.Firebrick:Ink;
 if(status=="Reading"||status=="Transferring")l.EnsureVisible();});
 }
 void ShowFiles(List<Entry> files){
  UI(()=>{
   if(files.Any(x=>x.Slot=="Slot 1"||x.Slot=="Slot 2")){one.Text=Card(files,"Slot 1");two.Text=Card(files,"Slot 2");}else{one.Text="Camera    /    "+files.Count+" files";two.Text="USB storage    /    "+(files.Sum(x=>x.Size)/1e9).ToString("0.00")+" GB";}
   ResetCounts();foreach(var file in files)totals[Array.IndexOf(kinds,Stamp.Kind(file.Name))]++;
   for(int i=0;i<4;i++)UpdateCounts(i);
   grid.BeginUpdate();
  });
  foreach(var e in files)UpdateRow(e,"Queued","");
  UI(()=>grid.EndUpdate());
 }
 void RequestFormat(){
  if(eligible==null||busy||retry||formatting)return;
  var plan=eligible;LockFormat();formatting=true;
  warning.Text="Checking camera support. Keep USB connected.";
  Interlocked.Exchange(ref requested,plan);
 }
 // Runs on the same worker as imports. Never queue a format in the retry path.
 void RunFormat(CardFormat plan){
  string result;
  try{
   result=Camera.FormatCards(plan,()=> (bool)Invoke(new Func<bool>(()=>{
    var answer=MessageBox.Show(this,
     "X-T6    •    Slot 1: "+plan.First+" verified    •    Slot 2: "+plan.Second+" verified\n\n"+
     "This will permanently erase BOTH SD cards, including protected files and files hidden from USB. Windows cannot select one slot.\n\n"+
     "Select Yes only if you have checked both cards and have a separate backup.\n\nFormat both SD cards now?",
     "Permanently erase both SD cards?",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2);
    if(answer==DialogResult.Yes)warning.Text="Rechecking files and formatting both cards. Do not disconnect.";
    return answer==DialogResult.Yes;
   })),()=>exit);
  }catch(Exception ex){
   result=(plan.Sent?"Format outcome uncertain. Check both cards. No retry sent. ":"Formatting blocked. ")+ex.Message;
  }
  UI(()=>{
   formatting=false;LockFormat();warning.Text=result;
   MessageBox.Show(this,result,"Format cards on camera",MessageBoxButtons.OK,
    result.StartsWith("Format accepted. No")?MessageBoxIcon.Information:MessageBoxIcon.Warning);
  });
 }
 class EmptyCamera:Exception {}
 void ProcessCamera(string id,Profile profile,bool fullScan,bool restartReads){
  var job=new Import{Device=id??"",Config=profile,FullScan=fullScan,RestartReads=restartReads};
  job.UsingProfile=p=>UI(()=>{SetProfile(p);if(!p.LocalStaging)warning.Text="Direct transfer. Keep the camera connected until verification finishes.";});
  bool restored=File.Exists(job.ReadyFile);
  if(!restored)UI(()=>SetProfile(profile));
  Camera camera=null;
  try{
   if(!restored){
    camera=new Camera(id);
    camera.Stalled=()=>Progress("Camera read stalled","Reconnect the camera. Import will resume.",0);
    bool initial=true;
    job.Inventory=()=>{
     var files=new List<Entry>();
     foreach(var x in camera.Scan()){
      files.Add(x);
      if(files.Count%50==0)Progress(initial?"Scanning cards":"Reconciling",files.Count+" entries",-1);
     }
     if(initial&&files.Count==0)throw new EmptyCamera();
     initial=false;return files;
    };
    job.Read=camera.Read;
   }
   job.ShowFiles=ShowFiles;
   job.Status=Progress;job.Row=UpdateRow;
   job.Check=()=>{if(exit)throw new OperationCanceledException();};
   int ready=0;
   long lastUpdate=0;
   job.Network=(sent,verifiedCount,total,bytes,all)=>{
    long now=DateTime.UtcNow.Ticks;
    if(now-lastUpdate<2000000&&bytes!=all&&verifiedCount<total)return;
    lastUpdate=now;
    string text="SHA-256   /   "+job.VerificationMode+"    ·    "+sent+" uploaded or matched    ·    "+verifiedCount+" / "+total+" unique verified    ·    "+(bytes/1e9).ToString("0.00")+" GB checked";
    UI(()=>{summary.Text=text;if(Interlocked.CompareExchange(ref ready,0,0)==1&&all>0){bar.Style=ProgressBarStyle.Continuous;bar.Value=(int)Math.Min(99,100*bytes/all);}});
   };
   job.CameraReady=()=>{
    if(camera!=null){camera.Dispose();camera=null;}
    Interlocked.Exchange(ref ready,1);
    UI(()=>{
     warning.Text=restored?"Resuming from the SSD. Keep the original cards intact.":"Camera finished. Switch it off and disconnect. Keep the cards intact.";
     if(!restored)tray.ShowBalloonTip(5000,Text,"Camera reads complete. You can switch off and unplug the camera. Keep the cards.",ToolTipIcon.Info);
    });
    Progress("Storage verification","Checking unique files against their source checksums",job.PercentChecked);
   };
   job.Run();
   UI(()=>{
    eligible=job.FormatPlan;format.Enabled=eligible!=null;
    warning.Text=job.Complete?"USB files verified. You can disconnect. Check for hidden files before formatting.":"Verification incomplete. Keep the original media intact.";
    if(job.Complete&&eligible==null)warning.Text="Verified. USB formatting locked. Check both cards and use the camera menu.";
    if(job.Complete&&job.Config.Incremental&&!job.FullScan)warning.Text=(job.Verified-job.Reused)+" camera entries verified, "+job.Reused+" previous entries rechecked. Full rescan required to format.";
    tray.ShowBalloonTip(5000,Text,warning.Text,job.Complete?ToolTipIcon.Info:ToolTipIcon.Warning);
   });
  }finally{if(camera!=null)camera.Dispose();}
 }
 void Watch(){
 new Thread(WatchUsb){IsBackground=true}.Start();
 try{var defaultProfile=Profile.Load()[0];UI(()=>SetProfile(defaultProfile));}catch(Exception ex){Progress("Profile error",ex.Message,-1);}
 string last=null;bool done=false,fullScan=false;DateTime next=DateTime.MinValue;
 Progress("Waiting for camera","Connect your camera in USB CARD READER mode.",0);
 while(!exit){
 try{
 var request=Interlocked.Exchange(ref requested,null);
 if(request!=null){
  if(done&&!retry&&last==request.Device&&!File.Exists(Path.Combine(statePath,"ready.tsv")))RunFormat(request);
  else UI(()=>{formatting=false;LockFormat();warning.Text="Camera session changed. Rescan before formatting.";});
  continue;
 }
 bool cached=File.Exists(Path.Combine(statePath,"ready.tsv"));
 if(editing){Thread.Sleep(300);continue;}
 Profile selection=null;
 string id=cached?null:Camera.Find(out selection);
 if(editing)continue;
 if(id==null&&!cached){
 if(last!=null)UI(()=>{LockFormat();warning.Text="Camera disconnected. Formatting locked.";});
 if((last!=null&&!done)||retry){Progress("Waiting for camera","Reconnect the camera to scan both slots again.",0);
 UI(()=>warning.Text="Camera disconnected. Formatting locked.");}
 last=null;done=false;retry=false;fullScan=false;
 }else if(id!=last||retry||(!done&&DateTime.UtcNow>=next)){
 bool restartReads=retry;
 fullScan=retry||(id==last&&fullScan);
 bool open=id!=last||retry||cached;last=id;done=false;retry=false;
 UI(()=>{LockFormat();if(open)Reveal();grid.Items.Clear();rows.Clear();ResetCounts();one.Text="Slot 1    Scanning";two.Text="Slot 2    Scanning";
 summary.Text="Checking camera";warning.Text="Formatting locked   /   Keep the camera connected.";});
 if(cached)Progress("Restoring SSD queue","Rechecking local copies",-1);else Progress("Scanning cards","Reading X-T6 via USB",-1);
 busy=true;
 try{ProcessCamera(id,selection,fullScan,restartReads);}finally{busy=false;}
 done=true;fullScan=false;
 if(cached)last=Camera.Find();
 }
 }catch(EmptyCamera){
 done=true;
 Progress("No USB-visible files","Check both slots on the camera. Rescan after adding files.",0);
 UI(()=>{LockFormat();one.Text="Slot 1    —";two.Text="Slot 2    —";summary.Text="No files imported";warning.Text="Formatting locked. No files to verify.";});
 }catch(Exception e){
 if(exit)return;
 next=DateTime.UtcNow.AddSeconds(8);done=false;
 Progress("Import interrupted",e.Message+"   ·   Automatic retry in 8 seconds",0);
 UI(()=>{LockFormat();warning.Text="Verification incomplete. Keep both cards intact.";});
 }
 Thread.Sleep(2000);
 }}
 [STAThread]static void Main(){
 if(Environment.GetCommandLineArgs().Contains("/recover"))Thread.Sleep(5000);
 bool first;
 using(var mutex=new Mutex(true,@"Local\XT6ImportManagerV1",out first)){
 if(!first){if(!Environment.GetCommandLineArgs().Contains("/tray"))MessageBox.Show("Camera Import Manager is running. Double-click its system tray icon.");return;}
 Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);Application.Run(new Dashboard());
 GC.KeepAlive(mutex);}
 }
}
