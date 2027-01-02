using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using System.Diagnostics;

partial class Import {
 public static readonly string Share=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),"Camera Imports","X-T6");
 public string Root=Share;
 public Profile Config;
 public Action<Profile> UsingProfile=p=>{};
 NasVerifier nas;
 internal Func<FileInfo,string> RemoteDigest;
 bool configError;
 int remoteChecks,windowsChecks;
 public string VerificationMode {
  get{
   if(configError||(nas!=null&&nas.Offline))return "Windows fallback";
   if(remoteChecks>0)return windowsChecks>0?"NAS + Windows":"NAS";
   return windowsChecks>0||nas==null?"Windows":"Checking";
  }
 }
 string DestinationDigest(FileInfo file,bool final){
  Check();
  string hash=RemoteDigest==null?null:RemoteDigest(file);
  Check();
  if(hash!=null){
   if(final){remoteChecks++;Count(0,0,0,file.Length,0);}
   return hash;
  }
  if(final)windowsChecks++;
  return Digest(file.FullName,n=>{Check();if(final)Count(0,0,0,n,0);});
 }
 public string State=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"XT6Import");
 public Action<string,string,int> Status;
 public Action<Entry,string,string> Row;
 public Action<Entry,Action<byte[],int>> Read;
 public Func<List<Entry>> Inventory;
 public Action Check=()=>{};
 public int Verified,Duplicates,Existing,Errors,Reviews;
 public bool Stable;
 public long Total,Done;
 // Physical I/O counters exclude cached reads and existing destination matches.
 internal long InputBytes,OutputBytes;
 internal volatile bool PlanReady,AllQueued,ReadsDone;
 internal long CheckedBytes {get{lock(metrics)return checkedBytes;}}
 internal long UniqueBytes {get{lock(metrics)return uniqueBytes;}}
 public readonly Stopwatch Clock=new Stopwatch();
 public readonly Dictionary<string,string> Outcomes=new Dictionary<string,string>();
 public CardFormat FormatPlan {get;private set;}
 Dictionary<string,string> hashes=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
 Dictionary<string,string> pairs=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
 Dictionary<string,string> cache=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
 string[] dirs;
 static string Hex(byte[] b){return BitConverter.ToString(b).Replace("-","");}
 static string Key(FileInfo f){return f.Length+"|"+f.LastWriteTimeUtc.Ticks+"|"+f.FullName;}
 public static string Digest(string path,Action<int> progress=null){using(var s=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,1048576,FileOptions.SequentialScan))using(var h=new SHA256CryptoServiceProvider()){
 var b=new byte[1048576];int n;while((n=s.Read(b,0,b.Length))>0){h.TransformBlock(b,0,n,null,0);if(progress!=null)progress(n);}
 h.TransformFinalBlock(new byte[0],0,0);return Hex(h.Hash);}}
 public string Device="";
 public bool FullScan;
 public bool RestartReads;
 public int Reused {get{return previous.Count;}}
 public int FreshReads {get;private set;}
 readonly Dictionary<string,Copy> previous=new Dictionary<string,Copy>();
 string CatalogFile {get{return Path.Combine(State,"catalog-"+Token(Device)+".tsv");}}
 string CatalogKey(Entry item){
  return Token(string.Join("\n",new[]{Device,Config.Key,Config.Name,item.Slot,item.Path,item.Size.ToString(),item.Revision}
   .Concat(Config.Folders).Concat(Config.Patterns)));
 }
 void LoadCatalog(List<Entry> list){
  if(FullScan||!Config.Incremental||Device==""||!File.Exists(CatalogFile))return;
  // A missing or invalid catalogue is a cache miss, never evidence of a successful copy.
  try{
   var lines=File.ReadAllLines(CatalogFile);
   if(lines.Length<2||lines[0]!=Token(string.Join("\n",lines.Skip(1))))return;
   var saved=lines.Skip(1).Select(l=>l.Split('\t')).ToDictionary(p=>p[0]);
   var available=new Dictionary<string,FileInfo>(StringComparer.OrdinalIgnoreCase);
   foreach(var folder in dirs.Take(3).Distinct(StringComparer.OrdinalIgnoreCase))
    foreach(var f in new DirectoryInfo(folder).EnumerateFiles())available[f.FullName]=f;
   foreach(var e in list){
    if(e.Size<=0||string.IsNullOrEmpty(e.Revision))continue;
    string[] p;FileInfo f;
    if(!saved.TryGetValue(CatalogKey(e),out p)||p.Length!=4||!IsHash(p[1])||
       !available.TryGetValue(Decode(p[2]),out f)||f.Length!=e.Size||f.LastWriteTimeUtc.Ticks.ToString()!=p[3])continue;
    previous.Add(e.Path,new Copy{Item=e,Hash=p[1],Path=f.FullName,Existing=true});
   }
  }catch(IOException){previous.Clear();}catch(UnauthorizedAccessException){previous.Clear();}
   catch(FormatException){previous.Clear();}catch(ArgumentException){previous.Clear();}
 }
 void SaveCatalog(List<KeyValuePair<Entry,Copy>> records){
  if(Device=="")return;
  var lines=records.Where(r=>!string.IsNullOrEmpty(r.Key.Revision)&&!IsReview(r.Value.Path))
   .Select(r=>string.Join("\t",CatalogKey(r.Key),r.Value.Hash,Encode(r.Value.Path),r.Value.VerifiedTime.Ticks.ToString())).ToArray();
  if(Selective&&File.Exists(CatalogFile)){
   var old=File.ReadAllLines(CatalogFile);
   if(old.Length>1&&old[0]==Token(string.Join("\n",old.Skip(1)))){
    var keys=new HashSet<string>(lines.Select(l=>l.Split('\t')[0]));
    lines=lines.Concat(old.Skip(1).Where(l=>!keys.Contains(l.Split('\t')[0]))).ToArray();
   }
  }
  WriteAtomic(CatalogFile,new[]{Token(string.Join("\n",lines))}.Concat(lines));
 }
 string Token(string value){using(var h=SHA256.Create())return Hex(h.ComputeHash(Encoding.UTF8.GetBytes(value)));}
 void Index(){
 string file=Path.Combine(State,"index.tsv");
 var old=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
 if(File.Exists(file))foreach(string line in File.ReadLines(file)){var p=line.Split('\t');if(p.Length==2&&p[1].Length==64)old[p[0]]=p[1];}
 foreach(var d in dirs.Distinct(StringComparer.OrdinalIgnoreCase)){
 Directory.CreateDirectory(d);
 foreach(string path in Directory.EnumerateFiles(d)){
 Check();var f=new FileInfo(path);if(f.Length==0||f.Extension.Equals(".partial",StringComparison.OrdinalIgnoreCase))continue;
 string hash,key=Key(f);if(!old.TryGetValue(key,out hash))hash=DestinationDigest(f,false);
 hashes[d+"|"+hash]=path;cache[key]=hash;
 }}
 }
 void Save(){
 string file=Path.Combine(State,"index.tsv");
 File.WriteAllLines(file,cache.Select(p=>p.Key+"\t"+p.Value));
 }
 static string Safe(string s){
 foreach(char c in Path.GetInvalidFileNameChars())s=s.Replace(c,'_');
 s=s.Trim().TrimEnd('.');if(s.Length==0)s="unknown";
 if(System.Text.RegularExpressions.Regex.IsMatch(s,@"^(CON|PRN|AUX|NUL|COM\d|LPT\d)(\.|$)",System.Text.RegularExpressions.RegexOptions.IgnoreCase))s="_"+s;
 return s.Length>125?s.Substring(0,100)+Path.GetExtension(s).Substring(0,Math.Min(15,Path.GetExtension(s).Length)):s;
 }
 string Pair(Entry e){return Path.ChangeExtension(e.Path,null);}
 bool IsReview(string path){return dirs.Skip(3).Any(d=>string.Equals(Path.GetDirectoryName(path),d,StringComparison.OrdinalIgnoreCase));}
 string Target(Entry item,string temp){
 string kind=Stamp.Kind(item.Name),name=Safe(item.Name),ext=Path.GetExtension(name);
 int i=kind=="JPEG"?0:kind=="RAW"?1:kind=="VIDEO"?2:4;
 string original=Path.GetFileNameWithoutExtension(name);
 string time=Stamp.Get(temp,kind);
 string stem=Config.Stem(i,time,original);
 if(stem==null){i=3;stem=Config.Stem(i,null,original);}
 if(i<3)ext=ext.ToUpperInvariant();
 bool photo=i<2&&Config.Patterns[0]==Config.Patterns[1];
 string mate;
 if(photo&&pairs.TryGetValue(Pair(item),out mate)&&(mate==stem||mate.StartsWith(stem+"_",StringComparison.OrdinalIgnoreCase))&&!File.Exists(Path.Combine(dirs[i],mate+ext)))return Path.Combine(dirs[i],mate+ext);
 for(int n=0;n<100000;n++){
 string proposed=stem+(n==0?"":"_"+n.ToString("000"));
 if(photo&&(File.Exists(Path.Combine(dirs[0],proposed+".JPG"))||File.Exists(Path.Combine(dirs[0],proposed+".JPEG"))||File.Exists(Path.Combine(dirs[1],proposed+(kind=="RAW"?ext:".RAF")))))continue;
 string path=Path.Combine(dirs[i],proposed+ext);if(!File.Exists(path))return path;
 }throw new IOException("Name collision limit.");
 }
 sealed class Copy {
  public Entry Item;
  public readonly List<Entry> Matches=new List<Entry>();
  public string Hash,Local,Path;
  public bool Existing,Verified;
  public DateTime VerifiedTime;
 }
 public Action CameraReady=()=>{};
 public Action<List<Entry>> ShowFiles=files=>{};
 public Action<int,int,int,long,long> Network=(sent,checkedCount,unique,bytes,all)=>{};
 public bool Complete;
 public string ReadyFile {get{return Path.Combine(State,"ready.tsv");}}
 string Stage {get{return Path.Combine(State,"Staging");}}
 string CacheFile(string hash){return Path.Combine(Stage,hash+".media");}
 readonly object metrics=new object();
 int sent,checkedCount,unique;
 long checkedBytes,uniqueBytes;
 public int PercentChecked {get{lock(metrics)return (int)Math.Min(99,100*checkedBytes/Math.Max(1,uniqueBytes));}}
 void Count(int add,int uploads,int checks,long read,long total){
  lock(metrics){
   sent+=uploads;checkedCount+=checks;unique+=add;checkedBytes+=read;uniqueBytes+=total;
   Network(sent,checkedCount,unique,checkedBytes,uniqueBytes);
  }
 }
 static void WriteAtomic(string file,IEnumerable<string> lines){
  string tmp=file+".new";
  using(var stream=new FileStream(tmp,FileMode.Create,FileAccess.Write,FileShare.None))
  using(var writer=new StreamWriter(stream,new UTF8Encoding(false))){
   foreach(string line in lines)writer.WriteLine(line);
   writer.Flush();stream.Flush(true);
  }
  if(File.Exists(file))File.Replace(tmp,file,null);else File.Move(tmp,file);
 }
 static string Encode(string value){return Convert.ToBase64String(Encoding.UTF8.GetBytes(value??""));}
 static string Decode(string value){return Encoding.UTF8.GetString(Convert.FromBase64String(value));}
 string Record(Entry e,string hash){
  return string.Join("\t",Encode(e.Id),Encode(e.Path),Encode(e.Slot),Encode(e.Name),e.Size.ToString(),hash,
   Encode(e.Revision),previous.ContainsKey(e.Path)?Encode(previous[e.Path].Path):"");
 }
 static bool IsHash(string s){return s.Length==64&&s.All(c=>Uri.IsHexDigit(c));}
 List<Entry> Resume(Dictionary<string,string> local){
  var list=new List<Entry>();var lines=File.ReadAllLines(ReadyFile);
  if(lines.Length<2||lines[0]!=Token(string.Join("\n",lines.Skip(1))))throw new IOException("Damaged SSD inventory. Keep the cards and staging folder.");
  bool hasProfile=lines[1].StartsWith("PROFILE\t",StringComparison.Ordinal);
  Config=hasProfile?Profile.Unpack(lines[1].Substring(8)):Profile.Default(Root);
  int start=hasProfile?2:1;
  if(lines.Length>start&&lines[start].StartsWith("DEVICE\t"))Device=Decode(lines[start++].Substring(7));
  foreach(var line in lines.Skip(start)){
   var p=line.Split('\t');
   if((p.Length!=6&&p.Length!=8)||!IsHash(p[5]))throw new IOException("Invalid SSD checkpoint.");
   var e=new Entry{Id=Decode(p[0]),Path=Decode(p[1]),Slot=Decode(p[2]),Name=Decode(p[3]),Size=long.Parse(p[4])};
   if(p.Length==8){
    e.Revision=Decode(p[6]);
    if(p[7]!=""){
     string saved=Decode(p[7]);
     if(!Config.Folders.Take(3).Contains(Path.GetDirectoryName(Path.GetFullPath(saved)),StringComparer.OrdinalIgnoreCase))
      throw new IOException("Invalid previous destination in SSD checkpoint.");
     previous.Add(e.Path,new Copy{Item=e,Hash=p[5],Path=saved,Existing=true});
    }
   }
   local.Add(Token(e.Identity),p[5]);list.Add(e);
  }
  return list;
 }
 string ReadToFile(Entry e,string file){
  string hash;long count=0;
  if(Config.LocalStaging&&new DriveInfo(Path.GetPathRoot(State)).AvailableFreeSpace<e.Size+536870912L)
   throw new IOException("Not enough local disk space. Keep both cards and free space on the PC.");
  using(var output=new FileStream(file,Config.LocalStaging?FileMode.Create:FileMode.CreateNew,FileAccess.Write,FileShare.None,1048576))
  using(var sha=new SHA256CryptoServiceProvider()){
   Read(e,(buffer,n)=>{
    Check();count+=n;
    if(count>e.Size)throw new IOException("Source exceeded its reported size.");
    output.Write(buffer,0,n);sha.TransformBlock(buffer,0,n,null,0);Done+=n;
    System.Threading.Interlocked.Add(ref InputBytes,n);
    if(!Config.LocalStaging)System.Threading.Interlocked.Add(ref OutputBytes,n);
    Status("Reading camera",e.Name+"    "+(Done/1e9).ToString("0.00")+" / "+(Total/1e9).ToString("0.00")+" GB",(int)(Done*100/Total));
   });
   output.Flush(true);
   if(count!=e.Size)throw new IOException("Incomplete read of "+e.Name);
   sha.TransformFinalBlock(new byte[0],0,0);hash=Hex(sha.Hash);
  }
  // Count each complete USB read, including duplicates, before deduplication.
  FreshReads++;
  return hash;
 }
 string StageFile(Entry e,string file){
  string hash=ReadToFile(e,file);
  var dest=CacheFile(hash);
  if(File.Exists(dest)){
   if(new FileInfo(dest).Length==e.Size&&Digest(dest)==hash)File.Delete(file);
   else File.Replace(file,dest,null);
  }else File.Move(file,dest);
  return hash;
 }
 void Upload(Copy c){
  var item=c.Item;
  string target=Target(item,c.Local),dir=Path.GetDirectoryName(target);
  string key=dir+"|"+c.Hash,path;
  bool existing=hashes.TryGetValue(key,out path)&&File.Exists(path)&&new FileInfo(path).Length==item.Size;
  if(!existing){
   string temp;
   if(!Config.LocalStaging&&string.Equals(Path.GetDirectoryName(c.Local),dir,StringComparison.OrdinalIgnoreCase)){
    temp=c.Local;
   }else{
   temp=Path.Combine(dir,".xt6-"+c.Hash+".partial");
   if(File.Exists(temp)&&(new FileInfo(temp).Length!=item.Size||Digest(temp)!=c.Hash))
    temp=Path.Combine(dir,".xt6-"+Guid.NewGuid().ToString("N")+".partial");
   if(!File.Exists(temp)){
    using(var input=File.OpenRead(c.Local))
    using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None,1048576)){
     var b=new byte[1048576];int n;
     while((n=input.Read(b,0,b.Length))>0){Check();output.Write(b,0,n);System.Threading.Interlocked.Add(ref OutputBytes,n);}
     output.Flush(true);
    }
   }
   }
   path=target;
   File.Move(temp,path);
   hashes[key]=path;
  }
  c.Path=path;c.Existing=existing;
  if(!IsReview(path)&&Stamp.Kind(item.Name)!="VIDEO")
   pairs[Pair(item)]=Path.GetFileNameWithoutExtension(path);
  Row(item,existing?"Already stored":"Copied",path);
  Count(0,1,0,0,0);
 }
 void Verify(Copy c){
  var info=new FileInfo(c.Path);
  string actual=DestinationDigest(info,true);
  c.VerifiedTime=info.LastWriteTimeUtc;
  lock(c){
   c.Verified=info.Length==c.Item.Size&&actual==c.Hash;
   if(c.Verified){
    Count(0,0,1,0,0);Row(c.Item,previous.ContainsKey(c.Item.Path)?"Rechecked":"Verified",c.Path);
    foreach(var other in c.Matches)Row(other,previous.ContainsKey(other.Path)?"Rechecked":"Verified duplicate",c.Path);
   }else Row(c.Item,"Mismatch",c.Path);
  }
 }
 void Direct(Entry item,Dictionary<string,Copy> jobs,List<KeyValuePair<Entry,Copy>> records,
             System.Collections.Concurrent.BlockingCollection<Copy> verify,string pending){
  string kind=Stamp.Kind(item.Name);
  int folder=kind=="JPEG"?0:kind=="RAW"?1:kind=="VIDEO"?2:4;
  string partial=Path.Combine(dirs[folder],".camera-"+Guid.NewGuid().ToString("N")+".partial");
  File.WriteAllText(pending,Pair(item));
  Row(item,"Transferring","");
  Status("Opening camera file",item.Name,(int)(100*Done/Total));
  try{
   string hash=ReadToFile(item,partial);
   Status("Saving destination",item.Name,(int)(100*Done/Total));
   Copy copy;
   if(!jobs.TryGetValue(hash,out copy)){
    copy=new Copy{Item=item,Hash=hash,Local=partial};
    jobs.Add(hash,copy);Count(1,0,0,0,item.Size);
    Upload(copy);
    Row(item,"Transferred",copy.Path);
    verify.Add(copy);
   }else{
    Duplicates++;
    lock(copy){
     copy.Matches.Add(item);
     Row(item,"Transferred",copy.Path);
     if(copy.Verified)Row(item,"Verified duplicate",copy.Path);
    }
   }
   records.Add(new KeyValuePair<Entry,Copy>(item,copy));
   File.Delete(pending);
  }finally{
   if(File.Exists(partial))File.Delete(partial);
  }
 }
 void CleanSession(List<Entry> list,string journal,string frozen){
  File.Delete(ReadyFile);File.Delete(journal);File.Delete(frozen);File.Delete(DraftFile);
  if(Config.LocalStaging)foreach(var file in list.Where(e=>!e.Previous&&e.Media!=null).Select(e=>e.Media).Distinct())File.Delete(file);
 }
 public void Run(){
  try{RunSession();}finally{Closed=true;}
 }
 void RunSession(){
  FormatPlan=null;FreshReads=0;
  Directory.CreateDirectory(State);
  if(RemoteDigest==null&&File.Exists(Path.Combine(State,"nas.txt"))){
   try{nas=NasVerifier.Load(State);RemoteDigest=nas.TryDigest;}
   catch(Exception){configError=true;}
  }
  var local=new Dictionary<string,string>();
  bool resume=File.Exists(ReadyFile);
  var list=resume?Resume(local):Inventory();
  if(Config==null)Config=Profile.Default(Root);

  if(list.Count==0)throw new IOException("Empty inventory. Keep both cards.");
  ShowFiles(list);
  Total=list.Sum(e=>Math.Max(0L,e.Size));
  var expected=new HashSet<string>(list.Select(e=>e.Identity));
  if(expected.Count!=list.Count||list.Select(e=>e.Path).Distinct().Count()!=list.Count)
   throw new IOException("Ambiguous camera inventory.");
  string session=Token(Device+"\n"+string.Join("\n",expected.OrderBy(s=>s,StringComparer.Ordinal)));
  string journal=Path.Combine(State,"staging.tsv"),report=Path.Combine(State,"reconciliation.tsv");
  string frozen=Path.Combine(State,"staging-profile.tsv");
  if(!resume){
   if(Device!=""&&File.Exists(frozen)){
    var fields=File.ReadAllText(frozen).Trim().Split('\t');
    if(fields.Length==2&&fields[0]==session)Config=Profile.Unpack(fields[1]);
   }
   Config.Validate();
   WriteAtomic(frozen,new[]{session+"\t"+Config.Pack()});
  }
  if(resume)Config.LocalStaging=true;
  bool staged=Config.LocalStaging;
  if(staged)Directory.CreateDirectory(Stage);
  dirs=Config.Folders;UsingProfile(Config);
  if(!resume)LoadCatalog(list);
  PrepareSelection(list,session);
  if(!staged){WaitForChoice();list.ForEach(e=>{if(!Approved.Contains(e))Row(e,"Skipped","");});}
  Total=list.Where(e=>!previous.ContainsKey(e.Path)&&(staged||Approved.Contains(e))).Sum(e=>Math.Max(0L,e.Size));
  PlanReady=true;
  if(Reused>0)Status("Incremental import",(list.Count-Reused)+" camera reads   ·   "+Reused+" previous entries to recheck",0);
  if(!resume&&!RestartReads&&Device!=""&&File.Exists(journal)){
   foreach(string line in File.ReadLines(journal)){
    var cols=line.Split('\t');
    if(cols.Length==3&&cols[0]==session&&IsHash(cols[2]))local[cols[1]]=cols[2];
   }
  }
  if(!resume&&local.Count==0)WriteAtomic(journal,new string[0]);
  WriteAtomic(Path.Combine(State,"inventory.tsv"),list.Select(e=>e.Path+"\t"+e.Size));
  WriteAtomic(report,new[]{"Source\tBytes\tSHA256\tDestination\tResult"});
  string pending=Path.Combine(State,"pending.txt");
  string failed=File.Exists(pending)?File.ReadAllText(pending):"";
  var jobs=new Dictionary<string,Copy>();
  var records=new List<KeyValuePair<Entry,Copy>>();
  var upload=new System.Collections.Concurrent.BlockingCollection<Copy>();
  var verify=new System.Collections.Concurrent.BlockingCollection<Copy>();
  Exception uploadError=null,verifyError=null;
  var uploader=new System.Threading.Thread(()=>{
   try{
    bool indexed=false;
    foreach(var c in upload.GetConsumingEnumerable()){
     if(!indexed){Index();indexed=true;}
     Check();if(c.Local==null)Count(0,1,0,0,0);else Upload(c);verify.Add(c);
    }
   }catch(Exception ex){uploadError=ex;}finally{verify.CompleteAdding();}
  }){IsBackground=true};
  var verifier=new System.Threading.Thread(()=>{
   try{foreach(var c in verify.GetConsumingEnumerable()){Check();Verify(c);}}
   catch(Exception ex){verifyError=ex;}
  }){IsBackground=true};
  if(staged)uploader.Start();
  else{Status("Checking destinations","Direct transfer requires available destination folders",-1);Index();}
  verifier.Start();
  try{
   var waiting=new Queue<Entry>();
   var media=new Dictionary<string,Entry>();
   foreach(var item in ReadPlan(list,failed)){
    if(!staged&&!Approved.Contains(item))continue;
    Check();
    if(item.Size<=0){Errors++;Row(item,"Blocked","Empty or unknown size");continue;}
    if(!staged){
     if(!verify.IsAddingCompleted)Direct(item,jobs,records,verify,pending);
     continue;
    }
    string key=Token(item.Identity),hash;
    if(local.TryGetValue(key,out hash)&&File.Exists(CacheFile(hash))&&new FileInfo(CacheFile(hash)).Length==item.Size&&Digest(CacheFile(hash))==hash){
     Done+=item.Size;
    }else{
     if(resume)throw new IOException("Missing or damaged SSD file. Keep the cards. "+item.Name);
     File.WriteAllText(pending,Pair(item));
     Row(item,"Reading","");
     Status("Opening camera file",item.Name,(int)(100*Done/Total));
     hash=StageFile(item,Path.Combine(Stage,"transfer.partial"));
     File.Delete(pending);local[key]=hash;
     File.AppendAllText(journal,session+"\t"+key+"\t"+hash+"\n");
    }
    Row(item,"On SSD","");
    item.Hash=hash;
    item.Media=CacheFile(hash);
    Entry same;
    if(media.TryGetValue(hash,out same))item.Capture=same.Capture;
    else{media.Add(hash,item);item.Capture=Stamp.Get(item.Media,Stamp.Kind(item.Name));}
    Version++;
    waiting.Enqueue(item);
    QueueSelected(waiting,jobs,records,upload);
   }
   ReadsDone=true;
   if(!resume){
    Status("Reconciling","Rescanning USB storage before releasing the camera",-1);
    var after=Inventory();
    Stable=after.Count==list.Count&&expected.SetEquals(after.Select(e=>e.Identity));
    WriteAtomic(Path.Combine(State,"after.tsv"),after.Select(e=>e.Path+"\t"+e.Size));
    if(!Stable||(Config.TwoSlots&&(!list.Any(e=>e.Slot=="Slot 1"||e.Slot=="1")||!list.Any(e=>e.Slot=="Slot 2"||e.Slot=="2"))))Errors++;
    if(staged&&Errors==0){
     Status("Checking SSD","Validating local copies before disconnect",0);
     long checkedLocal=0;
     long stagedBytes=media.Values.Sum(e=>e.Size);
     foreach(var copy in media.Values){
      if(Digest(copy.Media,n=>{Check();checkedLocal+=n;Status("Checking SSD",copy.Name,(int)(100*checkedLocal/stagedBytes));})!=copy.Hash)
       throw new IOException("SSD readback failed for "+copy.Name);
     }
     var lines=new[]{"PROFILE\t"+Config.Pack(),"DEVICE\t"+Encode(Device)}.Concat(list.Select(e=>Record(e,e.Hash))).ToArray();
     WriteAtomic(ReadyFile,new[]{Token(string.Join("\n",lines))}.Concat(lines));
    }
   }else Stable=true;
   if(!staged){
    Status("Verifying destinations","Keep the camera connected until verification finishes.",PercentChecked);
   }else if(Errors==0){
    Status("Camera finished","SSD verified. Closing the camera connection.",100);
    CanDefer=true;
    CameraReady();
   }else Status("Inventory incomplete","Keep both cards. Reviewing accessible files.",-1);
   if(Errors!=0&&Approved==null)return;
   WaitForChoice();
   if(Discarded){CleanSession(list,journal,frozen);return;}
   Status("Storage verification","Checking selected destinations",PercentChecked);
   QueueSelected(waiting,jobs,records,upload);
   // New files get the USB connection first. Prior entries never count as camera reads.
   foreach(var saved in previous.Values){
    Check();
    if(!Approved.Contains(saved.Item)){if(staged)Row(saved.Item,"Skipped","");continue;}
    Copy copy;
    if(jobs.TryGetValue(saved.Hash,out copy)){
     Duplicates++;
     lock(copy){
      copy.Matches.Add(saved.Item);
      if(copy.Verified)Row(saved.Item,"Rechecked",copy.Path);
     }
    }else{
     copy=saved;jobs.Add(copy.Hash,copy);Count(1,0,0,0,copy.Item.Size);
     if(staged)upload.Add(copy);
     else{Count(0,1,0,0,0);verify.Add(copy);}
    }
    records.Add(new KeyValuePair<Entry,Copy>(saved.Item,copy));
   }
   AllQueued=true;
   upload.CompleteAdding();
  }finally{
   if(!Stable)Status("Waiting for camera","Finishing transfers already queued",-1);
   upload.CompleteAdding();
   if(staged)uploader.Join();else verify.CompleteAdding();
   verifier.Join();
   upload.Dispose();verify.Dispose();
  }
  if(uploadError!=null||verifyError!=null)throw new IOException("Destination transfer paused. "+(uploadError??verifyError).Message);
  var linesOut=new List<string>{"Source\tBytes\tSHA256\tDestination\tResult"};
  foreach(var c in jobs.Values){
   var info=new FileInfo(c.Path);
   if(!info.Exists||info.Length!=c.Item.Size||info.LastWriteTimeUtc!=c.VerifiedTime)c.Verified=false;
   if(c.Verified)cache[Key(info)]=c.Hash;
   if(c.Existing)Existing++;
  }
  foreach(var record in records){
   var item=record.Key;var copy=record.Value;
   bool match=copy.Verified&&copy.Item.Size==item.Size;
   linesOut.Add(item.Path+"\t"+item.Size+"\t"+copy.Hash+"\t"+copy.Path+"\t"+(match?(previous.ContainsKey(item.Path)?"Rechecked":"Verified"):"Mismatch"));
   if(!match){Errors++;Row(item,"Mismatch",copy.Path);continue;}
   if(IsReview(copy.Path))Reviews++;
   Verified++;Outcomes[item.Path]=copy.Path;
  }
  foreach(var e in list.Where(e=>!Approved.Contains(e)))linesOut.Add(e.Path+"\t"+e.Size+"\t\t\tSkipped");
  WriteAtomic(report,linesOut);Save();
  Complete=Stable&&Errors==0&&Verified==Approved.Count&&checkedBytes==uniqueBytes&&checkedCount==unique;
  if(Complete){
   if(Device!="")SaveCatalog(records);
   if(!Selective && !resume && FreshReads==list.Count && Reused==0 && Reviews==0 && Device!="" && Config.Key=="XT6")
    FormatPlan=CardFormat.Create(Device,list,jobs.Values.Select(c=>new CardFormat.Saved(c.Path,c.Item.Size,c.VerifiedTime)));
   CleanSession(list,journal,frozen);
  }
  Status(Complete?(Selective?"Selection verified":Reused>0?"Incremental complete":"USB files verified"):"Verification incomplete",
   Verified+" / "+Approved.Count+" USB entries   ·   "+unique+" unique   ·   "+Duplicates+" duplicates   ·   "+Reviews+" review   ·   "+Errors+" errors   ·   SHA-256: "+VerificationMode,Complete?100:-1);
 }

}
