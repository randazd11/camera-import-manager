using System;
using System.IO;
using System.Text;
using System.Globalization;

static class Stamp {
 public static string Kind(string name){
 switch(Path.GetExtension(name).ToUpperInvariant()){
 case ".JPEG":case ".JPG":return "JPEG";
 case ".RAF":case ".DNG":case ".NEF":case ".NRW":case ".ARW":case ".CR2":case ".CR3":case ".ORF":case ".RW2":case ".PEF":case ".SRW":return "RAW";
 case ".MOV":case ".MP4":case ".M4V":case ".AVI":case ".MTS":case ".M2TS":case ".MXF":return "VIDEO";
 default:return "REVIEW";}
 }
 static uint U(byte[] b,int p,bool little=false,int count=4){
 uint n=0;for(int i=0;i<count;i++)n=(n<<8)|b[p+(little?count-i-1:i)];return n;
 }
 static byte[] Read(Stream s,int count){byte[] b=new byte[count];int p=0;
 while(p<count){int n=s.Read(b,p,count-p);if(n==0)throw new EndOfStreamException();p+=n;}return b;}
 static DateTime Photo(Stream s,bool raf){
 if(raf){var h=Read(s,92);if((h[0]==73&&h[1]==73)||(h[0]==77&&h[1]==77)){s.Position=0;var tiff=Read(s,(int)Math.Min(s.Length,1048576));var exif=new byte[tiff.Length+6];Buffer.BlockCopy(tiff,0,exif,6,tiff.Length);return Exif(exif);}if(Encoding.ASCII.GetString(h,0,15)!="FUJIFILMCCD-RAW")return default(DateTime);s.Position=U(h,84);}
 if(s.ReadByte()!=255||s.ReadByte()!=216)return default(DateTime);
 for(int j=0;j<100;j++){
 if(s.ReadByte()!=255)break;int marker=s.ReadByte();if(marker==218||marker==217)break;
 int len=(s.ReadByte()<<8)+s.ReadByte()-2;if(len<0)break;
 if(marker!=225){s.Position+=len;continue;}
 var b=Read(s,len);if(len<14||Encoding.ASCII.GetString(b,0,6)!="Exif\0\0")continue;
 return Exif(b);
 }return default(DateTime);
 }
 static DateTime Exif(byte[] b){
 bool le=b[6]==73;if(b[7]!=b[6]||(!le&&b[6]!=77)||U(b,8,le,2)!=42)return default(DateTime);
 int dir=6+checked((int)U(b,10,le));
 for(int level=0;level<2;level++){
 int entries=(int)U(b,dir,le,2),next=-1;
 for(int i=0;i<entries;i++){
 int pos=dir+2+12*i;uint tag=U(b,pos,le,2);
 if(tag==0x8769)next=6+checked((int)U(b,pos+8,le));
 if(tag==0x9003&&U(b,pos+2,le,2)==2&&U(b,pos+4,le)>=19){
 var date=Encoding.ASCII.GetString(b,6+checked((int)U(b,pos+8,le)),19);
 return DateTime.ParseExact(date,"yyyy:MM:dd HH:mm:ss",CultureInfo.InvariantCulture);}
 }
 if(next<0)break;dir=next;}
 return default(DateTime);
 }
 static DateTime Movie(Stream s,long end,bool inner){
 for(int n=0;n<10000&&s.Position+8<=end;n++){
 long start=s.Position;var b=Read(s,8);long length=U(b,0);
 string name=Encoding.ASCII.GetString(b,4,4);
 if(length==1){var ext=Read(s,8);length=((long)U(ext,0)<<32)|U(ext,4);}
 if(length<s.Position-start||length>end-start)break;
 if(name=="moov"&&!inner)return Movie(s,start+length,true);
 if(inner&&name=="mvhd"&&length>=s.Position-start+12){
 var t=Read(s,12);if(t[0]>1)break;
 long seconds=t[0]==0?U(t,4):((long)U(t,4)<<32)|U(t,8);
 if(seconds<=0)break;
 // Keep the camera's stored QuickTime time, without applying the PC time zone.
 return new DateTime(1904,1,1).AddSeconds(seconds);}
 s.Position=start+length;
 }return default(DateTime);
 }
 public static string Get(string file,string kind){
 if(kind=="REVIEW")return null;
 using(var s=File.OpenRead(file)){
 try{
 var d=kind=="VIDEO"?Movie(s,s.Length,false):Photo(s,kind=="RAW");
 return d.Year<1990||d.Year>DateTime.Now.Year+1?null:d.ToString("yyyy-MM-dd-HH'h'mm'm'ss",CultureInfo.InvariantCulture);
 }catch(Exception e){if(e is FormatException||e is EndOfStreamException||e is IndexOutOfRangeException||e is ArgumentException||e is OverflowException)return null;throw;}
 }}
}
