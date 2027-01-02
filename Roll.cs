using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;

sealed class Shot {
 public List<Entry> Parts;
 public Entry Cover;
 public DateTime Date;
 public string Kind,Location;
 public bool Previous;
 public static bool Included(Entry e,int mode){
  return mode==0||Stamp.Kind(e.Name)==(mode==1?"JPEG":"RAW");
 }
 static bool Photo(Entry e){var k=Stamp.Kind(e.Name);return k=="JPEG"||k=="RAW";}
 static string LocalKey(Entry e){
  return Photo(e)?Path.ChangeExtension(e.Path,null):e.Path;
 }
 // Only merge shots across cards when each corresponding file is byte-identical.
 public static List<Shot> Build(IEnumerable<Entry> files,HashSet<Entry> draft){
  var result=new List<Shot>();
  var seen=new Dictionary<string,Shot>(StringComparer.OrdinalIgnoreCase);
  foreach(var group in files.GroupBy(LocalKey,StringComparer.OrdinalIgnoreCase)){
   var parts=group.OrderBy(e=>Stamp.Kind(e.Name)).ToList();
   bool ambiguous=parts.Select(e=>Stamp.Kind(e.Name)).Distinct().Count()!=parts.Count||
    parts.Where(e=>e.Capture!=null).Select(e=>e.Capture).Distinct().Count()>1;
   if(ambiguous){foreach(var e in parts)result.Add(Create(new List<Entry>{e}));continue;}
   var first=parts[0];
   Shot match;
   string key=string.Join("|",parts.Select(e=>e.Name+":"+e.Hash+":"+draft.Contains(e)));
   if(parts.All(e=>e.Hash!=null)){
    if(seen.TryGetValue(key,out match)&&match.Cover.Slot!=first.Slot){
     match.Parts.AddRange(parts);match.Location="Both cards";match.Previous&=parts.All(e=>e.Previous);continue;
    }
   }
   var shot=Create(parts);
   result.Add(shot);seen[key]=shot;
  }
  return result;
 }
 static Shot Create(List<Entry> parts){
  var first=parts[0];
  return new Shot{Parts=parts,Cover=first,Date=first.Date,Location=first.Slot+"  "+Path.GetFileName(Path.GetDirectoryName(first.Path)),
   Previous=parts.All(e=>e.Previous),Kind=string.Join(" + ",parts.Select(e=>Stamp.Kind(e.Name)).Distinct())};
 }
}
