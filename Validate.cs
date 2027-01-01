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
 var c=job();var percentages=new List<int>();var sequence=new List<string>();
 c.Status=(p,m,i)=>{if(p=="Verifying storage")percentages.Add(i);};
 c.Row=(e,s,p)=>{if(s.StartsWith("Verified"))sequence.Add(e.Path);};c.Run();
 Assert(c.Duplicates==2&&c.Existing==7&&c.Verified==9,"repeat import separates stored files from duplicates");
 Assert(percentages.Count==8&&percentages.SequenceEqual(percentages.OrderBy(n=>n))&&percentages.Last()==99&&
 Math.Abs(sequence.IndexOf("1/A.JPG")-sequence.IndexOf("2/A.JPG"))==1,"verify seven unique files once, credit both slots together, reserve completion for final scan");
 var d=job();bool injected=false;d.Status=(p,m,i)=>{if(!injected&&p=="Verifying storage"){File.WriteAllBytes(b.Outcomes["1/A.JPG"],Image(99));injected=true;}};d.Run();
 Assert(d.Errors==2&&d.Verified==7,"same-length corruption blocks both source entries");
 sources.Add("1/EMPTY.JPG",new byte[0]);var f=job();f.Run();Assert(f.Errors>0,"zero-byte rejection");
 var g=job();var scan=g.Inventory;int pass=0;g.Inventory=()=>{var entries=scan();if(++pass>1)entries.RemoveAt(0);return entries;};g.Run();Assert(!g.Stable,"changed inventory");
 Directory.Delete(tmp,true);
 }
}
