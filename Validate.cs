using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;
class Validate {
 static void Assert(bool test,string reason){if(!test)throw new Exception(reason);Console.WriteLine("PASS "+reason);}
 static byte[] Image(int tail){
 var mem=new MemoryStream();var w=new BinaryWriter(mem);
 w.Write(new byte[]{255,216,255,225,0,72});
 w.Write(Encoding.ASCII.GetBytes("Exif\0\0II"));w.Write((ushort)42);w.Write(8);
 w.Write((ushort)1);w.Write((ushort)0x8769);w.Write((ushort)4);w.Write(1);w.Write(26);w.Write(0);
 w.Write((ushort)1);w.Write((ushort)0x9003);w.Write((ushort)2);w.Write(20);w.Write(44);w.Write(0);
 w.Write(Encoding.ASCII.GetBytes("2026:11:30 15:42:10\0"));w.Write(tail);return mem.ToArray();}
 static byte[] Raw(int t){var a=new byte[92];Encoding.ASCII.GetBytes("FUJIFILMCCD-RAW").CopyTo(a,0);a[87]=92;return a.Concat(Image(t)).ToArray();}
 static void Main(){
 var tmp=Path.Combine(Path.GetTempPath(),"xt6-check-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(tmp);
 var sources=new Dictionary<string,byte[]>{{"1/A.JPG",Image(1)},{"1/A.RAF",Raw(1)},{"1/B.JPG",Image(2)},{"1/B.RAF",Raw(2)},{"2/A.JPG",Image(1)},{"2/A.RAF",Raw(1)},{"2/C.JPG",new byte[]{1,2}},{"2/X.BIN",new byte[]{3}},{"2/D.MOV",new byte[]{0,0,0,28,109,111,111,118,0,0,0,20,109,118,104,100,0,0,0,0,226,34,3,1,0,0,0,0}}};
 var job=new Func<Import>(()=>new Import{Choose=j=>j.Decide(null),Root=Path.Combine(tmp,"share"),State=Path.Combine(tmp,"cache"),
 Status=(p,m,i)=>{},Row=(e,s,p)=>{},Read=(e,w)=>w(sources[e.Path],sources[e.Path].Length),
 Inventory=()=>sources.Select(p=>new Entry{Id=p.Key,Name=Path.GetFileName(p.Key),Path=p.Key,Slot=p.Key.Substring(0,1),Size=p.Value.Length}).ToList()});
 var a=job();a.Device="camera";a.Read=(e,w)=>{if(e.Path=="2/A.JPG")throw new IOException("Offline");w(sources[e.Path],sources[e.Path].Length);};
 try{a.Run();throw new Exception("Expected disconnect");}catch(IOException e){if(e.Message!="Offline")throw;}
 var b=job();b.Device="camera";var read=b.Read;int reads=0;b.Read=(e,w)=>{reads++;read(e,w);};b.Run();
 Assert(reads==7&&File.ReadAllLines(Path.Combine(b.State,"reconciliation.tsv")).Length==10,"resume skips two completed files and reconciles all nine");
 Assert(b.Verified==9&&b.Duplicates==2&&b.Errors==0&&b.Stable,"resume and cross-slot deduplication");
 Assert(b.Outcomes["1/B.JPG"].EndsWith("2026-11-30-15h42m10_001.JPG")&&b.Outcomes["1/B.RAF"].EndsWith("_001.RAF"),"paired burst numbering");
 Assert(b.Reviews==2&&b.Outcomes["2/D.MOV"].Contains("VIDEO"),"video and review routing");
 var c=job();var percentages=new List<long>();bool released=false;
 c.Network=(sent,checkedCount,unique,bytes,all)=>{percentages.Add(bytes);};
 c.CameraReady=()=>released=File.Exists(c.ReadyFile);c.Run();
 Assert(c.Duplicates==2&&c.Existing==7&&c.Verified==9,"repeat import separates stored files from duplicates");
 Assert(released&&c.Complete&&percentages.SequenceEqual(percentages.OrderBy(n=>n))&&percentages.Last()==sources.Values.Sum(x=>x.Length)-sources["1/A.JPG"].Length-sources["1/A.RAF"].Length,"camera released after durable staging and unique byte accounting");
 // Recovery writes its own destination index. Preserve the main index for the corruption check below.
 var offline=job();offline.State=Path.Combine(tmp,"offline-cache");offline.Root=Path.Combine(tmp,"unavailable");File.WriteAllText(offline.Root,"offline");
 try{offline.Run();throw new Exception("Expected network interruption");}catch(IOException){}
 Assert(File.Exists(offline.ReadyFile),"offline camera dump survives upload failure");
 File.Delete(offline.Root); // Restore the unavailable destination captured in the SSD queue.
 var restore=job();restore.State=offline.State;restore.Inventory=()=>{throw new Exception("Camera needed after release");};restore.Read=null;restore.Run();
 Assert(restore.Complete&&restore.Verified==9&&!File.Exists(restore.ReadyFile),"finish from SSD without connected camera");
 var d=job();var damaged=b.Outcomes["1/A.JPG"];var stamp=File.GetLastWriteTimeUtc(damaged);
 File.WriteAllBytes(damaged,Image(99));File.SetLastWriteTimeUtc(damaged,stamp);d.Run();
 Assert(d.Errors==2&&d.Verified==7,"same-length corruption blocks both source entries");
 File.WriteAllBytes(damaged,Image(1));File.SetLastWriteTimeUtc(damaged,stamp);
 var repair=job();repair.Run();Assert(repair.Complete,"repair retains local data until verified");
 sources.Add("1/EMPTY.JPG",new byte[0]);var f=job();f.Run();Assert(f.Errors>0,"zero-byte rejection");
 var g=job();var scan=g.Inventory;int pass=0;g.Inventory=()=>{var entries=scan();if(++pass>1)entries.RemoveAt(0);return entries;};g.Run();Assert(!g.Stable,"changed inventory");
 Assert(f.FormatPlan==null&&g.FormatPlan==null&&d.FormatPlan==null,"failed validation never enables formatting");
 sources.Remove("1/EMPTY.JPG");
 TestSelection(tmp,job);
 TestFormatting(tmp);
 TestFreshDuplicates(tmp);
 TestNas(tmp);
 TestCameraDates();
 TestIncremental(tmp,true);
 TestIncremental(tmp,false);
 Directory.Delete(tmp,true);
 }
 static void TestSelection(string tmp,Func<Import> make){
  string state=Path.Combine(tmp,"chooser"),root=Path.Combine(tmp,"chosen");
  Func<Import> setup=()=>{
   var j=make();j.Device="test";j.State=state;j.Root=root;
   j.Choose=x=>{};return j;
  };
  var stage=setup();
  stage.CameraReady=()=>{
   Assert(stage.CanDefer&&stage.FreshReads==9&&File.Exists(stage.ReadyFile)&&!Directory.Exists(root),"all files staged without touching destination");
   var roll=Shot.Build(stage.Files,stage.Draft);
   Assert(roll.Count==5&&roll.Single(x=>x.Cover.Name=="A.JPG").Parts.Count==4,"paired JPEG/RAW and matching slots form one shot");
   var chosen=roll.Single(x=>x.Cover.Name=="A.JPG");
   Assert(chosen.Date.Year==2026&&chosen.Parts.Count(e=>Shot.Included(e,1))==2&&chosen.Parts.Count(e=>Shot.Included(e,2))==2,"EXIF date and JPEG/RAW selection");
   stage.Draft.UnionWith(chosen.Parts);stage.Mode=1;stage.SaveDraft();
   throw new OperationCanceledException();
  };
  try{stage.Run();}catch(OperationCanceledException){}
  var offline=setup();offline.Device="";offline.Read=null;offline.Inventory=null;
  offline.CameraReady=()=>{
   Assert(offline.Approved==null&&!Directory.Exists(root)&&offline.Mode==1&&offline.Draft.Count==4,"draft restored without implicit approval or camera");
   offline.Decide(offline.Draft.Where(e=>Stamp.Kind(e.Name)=="JPEG"));
  };
  offline.Run();
  Assert(offline.Complete&&offline.FreshReads==0&&offline.Verified==2&&offline.Outcomes.Values.Distinct().Count()==1&&
   Directory.GetFiles(root,"*",SearchOption.AllDirectories).Length==1&&offline.FormatPlan==null,"offline subset uploads only selected JPEG and verifies both copies");
  Assert(!File.Exists(offline.ReadyFile)&&!Directory.GetFiles(Path.Combine(state,"Staging")).Any()&&
   File.ReadAllLines(Path.Combine(state,"reconciliation.tsv")).Count(l=>l.EndsWith("\tSkipped"))==7,"skips reported and temporary media removed");
  var early=setup();var order=new List<string>();var read=early.Read;
  early.Read=(e,w)=>{order.Add(e.Name);read(e,w);if(order.Count==1)early.Decide(early.Files.Where(f=>f.Name=="B.RAF"));};
  early.Run();
  Assert(early.Complete&&early.FreshReads==9&&order[1]=="B.RAF"&&early.Verified==1&&early.FormatPlan==null,"selection during staging prioritises selected reads and locks formatting");
  var discard=setup();discard.CameraReady=()=>discard.Decide(new Entry[0],true);discard.Run();
  Assert(discard.Discarded&&!discard.Complete&&!File.Exists(discard.ReadyFile)&&discard.OutputBytes==0,"discard leaves originals and destinations alone");
  var direct=setup();direct.Config=Profile.Default(root);direct.Config.LocalStaging=false;
  direct.Choose=j=>j.Decide(j.Files.Where(e=>e.Name=="D.MOV"));direct.Run();
  Assert(direct.Complete&&direct.FreshReads==1&&direct.Verified==1&&direct.FormatPlan==null,"direct mode reads only selected files");
  var conflict=setup();conflict.CameraReady=()=>{
   var a=conflict.Files.First(e=>e.Name=="A.JPG");var original=a.Hash;a.Hash="different";
   Assert(Shot.Build(conflict.Files,conflict.Draft).Count==6,"same name with differing contents stays separate");
   a.Hash=original;conflict.Decide(conflict.Files);
  };
  conflict.Run();
  Assert(conflict.Complete&&conflict.FormatPlan==null,"selecting every entry via browser still locks formatting");
 }
 static void TestCameraDates(){
  var v=(PortableDeviceApiLib.IPortableDeviceValues)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("0c15d503-d017-47ce-9016-7b3f978721cc")));
  try{
   var key=new PortableDeviceApiLib._tagpropertykey{fmtid=new Guid("ef6b490d-5cd8-437a-affc-da8b60ee4a3c"),pid=19};
   var date=new CameraValue{Type=7,Value=BitConverter.DoubleToInt64Bits(46000.5)};
   ((CameraValues)v).SetValue(ref key,ref date);
   Assert(Camera.DateKey(v,19)=="7:"+date.Value&&Camera.DateKey(v,18)=="","WPD date extraction and missing timestamp fallback");
   date.Type=64;date.Value=DateTime.UtcNow.ToFileTimeUtc();
   ((CameraValues)v).SetValue(ref key,ref date);
   Assert(Camera.DateKey(v,19)=="64:"+date.Value,"WPD file time extraction");
  }finally{System.Runtime.InteropServices.Marshal.ReleaseComObject(v);}
 }
 static void TestIncremental(string tmp,bool staged){
  var root=Path.Combine(tmp,"repeat"+staged);
  var state=root+"-state";
  var photos=new List<Entry>();
  var data=Image(23);
  Action<int> add=i=>{
   string slot=i%2==0?"Slot 1":"Slot 2";
   string name="Test"+i+".JPG";
   photos.Add(new Entry{Slot=slot,Id=i.ToString(),Revision="date"+i,Name=name,Path=slot+"/"+name,Size=data.Length});
  };
  for(int i=0;i<539;i++)add(i);
  int reads=0;
  var config=Profile.Default(root);config.Incremental=true;config.LocalStaging=staged;
  Func<Import> setup=()=>{
   reads=0;
   return new Import{Choose=j=>j.Decide(null),State=state,Device="test camera",Config=config,Inventory=()=>photos.ToList(),
    Read=(e,w)=>{reads++;w(Image(int.Parse(e.Id)/2),data.Length);},Status=(p,m,i)=>{},Row=(e,s,p)=>{}};
  };
  var a=setup();a.Run();
  Assert(a.Complete&&reads==539&&a.FreshReads==539&&a.Reused==0&&a.FormatPlan!=null,"fresh incremental import allows formatting without rescan, staging="+staged);
  for(int i=539;i<587;i++)add(i);
  var b=setup();b.Run();
  Assert(b.Complete&&reads==48&&b.Reused==539&&b.Verified==587&&b.FormatPlan==null&&
   File.ReadAllLines(Path.Combine(state,"reconciliation.tsv")).Count(l=>l.EndsWith("\tRechecked"))==539,
   "539 previous + 48 new, 48 USB reads and formatting locked, staging="+staged);
  var c=setup();c.Run();
  Assert(c.Complete&&reads==0&&c.Reused==587&&c.FormatPlan==null,"unchanged import rechecks destinations with zero USB media reads");
  photos[0].Revision="different";photos[1].Revision="";
  var changed=setup();changed.Run();
  Assert(changed.Complete&&reads==2,"changed or unavailable timestamps force camera reads");
  photos[1].Revision="restored";
  File.Delete(b.Outcomes[photos[2].Path]);
  var lost=setup();lost.Run();
  Assert(lost.Complete&&reads==3,"missing saved copy forces both card entries to be read");
  var full=setup();full.FullScan=true;full.Run();
  Assert(full.Complete&&reads==587&&full.Reused==0&&full.FormatPlan!=null,"full rescan bypasses catalogue and permits format after verification");
  var dest=full.Outcomes[photos[0].Path];var timestamp=File.GetLastWriteTimeUtc(dest);
  File.WriteAllBytes(dest,Image(987));File.SetLastWriteTimeUtc(dest,timestamp);
  var broken=setup();broken.Run();
  Assert(!broken.Complete&&broken.Errors==2&&broken.FormatPlan==null,"same-size same-timestamp destination corruption blocks both prior entries");
  File.WriteAllBytes(dest,Image(0));File.SetLastWriteTimeUtc(dest,timestamp);
  if(staged){
   var recheck=setup();recheck.Inventory=()=>{throw new Exception("Expected offline catalogue");};recheck.Run();
   Assert(recheck.Complete&&reads==0,"all-previous checkpoint can finish without USB after repair");
   add(588);
   var interrupted=setup();
   interrupted.RemoteDigest=f=>{throw new IOException("Test outage");};
   try{interrupted.Run();}catch(IOException){}
   Assert(File.Exists(interrupted.ReadyFile)&&reads==1,"mixed SSD checkpoint after interruption");
   var resume=setup();resume.Device="";resume.Inventory=()=>{throw new Exception("Unexpected USB scan");};resume.Run();
   Assert(resume.Complete&&resume.Reused==587&&reads==0&&resume.FormatPlan==null,"mixed recovery without camera preserves previous flags");
  }
  var other=setup();other.Device="another camera";other.Run();
  Assert(other.Complete&&reads==photos.Count,"catalogues isolated by device");
 }
 static void TestFreshDuplicates(string tmp){
  var root=Path.Combine(tmp,"dual");
  var profile=Profile.Default(root);profile.Incremental=true;
  var entries=new List<Entry>();
  foreach(var slot in new[]{"Slot 1","Slot 2"})for(int n=0;n<54;n++){
   var name=n+".JPG";
   entries.Add(new Entry{Slot=slot,Name=name,Path=slot+"/"+name,Id=slot+name,Revision="capture",Size=Image(n).Length});
  }
  Func<Import> setup=()=>new Import{Choose=j=>j.Decide(null),Device="demo",State=root+"-state",Config=profile,
   Inventory=()=>entries.ToList(),Read=(e,w)=>w(Image(int.Parse(Path.GetFileNameWithoutExtension(e.Name))),(int)e.Size),
   Status=(p,m,i)=>{},Row=(e,s,p)=>{}};
  var fresh=setup();fresh.Run();
  Assert(fresh.Complete&&fresh.FreshReads==108&&fresh.Duplicates==54&&fresh.FormatPlan!=null&&
   fresh.FormatPlan.First==54&&fresh.FormatPlan.Second==54,"108 fresh entries across both slots allow formatting with 54 unique files");
  var repeat=setup();repeat.Run();
  Assert(repeat.Complete&&repeat.FreshReads==0&&repeat.Reused==108&&repeat.FormatPlan==null,"rechecking the same 108 entries cannot unlock formatting");
  var interrupted=setup();interrupted.FullScan=true;
  var read=interrupted.Read;
  interrupted.Read=(e,w)=>{if(interrupted.FreshReads==1)throw new IOException("Disconnect");read(e,w);};
  try{interrupted.Run();}catch(IOException){}
  var resumed=setup();resumed.FullScan=true;resumed.Run();
  Assert(resumed.Complete&&resumed.FreshReads==107&&resumed.Reused==0&&resumed.FormatPlan==null,
   "one SSD checkpoint blocks formatting even on a resumed full scan");
  foreach(var e in entries)e.Revision="changed";
  var existing=setup();existing.Run();
  Assert(existing.Complete&&existing.FreshReads==108&&existing.Existing==54&&existing.FormatPlan!=null,
   "fresh reads that match existing destination files still qualify");
 }
 static void TestNas(string tmp){
  var data=Image(9);
  var files=new[]{"Slot 1","Slot 2"}.Select(s=>new Entry{Slot=s,Path=s+"/D.JPG",Id=s,Name="D.JPG",Size=data.Length}).ToList();
  foreach(bool staged in new[]{true,false}){
   string root=Path.Combine(tmp,"nas"+staged);
   Func<Func<FileInfo,string>,Import> run=remote=>{
   var config=Profile.Default(root);config.LocalStaging=staged;config.Incremental=true;
    var job=new Import{Choose=j=>j.Decide(null),Device="demo",Config=config,State=root+"-state",RemoteDigest=remote,
      Inventory=()=>files,Read=(e,w)=>w(data,data.Length),Status=(p,m,i)=>{},Row=(e,s,p)=>{}};
    job.Run();return job;
   };
   int calls=0;
   var good=run(info=>{calls++;return Import.Digest(info.FullName);});
   Assert(good.Complete&&good.Verified==2&&good.FormatPlan!=null&&calls==1&&good.VerificationMode=="NAS",
    "one NAS read for both cards, staging="+staged);
   var fallback=run(info=>null);
   Assert(fallback.Complete&&fallback.Verified==2&&fallback.VerificationMode=="Windows","Windows readback on unavailable NAS service, staging="+staged);
   var bad=run(info=>new string('0',64));
   Assert(!bad.Complete&&bad.Errors==2&&bad.FormatPlan==null&&(!staged||File.Exists(bad.ReadyFile)),
    "NAS mismatch blocks both entries and formatting, staging="+staged);
  }
 }
 static void TestFormatting(string tmp){
  // Fake camera and command only. This test never opens a USB device.
  var files=new List<Entry>();
  var jpg=Image(4);
  foreach(string slot in new[]{"Slot 1","Slot 2"})
   files.Add(new Entry{Slot=slot,Name="A.JPG",Path=slot+"/A.JPG",Id=slot,Size=jpg.Length});
  Func<List<Entry>> scan=()=>files.ToList();
  Func<Import> run=()=>{
   var job=new Import{Choose=j=>j.Decide(null),Device="demo",Root=Path.Combine(tmp,"cards"),State=Path.Combine(tmp,"state"),
    Inventory=scan,Read=(e,w)=>w(e.Id=="unknown"?Image(5):jpg,jpg.Length),Status=(p,m,i)=>{},Row=(e,s,p)=>{}};
   job.Run();return job;
  };
  files.Add(new Entry{Slot="Slot 2",Name="other.bin",Path="Slot 2/other.bin",Id="unknown",Size=jpg.Length});
  var review=run();
  Assert(review.Complete&&review.Reviews>0&&review.FormatPlan==null,"review items block formatting even after verification");
  files.RemoveAt(2);
  var good=run();
  Assert(good.Complete&&good.Verified==2&&good.FormatPlan!=null,"verified two-slot import unlocks the one-shot action");
  int calls=0;
  Action send=()=>calls++;
  var plan=good.FormatPlan;
  plan.Execute("demo",scan,()=>false,send);
  Assert(!plan.Sent&&calls==0,"cancellation does not send a command");
  try{run().FormatPlan.Execute("other",scan,()=>true,send);}catch(IOException){}
  Assert(calls==0,"wrong camera blocked");
  try{run().FormatPlan.Execute("demo",()=>files.Take(1).ToList(),()=>true,send);}catch(IOException){}
  Assert(calls==0,"missing card blocked");
  try{run().FormatPlan.Execute("demo",()=>files.Concat(new[]{files[0]}).ToList(),()=>true,send);}catch(IOException){}
  Assert(calls==0,"new entry blocks formatting");
  plan=run().FormatPlan;
  plan.Execute("demo",scan,()=>true,send);
  try{plan.Execute("demo",scan,()=>true,send);}catch(InvalidOperationException){}
  Assert(plan.Sent&&calls==1,"confirmation sends exactly one simulated command");
  plan=run().FormatPlan;
  try{plan.Execute("demo",scan,()=>true,()=>{calls++;throw new IOException("disconnect");});}catch(IOException){}
  try{plan.Execute("demo",scan,()=>true,send);}catch(InvalidOperationException){}
  Assert(calls==2,"uncertain outcome is never retried");
  plan=run().FormatPlan;
  File.Delete(good.Outcomes[files[0].Path]);
  try{plan.Execute("demo",scan,()=>true,send);}catch(IOException){}
  Assert(calls==2,"missing destination blocks formatting");
  files.RemoveAt(1);
  Assert(run().FormatPlan==null,"single slot cannot arm both-card formatting");
 }
}
