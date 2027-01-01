using System;
using System.Linq;
using System.IO;
class Probe{
 static void Main(){
 try{Console.WriteLine("Looking up device");var id=Camera.Find(); if(id==null){Console.WriteLine("Disconnected");return;}
 Console.WriteLine("Opening camera");using(var c=new Camera(id)){Console.WriteLine("Checking commands");Console.WriteLine("Format advertised: "+c.FormatAdvertised()); c.Trace=Console.WriteLine;
 int seen=0;var files=c.Scan().Select(x=>{if(++seen%100==0)Console.WriteLine(seen);return x;}).ToList();
 foreach(var g in files.GroupBy(x=>x.Slot+Path.GetExtension(x.Name)))Console.WriteLine(g.Key+" count "+g.Count()+" bytes "+g.Sum(x=>x.Size)+" zero/unknown "+g.Count(x=>x.Size<=0));
 foreach(var e in files.GroupBy(x=>Path.GetExtension(x.Name)).Select(g=>g.First()).Take(5)){
 Console.WriteLine(e.Name+" "+e.Size);
 if(e.Size>0 && e.Size<110000000){long total=0;c.Read(e,(b,n)=>total+=n);Console.WriteLine("Read "+total);}
 }
 }}catch(Exception e){Console.WriteLine(e);Environment.ExitCode=1;}}
}
