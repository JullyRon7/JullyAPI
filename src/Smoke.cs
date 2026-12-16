using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
class Smoke {
 static IEnumerable<DependencyObject> Nodes(DependencyObject parent){
  for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++){
   var child=VisualTreeHelper.GetChild(parent,i);yield return child;
   foreach(var item in Nodes(child))yield return item;
  }
 }
 [STAThread] static int Main(string[] args){
  if(args.Length==2&&args[0]=="--wake-test"){
   using var test=EventWaitHandle.OpenExisting(args[1]);
   Desktop.Wake(test,false);return 0;
  }
  if(args.Contains("--check-local-limits")){
   var local=Config.Load();
   var isolated=new Config();
   foreach(var account in local.Accounts.Where(a=>a.Plan!=null)){
    isolated.Accounts.Add(new Account("ChatGPT "+(isolated.Accounts.Count+1),ChatGPT.Api,""){Plan=new Registration("test","",""+account.Plan!.Email,"",account.Plan.Access==""?"":"active","",0,"")});
   }
   Config.Folder=Path.GetFullPath("test-settings");
   Console.WriteLine(CodexUsage.Refresh(isolated,new Gateway(isolated)).GetAwaiter().GetResult());
   return 0;
  }
  var app=new Application();
  app.Resources.MergedDictionaries.Add(new ResourceDictionary{Source=new Uri("pack://application:,,,/Theme.xaml")});
  Config.Folder=Path.GetFullPath("test-settings");
  var cfg=new Config{Secret="test-local-only",Tray=false,Poll=false};
  var a=new Account("Альфа","http://127.0.0.1:19876/v1","test-a");
  var b=new Account("Бета","http://127.0.0.1:19876/v1","test-b");
  cfg.Accounts.AddRange([a,b]);cfg.Active=a.Name;
  cfg.Talker=new(a.Name,"alpha","low");cfg.Worker=new(b.Name,"beta","high");
  cfg.Save();
  if(Config.Load().Accounts[0].Key!=a.Key)throw new Exception();
  var w=new Desktop(cfg);
  int code=1;
  app.Dispatcher.InvokeAsync(async ()=>{
   try{
    await PlanTests.Run();cfg.Save();w.Show();
    cfg.Tray=true;
    w.WindowState=WindowState.Minimized;
    await Task.Delay(250);
    if(!w.IsVisible||!w.ShowInTaskbar||w.WindowState!=WindowState.Minimized)throw new Exception("Minimize failed");
    w.WindowState=WindowState.Normal;w.Close();
    if(w.IsVisible)throw new Exception("Tray close failed");
    cfg.Tray=false;w.Show();
    Console.WriteLine("Taskbar minimize + tray close OK");
    string eventName=@"Local\JullyApi.Test."+Guid.NewGuid();
    using(var signal=new EventWaitHandle(false,EventResetMode.AutoReset,eventName)){
     var listener=w.Listen(signal);
     w.Hide();Desktop.Wake(signal,true);await Task.Delay(200);
     if(w.IsVisible)throw new Exception("Silent startup restored window");
     using var second=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!,"--wake-test "+eventName){UseShellExecute=false,CreateNoWindow=true})!;
     await second.WaitForExitAsync();
     for(int i=0;i<50&&!w.IsVisible;i++)await Task.Delay(40);
     if(!w.IsVisible||second.ExitCode!=0)throw new Exception("Second launch did not restore window");
     listener.Unregister(null);
     Console.WriteLine("Silent launch and second-process window restore OK");
    }
    var quotas=CodexUsage.Parse(System.Text.Json.Nodes.JsonNode.Parse("""{"rateLimitsByLimitId":{"codex":{"primary":{"usedPercent":64,"windowDurationMins":300},"secondary":{"usedPercent":89,"windowDurationMins":10080}}}}""")!,DateTimeOffset.Now);
    if(quotas[false].Left!=36||quotas[true].Left!=11)throw new Exception("Codex remaining");
    Console.WriteLine("Codex 36% / 11% OK");
    var glass=new Glass{CornerRadius=new(20)};
    glass.Measure(new Size(400,400));glass.Arrange(new Rect(0,0,400,400));
    byte[] Center(Point? cursor){
     typeof(Glass).GetField("pointer",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)!.SetValue(glass,cursor);
     glass.InvalidateVisual();glass.UpdateLayout();
     var bmp=new RenderTargetBitmap(400,400,96,96,PixelFormats.Pbgra32);
     bmp.Render(glass);
     var pixels=new byte[300*300*4];
     bmp.CopyPixels(new Int32Rect(50,50,300,300),pixels,1200,0);
     return pixels;
    }
    var idle=Center(null);
    if(!idle.Any(x=>x!=0)||!idle.SequenceEqual(Center(new Point(200,200))))throw new Exception("Cursor halo");
    Console.WriteLine("No cursor halo in rendered panel OK");
    var demo=new Account("ChatGPT 1",ChatGPT.Api,""){Plan=new Registration("test","test","","","sample","",0,"")};
    var other=new Account("ChatGPT 2",ChatGPT.Api,""){Plan=demo.Plan};
    cfg.Accounts.AddRange([demo,other]);
    var now=DateTimeOffset.Now;
    var tmp=new Quota();
    if(tmp.Put(false,new(18,now,now.AddHours(2),"Test"),true)==null||
       tmp.Put(false,new(16,now,now.AddHours(2),"Test"),true)!=null||
       tmp.Put(false,new(9,now,now.AddHours(2),"Test"),true)==null||
       tmp.Put(false,new(7,now,now.AddHours(2),"Test"),true)!=null||
       tmp.Put(false,new(15,now.AddHours(3),now.AddHours(6),"Test"),true)==null)throw new Exception("Thresholds");
    if(Quota.Parse("NaN","300",null,null,false,now,"Test",out _)!=null)throw new Exception("Invalid sample");
    using var response=new System.Net.Http.HttpResponseMessage();
    response.Headers.Add("x-codex-primary-used-percent","27");
    response.Headers.Add("x-codex-primary-window-minutes","300");
    response.Headers.Add("x-codex-primary-reset-after-seconds","7980");
    w.api.Capture(demo,response);
    var reader=new QuotaStream((week,sample)=>w.api.Record(demo,week,sample));
    var bytes=System.Text.Encoding.UTF8.GetBytes("data: {\"type\":\"codex.rate_limits\",\"rate_limits\":{\"secondary\":{\"used_percent\":54,\"window_minutes\":10080,\"reset_after_seconds\":340000}}}\n");
    reader.Push(bytes.AsSpan(0,16));reader.Push(bytes.AsSpan(16));
    if(demo.Usage.Short?.Left!=73||Config.Load().Accounts[2].Usage.Week?.Left!=46||other.Usage.Short!=null)throw new Exception("Quota capture");
    other.Usage.Put(false,new(14,now,now.AddMinutes(40),"Вручную"),false);
    demo.Models=["gpt-6.1-sol","gpt-6.2-sol"];other.Models=demo.Models;
    demo.Check="Тестовые данные";other.Check="Тестовые данные";
    Console.WriteLine("Thresholds, reset, invalid data, isolation, headers, split SSE, persistence OK");
    cfg.Talker=new(demo.Name,"gpt-6.1-sol");cfg.Worker=new(other.Name,"gpt-6.2-sol");
    var today=DateOnly.FromDateTime(DateTime.Now);
    if(TokenBook.Streak([today,today.AddDays(-1),today.AddDays(-3),today.AddDays(-4),today.AddDays(-5)],today)!=(3,2))throw new Exception("Streak calculation");
    var streamTest=new TokenReader(true);
    var part="data: {\"usage\":{\"input_tokens\":100,\"output_tokens\":2}}\r\n\r\n"u8.ToArray();
    streamTest.Push(part.AsSpan(0,14));streamTest.Push(part.AsSpan(14));streamTest.Push(part);
    if(streamTest.Finish()?.Total!=102||new TokenReader(false).Finish()!=null)throw new Exception("Repeated or missing usage");
    var random=new Random(13);
    w.api.Tokens.Fixture(Enumerable.Range(0,365).Where(i=>i<5||i>6&&random.Next(10)<5).Select(i=>{
     long n=random.Next(2,450)*100;
     return new TokenDay(today.AddDays(-i),i%2==0?demo.Name:other.Name,i%2==0?"Talker":"Worker","gpt-6.1-sol",n,n*8/10,n*2/10,n/5,n/10,random.Next(300,125000),random.Next(1,20));
    }));
    for(int i=0;i<9;i++){
     w.ShowPage(i);w.UpdateLayout();
     if(i==0||i==2||i==6||i==7||i==8){
      var bmp=new RenderTargetBitmap((int)((FrameworkElement)w.Content).ActualWidth,(int)((FrameworkElement)w.Content).ActualHeight,96,96,PixelFormats.Pbgra32);
      bmp.Render((Visual)w.Content);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));
      using var f=File.Create("screen"+i+".png");png.Save(f);
     }
    }
    Click("По неделям");Click("Накопительно");Click("По дням");
    w.api.Tokens.Fixture([]);
    w.ShowPage(7);w.UpdateLayout();
    Nodes(w).OfType<Button>().First(btn=>btn.Content as string=="Внести остаток").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    w.UpdateLayout();
    var fields=Nodes(w).OfType<TextBox>().ToArray();
    fields[0].Text="48";fields[1].Text=DateTime.Now.AddHours(1).ToString("dd.MM.yyyy HH:mm");
    Click("Сохранить");
    if(demo.Usage.Short?.Left!=48||demo.Usage.Short.Source!="Вручную")throw new Exception("Manual quota failed");
    w.ShowPage(6);w.UpdateLayout();
    var alertToggle=Nodes(w).OfType<CheckBox>().First(c=>c.Content.ToString()!.Contains("20%"));
    alertToggle.IsChecked=false;alertToggle.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
    if(cfg.Alerts)throw new Exception("Alert toggle failed");
    Console.WriteLine("Manual quota and notification settings OK");
    cfg.Accounts.Remove(demo);cfg.Accounts.Remove(other);
    cfg.Talker=new(a.Name,"alpha","low");cfg.Worker=new(b.Name,"beta","high");
    Console.WriteLine("9 views, charts, missing & repeated usage, streaks + DPAPI OK");
    void Click(string text,int index=0){
     w.UpdateLayout();
     var button=Nodes(w).OfType<Button>().Where(b=>b.Content as string==text).ElementAt(index);
     button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }
    var resume="""{"operation":"resume","mode":"sprint","seconds":900}""";
    foreach(int limit in new[]{0,1800,3600,10800,420}){
     var parsed=System.Text.Json.Nodes.JsonNode.Parse(new WorkerPolicy(limit).Args(resume))!;
     if(parsed["mode"]?.ToString()!="standard"||(parsed["seconds"]?.GetValue<int>()??0)!=limit)throw new Exception("Worker time");
    }
    var otherCall="""{"operation":"stop","seconds":1}""";
    if(new WorkerPolicy(0).Args(otherCall)!=otherCall)throw new Exception("Unexpected tool edit");
    if(ApiEstimate.Price(new TokenDay(today,"A","Worker",Astra.Id,1100,1000,100,200,40,Known:1))!=.01048m)throw new Exception("Rate");
    w.ShowPage(6);w.UpdateLayout();
    Nodes(w).OfType<ComboBox>().Single().SelectedIndex=4;
    Nodes(w).OfType<TextBox>().First().Text="7";Click("Сохранить параметры");
    if(Config.Load().WorkerSeconds!=420)throw new Exception("Custom duration");
    w.UpdateLayout();Nodes(w).OfType<ComboBox>().Single().SelectedIndex=0;Click("Сохранить параметры");
    if(Config.Load().WorkerSeconds!=0)throw new Exception("Default duration");
    w.ShowPage(0);Click(b.Name);
    if(cfg.Talker.Account!=b.Name||Config.Load().Worker.Account!=b.Name||cfg.Talker.Model!="alpha"||cfg.Worker.Effort!="high")throw new Exception("Quick switch");
    cfg.Talker=cfg.Talker with{Account=a.Name};
    Console.WriteLine("Worker settings, quick switch, API price OK");
    w.ShowPage(1);Click("Выбрать",1);
    if(cfg.Active!=b.Name)throw new Exception("Switch failed");
    Click("Выбрать");Click("＋  Добавить аккаунт");w.UpdateLayout();
    var preset=Nodes(w).OfType<ComboBox>().Single();
    preset.SelectedIndex=2;Click("Сохранить");
    if(cfg.Accounts.Count!=3||cfg.Accounts[2].Url!="http://127.0.0.1:11434/v1")throw new Exception("Add failed");
    w.ShowPage(2);Click("Сохранить модели");
    if(Config.Load().Worker.Effort!="high")throw new Exception("Save failed");
    w.UpdateLayout();Nodes(w).OfType<CheckBox>().First(c=>c.Content as string=="Запустить шлюз").RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
    for(int i=0;i<100 && w.api.App==null;i++)await Task.Delay(50);
    if(w.api.App==null)throw new Exception("Start failed");
    Console.WriteLine("Add, switch, save, start buttons OK");
    await w.api.Probe(a);
    b.Models=[Astra.Id];
    if(a.Models.Length!=2||a.Limits=="")throw new Exception("Test failed "+a.Check);
    Console.WriteLine("READY");
    await Task.Delay(6000);
    await w.api.Stop();await w.api.Start();await w.api.Stop();
    var saved=new TokenBook().Rows();
    if(saved.Sum(r=>r.Total)!=301||saved.Sum(r=>r.Known)!=3||saved.Single(r=>r.Role=="Talker").Cached!=30||saved.Single(r=>r.Model=="beta").Reasoning!=35)throw new Exception("Token book totals");
    Console.WriteLine("Chat, Responses, JSON, encrypted totals after reload: 301 OK");
    await w.api.Start();
    b.Models=["alpha","beta",Astra.Id];
    using var client=new System.Net.Http.HttpClient{Timeout=TimeSpan.FromSeconds(5)};
    client.DefaultRequestHeaders.Authorization=new("Bearer",cfg.Secret);
    foreach(var target in new[]{b,a,b}){
     w.ShowPage(0);Click(target.Name);
     var loaded=Config.Load();
     if(loaded.Active!=target.Name||loaded.Talker!=new Route(target.Name,"alpha","low")||
        loaded.Worker!=new Route(target.Name,"beta","high"))throw new Exception("Saved routes");
     foreach(string role in new[]{"flecten-talker","flecten-worker","alpha"}){
      using var content=new System.Net.Http.StringContent(System.Text.Json.JsonSerializer.Serialize(new{model=role,input="switch-test"}),System.Text.Encoding.UTF8,"application/json");
      using var switchResponse=await client.PostAsync(Gateway.Url+"/responses",content);
      switchResponse.EnsureSuccessStatusCode();
      var result=System.Text.Json.Nodes.JsonNode.Parse(await switchResponse.Content.ReadAsStringAsync())!;
      if(result["account"]?.ToString()!=(target==a?"a":"b")||result["model"]?.ToString()!=(role=="flecten-worker"?"beta":"alpha"))throw new Exception("Wrong upstream "+role);
     }
    }
    await w.api.Stop();
    Console.WriteLine("Switch B -> A -> B: all 9 upstream credentials, models and saved roles OK");
    Console.WriteLine("Probe, limits, restart OK");code=0;
   }catch(Exception e){Console.WriteLine(e);}
   finally{w.Close();}
  });
  app.Run();return code;
 }
}



