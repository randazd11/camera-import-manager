using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading;

partial class Import {
 public Action<Import> Choose;
 public List<Entry> Files {get;private set;}
 public HashSet<Entry> Draft=new HashSet<Entry>();
 public int Mode;
 public volatile bool CanDefer,Closed;
 public volatile int Version;
 public bool Discarded {get;private set;}
 public bool Selective {get;private set;}
 public volatile HashSet<Entry> Approved;
 string draftKey;
 string DraftFile {get{return Path.Combine(State,"selection.tsv");}}
 void PrepareSelection(List<Entry> list,string session){
  Files=list;
  foreach(var e in list){
   e.Media=e.Hash=e.Capture=null;
   Copy saved;
   e.Previous=previous.TryGetValue(e.Path,out saved);
   if(e.Previous){e.Hash=saved.Hash;e.Media=saved.Path;}
  }
  draftKey=Token(session+"\n"+Config.Pack());
  if(File.Exists(DraftFile)){
   var lines=File.ReadAllLines(DraftFile);
   int mode;
   if(lines.Length>=3&&lines[0]==Token(string.Join("\n",lines.Skip(1)))&&lines[1]==draftKey&&
      int.TryParse(lines[2],out mode)&&mode>=0&&mode<=2){
    Mode=mode;
    var ids=new HashSet<string>(lines.Skip(3));
    Draft=new HashSet<Entry>(list.Where(e=>ids.Contains(Encode(e.Identity))));
   }
  }
  if(Choose==null)throw new InvalidOperationException("Upload choice required.");
  Choose(this);
 }
 public void SaveDraft(){
  var lines=new[]{draftKey,Mode.ToString()}.Concat(Draft.Select(e=>Encode(e.Identity))).ToArray();
  WriteAtomic(DraftFile,new[]{Token(string.Join("\n",lines))}.Concat(lines));
 }
 public void Decide(IEnumerable<Entry> selection,bool discard=false){
  if(Closed||Approved!=null)return;
  if(discard&&!CanDefer)throw new InvalidOperationException("Wait for the SSD check.");
  var set=selection==null?new HashSet<Entry>(Files):new HashSet<Entry>(selection);
  if(!discard&&set.Count==0)throw new InvalidOperationException("Select files to upload.");
  Selective=selection!=null;
  Discarded=discard;
  if(Selective&&!discard)SaveDraft();
  Approved=discard?new HashSet<Entry>():set;
 }
 void WaitForChoice(){
  if(Approved!=null)return;
  Status(CanDefer?"Ready to choose":"Choose files","Upload all or open the selection browser.",-1);
  while(Approved==null){Check();Thread.Sleep(100);}
 }
 IEnumerable<Entry> ReadPlan(List<Entry> list,string failed){
  var pending=list.Where(x=>!x.Previous).OrderBy(x=>Pair(x)==failed?1:0)
   .ThenBy(x=>Stamp.Kind(x.Name)=="JPEG"?0:1).ThenByDescending(x=>x.Date)
   .ThenBy(x=>x.Path,StringComparer.OrdinalIgnoreCase).ToList();
  bool prioritised=false;
  for(int i=0;i<pending.Count;i++){
   if(!prioritised&&Approved!=null){
    prioritised=true;
    pending=pending.Skip(i).OrderByDescending(x=>Approved.Contains(x)).ToList();
    i=0;
   }
   yield return pending[i];
  }
 }
 void QueueSelected(Queue<Entry> waiting,Dictionary<string,Copy> jobs,List<KeyValuePair<Entry,Copy>> records,
                    System.Collections.Concurrent.BlockingCollection<Copy> upload){
  if(Approved==null)return;
  while(waiting.Count>0){
   var item=waiting.Dequeue();
   if(!Approved.Contains(item)){Row(item,"Skipped","");continue;}
   Copy copy;
   if(!jobs.TryGetValue(item.Hash,out copy)){
    copy=new Copy{Item=item,Hash=item.Hash,Local=item.Media};
    jobs.Add(item.Hash,copy);Count(1,0,0,0,item.Size);upload.Add(copy);
   }else{
    Duplicates++;
    lock(copy){
     copy.Matches.Add(item);
     if(copy.Verified)Row(item,"Verified duplicate",copy.Path);
    }
   }
   records.Add(new KeyValuePair<Entry,Copy>(item,copy));
  }
 }
}
