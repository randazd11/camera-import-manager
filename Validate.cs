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
 var job=new Func<Import>(()=>new Import{Root=Path.Combine(tmp,"share"),State=Path.Combine(tmp,"cache"),
 Status=(p,m,i)=>{},Row=(e,s,p)=>{},Read=(e,w)=>w(sources[e.Path],sources[e.Path].Length),
 Inventory=()=>sources.Select(p=>new Entry{Id=p.Key,Name=Path.GetFileName(p.Key),Path=p.Key,Slot=p.Key.Substring(0,1),Size=p.Value.Length}).ToList()});
 var a=job();a.Device="camera";a.Read=(e,w)=>{if(e.Path=="1/B.JPG")throw new IOException("Offline");w(sources[e.Path],sources[e.Path].Length);};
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
 TestFormatting(tmp);
 TestNas(tmp);
 Directory.Delete(tmp,true);
 }
 static void TestNas(string tmp){
  var data=Image(9);
  var files=new[]{"Slot 1","Slot 2"}.Select(s=>new Entry{Slot=s,Path=s+"/D.JPG",Id=s,Name="D.JPG",Size=data.Length}).ToList();
  foreach(bool staged in new[]{true,false}){
   string root=Path.Combine(tmp,"nas"+staged);
   Func<Func<FileInfo,string>,Import> run=remote=>{
    var config=Profile.Default(root);config.LocalStaging=staged;
    var job=new Import{Device="demo",Config=config,State=root+"-state",RemoteDigest=remote,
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
   var job=new Import{Device="demo",Root=Path.Combine(tmp,"cards"),State=Path.Combine(tmp,"state"),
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
