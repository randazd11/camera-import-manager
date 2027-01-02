using System;
using System.IO;
using System.Drawing;
using System.Linq;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Threading.Tasks;

partial class Dashboard {
 Button uploadAll,browse;
 Import waiting;
 Browser browser;
 int[] selectedTotals;
 void UpdateActions(){
  bool enabled=waiting!=null&&!waiting.Closed&&waiting.Approved==null;
  browse.Enabled=enabled;
  uploadAll.Enabled=enabled&&browser==null;
  browse.Text=enabled&&waiting.CanDefer?"Review selection…":"Upload selection…";
 }
 void EndChoice(){
  waiting=null;
  if(browser!=null)browser.Close();
  UpdateActions();
 }
 void CommitAll(){
  if(waiting==null||browser!=null)return;
  waiting.Decide(null);
  UpdateActions();
  warning.Text=released?"All files approved. Camera can be disconnected.":"All files approved. Keep the camera connected.";
 }
 void OpenBrowser(){
  if(browser!=null){browser.WindowState=FormWindowState.Normal;browser.Activate();return;}
  if(waiting==null||waiting.Closed||waiting.Approved!=null)return;
  browser=new Browser(this,waiting);
  browser.FormClosed+=(s,e)=>{browser=null;UpdateActions();};
  browser.Show(this);UpdateActions();
 }
 sealed class Browser:Form {
  readonly Dashboard host;
  readonly Import job;
  readonly Sheet sheet;
  readonly Label status=new Label(),summary=new Label();
  readonly ComboBox filter=new ComboBox(),dates=new ComboBox(),order=new ComboBox(),mode=new ComboBox(),layout=new ComboBox();
  readonly CheckBox fresh=new CheckBox{AutoSize=true,Text="New only",Margin=new Padding(10,8,0,0)};
  readonly Button submit,later,discard;
  readonly Timer timer=new Timer{Interval=400};
  List<Shot> all;
  int version=-1;
  bool rebuilding,dirty;
  DateTime changed;
  public Browser(Dashboard owner,Import import){
   host=owner;job=import;
   Text="Choose files  •  "+job.Config.Name;Icon=host.Icon;
   BackColor=host.paper;ForeColor=host.ink;Font=new Font("Segoe UI",10);
   StartPosition=FormStartPosition.CenterParent;
   ClientSize=new Size(1120,740);MinimumSize=new Size(995,560);
   var page=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=6,Padding=new Padding(14,8,14,10)};
   page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
   foreach(int h in new[]{36,42,46,0,35,47})page.RowStyles.Add(h==0?new RowStyle(SizeType.Percent,100):new RowStyle(SizeType.Absolute,h));
   Controls.Add(page);
   var filters=Bar();var tools=Bar();var actions=Bar();
   sheet=new Sheet(this);
   foreach(var label in new[]{summary,status}){
    label.TextAlign=ContentAlignment.MiddleLeft;label.AutoEllipsis=true;label.Dock=DockStyle.Fill;
   }
   status.Font=new Font("Segoe UI Semibold",11);
   page.Controls.Add(status);page.Controls.Add(filters);page.Controls.Add(tools);
   page.Controls.Add(sheet);page.Controls.Add(summary);page.Controls.Add(actions);
   Options(filters,filter,126,"All files","Photos","JPEG","RAW","Videos","Other");
   Options(filters,dates,142,"All dates");
   Options(filters,order,138,"Newest first","Oldest first");
   Options(filters,layout,142,"Medium tiles","Small tiles","Large tiles","Compact list");
   Options(filters,mode,154,"JPEG + RAW","JPEG only","RAW only");mode.SelectedIndex=job.Mode;
   filters.Controls.Add(fresh);
   foreach(var combo in new[]{filter,dates,order,layout,mode})combo.SelectedIndexChanged+=(s,e)=>{
    if(rebuilding)return;
    if(job.Mode!=mode.SelectedIndex){job.Mode=mode.SelectedIndex;Changed();}
    Rebuild();
   };
   fresh.CheckedChanged+=(s,e)=>Rebuild();
   Add(tools,"Select all",93,()=>sheet.Bulk(1));
   Add(tools,"Clear",75,()=>sheet.Bulk(0));
   Add(tools,"Invert",77,()=>sheet.Bulk(2));
   Add(tools,"From here • newer",166,()=>sheet.Range(1));
   Add(tools,"Up to here • older",164,()=>sheet.Range(-1));
   Add(tools,"Select day",112,()=>sheet.Range(0));
   Add(tools,"Preview  [Space]",148,()=>sheet.Preview());
   submit=Add(actions,"Upload selection",207,Submit);
   submit.BackColor=host.teal;submit.ForeColor=host.dark?host.paper:Color.White;
   later=Add(actions,"Finish selecting later",187,()=>{if(FlushDraft()){Close();host.Hide();}});
   Add(actions,"Back to dashboard",173,Close);
   discard=Add(actions,"Discard SSD session…",199,Discard);
   discard.ForeColor=host.red;
   timer.Tick+=(s,e)=>RefreshState();
   Shown+=(s,e)=>{RefreshState();timer.Start();sheet.Focus();};
   FormClosing+=(s,e)=>{if(!job.Closed&&job.Approved==null&&e.CloseReason==CloseReason.UserClosing&&!FlushDraft())e.Cancel=true;};
   FormClosed+=(s,e)=>timer.Dispose();
   KeyPreview=true;
   KeyDown+=(s,e)=>{
    if(e.KeyCode==Keys.Space)sheet.Preview();
    else if(e.Control&&e.KeyCode==Keys.A)sheet.Bulk(1);
    else if(e.KeyCode==Keys.Escape)Close();
    else return;
    e.SuppressKeyPress=true;
   };
  }
  static FlowLayoutPanel Bar(){return new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=false,Margin=Padding.Empty};}
  static void Options(Panel panel,ComboBox box,int width,params string[] choices){
   box.DropDownStyle=ComboBoxStyle.DropDownList;box.Width=width;box.Items.AddRange(choices);box.SelectedIndex=0;
   box.Margin=new Padding(3,5,6,3);panel.Controls.Add(box);
  }
  Button Add(Panel panel,string text,int width,Action action){
   var button=ActionButton(text,action);button.Width=width;button.BackColor=host.surface;button.ForeColor=host.ink;
   panel.Controls.Add(button);return button;
  }
  static string Day(Shot shot){return shot.Date==DateTime.MinValue?"Undated":shot.Date.ToString("yyyy-MM-dd");}
  void Rebuild(bool preserve=false){
   if(rebuilding||sheet.Dragging)return;
   rebuilding=true;
   if(version!=job.Version){
    version=job.Version;
    all=Shot.Build(job.Files,job.Draft);
    var old=dates.SelectedItem;
    dates.BeginUpdate();dates.Items.Clear();dates.Items.Add("All dates");
    dates.Items.AddRange(all.Select(Day).Distinct().OrderByDescending(x=>x).ToArray());
    dates.SelectedIndex=Math.Max(0,dates.Items.IndexOf(old));dates.EndUpdate();
   }
   var items=all.Where(x=>x.Parts.Any(Included)&&(!fresh.Checked||!x.Previous)&&(dates.SelectedIndex==0||Day(x)==dates.Text)&&
    (filter.SelectedIndex==0||filter.SelectedIndex==1&&(x.Kind.Contains("JPEG")||x.Kind.Contains("RAW"))||
     filter.SelectedIndex>=2&&x.Kind.Contains(new[]{"","","JPEG","RAW","VIDEO","REVIEW"}[filter.SelectedIndex])));
   var sorted=items.OrderBy(x=>x.Date).ThenBy(x=>x.Cover.Name).ThenBy(x=>x.Cover.Path);
   sheet.Set((order.SelectedIndex==0?sorted.Reverse():sorted).ToList(),layout.SelectedIndex,preserve);
   rebuilding=false;Summarise();
  }
  void RefreshState(){
   if(job.Closed){Close();return;}
   if(version!=job.Version&&!sheet.Dragging)Rebuild(true);
   bool ready=job.CanDefer&&host.released;
   later.Enabled=discard.Enabled=ready;
   status.ForeColor=ready?host.teal:host.ink;
   status.Text=ready?"SSD verified   •   Camera can be disconnected   •   Finish now or save for later":
    !job.Config.LocalStaging?"Direct transfer   •   Keep connected. Enable local staging for previews and offline selection.":
    (host.restoring?"Restoring from SSD":"Keep camera connected")+"   •   "+host.phase+"   "+Volume(job.Done)+" / "+Volume(job.Total);
   if(dirty&&!sheet.Dragging&&(DateTime.UtcNow-changed).TotalSeconds>0.6)FlushDraft();
  }
  public bool FlushDraft(){
   if(job.Closed||job.Approved!=null||!dirty)return true;
   try{job.SaveDraft();dirty=false;return true;}
   catch(Exception ex){changed=DateTime.UtcNow.AddMinutes(1);MessageBox.Show(this,ex.Message,"Selection could not be saved");return false;}
  }
  void Changed(){dirty=true;changed=DateTime.UtcNow;Summarise();}
  bool Included(Entry e){
   return Shot.Included(e,job.Mode);
  }
  void Summarise(){
   if(all==null)return;
   var selected=job.Draft.Where(Included).ToList();
   int count=all.Count(x=>x.Parts.Any(e=>job.Draft.Contains(e)&&Included(e)));
   long size=selected.GroupBy(e=>e.Hash??e.Path).Sum(g=>Math.Max(0L,g.First().Size));
   summary.Text=sheet.Items.Count+" shown   •   "+count+" selected across all filters   •   "+selected.Count+" card entries   •   "+Volume(size)+" before existing matches   •   Shift for range, drag for rectangle";
   submit.Enabled=count>0;submit.Text=count==0?"Upload selection":"Upload "+count+" selected";
   sheet.Invalidate();
  }
  void Submit(){
   if(job.Closed||job.Approved!=null)return;
   var selected=job.Draft.Where(Included).ToList();
   var hidden=selected.Except(sheet.Items.SelectMany(x=>x.Parts)).Count();
   if(hidden>0&&MessageBox.Show(this,hidden+" selected entries are hidden by the current filters. Include them and upload?","Confirm selection",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
   try{job.Decide(selected);}
   catch(Exception ex){MessageBox.Show(this,ex.Message);return;}
   host.selectedTotals=host.kinds.Select(k=>selected.Count(e=>Stamp.Kind(e.Name)==k)).ToArray();
   host.warning.Text=host.released?"Selection approved. Camera can be disconnected.":"Selection approved. Keep the camera connected.";Close();
  }
  void Discard(){
   if(MessageBox.Show(this,"Remove this temporary SSD session and its selection? Keep your original cards. Camera and destination files will remain untouched.","Discard staged copies?",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
   job.Decide(new Entry[0],true);Close();
  }

  sealed class Sheet:ScrollableControl {
   readonly Browser ui;
   readonly Dashboard theme;
   readonly Import job;
   readonly Thumbnails cache;
   public List<Shot> Items=new List<Shot>();
   int width,height,columns=1,layout;
   Entry anchor,focus;
   Point start;
   Rectangle marquee;
   public bool Dragging;
   HashSet<Entry> before;
   public Sheet(Browser browser){
    ui=browser;job=ui.job;theme=ui.host;
    cache=new Thumbnails(Invalidate);
    Dock=DockStyle.Fill;AutoScroll=true;DoubleBuffered=true;ResizeRedraw=true;
    BackColor=theme.paper;TabStop=true;SetStyle(ControlStyles.Selectable,true);
    var menu=new ContextMenuStrip();
    menu.Items.Add("Select from here onwards",null,(s,e)=>Range(1));
    menu.Items.Add("Select up to here",null,(s,e)=>Range(-1));
    menu.Items.Add("Select this day",null,(s,e)=>Range(0));
    menu.Items.Add("Preview JPEG",null,(s,e)=>Preview());
    ContextMenuStrip=menu;
    Disposed+=(s,e)=>{cache.Dispose();menu.Dispose();};
   }
   public void Set(List<Shot> items,int mode,bool preserve){
    var top=preserve&&height>0?Items.ElementAtOrDefault(-AutoScrollPosition.Y/height*columns):null;
    Items=items;layout=mode;Arrange();
    if(!preserve)AutoScrollPosition=Point.Empty;
    if(top!=null){
     int index=Find(top.Cover);
     if(index>=0&&-AutoScrollPosition.Y>=height)AutoScrollPosition=new Point(0,index/columns*height);
    }
    if(Find(focus)<0)focus=null;
    Invalidate();
   }
   void Arrange(){
    int available=Math.Max(1,ClientSize.Width-2);
    columns=layout==3?1:Math.Max(1,available/new[]{208,172,295}[layout]);
    width=available/columns;height=layout==3?78:width*2/3+95;
    AutoScrollMinSize=new Size(0,(Items.Count+columns-1)/columns*height);
   }
   protected override void OnResize(EventArgs e){base.OnResize(e);if(Items!=null)Arrange();}
   int Find(Entry entry){return entry==null?-1:Items.FindIndex(x=>x.Parts.Contains(entry));}
   Rectangle BoundsAt(int index){return new Rectangle(index%columns*width+4,index/columns*height+4,width-8,height-8);}
   Point Local(Point point){return new Point(point.X,point.Y-AutoScrollPosition.Y);}
   int Hit(Point p){
    int i=p.Y/height*columns+p.X/width;
    return i>=0&&i<Items.Count&&BoundsAt(i).Contains(p)?i:-1;
   }
   void SelectShot(Shot x,bool on){
    if(on&&!x.Parts.Any(ui.Included))return;
    foreach(var entry in x.Parts)if(on)job.Draft.Add(entry);else job.Draft.Remove(entry);
   }
   bool Checked(Shot x){return x.Parts.Any(e=>ui.Included(e)&&job.Draft.Contains(e));}
   public void Bulk(int action){
    foreach(var x in Items)SelectShot(x,action==1||action==2&&!Checked(x));
    ui.Changed();Focus();
   }
   public void Range(int direction){
    int index=Find(focus);
    if(index<0){MessageBox.Show(ui,"Click the starting photograph first.");return;}
    var point=Items[index];
    for(int i=0;i<Items.Count;i++){
     var x=Items[i];
     if(direction==0?x.Date.Date==point.Date.Date:
        (x.Date==DateTime.MinValue)==(point.Date==DateTime.MinValue)&&
        (ui.order.SelectedIndex==0?index-i:i-index)*direction>=0)SelectShot(x,true);
    }
    ui.Changed();Focus();
   }
   protected override void OnMouseDown(MouseEventArgs e){
    base.OnMouseDown(e);Focus();
    start=Local(e.Location);int i=Hit(start);
    focus=i<0?null:Items[i].Cover;Invalidate();
    if(e.Button!=MouseButtons.Left)return;
    Dragging=true;Capture=true;marquee=Rectangle.Empty;
    before=new HashSet<Entry>(job.Draft);
   }
   protected override void OnMouseMove(MouseEventArgs e){
    base.OnMouseMove(e);if(!Dragging)return;
    var end=Local(e.Location);
    if(Math.Abs(end.X-start.X)+Math.Abs(end.Y-start.Y)<6&&marquee.IsEmpty)return;
    marquee=Rectangle.FromLTRB(Math.Min(start.X,end.X),Math.Min(start.Y,end.Y),Math.Max(start.X,end.X)+1,Math.Max(start.Y,end.Y)+1);
    job.Draft=new HashSet<Entry>(before);
    for(int i=Math.Max(0,marquee.Top/height*columns);i<Math.Min(Items.Count,(marquee.Bottom/height+1)*columns);i++)
     if(BoundsAt(i).IntersectsWith(marquee))SelectShot(Items[i],(ModifierKeys&Keys.Control)==0||!Items[i].Parts.Any(before.Contains));
    Invalidate();
   }
   protected override void OnMouseUp(MouseEventArgs e){
    base.OnMouseUp(e);if(!Dragging)return;
    int i=Hit(start),a=Find(anchor);
    if(i>=0){
     if(marquee.IsEmpty){
      if((ModifierKeys&Keys.Shift)!=0&&a>=0){
       for(int j=Math.Min(i,a);j<=Math.Max(i,a);j++)SelectShot(Items[j],true);
      }else{SelectShot(Items[i],!Checked(Items[i]));anchor=focus;}
     }else anchor=focus;
    }
    Dragging=false;Capture=false;before=null;marquee=Rectangle.Empty;ui.Changed();
   }
   protected override void OnMouseCaptureChanged(EventArgs e){
    base.OnMouseCaptureChanged(e);
    if(Dragging&&!Capture){Dragging=false;marquee=Rectangle.Empty;ui.Changed();}
   }
   public async void Preview(){
    var i=Find(focus);if(i<0)return;
    var file=Items[i].Cover;var path=file.Media;
    if(path==null||Stamp.Kind(file.Name)!="JPEG"){MessageBox.Show(ui,"Select a JPEG with an available preview.");return;}
    using(var dialog=new Form{Text=file.Name,BackColor=Color.Black,StartPosition=FormStartPosition.CenterParent,ClientSize=ui.ClientSize,KeyPreview=true}){
     dialog.KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Space||e.KeyCode==Keys.Escape)dialog.Close();};
     var picture=new PictureBox{Dock=DockStyle.Fill,SizeMode=PictureBoxSizeMode.Zoom};
     dialog.Controls.Add(picture);
     try{
      using(var image=await Task.Run(()=>JpegPreview.Load(path,2400))){
       if(IsDisposed)return;
       picture.Image=image;dialog.ShowDialog(ui);
      }
     }catch(Exception ex){if(!IsDisposed)MessageBox.Show(ui,ex.Message,"Preview unavailable");}
    }
   }
   protected override void OnPaint(PaintEventArgs e){
    base.OnPaint(e);var g=e.Graphics;
    if(Items.Count==0){TextAt(g,"No files match these filters.",16,16,440,30,theme.muted,16);return;}
    cache.BeginFrame();
    int top=-AutoScrollPosition.Y;
    g.TranslateTransform(0,-top);
    for(int i=top/height*columns;i<Math.Min(Items.Count,((top+ClientSize.Height)/height+1)*columns);i++){
     var r=BoundsAt(i);var x=Items[i];var file=x.Cover;
     bool on=Checked(x),active=x.Parts.Contains(focus),list=layout==3;
     Round(g,on?theme.teal:active?theme.blue:theme.line,r.X,r.Y,r.Width,r.Height,9);
     int border=on||active?3:1;
     Round(g,on?Mix(theme.surface,theme.teal,12):theme.surface,r.X+border,r.Y+border,r.Width-2*border,r.Height-2*border,7);
     var photo=new Rectangle(r.X+7,r.Y+7,list?95:r.Width-14,list?r.Height-14:r.Height-87);
     Fill(g,theme.paper,photo);
     bool failed=false,jpeg=Stamp.Kind(file.Name)=="JPEG";
     string path=file.Media;
     var image=jpeg&&path!=null?cache.Get(path,out failed):null;
     if(image!=null){
      float scale=Math.Min((float)photo.Width/image.Width,(float)photo.Height/image.Height);
      float w=scale*image.Width,h=scale*image.Height;
      g.DrawImage(image,photo.X+(photo.Width-w)/2,photo.Y+(photo.Height-h)/2,w,h);
     }else TextAt(g,!jpeg?x.Kind:failed?"Unavailable":!job.Config.LocalStaging?"JPEG":"Loading…",photo.X+8,photo.Y+photo.Height/2-7,photo.Width-12,22,theme.muted,12);
     int left=list?r.X+115:r.X+11,y=list?r.Y+10:photo.Bottom+3,wText=list?260:r.Width-20;
     TextAt(g,file.Name,left,y,wText,21,theme.ink,14,true);
     TextAt(g,x.Date==DateTime.MinValue?"Date unavailable":x.Date.ToString("dd MMM yyyy  HH:mm:ss"),left,y+21,wText,18,theme.muted,12);
     TextAt(g,x.Kind+"   ·   "+x.Location,list?left+272:left,list?y:y+39,list?350:wText,18,theme.muted,11);
     if(x.Previous)TextAt(g,"Already imported",list?left+272:left,list?y+22:y+56,wText,16,theme.teal,11,true);
     ControlPaint.DrawCheckBox(g,photo.Left+4,photo.Top+4,18,18,on?ButtonState.Checked:ButtonState.Normal);
    }
    if(!marquee.IsEmpty){Fill(g,Color.FromArgb(55,theme.blue),marquee);using(var pen=new Pen(theme.blue))g.DrawRectangle(pen,marquee);}
    cache.Pump();
   }
  }
 }
}
