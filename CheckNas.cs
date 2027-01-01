using System;
using System.IO;
using System.Linq;
using System.Diagnostics;

// Strict, read-only benchmark. Never falls back to reading media through SMB.
class CheckNas {
 static int Main(){
  try{
   var state=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"XT6Import");
   var nas=NasVerifier.Load(state);
   var rows=File.ReadAllLines(Path.Combine(state,"reconciliation.tsv")).Skip(1).Select(l=>l.Split('\t')).ToArray();
   if(rows.Length==0||rows.Any(r=>r.Length!=5||(r[4]!="Verified"&&r[4]!="Rechecked")))throw new IOException("A completed import report is required.");
   var clock=Stopwatch.StartNew();long total=0;
   foreach(var group in rows.GroupBy(r=>r[3])){
    var info=new FileInfo(group.Key);
    var hash=nas.TryDigest(info);
    if(hash==null)throw new IOException(nas.Failure??"Destination outside the mapped NAS folder.");
    if(group.Any(r=>r[2]!=hash||r[1]!=info.Length.ToString()))throw new IOException("Mismatch for "+info.Name);
    total+=info.Length;
    if(nas.Verified%50==0)Console.WriteLine("{0} destinations checked in {1:F1}s",nas.Verified,clock.Elapsed.TotalSeconds);
   }
   Console.WriteLine("{0} entries / {1} unique files / {2} bytes verified on NAS in {3:F1}s",rows.Length,nas.Verified,total,clock.Elapsed.TotalSeconds);
   return 0;
  }catch(Exception e){Console.Error.WriteLine(e.Message);return 1;}
 }
}
