using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Windows.Forms;
using System.Diagnostics;
using System.Threading;

partial class Dashboard {
 sealed class Canvas:Panel {
  public Canvas(){DoubleBuffered=true;ResizeRedraw=true;}
 }
 sealed class FileList:ListView {
  public FileList(){DoubleBuffered=true;}
 }
 sealed class Rate {
  public readonly Queue<float> Points=new Queue<float>();
  long last;double time=-1,lastActive=-1;
  public void Clear(){Points.Clear();last=0;time=lastActive=-1;}
  public void Sample(long bytes,double now){
   if(time>=0&&now-time<0.35)return;
   if(time>=0){
    float speed=(float)(Math.Max(0,bytes-last)/1e6/(now-time));
    Points.Enqueue(speed);if(Points.Count>40)Points.Dequeue();
    if(speed>0)lastActive=now;
   }
   last=bytes;time=now;
  }
  public double Speed{get{return Points.Count<2||lastActive<0||time-lastActive>=4?0:Points.Skip(Math.Max(0,Points.Count-10)).Average();}}
  public string Estimate(long remaining){
   if(Points.Count<5||Speed<=0||remaining<=0)return "";
   double seconds=remaining/1e6/Speed;if(seconds>86400)return "";
   return seconds<60?"~"+Math.Ceiling(seconds)+"s left":"~"+Math.Ceiling(seconds/60)+"m left";
  }
 }
 readonly Rate[] rates={new Rate(),new Rate(),new Rate()};
 readonly Stopwatch elapsed=new Stopwatch();
 Import current;
 bool dark,finished,released,restoring,problem;
 int unique;
 long inventoryBytes;
 readonly HashSet<string> routed=new HashSet<string>();
 readonly Label warning=new Label();
 string phase="Waiting for camera",detail="Connect your camera with a USB data cable to begin.",one="Slot 1    —",two="Slot 2    —";
 Canvas overview=new Canvas();
 Panel header=new Panel(),bottom=new Panel(),filesHeader=new Panel();
 Label activity=new Label(),empty=new Label(),brand=new Label();
 Button theme,settings,rescan,folders,minimise,follow;
 bool autoFollow=true;
 readonly System.Windows.Forms.Timer refresh=new System.Windows.Forms.Timer{Interval=500};
 readonly ToolTip hints=new ToolTip();
 readonly string themePath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"XT6Import","dashboard-theme.txt");
 Color ink,muted,paper,surface,line,teal,blue,violet,red;
 static Color Hex(string s){return ColorTranslator.FromHtml("#"+s);}
 static Color Mix(Color a,Color b,int percent){
  int n=100-percent;return Color.FromArgb((a.R*n+b.R*percent)/100,(a.G*n+b.G*percent)/100,(a.B*n+b.B*percent)/100);
 }
 static Button ActionButton(string text,Action click){
  var b=new Button{FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand,Text=text,Height=34,Font=new Font("Segoe UI Semibold",9.5f)};
  b.FlatAppearance.BorderSize=0;b.Click+=(s,e)=>click();return b;
 }
 void Palette(){
  ink=Hex(dark?"EDF3FA":"14283E");muted=Hex(dark?"A3B6CB":"52677D");
  paper=Hex(dark?"0C1522":"F1F5F9");surface=Hex(dark?"162437":"FFFFFF");
  line=Hex(dark?"2A3B51":"DFE7EF");teal=Hex(dark?"38DDC4":"007B70");
  blue=Hex(dark?"74B8FF":"2664C9");violet=Hex(dark?"B6A0FF":"7451C6");
  red=Hex(dark?"FF948D":"B83631");
  BackColor=overview.BackColor=paper;header.BackColor=Hex("10243A");
  header.ForeColor=brand.ForeColor=Color.White;
  theme.Text=dark?"Light mode":"Dark mode";theme.ForeColor=Color.White;theme.BackColor=Hex("263D55");
  settings.BackColor=Hex("71E8D5");settings.ForeColor=Hex("093139");
  grid.BackColor=filesHeader.BackColor=bottom.BackColor=empty.BackColor=surface;
  grid.ForeColor=activity.ForeColor=ink;empty.ForeColor=muted;
  foreach(var b in new[]{folders,minimise,rescan,follow}){b.BackColor=paper;b.ForeColor=ink;}
  uploadAll.BackColor=blue;uploadAll.ForeColor=dark?paper:Color.White;
  browse.BackColor=teal;browse.ForeColor=dark?paper:Color.White;
  StyleFormat();UpdateWarning();UpdateFollow();grid.Invalidate();overview.Invalidate();
 }
 void StyleFormat(){
  format.BackColor=format.Enabled?Hex("AB302E"):dark?Hex("97AABD"):line;format.ForeColor=Color.White;
 }
 void UpdateWarning(){
  warning.ForeColor=problem?red:released||finished?teal:muted;
  hints.SetToolTip(warning,warning.Text);
 }
 void UpdateFollow(){
  follow.Text=autoFollow?"Following latest":"Follow latest";
  follow.BackColor=autoFollow?Mix(surface,teal,12):paper;follow.ForeColor=autoFollow?teal:ink;
 }
 void InitView(){
  Text="Camera Import Manager";AutoScaleMode=AutoScaleMode.Dpi;AutoScaleDimensions=new SizeF(96,96);
  Font=new Font("Segoe UI",10);StartPosition=FormStartPosition.CenterScreen;
  ClientSize=new Size(1130,796);MinimumSize=new Size(910,650);
  var page=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=5,Margin=Padding.Empty};
  page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
  foreach(int h in new[]{64,335,46,0,94})page.RowStyles.Add(h==0?new RowStyle(SizeType.Percent,100):new RowStyle(SizeType.Absolute,h));
  Controls.Add(page);
  var listPanel=new Panel();
  foreach(Control c in new Control[]{header,overview,filesHeader,listPanel,bottom}){
   c.Dock=DockStyle.Fill;c.Margin=Padding.Empty;page.Controls.Add(c);
  }
  listPanel.Margin=filesHeader.Margin=new Padding(24,0,24,0);bottom.Margin=new Padding(0,14,0,0);
  var logo=new PictureBox{Image=Icon.ToBitmap(),SizeMode=PictureBoxSizeMode.Zoom};
  logo.SetBounds(24,14,36,36);header.Controls.Add(logo);
  brand.Text=Text;brand.Font=new Font("Segoe UI Semibold",15);brand.TextAlign=ContentAlignment.MiddleLeft;
  brand.SetBounds(71,0,360,64);header.Controls.Add(brand);
  theme=ActionButton("Dark mode",()=>{
   dark=!dark;Palette();
   try{Directory.CreateDirectory(statePath);File.WriteAllText(themePath,dark?"dark":"light");}
   catch(Exception){warning.Text="Theme changed for this session only.";}
  });
  settings=ActionButton("Camera settings",Configure);
  PlaceRight(header,theme,291,15,111);PlaceRight(header,settings,168,15,144);
  overview.Paint+=(s,e)=>PaintOverview(e.Graphics);
  filesHeader.Width=bottom.Width=header.Width=ClientSize.Width;
  activity.TextAlign=ContentAlignment.MiddleLeft;activity.Font=new Font("Segoe UI Semibold",10);
  activity.AutoEllipsis=true;activity.SetBounds(16,0,Math.Max(1,filesHeader.Width-168),46);
  activity.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;filesHeader.Controls.Add(activity);
  uploadAll=ActionButton("Upload all",()=>CommitAll());
  browse=ActionButton("Upload selection…",()=>OpenBrowser());
  PlaceRight(filesHeader,uploadAll,441,6,115);
  PlaceRight(filesHeader,browse,318,6,162);
  activity.Width-=300;
  UpdateActions();
  follow=ActionButton("Following latest",()=>{autoFollow=!autoFollow;UpdateFollow();});
  PlaceRight(filesHeader,follow,148,8,132);follow.Height=30;
  grid.View=View.Details;grid.FullRowSelect=true;grid.Dock=DockStyle.Fill;grid.BorderStyle=BorderStyle.None;
  grid.HeaderStyle=ColumnHeaderStyle.Nonclickable;grid.Font=new Font("Segoe UI",9.5f);
  grid.Columns.Add("Card",91);grid.Columns.Add("Original file",186);grid.Columns.Add("Size",99);
  grid.Columns.Add("Status",166);grid.Columns.Add("Destination",410);
  grid.SmallImageList=new ImageList{ImageSize=new Size(1,30)};
  grid.ShowItemToolTips=true;grid.HideSelection=false;grid.OwnerDraw=true;
  grid.DrawColumnHeader+=DrawHeader;grid.DrawItem+=(s,e)=>{};grid.DrawSubItem+=DrawCell;
  grid.Resize+=(s,e)=>FitColumns();grid.ColumnWidthChanged+=(s,e)=>{if(e.ColumnIndex!=4)FitColumns();};
  grid.MouseWheel+=(s,e)=>{if(autoFollow&&busy){autoFollow=false;UpdateFollow();}};
  grid.DoubleClick+=(s,e)=>{
   if(grid.SelectedItems.Count!=1)return;
   string path=grid.SelectedItems[0].SubItems[4].Text;
   if(File.Exists(path))Process.Start("explorer.exe","/select,\""+path+"\"");
  };
  listPanel.Controls.Add(grid);
  empty.Dock=DockStyle.Fill;empty.TextAlign=ContentAlignment.MiddleCenter;
  empty.Text="Files will appear here when a camera is connected.";
  listPanel.Controls.Add(empty);empty.BringToFront();
  warning.Text="Formatting locked until both cards are read and verified.";warning.AutoEllipsis=true;
  warning.Font=new Font("Segoe UI Semibold",9.5f);warning.TextAlign=ContentAlignment.MiddleLeft;
  warning.TextChanged+=(s,e)=>UpdateWarning();
  warning.SetBounds(24,3,Math.Max(1,bottom.Width-48),29);
  warning.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;bottom.Controls.Add(warning);
  folders=ActionButton("Open folders",OpenFolder);rescan=ActionButton("Full rescan",()=>{if(!busy&&!formatting){LockFormat();retry=true;}});
  minimise=ActionButton("Minimise to tray",()=>Hide());
  format=ActionButton("Format cards on camera…",RequestFormat);
  format.EnabledChanged+=(o,e)=>StyleFormat();format.Enabled=false;
  bottom.Controls.Add(folders);bottom.Controls.Add(rescan);
  folders.SetBounds(24,35,125,34);rescan.SetBounds(158,35,115,34);
  PlaceRight(bottom,minimise,395,35,147);PlaceRight(bottom,format,237,35,213);
  hints.SetToolTip(rescan,"Read all camera files, including those already imported.");
  hints.SetToolTip(follow,"Turn off tracking to inspect earlier rows without losing your place.");
  try{dark=File.Exists(themePath)&&File.ReadAllText(themePath)=="dark";}catch(IOException){}catch(UnauthorizedAccessException){}
  Palette();ResetPanel();refresh.Tick+=(s,e)=>TickView();refresh.Start();
  FormClosed+=(s,e)=>{refresh.Dispose();hints.Dispose();logo.Image.Dispose();grid.SmallImageList.Dispose();};
 }
 static void PlaceRight(Panel p,Button b,int offset,int y,int width){
  p.Controls.Add(b);b.SetBounds(p.ClientSize.Width-offset,y,width,34);b.Anchor=AnchorStyles.Top|AnchorStyles.Right;
 }
 void FitColumns(){
  int width=grid.ClientSize.Width;for(int i=0;i<4;i++)width-=grid.Columns[i].Width;
  int target=Math.Max(180,width-20);
  if(grid.Columns[4].Width!=target)grid.Columns[4].Width=target;
 }
 void ResetPanel(){
  EndChoice();selectedTotals=null;current=null;finished=problem=restoring=released=false;unique=0;inventoryBytes=0;elapsed.Reset();routed.Clear();
  foreach(var r in rates)r.Clear();autoFollow=true;UpdateFollow();
  grid.Items.Clear();rows.Clear();ResetCounts();grid.Visible=false;empty.Visible=true;follow.Visible=false;
  empty.Text="Files will appear here when a camera is connected.";
  one="Slot 1    —";two="Slot 2    —";activity.Text="File activity";UpdateWarning();overview.Invalidate();
 }
 void TickView(){
  UpdateActions();
  rescan.Enabled=!busy&&!formatting&&!retry;settings.Enabled=!formatting&&browser==null;
  var j=current;
  if(j==null)return;
  if(elapsed.IsRunning){
   double now=elapsed.Elapsed.TotalSeconds;
   rates[0].Sample(Interlocked.Read(ref j.InputBytes),now);
   rates[1].Sample(Interlocked.Read(ref j.OutputBytes),now);rates[2].Sample(j.CheckedBytes,now);
  }
  string savings=!j.Selective&&j.AllQueued&&inventoryBytes>j.UniqueBytes&&j.Errors==0?" ("+Volume(inventoryBytes-j.UniqueBytes)+")":"";
  string stats=totals.Sum()+" files    ·    "+j.Duplicates+" duplicates"+savings+"    ·    "+(j.PlanReady?j.Reused:0)+" previous    ·    "+j.Errors+" errors";
  string caption="File activity     /     "+stats+"    ·    "+elapsed.Elapsed.ToString(@"hh\:mm\:ss");
  if(activity.Text!=caption)activity.Text=caption;
  if(Visible&&elapsed.IsRunning)overview.Invalidate();
 }
 static void Fill(Graphics g,Color color,Rectangle bounds){
  using(var b=new SolidBrush(color))g.FillRectangle(b,bounds);
 }
 static void Round(Graphics g,Color color,float x,float y,float w,float h,float radius){
  if(w<1||h<1)return;
  using(var path=new GraphicsPath())using(var brush=new SolidBrush(color)){
   float d=Math.Min(Math.Min(w,h),radius*2);
   path.AddArc(x,y,d,d,180,90);path.AddArc(x+w-d,y,d,d,270,90);
   path.AddArc(x+w-d,y+h-d,d,d,0,90);path.AddArc(x,y+h-d,d,d,90,90);path.CloseFigure();g.FillPath(brush,path);
  }
 }
 static void TextAt(Graphics g,string value,float x,float y,float w,float h,Color color,float size,bool bold=false,bool right=false){
  using(var font=new Font(bold?"Segoe UI Semibold":"Segoe UI",size,FontStyle.Regular,GraphicsUnit.Pixel))
  using(var b=new SolidBrush(color))using(var f=new StringFormat{Alignment=right?StringAlignment.Far:StringAlignment.Near,
   LineAlignment=StringAlignment.Center,FormatFlags=StringFormatFlags.NoWrap,Trimming=StringTrimming.EllipsisCharacter})
   g.DrawString(value,font,b,new RectangleF(x,y,w,h),f);
 }
 void DrawHeader(object sender,DrawListViewColumnHeaderEventArgs e){
  Fill(e.Graphics,Mix(surface,line,40),e.Bounds);
  var box=e.Bounds;box.Inflate(-12,0);TextRenderer.DrawText(e.Graphics,e.Header.Text,grid.Font,box,muted,TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine);
 }
 void DrawCell(object sender,DrawListViewSubItemEventArgs e){
  var rect=e.Bounds;
  var bg=e.Item.Selected?Mix(surface,blue,16):e.ItemIndex%2==0?surface:Mix(surface,paper,45);
  Fill(e.Graphics,bg,rect);
  var fg=e.ColumnIndex==1?ink:muted;string s=e.SubItem.Text;
  if(e.ColumnIndex==3){
   fg=s.StartsWith("Verified")?teal:s=="Rechecked"?violet:s=="Blocked"||s=="Mismatch"?red:s=="Queued"?muted:blue;
   var dot=rect.Left+15;Round(e.Graphics,fg,dot,rect.Top+rect.Height/2-3,6,6,3);
   rect.X+=12;rect.Width-=12;
  }
  rect.Inflate(-12,0);
  TextRenderer.DrawText(e.Graphics,s,grid.Font,rect,fg,TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix|
   (e.ColumnIndex==4?TextFormatFlags.PathEllipsis:TextFormatFlags.EndEllipsis));
 }
 static string Volume(long bytes){
  return bytes>999999999?(bytes/1e9).ToString("0.00")+" GB":(bytes/1e6).ToString("0.#")+" MB";
 }
 void PaintOverview(Graphics g){
  float scale=g.DpiX/96f,w=overview.ClientSize.Width/scale;
  g.ScaleTransform(scale,scale);g.SmoothingMode=SmoothingMode.AntiAlias;
  g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
  Color accent=problem?red:released||finished?teal:current==null?muted:blue;
  Round(g,accent,26,29,10,10,5);
  TextAt(g,phase,44,12,w-505,39,ink,24,true);
  TextAt(g,detail,24,49,w-487,24,problem?red:muted,13);
  string profile=active.Name+"    /    "+(active.LocalStaging?"SSD staging":"Direct")+
   (current!=null&&current.FullScan?"    /    Full rescan":active.Incremental?"    /    Incremental":"    /    Full import");
  TextAt(g,profile,w-461,17,437,25,ink,15,true,true);
  TextAt(g,one+"     ·     "+two,w-471,46,447,23,muted,13,false,true);
  float width=(w-72)/3;
  var job=current;int total=totals.Sum(),done=verified.Sum()+rechecked.Sum();
  bool plan=job!=null&&job.PlanReady;
  if(plan&&job.Approved!=null)total=job.Approved.Count;
  long input=plan?Interlocked.Read(ref job.Done):0,expected=plan?job.Total:0;
  bool readEnd=plan&&job.ReadsDone;
  long checkedBytes=job==null?0:job.CheckedBytes;
  long uniqueBytes=job==null?0:job.UniqueBytes;
  string pending=job==null?"Idle":"Waiting for files";
  for(int i=0;i<3;i++){
   float x=24+i*(width+12);var r=rates[i];Color color=i==0?blue:i==1?teal:violet;
   string label=i==0?(active.LocalStaging?"Camera to SSD":"Camera read"):i==1?"Destination":"Verification";
   bool complete=finished||(i==0&&(readEnd||restoring))||(i==1&&total>0&&routed.Count==total);
   long part=i==0?input:i==1?routed.Count:done;
   long whole=i==0?expected:total;
   int percent=complete?100:whole==0?0:(int)Math.Min(99,100.0*part/whole);
   string count=i==0?(restoring?"Restored from SSD":!plan?pending:expected==0?"No new media to read":Volume(input)+" / "+Volume(expected)):
    total==0?pending:part+" / "+total+(i==1?" saved or matched":" entries checked");
   if(i>0&&plan&&job.Approved==null)count="Awaiting your choice";
   string hint="";
   if(i==0){
    if(!complete&&plan)hint=r.Estimate(expected-input);
    if(hint=="")hint=complete?(restoring?"Recovered":released||finished?"Complete":"Read complete"):plan?"USB transfer":"USB";
   }else if(i==1)hint=job==null?"Storage":Volume(Interlocked.Read(ref job.OutputBytes))+" written";
   else{
    string eta=readEnd&&!complete?r.Estimate(uniqueBytes-checkedBytes):"";
    hint=job==null?"SHA-256":job.VerificationMode+" · "+(eta==""?Volume(checkedBytes):eta);
   }
   Round(g,line,x,88,width,138,13);Round(g,surface,x+1,89,width-2,136,12);
   Round(g,Mix(surface,color,12),x+16,103,29,29,9);
   Glyph(g,i,color,x+30.5f,117.5f);
   TextAt(g,label,x+54,100,width-145,34,ink,16,true);
   TextAt(g,whole==0&&!complete?"—":percent+"%",x+width-92,98,75,37,color,23,true,true);
   TextAt(g,count,x+16,136,width-32,22,muted,13);
   Round(g,line,x+17,166,width-34,7,4);
   Round(g,color,x+17,166,(width-34)*percent/100f,7,4);
   string speed=complete||!elapsed.IsRunning||r.Speed<=0?"—":r.Speed.ToString("0.#")+" MB/s";
   TextAt(g,speed,x+16,185,100,25,ink,13,true);
   float sparkWidth=width-268;
   if(r.Points.Count>1&&sparkWidth>18){
    var points=r.Points.ToArray();float max=Math.Max(1,points.Max());
    using(var pen=new Pen(color,1.6f){LineJoin=LineJoin.Round}){
     var xy=points.Select((v,n)=>new PointF(x+109+sparkWidth*n/(points.Length-1),207-20*v/max)).ToArray();g.DrawLines(pen,xy);
    }
   }
   TextAt(g,hint,x+width-160,185,144,25,muted,12,false,true);
  }
  Round(g,line,24,238,w-48,83,12);Round(g,surface,25,239,w-50,81,11);
  float step=(w-48)/4;
  for(int i=0;i<4;i++){
   float x=24+i*step;
   if(i>0)Round(g,line,x,253,1,52,1);
   int n=verified[i]+rechecked[i];
   string state=selectedTotals!=null?verified[i]+" verified  ·  "+rechecked[i]+" rechecked":rechecked[i]>0?verified[i]+" verified  ·  "+rechecked[i]+" rechecked":
    stored[i]+(active.LocalStaging?" staged":" copied")+"  ·  "+verified[i]+" verified";
   TextAt(g,i==3?"Other":kinds[i],x+17,246,79,25,muted,13,true);
   int target=selectedTotals==null?totals[i]:selectedTotals[i];
   TextAt(g,n+" / "+target,x+82,244,step-99,28,ink,17,true,true);
   Round(g,line,x+18,278,step-36,4,2);
   if(target>0)Round(g,teal,x+18,278,(step-36)*n/target,4,2);
   TextAt(g,state,x+17,286,step-34,24,muted,12);
  }
 }
 static void Glyph(Graphics g,int i,Color color,float x,float y){
  var state=g.Save();g.TranslateTransform(x,y);
  using(var pen=new Pen(color,1.7f){LineJoin=LineJoin.Round,StartCap=LineCap.Round,EndCap=LineCap.Round}){
   if(i==0){
    g.DrawPolygon(pen,new[]{new Point(-8,-4),new Point(-4,-4),new Point(-3,-6),new Point(3,-6),new Point(4,-4),new Point(8,-4),new Point(8,6),new Point(-8,6)});
    g.DrawEllipse(pen,-3,-2,6,6);
   }else if(i==1){
    g.DrawRectangle(pen,-8,-6,16,12);g.DrawLine(pen,-8,0,8,0);g.DrawLine(pen,4,3,5,3);g.DrawLine(pen,4,-3,5,-3);
   }else{
    g.DrawPolygon(pen,new[]{new Point(0,-8),new Point(7,-5),new Point(6,3),new Point(0,8),new Point(-6,3),new Point(-7,-5)});
    g.DrawLines(pen,new[]{new Point(-3,0),new Point(-1,2),new Point(3,-2)});
   }
  }g.Restore(state);
 }
}
