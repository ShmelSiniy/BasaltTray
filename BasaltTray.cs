using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Net;
using System.Threading;
using System.Windows.Forms;
using System.Text;
using System.Collections;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using System.Reflection;
using System.Security.Cryptography;

[assembly: System.Reflection.AssemblyVersion("1.0.3.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.0.3.0")]
static class Program {
 static readonly string Root = @"C:\Basalt", Exe = @"C:\Basalt\bin\basalt.exe", Config = @"C:\Basalt\basalt_config.json";
 static NotifyIcon icon; static Process owned; static ToolStripMenuItem status, modelStatus, start, stop; static System.Windows.Forms.Timer timer; static int checking;
 static readonly string AutoFile=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"BasaltTray","autostart-server.txt");
 static readonly string Shortcut=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup),"BasaltTray.lnk");
 static bool autoPending;
 static string url = "http://127.0.0.1:8080/";
 [STAThread] static void Main() {
  bool created; using (var mutex = new Mutex(true, "Local\\BasaltTrayUser", out created)) {
   if (!created) { MessageBox.Show("BasaltTray уже запущен. Проверьте значок в трее.", "BasaltTray"); return; }
   ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
   Application.EnableVisualStyles();
   var menu = new ContextMenuStrip(); status = new ToolStripMenuItem("Проверка состояния..."); status.Enabled=false; menu.Items.Add(status);
   modelStatus=new ToolStripMenuItem("Модель: состояние неизвестно"); modelStatus.Enabled=false; menu.Items.Add(modelStatus);
   start = new ToolStripMenuItem("Запустить Basalt", null, delegate { Start(); }); menu.Items.Add(start);
   stop = new ToolStripMenuItem("Остановить запущенный отсюда Basalt", null, delegate { Stop(); }); menu.Items.Add(stop);
   menu.Items.Add("Настройки модели...", null, delegate { Settings(); });
   menu.Items.Add("Выбрать файл модели...", null, delegate { SelectModel(); });
   menu.Items.Add("Загрузить модель", null, delegate { ControlModel("load"); });
   menu.Items.Add("Выгрузить модель из памяти", null, delegate { ControlModel("unload"); });
   var endpoints=new ToolStripMenuItem("Подключение к модели");
   endpoints.DropDownItems.Add("OpenAI: http://127.0.0.1:8080/v1 — копировать", null, delegate { Clipboard.SetText(url+"v1"); });
   endpoints.DropDownItems.Add("Anthropic: http://127.0.0.1:8080 — копировать", null, delegate { Clipboard.SetText(url.TrimEnd('/')); });
   endpoints.DropDownItems.Add("Имя модели — копировать", null, delegate { try { Clipboard.SetText(CurrentAlias()); } catch(Exception e) { ShowError(e); } }); menu.Items.Add(endpoints);
   var updates=new ToolStripMenuItem("Проверка обновлений"); updates.DropDownItems.Add("Проверить BasaltTray",null,delegate { CheckTrayUpdates(false); }); updates.DropDownItems.Add("Проверить Basalt",null,delegate { CheckUpdates(false); }); updates.DropDownItems.Add("Проверить модель Qwen4",null,delegate { CheckModelUpdate(); }); menu.Items.Add(updates);
   menu.Items.Add("Открыть панель", null, delegate { try { Process.Start(url); } catch (Exception e) { ShowError(e); } });
   var login=new ToolStripMenuItem("Запускать BasaltTray при входе в Windows"); login.Checked=File.Exists(Shortcut); login.Click += delegate { try { SetLogin(!login.Checked); login.Checked=File.Exists(Shortcut); } catch(Exception e) { ShowError(e); } }; menu.Items.Add(login);
   var auto=new ToolStripMenuItem("Автоматически запускать Basalt"); auto.Checked=File.Exists(AutoFile); auto.Click += delegate { try { if(auto.Checked) File.Delete(AutoFile); else { Directory.CreateDirectory(Path.GetDirectoryName(AutoFile)); File.WriteAllText(AutoFile,"enabled"); } auto.Checked=File.Exists(AutoFile); } catch(Exception e) { ShowError(e); } }; menu.Items.Add(auto);
   menu.Items.Add(new ToolStripSeparator()); menu.Items.Add("Выход из BasaltTray", null, delegate { timer.Stop(); icon.Visible=false; icon.Dispose(); Application.Exit(); });
   var handle=menu.Handle;
   icon=new NotifyIcon(); icon.Icon=MakeIcon(); icon.Text="BasaltTray"; icon.ContextMenuStrip=menu; icon.Visible=true;
   icon.DoubleClick += delegate { try { Process.Start(url); } catch (Exception e) { ShowError(e); } };
   autoPending=File.Exists(AutoFile); timer=new System.Windows.Forms.Timer(); timer.Interval=5000; timer.Tick += delegate { Check(); }; timer.Start(); Check(); CheckUpdates(true); CheckTrayUpdates(true); Application.Run();
  }
 }
 static void ShowError(Exception e) { MessageBox.Show(e.Message,"BasaltTray",MessageBoxButtons.OK,MessageBoxIcon.Error); }
 static string DownloadText(string address) { var request=(HttpWebRequest)WebRequest.Create(address); request.UserAgent="BasaltTray/1.0.0"; request.Accept="application/vnd.github+json"; request.Timeout=15000; request.ReadWriteTimeout=15000; using(var response=request.GetResponse()) using(var reader=new StreamReader(response.GetResponseStream())) return reader.ReadToEnd(); }
 static void CheckTrayUpdates(bool silent) { ThreadPool.QueueUserWorkItem(delegate { try { var obj=Serializer().DeserializeObject(DownloadText("https://api.github.com/repos/ShmelSiniy/BasaltTray/releases/latest")) as Dictionary<string,object>; if(obj==null) throw new Exception("Некорректный ответ GitHub."); if((obj.ContainsKey("prerelease") && Convert.ToBoolean(obj["prerelease"])) || (obj.ContainsKey("draft") && Convert.ToBoolean(obj["draft"]))) throw new Exception("GitHub вернул неустойчивый релиз."); string latest=Convert.ToString(obj["tag_name"]); Version remote; if(!Version.TryParse(latest.TrimStart('v','V'),out remote)) throw new Exception("Не удалось определить версию релиза: "+latest); var current=Assembly.GetExecutingAssembly().GetName().Version; var installed=new Version(current.Major,current.Minor,current.Build); if(remote>installed) MessageBox.Show("Доступен стабильный BasaltTray "+latest+". Установлен v"+installed+".\nhttps://github.com/ShmelSiniy/BasaltTray/releases","BasaltTray"); else if(!silent) MessageBox.Show("Стабильных обновлений нет. Установлен v"+installed+", последний стабильный релиз "+latest+".","BasaltTray"); } catch(WebException e) { var response=e.Response as HttpWebResponse; if(response!=null && response.StatusCode==HttpStatusCode.NotFound) { if(!silent) MessageBox.Show("Стабильных релизов BasaltTray пока нет.","BasaltTray"); } else if(!silent) ShowError(e); } catch(Exception e) { if(!silent) ShowError(e); } }); }
 static string InstalledVersion() { var info=new ProcessStartInfo(Exe,"--version"); info.WorkingDirectory=Root; info.UseShellExecute=false; info.CreateNoWindow=true; info.RedirectStandardOutput=true; using(var p=Process.Start(info)) { string v=p.StandardOutput.ReadToEnd().Trim(); if(!p.WaitForExit(5000) || p.ExitCode!=0) throw new Exception("Не удалось определить версию Basalt."); return v; } }
 static void CheckUpdates(bool silent) { ThreadPool.QueueUserWorkItem(delegate { try { var obj=Serializer().DeserializeObject(DownloadText("https://api.github.com/repos/jesdga95/basalt/releases/latest")) as Dictionary<string,object>; string latest=Convert.ToString(obj["tag_name"]), current=InstalledVersion(); Version a,b; if(!Version.TryParse(current.TrimStart('v','V'),out a)||!Version.TryParse(latest.TrimStart('v','V'),out b)) throw new Exception("Не удалось сравнить версии: "+current+" и "+latest); if(b>a) MessageBox.Show("Доступен Basalt "+latest+". Установлен "+current+".\nОбновление не устанавливалось. Страница: https://github.com/jesdga95/basalt/releases","BasaltTray"); else if(!silent) MessageBox.Show("Установлен Basalt "+current+"; последний стабильный релиз: "+latest+".","BasaltTray"); } catch(Exception e) { if(!silent) ShowError(e); else if(icon!=null) { try { icon.BalloonTipTitle="BasaltTray"; icon.BalloonTipText="Не удалось проверить обновления Basalt. Проверьте сеть и повторите проверку из меню."; icon.ShowBalloonTip(5000); } catch {} } } }); }
 static void CheckModelUpdate() { ThreadPool.QueueUserWorkItem(delegate { try { var model=OneModel(ReadConfig()); var name=Convert.ToString(model["model"]); var full=Path.GetFullPath(Path.IsPathRooted(name)?name:Path.Combine(Root,name)); string file=Path.GetFileName(full); if(!String.Equals(file,"Qwen4-35B-A3B-NVFP4.basalt",StringComparison.OrdinalIgnoreCase) && !String.Equals(file,"Qwen4-35B-A3B-MXFP8.basalt",StringComparison.OrdinalIgnoreCase)) throw new Exception("Для этой модели источник обновлений не настроен. Автоматически определяется только официальный пакет Qwen4 NVFP4 или MXFP8.");
   var data=Serializer().DeserializeObject(DownloadText("https://huggingface.co/api/models/jesdga/Qwen4-35B-A3B-Basalt?blobs=true")) as Dictionary<string,object>; var siblings=data["siblings"] as object[]; string expected=null; long expectedSize=-1; foreach(var item in siblings) { var row=item as Dictionary<string,object>; if(row!=null && Convert.ToString(row["rfilename"])==file) { if(row.ContainsKey("size")) expectedSize=Convert.ToInt64(row["size"]); var lfs=row.ContainsKey("lfs")?row["lfs"] as Dictionary<string,object>:null; if(lfs!=null && lfs.ContainsKey("sha256")) expected=Convert.ToString(lfs["sha256"]); break; } } if(String.IsNullOrEmpty(expected)) throw new Exception("Hugging Face не вернул SHA-256 файла. Сравнение невозможно."); if(!File.Exists(full)) throw new Exception("Файл модели не найден: "+full); if(expectedSize>=0 && new FileInfo(full).Length!=expectedSize) { MessageBox.Show("Размер локального файла отличается от актуального файла на Hugging Face. Возможны новая версия или неполная загрузка; файл не изменён.","BasaltTray"); return; }
   MessageBox.Show("Сейчас будет проверена SHA-256 модели. Чтение файла занимает время и нагружает диск.","BasaltTray"); string hash; using(var fs=File.OpenRead(full)) using(var sha=SHA256.Create()) hash=BitConverter.ToString(sha.ComputeHash(fs)).Replace("-","").ToLowerInvariant(); MessageBox.Show(String.Equals(hash,expected,StringComparison.OrdinalIgnoreCase)?"Локальный файл совпадает с текущим официальным файлом на Hugging Face.":"Файл отличается от текущего официального файла. Это может быть обновление или повреждение; автоматически ничего не заменено.","BasaltTray");
  } catch(Exception e) { ShowError(e); } }); }
 static JavaScriptSerializer Serializer() { var s=new JavaScriptSerializer(); s.MaxJsonLength=1024*1024; return s; }
 static Dictionary<string,object> ReadConfig() { var x=Serializer().DeserializeObject(File.ReadAllText(Config,Encoding.UTF8)) as Dictionary<string,object>; if(x==null) throw new Exception("Некорректная конфигурация."); return x; }
 static Dictionary<string,object> OneModel(Dictionary<string,object> x) { var a=x.ContainsKey("models")?x["models"] as object[]:null; if(a==null || a.Length!=1 || !(a[0] is Dictionary<string,object>)) throw new Exception("Поддерживается конфигурация с одной моделью."); return (Dictionary<string,object>)a[0]; }
 static string CurrentAlias() { var m=OneModel(ReadConfig()); return m.ContainsKey("alias")?Convert.ToString(m["alias"]):Path.GetFileName(Convert.ToString(m["model"])); }
 static void WriteConfig(Dictionary<string,object> obj) { var backup=Config+".backup-"+DateTime.Now.ToString("yyyyMMdd-HHmmssfff"); File.Copy(Config,backup,false); var tmp=Config+".basalttray.tmp"; if(File.Exists(tmp)) throw new Exception("Временный файл уже существует: "+tmp); File.WriteAllText(tmp,Serializer().Serialize(obj),new UTF8Encoding(false)); File.Replace(tmp,Config,null); }
 static void SelectModel() { try { var obj=ReadConfig(); var current=OneModel(obj); using(var d=new OpenFileDialog()) { d.Filter="Basalt models (*.basalt)|*.basalt"; d.InitialDirectory=Directory.Exists(Path.Combine(Root,"models"))?Path.Combine(Root,"models"):Root; if(d.ShowDialog()!=DialogResult.OK) return;
   var profilesDir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"BasaltTray"); Directory.CreateDirectory(profilesDir); var profilesPath=Path.Combine(profilesDir,"model-profiles.json"); var profiles=File.Exists(profilesPath)?Serializer().DeserializeObject(File.ReadAllText(profilesPath,Encoding.UTF8)) as Dictionary<string,object>:new Dictionary<string,object>(); if(profiles==null) throw new Exception("Не удалось прочитать профили моделей.");
   var previous=Convert.ToString(current["model"]); var full=Path.GetFullPath(Path.IsPathRooted(previous)?previous:Path.Combine(Root,previous)); profiles[full]=current;
   Dictionary<string,object> chosen; if(profiles.ContainsKey(d.FileName)) chosen=profiles[d.FileName] as Dictionary<string,object>; else { chosen=new Dictionary<string,object>(); chosen["model"]=d.FileName; chosen["alias"]=Path.GetFileNameWithoutExtension(d.FileName); chosen["gpu"]=0; chosen["kv"]="int8"; chosen["max-context"]=131072; chosen["vision"]="off"; }
   if(chosen==null) throw new Exception("Повреждён профиль модели."); chosen["model"]=d.FileName; obj["models"]=new object[]{chosen}; File.WriteAllText(profilesPath,Serializer().Serialize(profiles),new UTF8Encoding(false)); WriteConfig(obj); MessageBox.Show("Выбрана модель: "+Convert.ToString(chosen["alias"])+"\nПерезапустите Basalt, чтобы применить выбор. Файл модели не копируется.","BasaltTray");
  } } catch(Exception e) { ShowError(e); } }
 static void ControlModel(string action) { ThreadPool.QueueUserWorkItem(delegate { try { var req=(HttpWebRequest)WebRequest.Create(url+"v1/"+action); req.Proxy=null; req.Method="POST"; req.ContentType="application/json"; req.Timeout=60000; req.ReadWriteTimeout=60000; byte[] b=Encoding.UTF8.GetBytes("{}"); req.ContentLength=b.Length; using(var st=req.GetRequestStream()) st.Write(b,0,b.Length); string reply; using(var resp=(HttpWebResponse)req.GetResponse()) using(var sr=new StreamReader(resp.GetResponseStream())) reply=sr.ReadToEnd(); MessageBox.Show("Ответ Basalt: "+reply,"BasaltTray"); } catch(WebException e) { string detail=e.Message; if(e.Response!=null) using(var sr=new StreamReader(e.Response.GetResponseStream())) detail=sr.ReadToEnd(); MessageBox.Show(detail,"BasaltTray",MessageBoxButtons.OK,MessageBoxIcon.Warning); } catch(Exception e) { ShowError(e); } }); }
 static void SetLogin(bool enabled) {
  if (!enabled) { if(File.Exists(Shortcut)) File.Delete(Shortcut); return; }
  var t=Type.GetTypeFromProgID("WScript.Shell"); if(t==null) throw new Exception("Не удалось создать ярлык автозапуска.");
  var shell=Activator.CreateInstance(t); var link=t.InvokeMember("CreateShortcut",BindingFlags.InvokeMethod,null,shell,new object[]{Shortcut}); var lt=link.GetType();
  lt.InvokeMember("TargetPath",BindingFlags.SetProperty,null,link,new object[]{Application.ExecutablePath});
  lt.InvokeMember("WorkingDirectory",BindingFlags.SetProperty,null,link,new object[]{Path.GetDirectoryName(Application.ExecutablePath)});
  lt.InvokeMember("Save",BindingFlags.InvokeMethod,null,link,null);
 }
 static Icon MakeIcon() {
  using(var b=new Bitmap(64,64)) using(var g=Graphics.FromImage(b)) {
   g.SmoothingMode=SmoothingMode.AntiAlias; g.Clear(Color.Transparent);
   using(var brush=new LinearGradientBrush(new Rectangle(2,2,60,60),Color.FromArgb(25,41,66),Color.FromArgb(8,16,30),45)) g.FillEllipse(brush,2,2,60,60);
   using(var pen=new Pen(Color.FromArgb(82,221,207),2.5f)) g.DrawEllipse(pen,3,3,58,58);
   Point[] mountain={new Point(10,48),new Point(24,22),new Point(31,32),new Point(40,15),new Point(55,48)};
   using(var brush=new SolidBrush(Color.FromArgb(77,202,192))) g.FillPolygon(brush,mountain);
   using(var brush=new SolidBrush(Color.FromArgb(181,255,242))) g.FillPolygon(brush,new Point[]{new Point(35,25),new Point(40,15),new Point(45,25),new Point(40,23)});
   using(var brush=new SolidBrush(Color.FromArgb(14,79,91))) g.FillPolygon(brush,new Point[]{new Point(10,48),new Point(24,22),new Point(31,32),new Point(27,48)});
   return Icon.FromHandle(b.GetHicon());
  }
 }
 static void Settings() {
  try {
   var ser=new JavaScriptSerializer(); ser.MaxJsonLength=1024*1024;
   var obj=ser.DeserializeObject(File.ReadAllText(Config,Encoding.UTF8)) as Dictionary<string,object>;
   if (obj==null || !obj.ContainsKey("models")) throw new Exception("Не найдены модели в конфигурации.");
   var models=obj["models"] as object[]; if(models==null || models.Length!=1) throw new Exception("Редактор поддерживает конфигурацию ровно с одной моделью.");
   var model=models[0] as Dictionary<string,object>; if(model==null) throw new Exception("Не удалось прочитать модель.");
   using(var f=new Form()) {
    f.Text="BasaltTray — настройки модели"; f.StartPosition=FormStartPosition.CenterScreen; f.FormBorderStyle=FormBorderStyle.FixedDialog; f.MaximizeBox=false; f.MinimizeBox=false; f.ClientSize=new Size(500,340);
    var title=new Label {Text="Модель: "+(model.ContainsKey("alias")?Convert.ToString(model["alias"]):"модель 1"),Left=18,Top=15,Width=460}; f.Controls.Add(title);
    f.Controls.Add(new Label {Text="Максимальный контекст:",Left=18,Top=50,Width=200});
    var ctx=new NumericUpDown {Left=235,Top=47,Width=220,Minimum=1024,Maximum=1048576,Increment=1024,ThousandsSeparator=true}; ctx.Value=model.ContainsKey("max-context")?Convert.ToDecimal(model["max-context"]):131072; f.Controls.Add(ctx);
    f.Controls.Add(new Label {Text="KV-кеш:",Left=18,Top=86,Width=200});
    var kv=new ComboBox {Left=235,Top=83,Width=220,DropDownStyle=ComboBoxStyle.DropDownList}; kv.Items.AddRange(new object[]{"int8","fp16","nvfp4","q4_0","k8v4","k8v5"}); var current=model.ContainsKey("kv")?Convert.ToString(model["kv"]):"fp16"; if(!kv.Items.Contains(current)) kv.Items.Add(current); kv.SelectedItem=current; f.Controls.Add(kv);
    f.Controls.Add(new Label {Text="Обработка изображений:",Left=18,Top=122,Width=200});
    var vision=new ComboBox {Left=235,Top=119,Width=220,DropDownStyle=ComboBoxStyle.DropDownList}; vision.Items.AddRange(new object[]{"off","dynamic","cpu","0"}); var vm=model.ContainsKey("vision")?Convert.ToString(model["vision"]):"off"; if(!vision.Items.Contains(vm)) vision.Items.Add(vm); vision.SelectedItem=vm; f.Controls.Add(vision);
    var server=obj.ContainsKey("server")?obj["server"] as Dictionary<string,object>:new Dictionary<string,object>(); if(server==null) throw new Exception("Некорректный раздел server.");
    var lazy=new CheckBox {Text="Загружать модель при первом запросе",Left=18,Top=159,Width=440,Checked=server.ContainsKey("lazy") && Convert.ToBoolean(server["lazy"])}; f.Controls.Add(lazy);
    f.Controls.Add(new Label {Text="Выгружать после простоя, сек. (0 — выкл.):",Left=18,Top=199,Width=300});
    var idle=new NumericUpDown {Left=340,Top=196,Width=115,Minimum=0,Maximum=604800,Increment=60}; idle.Value=model.ContainsKey("idle-unload")?Convert.ToDecimal(model["idle-unload"]):0; f.Controls.Add(idle);
    f.Controls.Add(new Label {Text="Изменения вступят в силу после перезапуска Basalt.",Left=18,Top=237,Width=460});
    var save=new Button {Text="Сохранить",Left=278,Top=285,Width=86}; var cancel=new Button {Text="Отмена",Left=370,Top=285,Width=86,DialogResult=DialogResult.Cancel}; f.Controls.Add(save); f.Controls.Add(cancel); f.CancelButton=cancel;
    save.Click += delegate { try { var chosen=kv.SelectedItem.ToString(); if(chosen!="int8" && chosen!="fp16" && chosen!=current && MessageBox.Show("Выбранный формат хранит часть KV-кеша с точностью ниже 8 бит. Продолжить?", "BasaltTray", MessageBoxButtons.YesNo, MessageBoxIcon.Information)!=DialogResult.Yes) return; model["max-context"]=(int)ctx.Value; model["kv"]=chosen; model["vision"]=vision.SelectedItem.ToString();
      server["lazy"]=lazy.Checked; obj["server"]=server; if(idle.Value==0) model.Remove("idle-unload"); else model["idle-unload"]=(int)idle.Value;
      var backup=Config+".backup-"+DateTime.Now.ToString("yyyyMMdd-HHmmssfff"); File.Copy(Config,backup,false);
      var tmp=Config+".basalttray.tmp"; if(File.Exists(tmp)) throw new Exception("Временный файл уже существует: "+tmp); File.WriteAllText(tmp,ser.Serialize(obj),new UTF8Encoding(false)); File.Replace(tmp,Config,null);
      MessageBox.Show("Настройки сохранены. Перезапустите Basalt, чтобы применить изменения.\nРезервная копия: "+backup,"BasaltTray"); f.Close();
     } catch(Exception e) { ShowError(e); } };
    f.ShowDialog();
   }
  } catch(Exception e) { ShowError(e); }
 }
 static bool Alive() { try { return owned!=null && !owned.HasExited; } catch { return false; } }
 static void Start() {
  if (Alive()) return;
  if (!File.Exists(Exe) || !File.Exists(Config)) { MessageBox.Show("Не найден basalt.exe или конфигурация в C:\\Basalt."); return; }
  if (status.Text.Contains("доступен")) { MessageBox.Show("Сервер уже доступен. Вторая копия не запускается."); return; }
  try { var probe=new System.Net.Sockets.TcpListener(IPAddress.Loopback,8080); probe.ExclusiveAddressUse=true; probe.Start(); probe.Stop(); } catch { MessageBox.Show("Порт 8080 уже занят. Basalt не запущен повторно.","BasaltTray"); return; }
  try { var info=new ProcessStartInfo(Exe, "serve --config \""+Config+"\""); info.WorkingDirectory=Root; info.UseShellExecute=false; info.CreateNoWindow=true; owned=Process.Start(info); status.Text="Запускается; проверка..."; stop.Enabled=true; Check(); } catch(Exception e) { ShowError(e); }
 }
 static void Stop() { if (!Alive()) { MessageBox.Show("BasaltTray может остановить только процесс, который запустил сам в этом сеансе."); return; }
  try { var p=new ProcessStartInfo("taskkill.exe", "/PID " + owned.Id + " /T /F"); p.UseShellExecute=false; p.CreateNoWindow=true; Process.Start(p); owned=null; status.Text="Остановка..."; } catch(Exception e) { ShowError(e); }
 }
 static void Check() { if (Interlocked.Exchange(ref checking,1)!=0) return; ThreadPool.QueueUserWorkItem(delegate {
  bool online=false; string state="Модель: состояние неизвестно"; try { var req=(HttpWebRequest)WebRequest.Create(url+"health"); req.Proxy=null; req.Timeout=1500; using (var resp=(HttpWebResponse)req.GetResponse()) online=resp.StatusCode==HttpStatusCode.OK; } catch {}
  if(online) try { var req=(HttpWebRequest)WebRequest.Create(url+"v1/models"); req.Proxy=null; req.Timeout=1500; using(var resp=req.GetResponse()) using(var sr=new StreamReader(resp.GetResponseStream())) { var data=Serializer().DeserializeObject(sr.ReadToEnd()) as Dictionary<string,object>; var rows=data["data"] as object[]; if(rows!=null && rows.Length>0) { var row=rows[0] as Dictionary<string,object>; var st=row["status"] as Dictionary<string,object>; state="Модель: "+Convert.ToString(row["id"])+" — "+(st!=null && st.ContainsKey("value")?Convert.ToString(st["value"]):"состояние неизвестно"); } } } catch {}
  string display=state; try { if (menuControl()!=null && !menuControl().IsDisposed) menuControl().BeginInvoke((MethodInvoker)delegate { status.Text=online?"Сервер доступен":"Сервер не отвечает"; modelStatus.Text=display; start.Enabled=!online && !Alive(); stop.Enabled=Alive(); icon.Text=online?"BasaltTray: сервер доступен":"BasaltTray: сервер не отвечает"; if(autoPending) { autoPending=false; if(!online) Start(); } }); } catch {} finally { Interlocked.Exchange(ref checking,0); }
 }); }
 static Control menuControl() { return icon==null?null:icon.ContextMenuStrip; }
}

