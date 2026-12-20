using System;
using System.IO;
using System.IO.Pipes;
using System.Net;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Security.Cryptography;
using System.IO.Compression;
using Microsoft.Win32;
using System.Drawing;

static class Engine {
 public static string Home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ZapretPulse");
 public static string Root; 
 public const string Repo="https://github.com/Flowseal/zapret-discord-youtube";
 public static string[] Names;
 public static string VersionOf(string dir){
 var m=Regex.Match(File.ReadAllText(Path.Combine(dir,"service.bat")),"LOCAL_VERSION=\"?([0-9.]+)");
 if(!m.Success)throw new Exception("Не найдена версия сборки");
 return m.Groups[1].Value;
 }
 static string[] List(string dir){
 if(!File.Exists(Path.Combine(dir,@"bin\winws2.exe")))throw new Exception("Не найден bin\\winws2.exe");
 var names=Directory.GetFiles(dir,"general*.bat").Select(Path.GetFileNameWithoutExtension).Where(x=>Regex.IsMatch(x,@"^general( \([A-Za-z0-9 _.-]+\))?$")).OrderBy(x=>Regex.Replace(x,@"\d+",m=>m.Value.PadLeft(5,'0')),StringComparer.Ordinal).ToArray();
 if(names.Length==0)throw new Exception("Нет совместимых пресетов");
 return names;
 }

