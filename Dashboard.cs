using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using System.Drawing;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;

partial class Dashboard:Form {
 readonly string[] kinds={"JPEG","RAW","VIDEO","REVIEW"};
 readonly int[] totals=new int[4],stored=new int[4],verified=new int[4],rechecked=new int[4];
 void ResetCounts(){for(int i=0;i<4;i++)totals[i]=stored[i]=verified[i]=rechecked[i]=0;}
 FileList grid=new FileList();
 Dictionary<string,ListViewItem> rows=new Dictionary<string,ListViewItem>();
 Button format;
 CardFormat eligible,requested;
 volatile bool formatting;
 void LockFormat(){eligible=null;format.Enabled=false;}
 Profile active=Profile.Default(Import.Share);
 volatile bool editing,busy;
 void SetProfile(Profile p){
  active=p;overview.Invalidate();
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
 public Dashboard(){
 Icon=new Icon(typeof(Dashboard),"Camera.ico");
 InitView();
 var smallIcon=new Icon(Icon,SystemInformation.SmallIconSize);
 tray=new NotifyIcon{Text=Text,Icon=smallIcon,Visible=true};
 tray.DoubleClick+=(o,e)=>Reveal();var menu=new ContextMenuStrip();
 menu.Items.Add("Show dashboard",null,(o,e)=>Reveal());menu.Items.Add("Exit importer",null,(o,e)=>Close());tray.ContextMenuStrip=menu;
 FormClosing+=(o,e)=>{
  if(formatting&&e.CloseReason==CloseReason.UserClosing){e.Cancel=true;return;}
  if(browser!=null&&!browser.FlushDraft()&&e.CloseReason==CloseReason.UserClosing){e.Cancel=true;return;}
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
 if(p=="Camera finished"||p=="Storage verification"||p=="Opening camera file"||p=="Camera read stalled"||tick-lastWrite>20000000||p=="Selection verified"||p=="USB files verified"||p=="Incremental complete"||p=="Verification incomplete"||p=="Import interrupted"){
 lastWrite=tick;try{Directory.CreateDirectory(statePath);File.WriteAllText(Path.Combine(statePath,"current.txt"),p+" "+value+"% "+msg);}catch(IOException){} }
 bool transfer=p=="Opening camera file"||p=="Reading camera"||p=="Saving destination";
 UI(()=>{
  problem=p=="Camera read stalled"||p=="Import interrupted"||p=="Verification incomplete"||p=="Inventory incomplete"||p=="Profile error";
  phase=transfer?"Importing from camera":p=="Reconciling"?"Checking camera inventory":p=="Storage verification"?"Verifying saved files":p=="Checking SSD"?"Checking SSD   "+value+"%":p;
  detail=transfer?msg.Replace("    ","   ·   "):msg;
  if(p=="Storage verification"&&released&&!restoring)phase="Safe to disconnect";
  if(p=="Ready to choose"&&released&&!restoring)phase="Safe to disconnect";
  if(tray!=null&&!exit){
   var caption=Text+" • "+phase;
   if(caption.Length<=63&&tray.Text!=caption)tray.Text=caption;
  }
  if(p=="Scanning cards")empty.Text="Scanning camera storage…";
  if(problem)hints.SetToolTip(overview,msg);else hints.SetToolTip(overview,null);
  if(p=="Waiting for camera"||p=="Import interrupted"||p=="Verification incomplete")elapsed.Stop();
  UpdateWarning();overview.Invalidate();
 });
 }

 static string Card(List<Entry> all,string slot){
 var items=all.Where(x=>x.Slot==slot).ToList();
 return slot+"   "+items.Count+" files  ·  "+(items.Sum(x=>Math.Max(0L,x.Size))/1073741824.0).ToString("0.00")+" GiB";}
 void UpdateRow(Entry e,string status,string path){
 UI(()=>{ListViewItem l;
 int idx=Array.IndexOf(kinds,Stamp.Kind(e.Name));
 if(status=="On SSD"||status=="Transferred")stored[idx]++;
 if(status.StartsWith("Verified"))verified[idx]++;
 if(status=="Rechecked")rechecked[idx]++;
 if(status=="Mismatch"&&rows.TryGetValue(e.Identity,out l)&&l.SubItems[3].Text=="Rechecked")rechecked[idx]--;
 if(status=="Mismatch"&&rows.TryGetValue(e.Identity,out l)&&l.SubItems[3].Text.StartsWith("Verified"))verified[idx]--;
 if(status=="Already stored"||status=="Copied"||status=="Rechecked"||status.StartsWith("Verified"))routed.Add(e.Identity);
 if(!rows.TryGetValue(e.Identity,out l)){
 l=new ListViewItem(new[]{e.Slot,e.Name,(e.Size/1048576.0).ToString("0.0")+" MB","",""});rows[e.Identity]=l;grid.Items.Add(l);}
 l.SubItems[3].Text=status;l.SubItems[4].Text=path;
 l.ToolTipText=e.Path+Environment.NewLine+path;
 if(autoFollow&&(status=="Reading"||status=="Transferring"))l.EnsureVisible();});
 }
 void ShowFiles(List<Entry> files){
  UI(()=>{
   if(files.Any(x=>x.Slot=="Slot 1"||x.Slot=="Slot 2")){one=Card(files,"Slot 1");two=Card(files,"Slot 2");}else{one="Camera    /    "+files.Count+" files";two="USB storage    /    "+(files.Sum(x=>x.Size)/1e9).ToString("0.00")+" GB";}
   ResetCounts();foreach(var file in files)totals[Array.IndexOf(kinds,Stamp.Kind(file.Name))]++;
   inventoryBytes=files.Sum(e=>Math.Max(0L,e.Size));
   empty.Visible=false;grid.Visible=true;follow.Visible=true;overview.Invalidate();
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
  UI(()=>{current=job;restoring=restored;elapsed.Restart();});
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
   job.Choose=j=>UI(()=>{
    if(current!=j||j.Closed)return;
    waiting=j;UpdateActions();
    warning.Text=j.Config.LocalStaging?"Staging locally. Choose Upload all or Upload selection. Keep the camera connected.":"Direct mode. Choose files by name before transfer. Enable staging for previews.";
   });
   job.ShowFiles=ShowFiles;
   job.Status=Progress;job.Row=UpdateRow;
   job.Check=()=>{if(exit)throw new OperationCanceledException();};
   job.Network=(uploaded,checks,total,bytes,all)=>{
    Interlocked.Exchange(ref unique,total);
   };
   job.CameraReady=()=>{
    if(camera!=null){camera.Dispose();camera=null;}
    UI(()=>{
     released=true;UpdateActions();UpdateWarning();overview.Invalidate();
     warning.Text=restored?"Resuming from the SSD. Keep the original cards intact.":"Camera finished. Switch it off and disconnect. Keep the cards intact.";
     if(!restored)tray.ShowBalloonTip(5000,Text,"Camera reads complete. You can switch off and unplug the camera. Keep the cards.",ToolTipIcon.Info);
    });

   };
   job.Run();
   UI(()=>{
    EndChoice();
    if(job.Discarded){
     ResetPanel();phase="Session discarded";detail="No upload requested.";warning.Text="Original camera files were left intact.";return;
    }
    elapsed.Stop();finished=job.Complete;problem=!finished;TickView();overview.Invalidate();UpdateWarning();
    if(finished){phase=job.Selective?"Selection verified":job.Reused>0?"Incremental import complete":"Import complete";detail=job.Verified+" entries checked   ·   "+unique+" unique files   ·   "+job.Duplicates+" duplicates   ·   "+job.VerificationMode+" SHA-256";}
    eligible=job.FormatPlan;format.Enabled=eligible!=null;
    if(!job.Complete)warning.Text="Verification incomplete. Keep the original media intact.";
    else if(job.Selective)warning.Text="Selection verified. "+(job.Files.Count-job.Verified)+" entries skipped. Formatting locked. Keep the cards intact.";
    else if(eligible!=null)warning.Text="Both slots verified. No rescan needed. Check your backup and hidden files before formatting.";
    else if(job.Reviews>0)warning.Text="Formatting locked. Check the files routed to review.";
    else if(job.FreshReads<job.Verified)warning.Text=job.FreshReads+" of "+job.Verified+" entries read from the camera this time. Choose Full rescan to format.";
    else warning.Text="Verified. USB formatting requires a connected X-T6 with files in both slots.";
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
 UI(()=>{LockFormat();if(open)Reveal();ResetPanel();one="Slot 1   Scanning";two="Slot 2   Scanning";
 warning.Text=cached?"Restoring the SSD queue. Keep the cards intact.":"Keep the camera connected. Formatting is locked.";});
 if(cached)Progress("Restoring SSD queue","Rechecking local copies",-1);else Progress("Scanning cards","Reading X-T6 via USB",-1);
 busy=true;
 try{ProcessCamera(id,selection,fullScan,restartReads);}finally{busy=false;}
 done=true;fullScan=false;
 if(cached)last=Camera.Find();
 }
 }catch(EmptyCamera){
 done=true;
 Progress("No USB-visible files","Check both slots on the camera. Rescan after adding files.",0);
 UI(()=>{LockFormat();one="Slot 1    —";two="Slot 2    —";activity.Text="No files imported";elapsed.Stop();empty.Text="No USB-visible files found.";warning.Text="Formatting locked. No files to verify.";});
 }catch(Exception e){
 if(exit)return;
 next=DateTime.UtcNow.AddSeconds(8);done=false;
 Progress("Import interrupted",e.Message+"   ·   Automatic retry in 8 seconds",0);
 UI(()=>{EndChoice();LockFormat();warning.Text="Verification incomplete. Keep both cards intact.";});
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
