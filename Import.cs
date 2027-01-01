using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using System.Diagnostics;

class Import {
 public const string Share=@"D:\Photos\X-T6";
 public string Root=Share;
 public string State=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"XT6Import");
 public Action<string,string,int> Status;
 public Action<Entry,string,string> Row;
 public Action<Entry,Action<byte[],int>> Read;
 public Func<List<Entry>> Inventory;
 public Action Check=()=>{};
 public int Verified,Duplicates,Errors,Reviews;
 public bool Stable;
 public long Total,Done;
 public readonly Stopwatch Clock=new Stopwatch();
 public readonly Dictionary<string,string> Outcomes=new Dictionary<string,string>();
 Dictionary<string,string> hashes=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
 Dictionary<string,string> pairs=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
 Dictionary<string,string> cache=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
 string[] dirs={"JPEG","RAW","VIDEO",@"REVIEW\Missing Metadata",@"REVIEW\Unknown File Types"};
 static string Hex(byte[] b){return BitConverter.ToString(b).Replace("-","");}
 static string Key(FileInfo f){return f.Length+"|"+f.LastWriteTimeUtc.Ticks+"|"+f.FullName;}
 public static string Digest(string path){using(var s=File.OpenRead(path))using(var h=SHA256.Create())return Hex(h.ComputeHash(s));}
 void Index(){
 string file=Path.Combine(State,"index.tsv");
 var old=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
 if(File.Exists(file))foreach(string line in File.ReadLines(file)){var p=line.Split('\t');if(p.Length==2&&p[1].Length==64)old[p[0]]=p[1];}
 foreach(var dir in dirs){
 string d=Path.Combine(Root,dir);Directory.CreateDirectory(d);
 foreach(string path in Directory.EnumerateFiles(d)){
 Check();var f=new FileInfo(path);if(f.Length==0)continue;
 string hash,key=Key(f);if(!old.TryGetValue(key,out hash))hash=Digest(path);
 hashes[hash]=path;cache[key]=hash;
 }}
 }
 void Save(){
 string file=Path.Combine(State,"index.tsv");
 File.WriteAllLines(file,cache.Select(p=>p.Key+"\t"+p.Value));
 }
 string Physical(string folder,string name){return Path.Combine(Root,folder,name);}
 static string Safe(string s){
 foreach(char c in Path.GetInvalidFileNameChars())s=s.Replace(c,'_');
 s=s.Trim().TrimEnd('.');if(s.Length==0)s="unknown";
 if(System.Text.RegularExpressions.Regex.IsMatch(s,@"^(CON|PRN|AUX|NUL|COM\d|LPT\d)(\.|$)",System.Text.RegularExpressions.RegexOptions.IgnoreCase))s="_"+s;
 return s.Length>125?s.Substring(0,100)+Path.GetExtension(s).Substring(0,Math.Min(15,Path.GetExtension(s).Length)):s;
 }
 string Pair(Entry e){return Path.ChangeExtension(e.Path,null);}
 string Target(Entry item,string temp){
 string kind=Stamp.Kind(item.Name),name=Safe(item.Name),ext=Path.GetExtension(name).ToUpperInvariant();
 string time=Stamp.Get(temp,kind);string stem=time;
 if(time==null){kind=kind=="REVIEW"?dirs[4]:dirs[3];stem=Path.GetFileNameWithoutExtension(name);ext=Path.GetExtension(name);}
 bool photo=kind=="JPEG"||kind=="RAW";
 string mate;
 if(photo&&pairs.TryGetValue(Pair(item),out mate)&&mate.StartsWith(time,StringComparison.Ordinal)&&!File.Exists(Physical(kind,mate+ext)))return Physical(kind,mate+ext);
 for(int i=0;i<100000;i++){
 string suffix=i==0?"":"_"+i.ToString("000");string proposed=stem+suffix;
 if(photo&&(File.Exists(Physical("JPEG",proposed+".JPG"))||File.Exists(Physical("JPEG",proposed+".JPEG"))||File.Exists(Physical("RAW",proposed+".RAF"))))continue;
 string path=Physical(kind,proposed+ext);if(!File.Exists(path))return path;
 }throw new IOException("Name collision limit.");
 }
 class Saved{public Entry Item;public string Path,Hash;public bool Duplicate;}
 public void Run(){
 Directory.CreateDirectory(State);
 var list=Inventory();
 if(list.Count==0)throw new IOException("No files reported. Card coverage unconfirmed.");
 Total=list.Sum(e=>Math.Max(0L,e.Size));Status("Checking storage",list.Count+" files on camera",-1);
 Index();var saved=new List<Saved>();
 var expected=new HashSet<string>(list.Select(x=>x.Identity));
 if(expected.Count!=list.Count)throw new IOException("Ambiguous camera inventory.");
 Clock.Start();
 string staging=Path.Combine(State,"transfer.partial");
 if(File.Exists(staging))File.Delete(staging);
 string pending=Path.Combine(State,"pending.txt");
 string failed=File.Exists(pending)?File.ReadAllText(pending):"";
 foreach(var item in list.OrderBy(x=>Pair(x)==failed?1:0).ThenBy(x=>x.Path,StringComparer.OrdinalIgnoreCase)){
 Check();Row(item,"Reading","");
 if(item.Size<=0){Errors++;Row(item,"Blocked","Missing size or empty source");continue;}
 long count=0;string hash;
 File.WriteAllText(pending,Pair(item));
 Status("Opening camera file",item.Name,(int)(Done*100/Total));
 try{
 using(var f=new FileStream(staging,FileMode.CreateNew,FileAccess.Write,FileShare.None,262144))
 using(var sha=SHA256.Create()){
 Read(item,(buf,n)=>{Check();count+=n;if(count>item.Size)throw new IOException("Source exceeded reported size");
 f.Write(buf,0,n);sha.TransformBlock(buf,0,n,null,0);Done+=n;
 Status("Reading camera",item.Name+"   ·   "+(Done/1048576.0/Math.Max(.1,Clock.Elapsed.TotalSeconds)).ToString("0.0")+" MB/s",(int)(Done*100/Math.Max(1,Total)));});
 sha.TransformFinalBlock(new byte[0],0,0);hash=Hex(sha.Hash);}
 if(count!=item.Size){Row(item,"Blocked","Incomplete source stream");throw new IOException("Incomplete camera stream. Reconnecting.");}
 File.Delete(pending);
 string path;bool dup=hashes.TryGetValue(hash,out path)&&File.Exists(path)&&new FileInfo(path).Length==count;
 // Reopen and verify every matched destination during reconciliation.
 if(!dup){
 Status("Copying to storage",item.Name,(int)(Done*100/Total));
 string temp=Path.Combine(Root,".xt6-"+hash+".partial");
 if(File.Exists(temp)){
 if(new FileInfo(temp).Length!=count||Digest(temp)!=hash)temp=Path.Combine(Root,".xt6-"+Guid.NewGuid().ToString("N")+".partial");}
 if(!File.Exists(temp)){
 using(var input=File.OpenRead(staging))using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None,262144)){
 input.CopyTo(output,262144);output.Flush(true);}}
 path=Target(item,staging);
 File.Move(temp,path);hashes[hash]=path;
 }else Duplicates++;
 if(path.StartsWith(Path.Combine(Root,"REVIEW")+@"\",StringComparison.OrdinalIgnoreCase))Reviews++;
 else if(Stamp.Kind(item.Name)!="VIDEO")pairs[Pair(item)]=Path.GetFileNameWithoutExtension(path);
 saved.Add(new Saved{Item=item,Path=path,Hash=hash,Duplicate=dup});
 Row(item,dup?"Duplicate":"Copied",path);
 }finally{if(File.Exists(staging))File.Delete(staging);}
 }

 Status("Verifying storage","Reading final files",0);
 var checkedPaths=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
 foreach(var f in saved){
 Check();string actual;var info=new FileInfo(f.Path);
 if(!checkedPaths.TryGetValue(f.Path,out actual)){
 Status("Verifying storage",info.Name,(int)(100L*Verified/list.Count));
 actual=Digest(f.Path);checkedPaths[f.Path]=actual;}
 if(info.Length!=f.Item.Size||actual!=f.Hash){Errors++;Row(f.Item,"Mismatch",f.Path);continue;}
 cache[Key(info)]=actual;Verified++;Outcomes[f.Item.Path]=f.Path;
 Row(f.Item,f.Duplicate?"Verified duplicate":"Verified",f.Path);
 }
 Save();
 Status("Reconciling","Checking both slots again",-1);
 var after=Inventory();
 Stable=after.Count==list.Count&&expected.SetEquals(after.Select(x=>x.Identity));
 if(!Stable||!list.Any(e=>e.Slot=="Slot 1"||e.Slot=="1")||!list.Any(e=>e.Slot=="Slot 2"||e.Slot=="2"))Errors++;
 Status(Errors==0?"Card coverage unconfirmed":"Verification incomplete",
 Verified+" / "+list.Count+" USB files verified   ·   "+Duplicates+" duplicates   ·   "+Reviews+" review   ·   "+Errors+" errors",Verified*100/list.Count);
 }
}
