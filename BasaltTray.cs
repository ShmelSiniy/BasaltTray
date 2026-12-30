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

[assembly: System.Reflection.AssemblyVersion("1.1.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.1.0.0")]
static class Program {
 static readonly string Root = @"C:\Basalt", Exe = @"C:\Basalt\bin\basalt.exe", Config = @"C:\Basalt\basalt_config.json";
 static NotifyIcon icon; static Process owned; static ToolStripMenuItem status, modelStatus, start, stop; static System.Windows.Forms.Timer timer; static int checking;
 static readonly string AutoFile=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"BasaltTray","autostart-server.txt");
 static readonly string Shortcut=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup),"BasaltTray.lnk");
 static bool autoPending, english, serverOnline;
 static readonly string LanguageFile=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"BasaltTray","language.txt");
 static string L(string ru,string en) { return english?en:ru; }
 static string url = "http://127.0.0.1:8080/";
 [STAThread] static void Main() {
  try { english=File.Exists(LanguageFile) && File.ReadAllText(LanguageFile).Trim()=="en"; } catch {}
  bool created; using (var mutex = new Mutex(true, "Local\\BasaltTrayUser", out created)) {
   if (!created) { MessageBox.Show(L("BasaltTray уже запущен. Проверьте значок в трее.","BasaltTray is already running. Check the tray icon."), "BasaltTray"); return; }
   ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
   Application.EnableVisualStyles();
   var menu=BuildMenu();
   icon=new NotifyIcon(); icon.Icon=MakeIcon(); icon.Text="BasaltTray"; icon.ContextMenuStrip=menu; icon.Visible=true;
   icon.DoubleClick += delegate { try { Process.Start(url); } catch (Exception e) { ShowError(e); } };
   autoPending=File.Exists(AutoFile); timer=new System.Windows.Forms.Timer(); timer.Interval=5000; timer.Tick += delegate { Check(); }; timer.Start(); Check(); CheckUpdates(true); CheckTrayUpdates(true); Application.Run();
  }
 }
 static ContextMenuStrip BuildMenu() {
   var menu = new ContextMenuStrip(); status = new ToolStripMenuItem(L("Проверка состояния...","Checking status...")); status.Enabled=false; menu.Items.Add(status);
   modelStatus=new ToolStripMenuItem(L("Модель: состояние неизвестно","Model: state unknown")); modelStatus.Enabled=false; menu.Items.Add(modelStatus);
   start = new ToolStripMenuItem(L("Запустить Basalt","Start Basalt"), null, delegate { Start(); }); menu.Items.Add(start);
   stop = new ToolStripMenuItem(L("Остановить запущенный отсюда Basalt","Stop Basalt started from here"), null, delegate { Stop(); }); menu.Items.Add(stop);
   menu.Items.Add(L("Настройки модели...","Model settings..."), null, delegate { Settings(); });
   menu.Items.Add(L("Выбрать файл модели...","Choose model file..."), null, delegate { SelectModel(); });
   menu.Items.Add(L("Загрузить модель","Load model"), null, delegate { ControlModel("load"); });
   menu.Items.Add(L("Выгрузить модель из памяти","Unload model from memory"), null, delegate { ControlModel("unload"); });
   var endpoints=new ToolStripMenuItem(L("Подключение к модели","Connect to model"));
   endpoints.DropDownItems.Add(L("OpenAI: http://127.0.0.1:8080/v1 — копировать","OpenAI: http://127.0.0.1:8080/v1 — copy"), null, delegate { Clipboard.SetText(url+"v1"); });
   endpoints.DropDownItems.Add(L("Anthropic: http://127.0.0.1:8080 — копировать","Anthropic: http://127.0.0.1:8080 — copy"), null, delegate { Clipboard.SetText(url.TrimEnd('/')); });
   endpoints.DropDownItems.Add(L("Имя модели — копировать","Model name — copy"), null, delegate { try { Clipboard.SetText(CurrentAlias()); } catch(Exception e) { ShowError(e); } }); menu.Items.Add(endpoints);
   var updates=new ToolStripMenuItem(L("Проверка обновлений","Check for updates")); updates.DropDownItems.Add(L("Проверить BasaltTray","Check BasaltTray"),null,delegate { CheckTrayUpdates(false); }); updates.DropDownItems.Add(L("Проверить Basalt","Check Basalt"),null,delegate { CheckUpdates(false); }); updates.DropDownItems.Add(L("Проверить модель Qwen4","Check Qwen4 model"),null,delegate { CheckModelUpdate(); }); menu.Items.Add(updates);
   menu.Items.Add(L("Открыть панель","Open web panel"), null, delegate { try { Process.Start(url); } catch (Exception e) { ShowError(e); } });
   var login=new ToolStripMenuItem(L("Запускать BasaltTray при входе в Windows","Start BasaltTray when signing in to Windows")); login.Checked=File.Exists(Shortcut); login.Click += delegate { try { SetLogin(!login.Checked); login.Checked=File.Exists(Shortcut); } catch(Exception e) { ShowError(e); } }; menu.Items.Add(login);
   var auto=new ToolStripMenuItem(L("Автоматически запускать Basalt","Start Basalt automatically")); auto.Checked=File.Exists(AutoFile); auto.Click += delegate { try { if(auto.Checked) File.Delete(AutoFile); else { Directory.CreateDirectory(Path.GetDirectoryName(AutoFile)); File.WriteAllText(AutoFile,"enabled"); } auto.Checked=File.Exists(AutoFile); } catch(Exception e) { ShowError(e); } }; menu.Items.Add(auto);
   var language=new ToolStripMenuItem("Language / Язык"); var ruItem=new ToolStripMenuItem("Русский",null,delegate { SetLanguage(false); }); ruItem.Checked=!english; var enItem=new ToolStripMenuItem("English",null,delegate { SetLanguage(true); }); enItem.Checked=english; language.DropDownItems.Add(ruItem); language.DropDownItems.Add(enItem); menu.Items.Add(language);
   menu.Items.Add(new ToolStripSeparator()); menu.Items.Add(L("Выход из BasaltTray","Exit BasaltTray"), null, delegate { timer.Stop(); icon.Visible=false; icon.Dispose(); Application.Exit(); });
   var handle=menu.Handle;
   return menu;
 }
 static void SetLanguage(bool value) {
  if (value==english) return;
  try { Directory.CreateDirectory(Path.GetDirectoryName(LanguageFile)); File.WriteAllText(LanguageFile,value?"en":"ru"); } catch(Exception e) { ShowError(e); }
  english=value;
  icon.ContextMenuStrip.BeginInvoke((MethodInvoker)delegate { var old=icon.ContextMenuStrip; icon.ContextMenuStrip=BuildMenu(); old.Dispose(); Check(); });
 }
 static void ShowError(Exception e) { MessageBox.Show(e.Message,"BasaltTray",MessageBoxButtons.OK,MessageBoxIcon.Error); }
 static string DownloadText(string address) { var request=(HttpWebRequest)WebRequest.Create(address); request.UserAgent="BasaltTray/1.1.0"; request.Accept="application/vnd.github+json"; request.Timeout=15000; request.ReadWriteTimeout=15000; using(var response=request.GetResponse()) using(var reader=new StreamReader(response.GetResponseStream())) return reader.ReadToEnd(); }
 static void CheckTrayUpdates(bool silent) { ThreadPool.QueueUserWorkItem(delegate { try { var obj=Serializer().DeserializeObject(DownloadText("https://api.github.com/repos/ShmelSiniy/BasaltTray/releases/latest")) as Dictionary<string,object>; if(obj==null) throw new Exception(L("Некорректный ответ GitHub.","Invalid response from GitHub.")); if((obj.ContainsKey("prerelease") && Convert.ToBoolean(obj["prerelease"])) || (obj.ContainsKey("draft") && Convert.ToBoolean(obj["draft"]))) throw new Exception(L("GitHub вернул неустойчивый релиз.","GitHub returned a non-stable release.")); string latest=Convert.ToString(obj["tag_name"]); Version remote; if(!Version.TryParse(latest.TrimStart('v','V'),out remote)) throw new Exception(L("Не удалось определить версию релиза: ","Could not read the release version: ")+latest); var current=Assembly.GetExecutingAssembly().GetName().Version; var installed=new Version(current.Major,current.Minor,current.Build); if(remote>installed) MessageBox.Show(L("Доступен стабильный BasaltTray ","A stable BasaltTray is available: ")+latest+L(". Установлен v",". Installed: v")+installed+".\nhttps://github.com/ShmelSiniy/BasaltTray/releases","BasaltTray"); else if(!silent) MessageBox.Show(L("Стабильных обновлений нет. Установлен v","No stable updates. Installed: v")+installed+L(", последний стабильный релиз ",", latest stable release: ")+latest+".","BasaltTray"); } catch(WebException e) { var response=e.Response as HttpWebResponse; if(response!=null && response.StatusCode==HttpStatusCode.NotFound) { if(!silent) MessageBox.Show(L("Стабильных релизов BasaltTray пока нет.","There are no stable BasaltTray releases yet."),"BasaltTray"); } else if(!silent) ShowError(e); } catch(Exception e) { if(!silent) ShowError(e); } }); }
 static string InstalledVersion() { var info=new ProcessStartInfo(Exe,"--version"); info.WorkingDirectory=Root; info.UseShellExecute=false; info.CreateNoWindow=true; info.RedirectStandardOutput=true; using(var p=Process.Start(info)) { string v=p.StandardOutput.ReadToEnd().Trim(); if(!p.WaitForExit(5000) || p.ExitCode!=0) throw new Exception(L("Не удалось определить версию Basalt.","Could not read the Basalt version.")); return v; } }
 static void CheckUpdates(bool silent) { ThreadPool.QueueUserWorkItem(delegate { try { var obj=Serializer().DeserializeObject(DownloadText("https://api.github.com/repos/jesdga95/basalt/releases/latest")) as Dictionary<string,object>; string latest=Convert.ToString(obj["tag_name"]), current=InstalledVersion(); Version a,b; if(!Version.TryParse(current.Split(' ')[0].TrimStart('v','V'),out a)||!Version.TryParse(latest.TrimStart('v','V'),out b)) throw new Exception(L("Не удалось сравнить версии: ","Could not compare versions: ")+current+L(" и "," and ")+latest); if(b>a) MessageBox.Show(L("Доступен Basalt ","Basalt is available: ")+latest+L(". Установлен ",". Installed: ")+current+L(".\nОбновление не устанавливалось. Страница: https://github.com/jesdga95/basalt/releases",".\nThe update was not installed. Page: https://github.com/jesdga95/basalt/releases"),"BasaltTray"); else if(!silent) MessageBox.Show(L("Установлен Basalt ","Installed Basalt: ")+current+L("; последний стабильный релиз: ","; latest stable release: ")+latest+".","BasaltTray"); } catch(Exception e) { if(!silent) ShowError(e); else if(icon!=null) { try { icon.BalloonTipTitle="BasaltTray"; icon.BalloonTipText=L("Не удалось проверить обновления Basalt. Проверьте сеть и повторите проверку из меню.","Could not check for Basalt updates. Check the network and retry from the menu."); icon.ShowBalloonTip(5000); } catch {} } } }); }
 static void CheckModelUpdate() { ThreadPool.QueueUserWorkItem(delegate { try { var model=OneModel(ReadConfig()); var name=Convert.ToString(model["model"]); var full=Path.GetFullPath(Path.IsPathRooted(name)?name:Path.Combine(Root,name)); string file=Path.GetFileName(full); if(!String.Equals(file,"Qwen4-35B-A3B-NVFP4.basalt",StringComparison.OrdinalIgnoreCase) && !String.Equals(file,"Qwen4-35B-A3B-MXFP8.basalt",StringComparison.OrdinalIgnoreCase)) throw new Exception(L("Для этой модели источник обновлений не настроен. Автоматически определяется только официальный пакет Qwen4 NVFP4 или MXFP8.","No update source is set for this model. Only the official Qwen4 NVFP4 or MXFP8 pack is recognized."));
   var data=Serializer().DeserializeObject(DownloadText("https://huggingface.co/api/models/jesdga/Qwen4-35B-A3B-Basalt?blobs=true")) as Dictionary<string,object>; var siblings=data["siblings"] as object[]; string expected=null; long expectedSize=-1; foreach(var item in siblings) { var row=item as Dictionary<string,object>; if(row!=null && Convert.ToString(row["rfilename"])==file) { if(row.ContainsKey("size")) expectedSize=Convert.ToInt64(row["size"]); var lfs=row.ContainsKey("lfs")?row["lfs"] as Dictionary<string,object>:null; if(lfs!=null && lfs.ContainsKey("sha256")) expected=Convert.ToString(lfs["sha256"]); break; } } if(String.IsNullOrEmpty(expected)) throw new Exception(L("Hugging Face не вернул SHA-256 файла. Сравнение невозможно.","Hugging Face returned no SHA-256 for the file. Cannot compare.")); if(!File.Exists(full)) throw new Exception(L("Файл модели не найден: ","Model file not found: ")+full); if(expectedSize>=0 && new FileInfo(full).Length!=expectedSize) { MessageBox.Show(L("Размер локального файла отличается от актуального файла на Hugging Face. Возможны новая версия или неполная загрузка; файл не изменён.","The local file size differs from the current file on Hugging Face. It may be a new version or an incomplete download; the file was not changed."),"BasaltTray"); return; }
   MessageBox.Show(L("Сейчас будет проверена SHA-256 модели. Чтение файла занимает время и нагружает диск.","The model SHA-256 will be checked now. Reading the file takes time and loads the disk."),"BasaltTray"); string hash; using(var fs=File.OpenRead(full)) using(var sha=SHA256.Create()) hash=BitConverter.ToString(sha.ComputeHash(fs)).Replace("-","").ToLowerInvariant(); MessageBox.Show(String.Equals(hash,expected,StringComparison.OrdinalIgnoreCase)?L("Локальный файл совпадает с текущим официальным файлом на Hugging Face.","The local file matches the current official file on Hugging Face."):L("Файл отличается от текущего официального файла. Это может быть обновление или повреждение; автоматически ничего не заменено.","The file differs from the current official file. It may be an update or corruption; nothing was replaced."),"BasaltTray");
  } catch(Exception e) { ShowError(e); } }); }
 static JavaScriptSerializer Serializer() { var s=new JavaScriptSerializer(); s.MaxJsonLength=1024*1024; return s; }
 static Dictionary<string,object> ReadConfig() { var x=Serializer().DeserializeObject(File.ReadAllText(Config,Encoding.UTF8)) as Dictionary<string,object>; if(x==null) throw new Exception(L("Некорректная конфигурация.","Invalid configuration.")); return x; }
 static Dictionary<string,object> OneModel(Dictionary<string,object> x) { var a=x.ContainsKey("models")?x["models"] as object[]:null; if(a==null || a.Length!=1 || !(a[0] is Dictionary<string,object>)) throw new Exception(L("Поддерживается конфигурация с одной моделью.","Only a configuration with one model is supported.")); return (Dictionary<string,object>)a[0]; }
 static string CurrentAlias() { var m=OneModel(ReadConfig()); return m.ContainsKey("alias")?Convert.ToString(m["alias"]):Path.GetFileName(Convert.ToString(m["model"])); }
 static void WriteConfig(Dictionary<string,object> obj) { var backup=Config+".backup-"+DateTime.Now.ToString("yyyyMMdd-HHmmssfff"); File.Copy(Config,backup,false); var tmp=Config+".basalttray.tmp"; if(File.Exists(tmp)) throw new Exception(L("Временный файл уже существует: ","A temporary file already exists: ")+tmp); File.WriteAllText(tmp,Serializer().Serialize(obj),new UTF8Encoding(false)); File.Replace(tmp,Config,null); }
 static void SelectModel() { try { var obj=ReadConfig(); var current=OneModel(obj); using(var d=new OpenFileDialog()) { d.Filter="Basalt models (*.basalt)|*.basalt"; d.InitialDirectory=Directory.Exists(Path.Combine(Root,"models"))?Path.Combine(Root,"models"):Root; if(d.ShowDialog()!=DialogResult.OK) return;
   var profilesDir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"BasaltTray"); Directory.CreateDirectory(profilesDir); var profilesPath=Path.Combine(profilesDir,"model-profiles.json"); var profiles=File.Exists(profilesPath)?Serializer().DeserializeObject(File.ReadAllText(profilesPath,Encoding.UTF8)) as Dictionary<string,object>:new Dictionary<string,object>(); if(profiles==null) throw new Exception(L("Не удалось прочитать профили моделей.","Could not read model profiles."));
   var previous=Convert.ToString(current["model"]); var full=Path.GetFullPath(Path.IsPathRooted(previous)?previous:Path.Combine(Root,previous)); profiles[full]=current;
   Dictionary<string,object> chosen; if(profiles.ContainsKey(d.FileName)) chosen=profiles[d.FileName] as Dictionary<string,object>; else { chosen=new Dictionary<string,object>(); chosen["model"]=d.FileName; chosen["alias"]=Path.GetFileNameWithoutExtension(d.FileName); chosen["gpu"]=0; chosen["kv"]="int8"; chosen["max-context"]=131072; chosen["vision"]="off"; }
   if(chosen==null) throw new Exception(L("Повреждён профиль модели.","The model profile is damaged.")); chosen["model"]=d.FileName; obj["models"]=new object[]{chosen}; File.WriteAllText(profilesPath,Serializer().Serialize(profiles),new UTF8Encoding(false)); WriteConfig(obj); MessageBox.Show(L("Выбрана модель: ","Model selected: ")+Convert.ToString(chosen["alias"])+L("\nПерезапустите Basalt, чтобы применить выбор. Файл модели не копируется.","\nRestart Basalt to apply. The model file is not copied."),"BasaltTray");
  } } catch(Exception e) { ShowError(e); } }
 static void ControlModel(string action) { ThreadPool.QueueUserWorkItem(delegate { try { var req=(HttpWebRequest)WebRequest.Create(url+"v1/"+action); req.Proxy=null; req.Method="POST"; req.ContentType="application/json"; req.Timeout=60000; req.ReadWriteTimeout=60000; byte[] b=Encoding.UTF8.GetBytes("{}"); req.ContentLength=b.Length; using(var st=req.GetRequestStream()) st.Write(b,0,b.Length); string reply; using(var resp=(HttpWebResponse)req.GetResponse()) using(var sr=new StreamReader(resp.GetResponseStream())) reply=sr.ReadToEnd(); MessageBox.Show(L("Ответ Basalt: ","Basalt replied: ")+reply,"BasaltTray"); } catch(WebException e) { string detail=e.Message; if(e.Response!=null) using(var sr=new StreamReader(e.Response.GetResponseStream())) detail=sr.ReadToEnd(); MessageBox.Show(detail,"BasaltTray",MessageBoxButtons.OK,MessageBoxIcon.Warning); } catch(Exception e) { ShowError(e); } }); }
 static void SetLogin(bool enabled) {
  if (!enabled) { if(File.Exists(Shortcut)) File.Delete(Shortcut); return; }
  var t=Type.GetTypeFromProgID("WScript.Shell"); if(t==null) throw new Exception(L("Не удалось создать ярлык автозапуска.","Could not create the startup shortcut."));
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
   if (obj==null || !obj.ContainsKey("models")) throw new Exception(L("Не найдены модели в конфигурации.","No models found in the configuration."));
   var models=obj["models"] as object[]; if(models==null || models.Length!=1) throw new Exception(L("Редактор поддерживает конфигурацию ровно с одной моделью.","The editor supports a configuration with exactly one model."));
   var model=models[0] as Dictionary<string,object>; if(model==null) throw new Exception(L("Не удалось прочитать модель.","Could not read the model."));
   using(var f=new Form()) {
    f.Text=L("BasaltTray — настройки модели","BasaltTray — model settings"); f.StartPosition=FormStartPosition.CenterScreen; f.FormBorderStyle=FormBorderStyle.FixedDialog; f.MaximizeBox=false; f.MinimizeBox=false; f.ClientSize=new Size(500,340);
    var title=new Label {Text=L("Модель: ","Model: ")+(model.ContainsKey("alias")?Convert.ToString(model["alias"]):L("модель 1","model 1")),Left=18,Top=15,Width=460}; f.Controls.Add(title);
    f.Controls.Add(new Label {Text=L("Максимальный контекст:","Maximum context:"),Left=18,Top=50,Width=200});
    var ctx=new NumericUpDown {Left=235,Top=47,Width=220,Minimum=1024,Maximum=1048576,Increment=1024,ThousandsSeparator=true}; ctx.Value=model.ContainsKey("max-context")?Convert.ToDecimal(model["max-context"]):131072; f.Controls.Add(ctx);
    f.Controls.Add(new Label {Text=L("KV-кеш:","KV cache:"),Left=18,Top=86,Width=200});
    var kv=new ComboBox {Left=235,Top=83,Width=220,DropDownStyle=ComboBoxStyle.DropDownList}; kv.Items.AddRange(new object[]{"int8","fp16","nvfp4","q4_0","k8v4","k8v5"}); var current=model.ContainsKey("kv")?Convert.ToString(model["kv"]):"fp16"; if(!kv.Items.Contains(current)) kv.Items.Add(current); kv.SelectedItem=current; f.Controls.Add(kv);
    f.Controls.Add(new Label {Text=L("Обработка изображений:","Image processing:"),Left=18,Top=122,Width=200});
    var vision=new ComboBox {Left=235,Top=119,Width=220,DropDownStyle=ComboBoxStyle.DropDownList}; vision.Items.AddRange(new object[]{"off","dynamic","cpu","0"}); var vm=model.ContainsKey("vision")?Convert.ToString(model["vision"]):"off"; if(!vision.Items.Contains(vm)) vision.Items.Add(vm); vision.SelectedItem=vm; f.Controls.Add(vision);
    var server=obj.ContainsKey("server")?obj["server"] as Dictionary<string,object>:new Dictionary<string,object>(); if(server==null) throw new Exception(L("Некорректный раздел server.","Invalid server section."));
    var lazy=new CheckBox {Text=L("Загружать модель при первом запросе","Load the model on the first request"),Left=18,Top=159,Width=440,Checked=server.ContainsKey("lazy") && Convert.ToBoolean(server["lazy"])}; f.Controls.Add(lazy);
    f.Controls.Add(new Label {Text=L("Выгружать после простоя, сек. (0 — выкл.):","Unload after idle, sec. (0 = off):"),Left=18,Top=199,Width=300});
    var idle=new NumericUpDown {Left=340,Top=196,Width=115,Minimum=0,Maximum=604800,Increment=60}; idle.Value=model.ContainsKey("idle-unload")?Convert.ToDecimal(model["idle-unload"]):0; f.Controls.Add(idle);
    f.Controls.Add(new Label {Text=L("Изменения вступят в силу после перезапуска Basalt.","Changes take effect after restarting Basalt."),Left=18,Top=237,Width=460});
    var save=new Button {Text=L("Сохранить","Save"),Left=278,Top=285,Width=86}; var cancel=new Button {Text=L("Отмена","Cancel"),Left=370,Top=285,Width=86,DialogResult=DialogResult.Cancel}; f.Controls.Add(save); f.Controls.Add(cancel); f.CancelButton=cancel;
    save.Click += delegate { try { var chosen=kv.SelectedItem.ToString(); if(chosen!="int8" && chosen!="fp16" && chosen!=current && MessageBox.Show(L("Выбранный формат хранит часть KV-кеша с точностью ниже 8 бит. Продолжить?","The selected format stores part of the KV cache below 8-bit precision. Continue?"), "BasaltTray", MessageBoxButtons.YesNo, MessageBoxIcon.Information)!=DialogResult.Yes) return; model["max-context"]=(int)ctx.Value; model["kv"]=chosen; model["vision"]=vision.SelectedItem.ToString();
      server["lazy"]=lazy.Checked; obj["server"]=server; if(idle.Value==0) model.Remove("idle-unload"); else model["idle-unload"]=(int)idle.Value;
      var backup=Config+".backup-"+DateTime.Now.ToString("yyyyMMdd-HHmmssfff"); File.Copy(Config,backup,false);
      var tmp=Config+".basalttray.tmp"; if(File.Exists(tmp)) throw new Exception(L("Временный файл уже существует: ","A temporary file already exists: ")+tmp); File.WriteAllText(tmp,ser.Serialize(obj),new UTF8Encoding(false)); File.Replace(tmp,Config,null);
      MessageBox.Show(L("Настройки сохранены. Перезапустите Basalt, чтобы применить изменения.\nРезервная копия: ","Settings saved. Restart Basalt to apply the changes.\nBackup: ")+backup,"BasaltTray"); f.Close();
     } catch(Exception e) { ShowError(e); } };
    f.ShowDialog();
   }
  } catch(Exception e) { ShowError(e); }
 }
 static bool Alive() { try { return owned!=null && !owned.HasExited; } catch { return false; } }
 static void Start() {
  if (Alive()) return;
  if (!File.Exists(Exe) || !File.Exists(Config)) { MessageBox.Show(L("Не найден basalt.exe или конфигурация в C:\\Basalt.","basalt.exe or the configuration was not found in C:\\Basalt.")); return; }
  if (serverOnline) { MessageBox.Show(L("Сервер уже доступен. Вторая копия не запускается.","The server is already available. A second copy is not started.")); return; }
  try { var probe=new System.Net.Sockets.TcpListener(IPAddress.Loopback,8080); probe.ExclusiveAddressUse=true; probe.Start(); probe.Stop(); } catch { MessageBox.Show(L("Порт 8080 уже занят. Basalt не запущен повторно.","Port 8080 is already in use. Basalt was not started again."),"BasaltTray"); return; }
  try { var info=new ProcessStartInfo(Exe, "serve --config \""+Config+"\""); info.WorkingDirectory=Root; info.UseShellExecute=false; info.CreateNoWindow=true; owned=Process.Start(info); status.Text=L("Запускается; проверка...","Starting; checking..."); stop.Enabled=true; Check(); } catch(Exception e) { ShowError(e); }
 }
 static void Stop() { if (!Alive()) { MessageBox.Show(L("BasaltTray может остановить только процесс, который запустил сам в этом сеансе.","BasaltTray can only stop a process it started in this session.")); return; }
  try { var p=new ProcessStartInfo("taskkill.exe", "/PID " + owned.Id + " /T /F"); p.UseShellExecute=false; p.CreateNoWindow=true; Process.Start(p); owned=null; status.Text=L("Остановка...","Stopping..."); } catch(Exception e) { ShowError(e); }
 }
 static void Check() { if (Interlocked.Exchange(ref checking,1)!=0) return; ThreadPool.QueueUserWorkItem(delegate {
  bool online=false; string state=L("Модель: состояние неизвестно","Model: state unknown"); try { var req=(HttpWebRequest)WebRequest.Create(url+"health"); req.Proxy=null; req.Timeout=1500; using (var resp=(HttpWebResponse)req.GetResponse()) online=resp.StatusCode==HttpStatusCode.OK; } catch {}
  if(online) try { var req=(HttpWebRequest)WebRequest.Create(url+"v1/models"); req.Proxy=null; req.Timeout=1500; using(var resp=req.GetResponse()) using(var sr=new StreamReader(resp.GetResponseStream())) { var data=Serializer().DeserializeObject(sr.ReadToEnd()) as Dictionary<string,object>; var rows=data["data"] as object[]; if(rows!=null && rows.Length>0) { var row=rows[0] as Dictionary<string,object>; var st=row["status"] as Dictionary<string,object>; state=L("Модель: ","Model: ")+Convert.ToString(row["id"])+" — "+(st!=null && st.ContainsKey("value")?Convert.ToString(st["value"]):L("состояние неизвестно","state unknown")); } } } catch {}
  string display=state; try { if (menuControl()!=null && !menuControl().IsDisposed) menuControl().BeginInvoke((MethodInvoker)delegate { serverOnline=online; status.Text=online?L("Сервер доступен","Server is available"):L("Сервер не отвечает","Server is not responding"); modelStatus.Text=display; start.Enabled=!online && !Alive(); stop.Enabled=Alive(); icon.Text=online?L("BasaltTray: сервер доступен","BasaltTray: server available"):L("BasaltTray: сервер не отвечает","BasaltTray: server not responding"); if(autoPending) { autoPending=false; if(!online) Start(); } }); } catch {} finally { Interlocked.Exchange(ref checking,0); }
 }); }
 static Control menuControl() { return icon==null?null:icon.ContextMenuStrip; }
}

