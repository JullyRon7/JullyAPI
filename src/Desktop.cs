using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms=System.Windows.Forms;
using System.Diagnostics;

partial class Desktop:Window {
 const string TitleText="JullyApi",run=@"Software\Microsoft\Windows\CurrentVersion\Run";
 static readonly string[] pages=["Главная","Аккаунты","Модели","API-шлюз","Статистика","Журнал ошибок","Настройки","Лимиты","Токены"];
 static readonly string[] icons=["\uE80F","\uE716","\uE8B1","\uE968","\uE9D9","\uE7BA","\uE713","\uE9D2","\uE9F9"];
 const string purple="#007AFF",blue="#A2EAFF",muted="#C4BFDC",green="#7CECD2",white="#FDFBFF";
 static Brush B(string hex)=>(Brush)new BrushConverter().ConvertFromString(hex)!;
 readonly Config cfg;
 internal readonly Gateway api;
 readonly StackPanel nav=new(),body=new();
 readonly ScrollViewer scroll=new(){HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
 readonly TextBlock notice=T("",14,green),state=T("",14,green);
 readonly Forms.NotifyIcon tray=new();
 int page;
 bool busy,exit;
 readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromSeconds(2)};
 Action? refresh;
 [System.Runtime.InteropServices.DllImport("user32.dll")]
 static extern bool AllowSetForegroundWindow(int processId);
 internal static void Wake(EventWaitHandle signal,bool silent){
  if(silent)return;
  using var self=Process.GetCurrentProcess();
  foreach(var other in Process.GetProcessesByName(self.ProcessName)){
   using(other){
    try{
     if(other.Id!=self.Id&&other.SessionId==self.SessionId&&string.Equals(other.MainModule?.FileName,Environment.ProcessPath,StringComparison.OrdinalIgnoreCase))
      AllowSetForegroundWindow(other.Id);
    }catch(Exception e) when(e is InvalidOperationException or System.ComponentModel.Win32Exception){}
   }
  }
  signal.Set();
 }
 internal RegisteredWaitHandle Listen(EventWaitHandle signal)=>
  ThreadPool.RegisterWaitForSingleObject(signal,(_,_)=>{
   if(!Dispatcher.HasShutdownStarted)Dispatcher.InvokeAsync(Restore);
  },null,Timeout.Infinite,false);
 [STAThread] public static void Main(string[] args){
  using var signal=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\JullyApi.ShowWindow");
  using var mutex=new Mutex(true,@"Local\FlectenGatewayDesktop",out bool first);
  if(!first){Wake(signal,args.Contains("--tray"));return;}
  var app=new Application();
  app.Resources.MergedDictionaries.Add(new ResourceDictionary{Source=new Uri("pack://application:,,,/Theme.xaml")});
  try{
   var cfg=Config.Load();cfg.Save();
   var w=new Desktop(cfg);app.MainWindow=w;
   var listener=w.Listen(signal);
   app.Exit+=(_,_)=>listener.Unregister(null);
   if(!args.Contains("--tray"))w.Show();
   app.Dispatcher.InvokeAsync(async ()=>{if(cfg.Auto)await w.Switch();});
   app.Run();
  }catch(Exception e){MessageBox.Show("Не удалось открыть приложение. Проверьте доступ к локальным данным.\n"+e.GetType().Name+" "+e.Message,TitleText);}
 }
 static TextBlock T(string s,double size=14,string color=white,bool bold=false)=>new(){Text=s,FontSize=size,Foreground=B(color),TextWrapping=TextWrapping.Wrap,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,VerticalAlignment=VerticalAlignment.Center};
 static Button Btn(string s,Action click,bool accent=false){
  var b=new Button{Content=s,Margin=new(0,4,9,4),Background=accent?Glass.Fade(5,"#F59ED9","#C3B5FF","#78E9FC"):B("#24E2DCFF"),Foreground=B(accent?"#221937":s=="Удалить"?danger:white)};
  b.Click+=(_,_)=>click();return b;
 }
 static WrapPanel Row(params UIElement[] items){var p=new WrapPanel();foreach(var i in items)p.Children.Add(i);return p;}
 static StackPanel Stack(params UIElement[] items){var p=new StackPanel();foreach(var i in items)p.Children.Add(i);return p;}
 static Border Card(params UIElement[] items)=>new Glass{Child=Stack(items),CornerRadius=new(21),Padding=new(22,18,22,18),Margin=new(0,0,0,15)};
 static TextBlock H(string s)=>new(){Text=s,FontWeight=FontWeights.SemiBold,FontSize=18,Margin=new(0,0,0,8),TextWrapping=TextWrapping.Wrap};
 static TextBlock Hint(string s){var t=T(s,14,muted);t.Margin=new(0,3,0,9);return t;}
 static ComboBox Select(IEnumerable<string> values,string selected){
  var b=new ComboBox{ItemsSource=values.ToArray(),SelectedItem=selected};
  if(b.SelectedIndex<0)b.SelectedIndex=0;
  return b;
 }
 void Copy(string s){try{Clipboard.SetText(s);notice.Text="Скопировано в буфер обмена";}catch{notice.Text="Буфер обмена занят";}}
 void Change(Action fn){lock(cfg){fn();cfg.Save();}ShowPage(page);notice.Text="Сохранено";}
 bool Confirm(string s)=>MessageBox.Show(this,s,TitleText,MessageBoxButton.YesNo,MessageBoxImage.Question)==MessageBoxResult.Yes;
 void Restore(){
  if(!IsVisible)Show();
  if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;
  Activate();
 }
 public Desktop(Config config){
  cfg=config;api=new(cfg);
  SourceInitialized+=(_,_)=>{int v=1;DwmSetWindowAttribute(new System.Windows.Interop.WindowInteropHelper(this).Handle,20,ref v,4);};
  api.Alert+=message=>Dispatcher.InvokeAsync(()=>{if(tray.Visible){tray.ShowBalloonTip(7500,"Лимиты JullyApi",message,Forms.ToolTipIcon.Warning);notice.Text=message;}});
  tray.BalloonTipClicked+=(_,_)=>Dispatcher.InvokeAsync(()=>{Restore();ShowPage(7);});
  Title=TitleText;Width=1140;Height=835;MinWidth=1020;MinHeight=640;WindowStartupLocation=WindowStartupLocation.CenterScreen;
  FontFamily=new FontFamily("Segoe UI Variable Text, Segoe UI");FontSize=15;Background=B("#000000");Foreground=B(white);
  var root=new DockPanel{Background=Optics.Background};Content=root;
  var side=new DockPanel{Width=217};root.Children.Add(new Glass{Tint=3,CornerRadius=new(22),Child=side,Margin=new(12,12,0,12)});
  var logo=new Image{Width=44,Height=44,Source=new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/brand.png"))};
  var brand=Row(logo,Stack(T("  JullyApi",22,white,true),T("    API Gateway",13,muted)));brand.Margin=new(20,25,0,29);DockPanel.SetDock(brand,Dock.Top);side.Children.Add(brand);
  var bottom=Stack(state,Space(4),T("Версия 1.5.1",13,muted));bottom.Margin=new(26,12,10,20);DockPanel.SetDock(bottom,Dock.Bottom);side.Children.Add(bottom);
  nav.Margin=new(11,0,11,0);side.Children.Add(nav);
  var main=new DockPanel{Margin=new(28,21,18,8)};root.Children.Add(main);
  notice.Margin=new(0,6,0,0);DockPanel.SetDock(notice,Dock.Bottom);main.Children.Add(notice);
  main.Children.Add(scroll);body.MaxWidth=1050;body.Margin=new(0,0,10,0);scroll.Content=body;
  scroll.ScrollChanged+=(_,_)=>{foreach(var glass in body.Children.OfType<Glass>())glass.UpdateLens();if(page==0&&body.Children.OfType<Grid>().LastOrDefault() is Grid cols)foreach(var column in cols.Children.OfType<StackPanel>())foreach(var pane in column.Children.OfType<Glass>())pane.UpdateLens();};
  tray.Icon=System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!);tray.Text=TitleText;tray.Visible=true;
  tray.DoubleClick+=(_,_)=>Restore();
  var menu=new Forms.ContextMenuStrip();
  menu.Items.Add("Открыть",null,(_,_)=>Restore());
  menu.Items.Add("Лимиты",null,(_,_)=>{Restore();ShowPage(7);});
  menu.Items.Add("Запустить / остановить",null,async (_,_)=>await Switch());
  menu.Items.Add("Выход",null,(_,_)=>{exit=true;Close();});tray.ContextMenuStrip=menu;
  ShowInTaskbar=true;
  Closing+=(_,e)=>{if(!exit&&cfg.Tray){e.Cancel=true;Hide();return;}tray.Dispose();};
  Closed+=(_,_)=>{timer.Stop();Task.Run(api.Stop).Wait(3500);Application.Current.Shutdown();};
  timer.Tick+=(_,_)=>Tick();timer.Start();ShowPage(0);
 }
 async Task Switch(){
  if(busy)return;busy=true;string msg="";
  try{if(api.App==null)await api.Start();else await api.Stop();}
  catch{msg="Не удалось переключить шлюз. Проверьте, свободен ли порт 8787.";Restore();}
  busy=false;ShowPage(page);notice.Text=msg;
 }
 internal void ShowPage(int index){
  refresh=null;page=index;notice.Text="";body.Children.Clear();nav.Children.Clear();scroll.ScrollToTop();
  var on=api.App!=null;
  state.Text=on?"●   Шлюз работает":"○   Шлюз остановлен";state.Foreground=B(on?green:muted);
  foreach(int i in new[]{0,7,8,1,2,3,4,5,6}){
   if(i==1||i==4||i==6)nav.Children.Add(Space(12));
   int j=i;var b=Btn("",()=>ShowPage(j));b.HorizontalContentAlignment=HorizontalAlignment.Left;b.Margin=new(0,1,0,1);b.Padding=new(10,8,6,8);
   b.Background=i==index?Glass.Fade(12,"#555B79B8","#424E467E","#1A928CD2"):Brushes.Transparent;
   var glyph=Glyph(icons[i],i==index?blue:muted,17);glyph.Width=33;
   b.Padding=new(14,10,5,10);b.Content=Row(glyph,T(pages[i],15,i==index?white:muted,i==index));nav.Children.Add(b);  }
  var header=new DockPanel{Margin=new(1,0,0,18)};
  var toggle=new CheckBox{Content=on?"Шлюз работает":"Запустить шлюз",IsChecked=on,Foreground=B(on?white:muted),VerticalAlignment=VerticalAlignment.Center};
  toggle.Click+=async (_,_)=>await Switch();
  DockPanel.SetDock(toggle,Dock.Right);header.Children.Add(toggle);
  var title=T(pages[index],30,white,true);title.FontWeight=FontWeights.Bold;header.Children.Add(title);body.Children.Add(header);  switch(index){
   case 0:Home();break;
   case 7:Limits();break;
   case 8:TokenPage();break;
   case 1:
    body.Children.Add(Card(H("ChatGPT   ·   Подписка"),Hint("Войдите в браузере для каждого аккаунта. Для этих подключений выберите OpenAI Responses в Flecten."),
      login==null ? Row(Btn("Продолжить с ChatGPT",async ()=>await SignIn(),true)) : Row(Btn("Отменить вход",()=>login?.Cancel()))));
    body.Children.Add(Row(Btn("＋  Добавить аккаунт",Add)));
    body.Children.Add(Hint("Активный аккаунт принимает запросы по прямому ID модели и загрузки файлов."));
    foreach(var a in cfg.Accounts){
     var check=Hint(a.Check);var limits=Hint(a.Plan!=null?"Остаток подписки — в разделе «Лимиты»":a.Limits==""?"Лимиты пока неизвестны":a.Limits);
     var test=Btn("Проверить",()=>{});
     test.Click+=async (_,_)=>{test.IsEnabled=false;check.Text="Проверяем /models…";await api.Probe(a);check.Text=a.Check;limits.Text=a.Plan!=null?"Остаток подписки — в разделе «Лимиты»":a.Limits==""?"Сервер не сообщил лимиты":a.Limits;test.IsEnabled=true;cfg.Save();};
     var actions=Row(test,Btn("Выбрать",async ()=>{Change(()=>cfg.Active=a.Name);if(a.Plan!=null){await api.Probe(a);cfg.Save();if(page==1)ShowPage(1);}}),Btn("Список моделей",()=>Catalog(a)),Btn("Удалить",()=>Remove(a)));
     if(a.Plan!=null){
      actions.Children.Add(Btn("Лимиты",()=>ShowPage(7)));actions.Children.Add(Btn("Войти снова",async ()=>await SignIn(a)));
      if(a.Plan.Access!="")actions.Children.Add(Btn("Выйти",async ()=>await Disconnect(a,false)));
     }
     body.Children.Add(Card(H(a.Name+(cfg.Active==a.Name?"    ·    Активен":"")),T(a.Plan==null?a.Url:a.Plan.Email+"    ·    ChatGPT / Responses",14,muted),check,limits,actions));
    }break;
   case 2:
    if(cfg.Accounts.Count==0){body.Children.Add(Card(H("Сначала подключите провайдера"),Row(Btn("Добавить аккаунт",Add,true))));break;}
    body.Children.Add(Hint("∞ Persistent работает с GPT-6.3 Astra через OpenAI Responses. До 24 часов на задачу, возможен повышенный расход. Доступ зависит от аккаунта."));
    var talk=Editor("Talker","flecten-talker",cfg.Talker);var work=Editor("Worker","flecten-worker",cfg.Worker);
    body.Children.Add(Row(Btn("Сохранить модели",()=>{var x=talk();var y=work();if(x.Model==""||y.Model==""){notice.Text="Укажите обе модели";return;}
     if(new[]{x,y}.Any(r=>r.Effort=="persistent"&&r.Model!=Astra.Id)){notice.Text="Для ∞ Persistent укажите ID gpt-6.3-astra.";return;}
     Change(()=>{cfg.Talker=x;cfg.Worker=y;});},true)));
    if(Astra.Available(cfg.Accounts.ToArray(),cfg.Worker))body.Children.Add(Hint("Для отдельной задачи в Flecten выберите jully-astra-persistent или jully-astra-max. Оба используют аккаунт Worker."));
    break;
   case 3:
    body.Children.Add(Card(H("Подключение Flecten"),Hint("Добавьте свой сервер с протоколом OpenAI Chat или OpenAI Responses."),T(Gateway.Url,18),Row(Btn("Копировать адрес",()=>Copy(Gateway.Url)),Btn("Копировать ключ",()=>Copy(cfg.Secret),true)),Hint("Ключ хранится в зашифрованном виде. После замены обновите его в Flecten."),Row(Btn("Заменить ключ",()=>{if(Confirm("Отключить старый ключ?"))Change(()=>cfg.Secret=Config.Generate());}))));
    body.Children.Add(Card(H("Имена моделей"),Row(Btn("Копировать flecten-talker",()=>Copy("flecten-talker")),Btn("Копировать flecten-worker",()=>Copy("flecten-worker"))),Hint("Имена появятся в /models после сохранения ролей.")));
    if(Astra.Available(cfg.Accounts.ToArray(),cfg.Worker))
     body.Children.Add(Card(H("GPT-6.3 Astra · аккаунт Worker"),Hint("Выберите OpenAI Responses. Нажмите на имя, чтобы скопировать его в Flecten."),Row(Btn(Astra.Persistent,()=>Copy(Astra.Persistent)),Btn(Astra.Max,()=>Copy(Astra.Max)))));
    body.Children.Add(Card(H("Поддерживаемые запросы"),T("GET    /v1/models\nPOST  /v1/chat/completions\nPOST  /v1/responses\nPOST  /v1/files",15,muted)));break;
   case 4:case 5:
    var panel=new StackPanel();body.Children.Add(panel);long prev=-1;
    refresh=()=>{lock(api.History){
     if(prev==api.Total)return;prev=api.Total;panel.Children.Clear();
     panel.Children.Add(Hint($"За сеанс: {api.Total}   ·   Ошибок: {api.Failed}   ·   История последних 500 запросов"));
     var rows=api.History.Where(r=>index==4||r.Status>=400).ToList();
     if(rows.Count==0)panel.Children.Add(Card(H(index==4?"Запросов пока нет":"Ошибок пока нет")));
     foreach(var r in rows)panel.Children.Add(Card(T($"{r.Time:HH:mm:ss}     {r.Status}     {r.Path}     {r.Ms} мс",15,r.Status>=400?"#FF9B9B":green,true),T($"{r.Account}   ·   {r.Model}   {r.Detail}",14,muted)));
    }};refresh();break;
   case 6:
    Preferences();
    body.Children.Add(Card(H("Лимиты ChatGPT"),Flag("Проверять лимиты в Codex каждые 3 минуты",cfg.Poll,v=>{cfg.Poll=v;nextCheck=DateTime.Now;}),Flag("Предупреждать при остатке 20%, 10% и ошибке 429",cfg.Alerts,v=>cfg.Alerts=v),Hint("Шлюз читает лимиты текущего аккаунта через установленный Codex без генерации текста. Уведомления появляются в системном трее.")));
    using(var key=Registry.CurrentUser.CreateSubKey(run)){
     body.Children.Add(Card(H("Запуск и системный трей"),Flag("Запускать вместе с Windows в трее",key.GetValue("JullyApi")!=null,v=>{using var k=Registry.CurrentUser.CreateSubKey(run);if(v)k.SetValue("JullyApi","\""+Environment.ProcessPath+"\" --tray");else k.DeleteValue("JullyApi",false);}),Flag("Запускать шлюз при открытии приложения",cfg.Auto,v=>cfg.Auto=v),Flag("Скрывать в трей при нажатии на крестик",cfg.Tray,v=>cfg.Tray=v),Hint("При сворачивании окно остаётся на панели задач. Для выхода используйте меню в трее.")));
    }
    body.Children.Add(Card(H("Данные и безопасность"),Hint("Ключи и настройки защищены Windows DPAPI для текущего пользователя. Журнал — до выхода, дневные итоги токенов — на диске. Содержимое запросов не записывается."),T(TitleText+"   ·   1.5.1",14,muted)));break;
  }
 }
 TextBlock Summary(string label,Route r)=>Hint(label+"      "+(r.Model==""?"Не настроено":r.Account+"   /   "+r.Model));
 CheckBox Flag(string s,bool value,Action<bool> apply){
  var b=new CheckBox{Content=s,IsChecked=value,Foreground=B(white),Margin=new(0,9,0,9)};
  b.Click+=(_,_)=>Change(()=>apply(b.IsChecked==true));return b;
 }
 void Catalog(Account a){
  ShowPage(1);body.Children.Clear();
  var input=new TextBox();var result=T("",14,muted);
  void Filter()=>result.Text=a.Models.Length==0?"Проверьте подключение или введите ID вручную в разделе «Модели».":string.Join("\n",a.Models.Where(m=>m.Contains(input.Text,StringComparison.OrdinalIgnoreCase)));
  input.TextChanged+=(_,_)=>Filter();Filter();
  body.Children.Add(Card(Row(Btn("←  К аккаунтам",()=>ShowPage(1))),H(a.Name),T("Поиск по ID"),input,result));
 }
 CancellationTokenSource? login;
 async Task SignIn(Account? existing=null){
  if(login!=null)return;
  using var timer=new CancellationTokenSource(TimeSpan.FromMinutes(5));
  login=timer;ShowPage(1);notice.Text="Завершите вход в браузере…";
  string message="";
  try{
   var original=existing?.Plan;
   var plan=await ChatGPT.Login(cfg.Host,original,timer.Token);
   Account a;
   if(existing!=null)await existing.Gate.WaitAsync(timer.Token);
   try{
   lock(cfg){
    if(existing!=null&&(!cfg.Accounts.Contains(existing)||existing.Plan?.Client!=original?.Client||(original?.Access!=""&&existing.Plan?.Access=="")))throw new LoginError("Аккаунт изменился. Повторите вход.");
    if(existing==null&&cfg.Accounts.Any(x=>x.Plan?.Client==plan.Client))throw new LoginError("Регистрация уже сохранена. Используйте «Войти снова».");
    int number=1;
    while(cfg.Accounts.Any(x=>x.Name.Equals("ChatGPT "+number,StringComparison.OrdinalIgnoreCase)))number++;
    a=existing??new Account("ChatGPT "+number,ChatGPT.Api,"");
    a.Plan=plan;
    if(existing==null)cfg.Accounts.Add(a);
    if(cfg.Accounts.Count==1)cfg.Active=a.Name;
    cfg.Save();
   }
   }finally{existing?.Gate.Release();}
   await api.Probe(a);cfg.Save();nextCheck=DateTime.Now;message=a.Name+" подключён. "+a.Check;
  }catch(LoginError e){message=e.Message;}
  catch(OperationCanceledException){message="Вход отменён или время истекло.";}
  catch{message="Не удалось завершить вход. Проверьте доступ к OpenAI и разрешения плана.";}
  finally{login=null;ShowPage(1);notice.Text=message;}
 }
 async Task Disconnect(Account a,bool remove){
  if(login!=null){notice.Text="Завершите или отмените вход перед отключением.";return;}
  try{await ChatGPT.Logout(cfg,a);}
  catch{if(!remove||!Confirm("Не удалось отозвать доступ у OpenAI. Удалить только локальные данные?")){notice.Text="Не удалось отозвать сессию. Проверьте подключение.";return;}}
  if(remove)DeleteLocal(a);else ShowPage(1);
 }
 void Remove(Account a){
  if(!Confirm("Удалить "+a.Name+" и связанные настройки ролей?"))return;
  if(a.Plan!=null){_=Disconnect(a,true);return;}
  DeleteLocal(a);
 }
 void DeleteLocal(Account a){
  Change(()=>{cfg.Accounts.Remove(a);if(cfg.Active==a.Name)cfg.Active="";if(cfg.Talker.Account==a.Name)cfg.Talker=new();if(cfg.Worker.Account==a.Name)cfg.Worker=new();});
 }
 void Add(){
  ShowPage(1);body.Children.Clear();
  var provider=Select(["OpenAI","OpenRouter","Ollama","LM Studio","Другой совместимый сервер"],"OpenAI");
  var name=new TextBox{Text="OpenAI"};var url=new TextBox{Text="https://api.openai.com/v1",IsReadOnly=true};var key=new PasswordBox();
  provider.SelectionChanged+=(_,_)=>{key.Clear();name.Text=(string)provider.SelectedItem;url.IsReadOnly=provider.SelectedIndex<2;url.Text=provider.SelectedIndex switch{0=>"https://api.openai.com/v1",1=>"https://openrouter.ai/api/v1",2=>"http://127.0.0.1:11434/v1",3=>"http://127.0.0.1:1234/v1",_=>""};};
  void Save(){
   var a=new Account(name.Text.Trim(),url.Text.Trim().TrimEnd('/'),key.Password.Trim());
   if(a.Name==""||cfg.Accounts.Any(x=>x.Name.Equals(a.Name,StringComparison.OrdinalIgnoreCase))){notice.Text="Укажите уникальное имя";return;}
   if(!Account.Valid(a.Url)){notice.Text="Нужен HTTPS или локальный HTTP без параметров";return;}
   if((a.Key==""&&!new Uri(a.Url).IsLoopback)||a.Key.Any(char.IsWhiteSpace)){notice.Text="Проверьте API-ключ";return;}
   Change(()=>{cfg.Accounts.Add(a);if(cfg.Active=="" && cfg.Accounts.Count==1)cfg.Active=a.Name;});
  }
  body.Children.Add(Card(H("Новый аккаунт"),T("Провайдер"),provider,T("Имя аккаунта"),name,T("Базовый адрес API"),url,T("API-ключ"),key,Hint("Для локального сервера ключ можно оставить пустым. Вводите ключ только для доверенного адреса. Для подписки ChatGPT используйте отдельную кнопку входа в разделе «Аккаунты»."),Row(Btn("Сохранить",Save,true),Btn("Отмена",()=>ShowPage(1)))));
 }
 Func<Route> Editor(string label,string id,Route r){
  var acc=Select(cfg.Accounts.Select(x=>x.Name),r.Account==""?cfg.Active:r.Account);
  string[] levels=["","none","minimal","low","medium","high","xhigh","max","persistent"];
  string[] names=["Из запроса","Отключено","Минимальный","Низкий","Средний","Высокий","Очень высокий","Максимальный (Max)","∞ Persistent · до 24 ч"];
  var effort=Select(names,names[Math.Max(0,Array.IndexOf(levels,r.Effort))]);
  var model=new TextBox{Text=r.Model};
  var pick=Select([],"");
  string[] slugs=[];
  void Fill(){var a=cfg.Accounts.First(x=>x.Name==(string)acc.SelectedItem);slugs=a.Models;pick.ItemsSource=new[]{"Выбрать из списка ("+slugs.Length+")"}.Concat(slugs.Select(s=>a.Labels.GetValueOrDefault(s,s))).ToArray();pick.SelectedIndex=0;}
  Fill();acc.SelectionChanged+=(_,_)=>{model.Clear();Fill();};pick.SelectionChanged+=(_,_)=>{if(pick.SelectedIndex>0)model.Text=slugs[pick.SelectedIndex-1];};
  var grid=new System.Windows.Controls.Primitives.UniformGrid{Columns=2};
  foreach(var pair in new (string,UIElement)[]{("Аккаунт",acc),("Уровень рассуждения",effort),("Модели провайдера",pick),("ID модели",model)}){
   var s=Stack(T(pair.Item1,13,muted),pair.Item2);s.Margin=new(0,0,10,0);grid.Children.Add(s);
  }
  body.Children.Add(Card(H(label+"     ·     "+id),grid));
  return ()=>new((string)acc.SelectedItem,model.Text.Trim(),levels[effort.SelectedIndex]);
 }
}

















