using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using Microsoft.Win32;
using Timer=System.Windows.Forms.Timer;

class Pulse:Form{
 const string run=@"Software\Microsoft\Windows\CurrentVersion\Run",key=@"HKEY_CURRENT_USER\Software\ZapretPulse";
 string[] names=Engine.Names;
 string version=Engine.VersionOf(Engine.Root),message="Готов к запуску",update="Проверять при открытии и каждые 8 часов",baseline="";
 int selected,hover=-1,testing=-1,offset;
 public int page;
 bool pulseAuto,pulseChecking;
 PulseUpdate pending;
 string pulseStatus="При запуске и каждые 8 часов";
 int pulseGeneration;
 bool auto,updates,fx,loading,busy,online,scan,stopping,quit;
 string[] results;
 EventWaitHandle cancel;
 NotifyIcon tray;
 Timer animation=new Timer{Interval=25},period=new Timer{Interval=28800000};
 Stopwatch watch=new Stopwatch();
 float progress=1;
 Graphics g;
 Color bg=C(0x0b0e19),panel=C(0x13182a),edge=C(0x272e45),muted=C(0x9ca8c2),white=C(0xf2f5ff),mint=C(0x52f4da),violet=C(0xab92ff),pink=C(0xff889c);
 static Color C(int x){return Color.FromArgb(255,Color.FromArgb(x));}
 List<Tuple<Rectangle,Action>> hits=new List<Tuple<Rectangle,Action>>();
 string Short(int i){return names[i]=="general"?"General":names[i].Substring(9).TrimEnd(')');}
 bool Locked{get{return loading||busy;}}
 static object Read(string k,string n,object d){try{return Registry.GetValue(k,n,d)??d;}catch{return d;}}
 public Pulse(bool startup){
 Text="Zapret Pulse";FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.CenterScreen;
 ClientSize=new Size(880,580);DoubleBuffered=true;BackColor=bg;Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
 selected=Math.Max(0,Array.IndexOf(names,(string)Read(key,"Preset","general")));
 results=new string[names.Length];
 auto=Read(@"HKEY_CURRENT_USER\"+run,"ZapretPulse",null)!=null;
 pulseAuto=(int)Read(key,"PulseUpdate",1)==1;
 updates=(int)Read(key,"Update",1)==1;fx=(int)Read(key,"Motion",1)==1;
 animation.Tick+=delegate{progress=Math.Min(1,watch.ElapsedMilliseconds/740f);if(progress>=1||!Visible)animation.Stop();Invalidate();};
 period.Tick+=delegate{if(pulseAuto)CheckPulse();if(updates&&!loading&&(!busy||online))Check(false);};
 Shown+=delegate{
 var menu=new ContextMenuStrip();
 menu.Items.Add("Открыть",null,delegate{Restore();});
 menu.Items.Add("Остановить Zapret",null,delegate{if(busy)Stop();});
 menu.Items.Add("Выйти",null,delegate{Close();});
 tray=new NotifyIcon{Icon=Icon,Text=Text,Visible=true,ContextMenuStrip=menu};tray.DoubleClick+=delegate{Restore();};
 period.Start();Animate();if(pulseAuto)CheckPulse();
 if(startup){Hide();if(updates)Check(false,true);else Start(false);}else if(updates)Check(false);
 };
 FormClosing+=(s,e)=>{if(busy&&e.CloseReason==CloseReason.UserClosing){e.Cancel=true;quit=true;Stop();}};
 FormClosed+=(s,e)=>{
 if(pending!=null){
 try{pending.Install(Application.ExecutablePath);}
 catch(Exception err){if(e.CloseReason==CloseReason.UserClosing)MessageBox.Show("Не удалось обновить Pulse. Скачайте EXE из релиза вручную.\n"+err.Message,Text);}
 }
 if(tray!=null)tray.Dispose();period.Dispose();animation.Dispose();};
 MouseMove+=(s,e)=>{int h=hits.FindLastIndex(a=>a.Item1.Contains(e.Location));if(h!=hover){hover=h;Cursor=h<0?Cursors.Default:Cursors.Hand;Invalidate();}};
 MouseLeave+=delegate{hover=-1;Invalidate();};
 MouseDown+=(s,e)=>{if(e.Button!=MouseButtons.Left)return;
 int h=hits.FindLastIndex(a=>a.Item1.Contains(e.Location));
 if(h>=0){try{hits[h].Item2();}catch(Exception ex){MessageBox.Show(ex.Message,Text);}Invalidate();}
 else if(e.Y<80){ReleaseCapture();SendMessage(Handle,161,2,0);}
 };
 MouseWheel+=(s,e)=>{if(page==1){offset=Math.Max(0,Math.Min(Math.Max(0,names.Length-24),offset-Math.Sign(e.Delta)*2));Invalidate();}};
 KeyPreview=true;KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Escape)Hide();if(e.KeyCode==Keys.Space&&page==0&&(!loading||busy))Power();};
 }
 [System.Runtime.InteropServices.DllImport("user32.dll")]static extern bool ReleaseCapture();
 [System.Runtime.InteropServices.DllImport("user32.dll")]static extern IntPtr SendMessage(IntPtr h,int m,int a,int b);
 void Post(Action a){try{BeginInvoke(a);}catch(InvalidOperationException){}}
 public void Wake(){Post(Restore);}
 void Restore(){Show();WindowState=FormWindowState.Normal;Activate();Animate();}
 void Animate(){progress=1;if(Visible&&fx){watch.Restart();progress=0;animation.Start();}Invalidate();}
 void SelectPreset(int i){selected=i;Registry.SetValue(key,"Preset",names[i]);page=0;message="Выбран пресет  •  "+Short(i);Animate();}
 void CheckPulse(){
 if(pulseChecking||pending!=null)return;
 int seq=++pulseGeneration;
 pulseChecking=true;pulseStatus="Проверяем Crifik/Zapret-Pulse…";Invalidate();
 Task.Run(()=>{
 PulseUpdate found=null;string status;
 try{
 found=PulseUpdate.Fetch(Engine.Get);
 status=found==null?"Установлена последняя стабильная версия":"Версия "+found.Target.ToString(3)+" установится при выходе";
 }catch(Exception e){status="Ошибка проверки Pulse • "+e.Message;}
 Post(()=>{
 if(seq!=pulseGeneration)return;
 pulseChecking=false;pending=found;pulseStatus=status;
 if(found!=null&&tray!=null)tray.ShowBalloonTip(4500,"Zapret Pulse",status,ToolTipIcon.Info);
 Invalidate();
 });
 });
 }
 void Check(bool manual,bool launch=false){
 if(loading||(busy&&!online))return;loading=true;update="Проверяем GitHub…";Invalidate();
 Task.Run(()=>{string info;
 try{info=Engine.Update();}catch(Exception e){info="Ошибка обновления • "+e.Message;}
 Post(()=>{loading=false;update=info;
 try{var old=names[selected];if(busy){if(info.StartsWith("Установлена версия"))update=info+" • перезапустите лаунчер";Invalidate();return;}Engine.Load();if(version!=Engine.VersionOf(Engine.Root)){
 version=Engine.VersionOf(Engine.Root);names=Engine.Names;selected=Math.Max(0,Array.IndexOf(names,old));results=new string[names.Length];baseline="";message=info;}}
 catch(Exception ex){message=ex.Message;}
 if(launch)Start(false);if(manual&&info.Length>48)MessageBox.Show(info,Text);Invalidate();});});
 }
 void Power(){if(busy)Stop();else Start(false);}
 void Stop(){if(!busy)return;stopping=true;message="Останавливаем…";cancel.Set();Animate();}
 void Start(bool test){
 if(Locked)return;
 if(Engine.External()){message="Уже запущен другой экземпляр Zapret. Остановите его перед запуском.";Restore();return;}
 scan=test;busy=true;online=stopping=false;testing=-1;string id=Guid.NewGuid().ToString("N");
 cancel=new EventWaitHandle(false,EventResetMode.ManualReset,"PulseStop"+id);
 if(test){results=new string[names.Length];baseline="";}
 message="Ожидаем разрешения Windows…";Animate();
 string mode=test?"scan":selected.ToString();
 Task.Run(()=>{
 string err=null;
 try{Engine.Run(mode,cancel,id,line=>{
 if(line.StartsWith("error ")){err=line.Substring(6);return;}
 Post(()=>{string[] p=line.Split(' ');
 switch(p[0]){
 case "ready":online=true;message="Запущен  •  "+Short(selected);Animate();break;
 case "base":baseline=p[1];break;
 case "test":testing=int.Parse(p[1]);message="Проверяем "+Short(testing)+"   •   "+(testing+1)+" / "+names.Length;break;
 case "score":results[int.Parse(p[1])]=p[2];break;
 }if(tray!=null)tray.Text=online?"Zapret Pulse • Включён":"Zapret Pulse";Invalidate();});
 });}catch(System.ComponentModel.Win32Exception e){err=e.NativeErrorCode==1223?"Запуск отменён":e.Message;}catch(Exception e){err=e.Message;}
 Post(()=>{message=err??(stopping?"Остановлено":test?"Проверка завершена. Выберите пресет в списке.":"Отключено");
 cancel.Dispose();busy=scan=online=stopping=false;testing=-1;tray.Text=Text;if(quit){Close();return;}if(!loading&&update.Contains("перезапустите"))Check(false);if(err!=null&&!Visible)Restore();Animate();});
 });
 }
 GraphicsPath Round(Rectangle r,int rad){
 var p=new GraphicsPath();int d=rad*2;
 p.AddArc(r.Left,r.Top,d,d,180,90);p.AddArc(r.Right-d,r.Top,d,d,270,90);p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);p.AddArc(r.Left,r.Bottom-d,d,d,90,90);p.CloseFigure();return p;}
 void Box(int x,int y,int w,int h,int rad,Color c,Color border){
 using(var path=Round(new Rectangle(x,y,w,h),rad))using(var b=new SolidBrush(c))using(var pen=new Pen(border)){g.FillPath(b,path);g.DrawPath(pen,path);}}
 void T(string t,int x,int y,int w,int sz,Color c,bool bold=false,bool center=false){
 using(var f=new Font("Segoe UI",sz,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel))
 using(var b=new SolidBrush(c))using(var fmt=new StringFormat{LineAlignment=StringAlignment.Center,Alignment=center?StringAlignment.Center:StringAlignment.Near,FormatFlags=StringFormatFlags.NoWrap,Trimming=StringTrimming.EllipsisCharacter})
 g.DrawString(t,f,b,new RectangleF(x,y-17,w,34),fmt);}
 bool Hit(int x,int y,int w,int h,Action a){if(a==null)return false;hits.Add(Tuple.Create(new Rectangle(x,y,w,h),a));return hover==hits.Count-1;}
 void Btn(string label,int x,int y,int w,int h,Action a,bool main=false){
 bool hi=Hit(x,y,w,h,a);Color c=a==null?panel:main?(hi?white:mint):hi?C(0x313952):C(0x20273e);
 Box(x,y,w,h,11,c,main&&a!=null?c:edge);T(label,x,y+h/2,w,14,a==null?muted:main?bg:white,true,true);}
 void Line(int x,int y,int xx,int yy,Color c,float width=1){using(var p=new Pen(c,width))g.DrawLine(p,x,y,xx,yy);}
 void Dot(int x,int y,int r,Color c){using(var b=new SolidBrush(c))g.FillEllipse(b,x-r,y-r,r*2,r*2);}
 void Go(int i){page=i;hover=-1;Animate();}
 protected override void OnPaint(PaintEventArgs e){
 g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;hits.Clear();
 g.Clear(bg);using(var p=new Pen(edge))g.DrawRectangle(p,0,0,879,579);
 g.DrawIcon(Icon,new Rectangle(27,20,40,40));T("ZAPRET",76,39,94,20,white,true);T("PULSE",159,39,82,20,mint,true);
 string[] tabs={"Главная","Пресеты","Настройки"};
 for(int j=0;j<3;j++){int i=j,x=282+i*114;bool hi=Hit(x,14,112,52,()=>Go(i));
 T(tabs[i],x,39,112,15,page==i?mint:hi?white:muted,true,true);if(page==i)Line(x+30,66,x+82,66,mint,2);}
 T("Pulse "+PulseUpdate.Display,642,39,113,14,muted,false,true);
 bool h=Hit(763,14,44,48,Hide);Line(778,40,792,40,h?mint:muted,2);
 h=Hit(813,14,44,48,Close);Line(829,33,841,45,h?pink:muted,2);Line(841,33,829,45,h?pink:muted,2);
 Line(28,78,852,78,edge);
 g.TranslateTransform(0,(int)(9*(1-progress)*(1-progress)));
 if(page==0)MainPage();else if(page==1)Presets();else Settings();
 g.ResetTransform();Line(28,525,852,525,edge);Dot(39,552,4,busy?mint:violet);
 T(message,52,551,630,13,muted);T("Свернуть в трей",697,551,154,13,Hit(697,534,154,34,Hide)?mint:muted,false,true);
 }
 void MainPage(){
 Box(28,98,824,300,22,C(0x101426),edge);
 Color accent=online?mint:violet;
 int cy=222;
 for(int k=0;k<16;k++){
 var pts=new PointF[203];
 for(int i=0;i<pts.Length;i++){
 double t=i/202.0,d=t-.5;
 double amp=Math.Sin(Math.PI*t)*Math.Exp(-Math.Pow((Math.Abs(d)-.29)*6,2))*73;
 pts[i]=new PointF(36+i*4,cy+(float)(amp*Math.Sin(24*d+k*.15+progress*2.7)*Math.Cos(d*9+k*.04)));
 }
 using(var br=new LinearGradientBrush(new Point(36,0),new Point(844,0),Color.FromArgb(96,violet),Color.FromArgb(104,mint)))using(var p=new Pen(br,1))g.DrawLines(p,pts);
 }
 bool hi=Hit(354,136,172,172,loading&&!busy?null:(Action)Power);
 for(int i=35;i>0;i--)Dot(440,cy,81+i,Color.FromArgb(hi?6:3,accent));
 Dot(440,cy,86,bg);Dot(440,cy,76,C(0x1b2038));
 using(var p=new Pen(accent,2)){g.DrawEllipse(p,364,cy-76,152,152);p.Width=5;p.StartCap=p.EndCap=LineCap.Round;g.DrawArc(p,411,cy-28,58,58,-53,286);g.DrawLine(p,440,cy-36,440,cy-3);}
 using(var p=new Pen(Color.FromArgb(150,accent),2))for(int j=0;j<3;j++)g.DrawArc(p,354,cy-86,172,172,120*j+progress*110,74);
 T(stopping?"Остановка…":scan?"Проверка пресетов":online?"Zapret включён":busy?"Запуск…":"Zapret выключен",40,343,800,25,white,true,true);
 T(loading&&!busy?"Проверяем обновления…":busy?"Нажмите для остановки":"Нажмите на кнопку питания для запуска",40,374,800,14,muted,false,true);
 Box(28,414,824,92,16,panel,edge);
 T("ВЫБРАННЫЙ ПРЕСЕТ",51,443,300,12,muted,true);
 T(Short(selected),50,472,380,20,white,true);
 Btn("Сменить   ›",448,436,145,48,()=>Go(1));
 Btn(scan?"Остановить":"Проверить все",608,436,222,48,scan?(Action)Stop:Locked?null:(Action)(()=>{Go(1);Start(true);}),true);
 }
 void Scores(string s,int x,int y){
 if(s=="fail"){T("Ошибка",x,y,78,12,pink);return;}
 for(int j=0;j<4;j++)Dot(x+j*14+(j>1?12:0),y,4,s==null||s==""?C(0x404966):s[j]=='1'?mint:pink);}
 void Presets(){
 T("Пресеты",28,112,188,23,white,true);
 T("Без Zapret",206,114,97,14,muted);Scores(baseline,308,115);
 Btn(scan?"Остановить":"Проверить все",663,94,189,40,scan?(Action)Stop:Locked?null:(Action)(()=>Start(true)),true);
 T("Точки слева направо   •   Discord, API, YouTube, превью     /     Зелёная — доступен, розовая — нет",29,155,824,13,muted);
 for(int j=0;j<Math.Min(24,names.Length-offset);j++){
 int i=j+offset,x=28+j/12*418,y=179+j%12*28;
 bool hi=Hit(x,y,406,27,Locked?null:(Action)(()=>SelectPreset(i)));
 if(hi||selected==i||testing==i)Box(x,y,406,26,6,hi?C(0x28304a):C(0x18263b),panel);
 T((i+1).ToString("00"),x+8,y+13,32,12,muted);
 T(Short(i),x+44,y+13,260,14,i==selected?mint:white,i==selected);
 if(i==testing)T("•••",x+327,y+13,72,16,violet);else Scores(results[i],x+327,y+14);
 }}
 void Settings(){
 T("Настройки",28,116,350,24,white,true);
 string[] titles={"Автозапуск с Windows","Автообновление Pulse  •  "+PulseUpdate.Display,"Автообновление Zapret  •  "+version,"Анимации"};
 string[] notes={"Запускать выбранный пресет при входе с запросом прав Windows.",pulseStatus,update,"Плавное включение и выключение. В трее анимации приостановлены."};
 for(int j=0;j<4;j++){
 int i=j,y=142+74*i;bool on=i==0?auto:i==1?pulseAuto:i==2?updates:fx;
 bool hi=Hit(28,y,824,66,()=>{
 if(i==0){using(var rk=Registry.CurrentUser.CreateSubKey(run)){if(auto)rk.DeleteValue("ZapretPulse",false);else rk.SetValue("ZapretPulse","\""+Application.ExecutablePath+"\" --auto");auto=!auto;}}
 if(i==1){
 Registry.SetValue(key,"PulseUpdate",pulseAuto?0:1);pulseAuto=!pulseAuto;
 if(pulseAuto)CheckPulse();else{pulseGeneration++;pending=null;pulseChecking=false;pulseStatus="Автоматическая проверка выключена";}
 }
 if(i==2){updates=!updates;Registry.SetValue(key,"Update",updates?1:0);}
 if(i==3){fx=!fx;Registry.SetValue(key,"Motion",fx?1:0);Animate();}
 });
 Box(28,y,824,66,13,panel,hi?violet:edge);
 T(titles[i],50,y+20,680,16,white,true);T(notes[i],50,y+45,680,14,i==1&&pending!=null?mint:muted);
 Box(773,y+19,51,27,13,on?mint:edge,edge);Dot(on?810:787,y+32,9,on?bg:white);
 }
 Btn("Обновить оба",28,446,240,48,Locked||pulseChecking?null:(Action)(()=>{CheckPulse();Check(true);}),true);
 Btn("Папка сборки",282,446,158,48,()=>Process.Start("explorer.exe","\""+Engine.Root+"\""));
 Btn("Поиск на ПК",454,446,170,48,Locked?null:(Action)(()=>{
 if(!Engine.Search(false))return;
 version=Engine.VersionOf(Engine.Root);names=Engine.Names;results=new string[names.Length];baseline="";offset=0;
 update="Выбрана локальная сборка";SelectPreset(0);
 }));
 Btn("Релизы на GitHub  ↗",638,446,214,48,()=>Process.Start(PulseUpdate.Repository+"/releases"));
 }
}