 static string Current {get{return Path.Combine(Home,"current");}}
 static bool Valid(string d){
 try{
 if(string.IsNullOrEmpty(d)||!Path.IsPathRooted(d)||d.StartsWith(@"\\")||!Directory.Exists(Path.Combine(d,"lua"))||!Directory.Exists(Path.Combine(d,"lists")))return false;
 Version v;
 return Version.TryParse(VersionOf(d),out v)&&List(d).Length>0;
 }catch{return false;}
 }
 static void Remember(string d){
 Directory.CreateDirectory(Home);
 string tmp=Current+"."+Guid.NewGuid().ToString("N");
 File.WriteAllText(tmp,d);
 if(File.Exists(Current))File.Replace(tmp,Current,null);else File.Move(tmp,Current);
 }
 static string Saved(){
 if(!File.Exists(Current))return null;
 var d=File.ReadAllText(Current).Trim();
 if(Regex.IsMatch(d,@"^\d+(\.\d+){1,3}$"))d=Path.Combine(Home,d);
 return Valid(d)?d:null;
 }
 public static void Load(){
 string d=Saved();
 if(d==null)throw new IOException("Сборка не найдена. Откройте лаунчер и выберите папку.");
 Names=List(d);Root=d;
 }
 internal static string FindBuild(string dir){
 try{
 if(Valid(dir))return dir;
 if(string.IsNullOrWhiteSpace(dir))return null;
 foreach(string child in Directory.GetDirectories(dir,"zapret*").OrderByDescending(x=>x)){
 if(Valid(child))return child;
 foreach(string nested in Directory.GetDirectories(child,"zapret*"))if(Valid(nested))return nested;
 }
 }catch{}
 return null;
 }
 public static bool Browse(){
 using(var picker=new FolderBrowserDialog{Description="Выберите доверенную сборку Zapret с service.bat и bin\\winws2.exe",ShowNewFolderButton=false}){
 while(picker.ShowDialog()==DialogResult.OK){
 string candidate=FindBuild(picker.SelectedPath);
 if(candidate!=null){Remember(candidate);Load();return true;}
 MessageBox.Show("Нужны service.bat, general*.bat, bin\\winws2.exe, lua и lists.","Zapret Pulse");
 }
 return false;
 }}
 internal static void ScanDisk(string root,CancellationToken cancel,Action<string> found){
 var stack=new Stack<DirectoryInfo>();
 stack.Push(new DirectoryInfo(root));
 while(stack.Count>0&&!cancel.IsCancellationRequested){
 var dir=stack.Pop();
 try{
 foreach(var sub in dir.EnumerateDirectories()){
 if(cancel.IsCancellationRequested)return;
 if(sub.Name.Equals("bin",StringComparison.OrdinalIgnoreCase)&&Valid(dir.FullName))found(dir.FullName);
 if((sub.Attributes&FileAttributes.ReparsePoint)==0)stack.Push(sub);
 }
 }catch(UnauthorizedAccessException){}catch(IOException){}catch(System.Security.SecurityException){}
 }
 }
 static Button Choice(string text,int x,int w,Color color){
 return new Button{Text=text,Left=x,Top=319,Width=w,Height=41,FlatStyle=FlatStyle.Flat,ForeColor=color,BackColor=Color.FromArgb(29,35,58),Cursor=Cursors.Hand};
 }
 public static bool Search(bool first){
 var cancel=new CancellationTokenSource();
 using(var dlg=new Form{Text="Zapret Pulse",Font=new Font("Segoe UI",10),ClientSize=new Size(780,382),BackColor=Color.FromArgb(11,14,25),ForeColor=Color.White,StartPosition=FormStartPosition.CenterScreen,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false}){
 var mint=Color.FromArgb(82,244,218);
 var title=new Label{Text="Поиск Zapret на компьютере",Left=22,Top=17,Width=725,Height=38,Font=new Font("Segoe UI",16,FontStyle.Bold),ForeColor=mint};
 var status=new Label{Left=23,Top=61,Width=730,Height=25,Text="Ищем локальные сборки…"};
 var items=new ListBox{Left=25,Top=95,Width=730,Height=155,BackColor=Color.FromArgb(19,24,42),ForeColor=Color.White,HorizontalScrollbar=true,IntegralHeight=false,BorderStyle=BorderStyle.FixedSingle};
 var hint=new Label{Left=23,Top=263,Width=735,Height=48,Text="Выбирайте только доверенную сборку. При запуске её файлы получат права администратора.\nЗащищённые каталоги, сетевые диски и ссылки пропускаются."};
 var stop=Choice("Остановить",25,150,Color.Silver);
 var browse=Choice("Выбрать папку",188,175,Color.White);
 var download=Choice("Скачать с GitHub",376,178,Color.White);
 var use=Choice("Использовать",567,188,mint);
 download.Visible=first;use.Enabled=false;
 dlg.Controls.AddRange(new Control[]{title,status,items,hint,stop,browse,download,use});
 items.SelectedIndexChanged+=delegate{use.Enabled=items.SelectedIndex>=0;};
 use.Click+=delegate{if(items.SelectedIndex>=0)dlg.DialogResult=DialogResult.OK;};
 browse.Click+=delegate{dlg.DialogResult=DialogResult.Retry;};
 download.Click+=delegate{dlg.DialogResult=DialogResult.Yes;};
 stop.Click+=delegate{cancel.Cancel();stop.Enabled=false;status.Text="Поиск остановлен. Найдено сборок: "+items.Items.Count;};
 dlg.FormClosing+=delegate{cancel.Cancel();};
 dlg.Shown+=delegate{
 Action<Action> post=a=>{try{dlg.BeginInvoke(new Action(()=>{if(!cancel.IsCancellationRequested)a();}));}catch(InvalidOperationException){}};
 Task.Run(()=>{
 var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
 Action<string> add=d=>{if(d!=null&&seen.Add(d))post(()=>{items.Items.Add(d);if(items.Items.Count==1)items.SelectedIndex=0;});};
 try{
 foreach(string dir in new[]{Application.StartupPath,Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),Home}){
 if(cancel.IsCancellationRequested)return;
 add(FindBuild(dir));
 }
 foreach(var disk in DriveInfo.GetDrives().OrderByDescending(x=>x.Name)){
 if(cancel.IsCancellationRequested)return;
 try{
 if((disk.DriveType!=DriveType.Fixed&&disk.DriveType!=DriveType.Removable)||!disk.IsReady)continue;
 string drive=disk.Name;
 post(()=>status.Text="Поиск на диске "+drive+"   •   Можно выбрать сборку до окончания поиска");
 ScanDisk(drive,cancel.Token,add);
 }catch(IOException){}catch(UnauthorizedAccessException){}
 }
 post(()=>{stop.Enabled=false;status.Text="Поиск завершён. Найдено сборок: "+items.Items.Count;});
 }catch(Exception e){post(()=>status.Text=e.Message);}
 });
 };
 var action=dlg.ShowDialog();
 if(action==DialogResult.OK){string path=(string)items.SelectedItem;if(!Valid(path))throw new IOException("Папка недоступна");Remember(path);Load();return true;}
 if(action==DialogResult.Retry)return Browse();
 if(action!=DialogResult.Yes)return false;
 }
 return Download();
 }
 static bool Setup(){
 if(Saved()!=null){Load();return true;}
 return Search(true);
 }
 static bool Download(){
 try{
 using(var dialog=new Form{Text="Zapret Pulse",Width=440,Height=130,StartPosition=FormStartPosition.CenterScreen,ControlBox=false,FormBorderStyle=FormBorderStyle.FixedDialog}){
 dialog.Controls.Add(new Label{Text="Загрузка и проверка сборки с GitHub…",Dock=DockStyle.Fill,TextAlign=System.Drawing.ContentAlignment.MiddleCenter});
 dialog.Controls.Add(new ProgressBar{Style=ProgressBarStyle.Marquee,Dock=DockStyle.Bottom});
 var task=Task.Run(()=>Update());
 dialog.Shown+=async delegate{try{await task;}catch{}dialog.Close();};
 dialog.ShowDialog();
 string result=task.GetAwaiter().GetResult();
 if(Saved()==null)throw new IOException(result);
 Load();return true;
 }
 }catch(Exception e){MessageBox.Show(e.Message+"\nВыберите распакованную сборку вручную.","Zapret Pulse");}
 return Browse();
 }
 static Dictionary<string,string> Vars(string d){
 var dict=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
 foreach(string k in new[]{"BIN","LISTS","LUA"})dict[k]=Path.Combine(d,k.ToLowerInvariant())+@"\";
 var info=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"cmd.exe"),"/d /c \"call service.bat load_user_lists && call service.bat load_game_filter && call service.bat load_youtube_ws && set GameFilter && set YoutubeWS\""){WorkingDirectory=d,UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true};
 using(var p=Process.Start(info)){
 var read=p.StandardOutput.ReadToEndAsync();
 if(!p.WaitForExit(9000)){p.Kill();throw new Exception("Таймаут service.bat");}
 foreach(var line in read.Result.Split('\n')){
 var kv=line.TrimEnd('\r').Split(new[]{'='},2);
 if(kv.Length==2 && Regex.IsMatch(kv[0],"^(GameFilter(TCP|UDP)?|YoutubeWS(Options|Profile))$"))dict[kv[0]]=kv[1];
 }}
 if(!dict.ContainsKey("GameFilterTCP"))throw new Exception("Ошибка параметров service.bat");
 foreach(string key in new[]{"YoutubeWSOptions","YoutubeWSProfile"})if(!dict.ContainsKey(key))dict[key]="";
 return dict;
 }
 static string Args(string d,string name,Dictionary<string,string> vars){
 string data=File.ReadAllText(Path.Combine(d,name+".bat"));
 var m=Regex.Match(data,@"(?im)^start\s+""[^""]*""\s+/min\s+""%BIN%winws2\.exe""\s+");
 if(!m.Success)throw new Exception("Неподдерживаемый BAT • "+name);
 string s=Regex.Replace(data.Substring(m.Index+m.Length),@"\^[ \t]*\r?\n\s*"," ").Trim();
 if(s.IndexOfAny("\r\n&|<>".ToCharArray())>=0||!s.StartsWith("--"))throw new Exception("Проверьте формат "+name);
 return Regex.Replace(s,@"%(\w+)%",match=>vars[match.Groups[1].Value]);
 }
 public static bool External(){return Process.GetProcessesByName("winws2").Length+Process.GetProcessesByName("winws").Length>0;}
 static bool Probe(string url){
 try{
 var r=(HttpWebRequest)WebRequest.Create(url); r.Proxy=null;r.KeepAlive=false;r.Timeout=4200;r.ReadWriteTimeout=3500;r.UserAgent="Mozilla/5.0";r.AllowAutoRedirect=false;
 using(var res=(HttpWebResponse)r.GetResponse())return (int)res.StatusCode>=200&&(int)res.StatusCode<400;
 }catch(WebException e){if(e.Response!=null)e.Response.Close();return false;}catch{return false;}
 }
 static string Test(){
 var ts=new[]{"https://discord.com/","https://discord.com/api/v10/gateway","https://www.youtube.com/","https://i.ytimg.com/vi/dQw4w9WgXcQ/hqdefault.jpg"}.Select(url=>Task.Run(()=>Probe(url))).ToArray();
 Task.WaitAll(ts);return string.Concat(ts.Select(t=>t.Result?"1":"0"));
 }
 static void Worker(string token,string mode,int parent){
 Guid.ParseExact(token,"N");
 using(var pipe=new NamedPipeClientStream(".","Pulse"+token,PipeDirection.Out,PipeOptions.None,System.Security.Principal.TokenImpersonationLevel.Identification))
 using(var stop=EventWaitHandle.OpenExisting("PulseStop"+token))
 using(var owner=Process.GetProcessById(parent)){
 pipe.Connect(5000);
 using(var w=new StreamWriter(pipe){AutoFlush=true}){
 try{
 Load();
 if(External())throw new Exception("Сначала остановите другой экземпляр Zapret");
 var vars=Vars(Root);
 bool scan=mode=="scan";
 if(scan)w.WriteLine("base "+Test());
 int start=scan?0:int.Parse(mode);
 for(int i=start;i<(scan?Names.Length:start+1);i++){
 if(stop.WaitOne(0)||owner.HasExited)return;
 if(External())throw new Exception("Обнаружен другой процесс Zapret");
 if(scan)w.WriteLine("test "+i);
 string bin=Path.Combine(Root,"bin");
 var info=new ProcessStartInfo(Path.Combine(bin,"winws2.exe"),Args(Root,Names[i],vars)){WorkingDirectory=bin,UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true,RedirectStandardOutput=true};
 using(var proc=Process.Start(info)){
 try{
 proc.BeginOutputReadLine();proc.BeginErrorReadLine();
 if(proc.WaitForExit(950)){
 if(scan){w.WriteLine("score "+i+" fail");continue;}
 throw new Exception("winws2 завершился • код "+proc.ExitCode+" • проверьте драйвер и пресет");
 }
 if(scan){
 if(stop.WaitOne(0))return;
 string score=Test();
 w.WriteLine("score "+i+" "+(proc.HasExited?"fail":score));
 }else{
 w.WriteLine("ready "+Names[i]);
 while(!stop.WaitOne(800)&&!owner.HasExited)if(proc.HasExited)throw new Exception("winws2 остановлен • код "+proc.ExitCode);
 }
 }finally{if(!proc.HasExited){proc.Kill();proc.WaitForExit(3000);}}
 }
 }
 w.WriteLine("done");
 }catch(Exception e){w.WriteLine("error "+e.Message.Replace('\n',' '));}
 }
 }}
 public static void Run(string mode,EventWaitHandle cancel,string id,Action<string> receive){
 using(var pipe=new NamedPipeServerStream("Pulse"+id,PipeDirection.In,1,PipeTransmissionMode.Byte,PipeOptions.Asynchronous)){
 var pending=pipe.BeginWaitForConnection(null,null);
 using(var child=Process.Start(new ProcessStartInfo(Application.ExecutablePath,"--worker "+id+" "+mode+" "+Process.GetCurrentProcess().Id){UseShellExecute=true,Verb="runas",WorkingDirectory=Environment.SystemDirectory})){
 if(!pending.AsyncWaitHandle.WaitOne(12000))throw new Exception("Нет ответа от помощника");
 pipe.EndWaitForConnection(pending);
 using(var r=new StreamReader(pipe)){
 string line;bool ended=false;
 while((line=r.ReadLine())!=null){receive(line);if(line=="done"||line.StartsWith("error "))ended=true;}
 if(!ended&&!cancel.WaitOne(0))throw new Exception("Помощник неожиданно завершился");
 }
 child.WaitForExit(3000);
 }}
 }
 internal static byte[] Get(string url,int max){
 var r=(HttpWebRequest)WebRequest.Create(url);r.Timeout=18000;r.ReadWriteTimeout=20000;r.UserAgent="ZapretPulse/"+PulseUpdate.Display;r.AllowAutoRedirect=false;
 for(int i=0;i<5;i++){
 using(var res=(HttpWebResponse)r.GetResponse()){
 if((int)res.StatusCode==200){
 using(var mem=new MemoryStream()){
 var s=res.GetResponseStream();byte[] b=new byte[32768];int n;
 while((n=s.Read(b,0,b.Length))>0){if(mem.Length+n>max)throw new Exception("Размер загрузки превышен");mem.Write(b,0,n);}return mem.ToArray();}
 }
 var dest=new Uri(r.RequestUri,res.Headers["Location"]);
 if(dest.Scheme!="https"||!(dest.Host=="github.com"||dest.Host.EndsWith(".githubusercontent.com",StringComparison.OrdinalIgnoreCase)))throw new Exception("Неизвестный адрес загрузки");
 r=(HttpWebRequest)WebRequest.Create(dest);r.AllowAutoRedirect=false;r.Timeout=20000;r.ReadWriteTimeout=20000;r.UserAgent="ZapretPulse/"+PulseUpdate.Display;
 }}
 throw new Exception("Ошибка загрузки GitHub");
 }
 public static string Update(){
 string next=Saved();
 if(Root!=null&&next!=null&&new Version(VersionOf(next))>new Version(VersionOf(Root)))return "Установлена версия "+VersionOf(next);
 var js=new System.Web.Script.Serialization.JavaScriptSerializer();
 var rel=(Dictionary<string,object>)js.DeserializeObject(Encoding.UTF8.GetString(Get("https://api.github.com/repos/Flowseal/zapret-discord-youtube/releases/latest",2000000)));
 string tag=(string)rel["tag_name"],v=tag.TrimStart('v');
 if(!Regex.IsMatch(v,@"^\d+(\.\d+){1,3}$"))throw new Exception("Неизвестная версия "+tag);
 if(Root!=null&&new Version(v)<=new Version(VersionOf(Root)))return "Установлена последняя версия";
 foreach(Dictionary<string,object> a in (object[])rel["assets"]){
 string url=(string)a["browser_download_url"];
 if(!url.StartsWith(Repo+"/releases/download/"+tag+"/",StringComparison.Ordinal)||!url.EndsWith(".zip",StringComparison.OrdinalIgnoreCase)||!a.ContainsKey("digest")||a["digest"]==null)continue;
 byte[] data=Get(url,80000000);
 using(var sha=SHA256.Create())if(!String.Equals("sha256:"+BitConverter.ToString(sha.ComputeHash(data)).Replace("-",""),(string)a["digest"],StringComparison.OrdinalIgnoreCase))throw new Exception("Ошибка SHA-256");
 return Install(data,v);
 }
 return "Версия "+v+" • нет ZIP с SHA-256, откройте GitHub";
 }
 internal static string Install(byte[] data,string v){
 string stage=Path.Combine(Home,Guid.NewGuid().ToString("N")),dest=Path.Combine(Home,v);
 Directory.CreateDirectory(stage);
 try{
 using(var zip=new ZipArchive(new MemoryStream(data))){
 long size=0;
 foreach(var entry in zip.Entries){
 string path=Path.GetFullPath(Path.Combine(stage,entry.FullName));
 if(!path.StartsWith(stage+@"\",StringComparison.OrdinalIgnoreCase)||entry.FullName.Contains(":")||(size+=entry.Length)>240000000)throw new Exception("Ошибка структуры ZIP");
 if(entry.Name=="")continue;
 Directory.CreateDirectory(Path.GetDirectoryName(path));entry.ExtractToFile(path);
 }}
 string folder=Path.GetDirectoryName(Directory.GetFiles(stage,"service.bat",SearchOption.AllDirectories).Single());
 string[] names=List(folder);
 if(VersionOf(folder)!=v||!Directory.Exists(Path.Combine(folder,"lua"))||!Directory.Exists(Path.Combine(folder,"lists")))throw new Exception("Несовместимая сборка");
 foreach(string name in names)Args(folder,name,new Dictionary<string,string>{{"BIN",""},{"LISTS",""},{"LUA",""},{"GameFilterTCP","12"},{"GameFilterUDP","12"},{"YoutubeWSOptions",""},{"YoutubeWSProfile",""}});
 foreach(string sub in new[]{"lists","utils"}){
 Directory.CreateDirectory(Path.Combine(folder,sub));
 if(Root!=null&&Directory.Exists(Path.Combine(Root,sub)))foreach(string f in Directory.GetFiles(Path.Combine(Root,sub),sub=="lists"?"*-user.txt":"*.enabled"))File.Copy(f,Path.Combine(folder,sub,Path.GetFileName(f)),true);
 }
 if(Directory.Exists(dest))dest+="-"+Guid.NewGuid().ToString("N").Substring(0,8);
 Directory.Move(folder,dest);
 Remember(dest);
 return "Установлена версия "+v;
 }finally{if(Directory.Exists(stage))Directory.Delete(stage,true);}
 }
 [STAThread] static void Main(string[] args){
 ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
 try{
 if(args.Length==4&&args[0]=="--worker"){Worker(args[1],args[2],int.Parse(args[3]));return;}
 Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
 #if VERIFY
 Verify.Run();return;
 #else
 bool first;
 using(var one=new EventWaitHandle(false,EventResetMode.AutoReset,"Local\\PulseZapretShowV1",out first)){
 if(!first){one.Set();return;}
 bool known=Saved()!=null;
 if(!Setup())return;
 using(var ui=new Pulse(known&&args.Contains("--auto"))){
 var reg=ThreadPool.RegisterWaitForSingleObject(one,(s,t)=>ui.Wake(),null,-1,false);
 Application.Run(ui);reg.Unregister(null);
 }}
 #endif
 }catch(Exception e){
 #if VERIFY
 Console.Error.WriteLine(e);Environment.ExitCode=1;
 #else
 if(args.Length==0||args[0]!="--worker")MessageBox.Show(e.Message+"\n"+Root,"Zapret Pulse");
 #endif
 }}
 #if VERIFY
 
 #endif
}


