global using System;
global using System.Collections.Generic;
global using System.IO;
global using System.Linq;
global using System.Threading;
global using System.Threading.Tasks;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Configuration;

record Account(string Name,string Url,string Key){
 public Quota Usage {get;set;}=new();
 public Registration? Plan {get;set;}
 public Dictionary<string,string> Labels {get;set;}=new();
 [System.Text.Json.Serialization.JsonIgnore] public SemaphoreSlim Gate {get;}=new(1,1);
 public string[] Models {get;set;}=[];
 public string Limits {get;set;}="";
 public string Check {get;set;}="Нет проверки";
 public static bool Valid(string url)=>Uri.TryCreate(url,UriKind.Absolute,out var u)
 && (u.Scheme=="https" || u.Scheme=="http" && u.IsLoopback)
 && u.UserInfo+u.Query+u.Fragment=="" && !(u.IsLoopback && u.Port==8787);
}
record Route(string Account="",string Model="",string Effort="");
class Config {
 public int WorkerSeconds {get;set;}
 public decimal RubRate {get;set;}=83.3603m;
 public void SwitchBoth(Account target){
  if(!Accounts.Contains(target)||target.Plan?.Access=="")throw new InvalidOperationException("Сначала войдите в аккаунт.");
  foreach(var route in new[]{Talker,Worker}){
   if(route.Model=="")throw new InvalidOperationException("Сначала настройте обе модели.");
   if(target.Models.Length>0&&!target.Models.Contains(route.Model))throw new InvalidOperationException("Модель недоступна на аккаунте: "+route.Model);
  }
  Active=target.Name;Talker=Talker with{Account=Active};Worker=Worker with{Account=Active};
 }
 public bool Alerts {get;set;}=true;
 public bool Poll {get;set;}=true;
 public string Host {get;set;}="urn:uuid:"+Guid.NewGuid();
 public static string Generate()=>"fg-"+Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
 public string Secret {get;set;}=Generate();
 public List<Account> Accounts {get;set;}=[];
 public string Active {get;set;}="";
 public Route Talker {get;set;}=new();
 public Route Worker {get;set;}=new();
 public bool Auto {get;set;}=true;
 public bool Tray {get;set;}=true;
 public static string Folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"FlectenGateway");
 static string FileName=>Path.Combine(Folder,"settings.dat");
 public static Config Load()=>File.Exists(FileName)?JsonSerializer.Deserialize<Config>(ProtectedData.Unprotect(File.ReadAllBytes(FileName),null,DataProtectionScope.CurrentUser))!:new();
 public void Save(){lock(this) SaveLocked();}
 void SaveLocked(){
  Directory.CreateDirectory(Folder);
  var bytes=ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(this),null,DataProtectionScope.CurrentUser);
  File.WriteAllBytes(FileName+".tmp",bytes);
  File.Move(FileName+".tmp",FileName,true);
 }
}
record Entry(DateTime Time,string Path,string Account,string Model,int Status,long Ms,string Detail);
partial class Gateway(Config cfg){
 public readonly TokenBook Tokens=new();
#if SMOKE
 const int Port=19877;
#else
 const int Port=8787;
#endif
 public static readonly string Url=$"http://127.0.0.1:{Port}/v1";
 public readonly List<Entry> History=[];
 public long Total,Failed;
 public WebApplication? App;
 static readonly HttpClient Client=new(new SocketsHttpHandler{AllowAutoRedirect=false,UseCookies=false,PooledConnectionLifetime=TimeSpan.FromMinutes(5)}){Timeout=Timeout.InfiniteTimeSpan,MaxResponseContentBufferSize=8388608};
 async Task<HttpRequestMessage> Request(Account a,string path,CancellationToken ct,HttpContent? content=null){
  var key=await ChatGPT.Bearer(cfg,a,ct);
  var req=new HttpRequestMessage(content==null?HttpMethod.Get:HttpMethod.Post,a.Url+path){Content=content};
  if(key!="")req.Headers.Authorization=new AuthenticationHeaderValue("Bearer",key);
  return req;
 }
 static bool Limit(string k)=>k.StartsWith("x-ratelimit-",StringComparison.OrdinalIgnoreCase)||k.Equals("retry-after",StringComparison.OrdinalIgnoreCase);
 void ReadLimits(Account a,HttpResponseMessage r){
  Capture(a,r);
  var limits=r.Headers.Where(p=>Limit(p.Key)).Select(p=>p.Key.ToLowerInvariant().Replace("x-ratelimit-","").Replace("remaining-","остаток ").Replace("reset-","сброс ").Replace("limit-","лимит ").Replace("requests","запросов").Replace("tokens","токенов").Replace("retry-after","повтор через")+"  "+string.Join(", ",p.Value)).ToArray();
  if(limits.Length>0)a.Limits=DateTime.Now.ToString("HH:mm")+"   "+string.Join("   ·   ",limits);
 }
 public async Task Probe(Account a){
  using var timer=new CancellationTokenSource(20000);
  try{
   using var req=await Request(a,"/models",timer.Token);
   using var r=await Client.SendAsync(req,timer.Token);
   ReadLimits(a,r);
   if(!r.IsSuccessStatusCode){a.Check="HTTP "+(int)r.StatusCode+" · "+Reason((int)r.StatusCode);return;}
   var root=JsonNode.Parse(await r.Content.ReadAsStringAsync());
   if(a.Plan!=null){
    var labels=new Dictionary<string,string>();
    foreach(var item in root!["models"]!.AsArray()){
     if(item?["visibility"]?.ToString()!="list"||item["slug"]?.ToString() is not string slug)continue;
     labels[slug]=item["display_name"]?.ToString()??slug;
    }
    a.Labels=labels;a.Models=labels.Keys.ToArray();
   }else{
   var data=root?["data"]!.AsArray()??throw new JsonException();
   a.Models=data.Select(x=>x?["id"]?.GetValue<string>()??"").Where(x=>x.Length>0).Distinct().Order().ToArray();
   }
   a.Check=$"Проверено в {DateTime.Now:HH:mm}   ·   Моделей: {a.Models.Length}";
  }catch(LoginError e){a.Check=e.Message;}
  catch(OperationCanceledException){a.Check="Время ожидания истекло";}
  catch(HttpRequestException){a.Check="Ошибка сети или TLS";}
  catch{a.Check="Некорректный ответ /models";}
 }
 public async Task Start(){
  var b=WebApplication.CreateSlimBuilder(new WebApplicationOptions{Args=[],ContentRootPath=AppContext.BaseDirectory});
  b.Configuration.Sources.Clear();
  b.Logging.ClearProviders();
  b.WebHost.ConfigureKestrel(o=>{o.Listen(IPAddress.Loopback,Port);o.Limits.MaxRequestBodySize=100*1024*1024; o.AddServerHeader=false;});
  var app=b.Build();
  app.Run(Handle);
  try{await app.StartAsync();App=app;}catch{await app.DisposeAsync();throw;}
 }
 public async Task Stop(){
  var app=App;if(app==null)return;
  using var c=new CancellationTokenSource(2000);
  await app.StopAsync(c.Token);await app.DisposeAsync();App=null;
 }
 public static string Reason(int n)=>n switch{400=>"Проверьте параметры запроса",401=>"Ключ не принят",403=>"Доступ запрещён",404=>"Модель или метод не найдены",413=>"Слишком большой запрос",429=>"Лимит запросов или квота",503=>"Нет подключения или сервис недоступен",504=>"Истекло время ожидания",499=>"Клиент отключился",_=>"Ошибка провайдера или сети"};
 async Task Handle(HttpContext c){
  var t=System.Diagnostics.Stopwatch.StartNew();
  var q=c.Request;var resp=c.Response;
  string path=q.Path.Value??"",name="—",model="—",detail="";
  int status=200;
  using var timer=CancellationTokenSource.CreateLinkedTokenSource(c.RequestAborted);
  timer.CancelAfter(TimeSpan.FromMinutes(30));
  var ct=timer.Token;
  async Task Error(int code,string msg){
   status=code;detail=msg;
   if(resp.HasStarted){c.Abort();return;}
   resp.StatusCode=code;
   await resp.WriteAsJsonAsync(new{error=new{message=msg,type="gateway_error",code}},c.RequestAborted);
  }
  try{
   if(q.Headers.ContainsKey("Origin")||q.Host.Host is not ("127.0.0.1" or "localhost")){await Error(403,"Разрешены только локальные клиенты");return;}
   Account? a;Route talk,work;Account[] list;string secret;
   lock(cfg){secret=cfg.Secret;list=cfg.Accounts.ToArray();a=list.FirstOrDefault(x=>x.Name==cfg.Active);talk=cfg.Talker;work=cfg.Worker;}
   if(!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(q.Headers.Authorization.ToString()),Encoding.UTF8.GetBytes("Bearer "+secret))){await Error(401,"Неверный локальный ключ");return;}
   if(path=="/v1/models"&&q.Method=="GET"){
    var ids=new List<string>();
    if(talk.Model!="")ids.Add("flecten-talker");
    if(work.Model!="")ids.Add("flecten-worker");
    if(Astra.Available(list,work)){ids.Add(Astra.Persistent);ids.Add(Astra.Max);}
    ids.AddRange(a?.Models??[]);
    await resp.WriteAsJsonAsync(new{@object="list",data=ids.Distinct().Select(id=>new{id,@object="model",created=0,owned_by="gateway"})},ct);return;
   }
   if(q.Method!="POST"||path is not ("/v1/chat/completions" or "/v1/responses" or "/v1/files")){await Error(404,"Неизвестный метод");return;}
   HttpContent content;
   string routeName="Прямой";
   WorkerPolicy? policy=null;
   if(path=="/v1/files"){
    if(a?.Plan!=null){await Error(400,"План ChatGPT поддерживает только Responses.");return;}
    if(!MediaTypeHeaderValue.TryParse(q.ContentType,out var mt)||mt.MediaType!="multipart/form-data"){await Error(400,"Нужен multipart/form-data");return;}
    content=new StreamContent(q.Body);content.Headers.ContentType=mt;
   }else{
    var body=(await JsonNode.ParseAsync(q.Body,cancellationToken:ct))?.AsObject()??throw new JsonException();
    var id=body["model"]?.GetValue<string>();
    if(id=="flecten-talker"&&cfg.WorkerSeconds>=0&&body["tools"] is JsonArray tools&&
       tools.OfType<JsonObject>().Any(t=>(t["name"]??t["function"]?["name"])?.ToString()=="worker"))
     policy=new WorkerPolicy(cfg.WorkerSeconds);
    if(string.IsNullOrWhiteSpace(id)){await Error(400,"Нужен model");return;}
    var role=id switch{"flecten-talker"=>talk,"flecten-worker"=>work,
     Astra.Persistent=>new Route(work.Account,Astra.Id,"persistent"),
     Astra.Max=>new Route(work.Account,Astra.Id,"max"),_=>null};
    if(id is Astra.Persistent or Astra.Max){
     if(!Astra.Available(list,work)){await Error(400,"Проверьте доступ к GPT-6.3 Astra на аккаунте Worker.");return;}
     if(path!="/v1/responses"){await Error(400,"Выберите OpenAI Responses для Astra.");return;}
    }
    if(role!=null){
     routeName=id=="flecten-talker"?"Talker":"Worker";
     a=list.FirstOrDefault(x=>x.Name==role.Account);
     body["model"]=model=role.Model;
     try{Astra.Apply(body,role.Effort,path=="/v1/responses");}
     catch(LoginError e){await Error(400,e.Message);return;}
     if(role.Effort=="persistent")timer.CancelAfter(TimeSpan.FromHours(25));
    }else if(a?.Models.Contains(id)==true)model=id;
    if(a?.Plan!=null){
     if(path!="/v1/responses"){await Error(400,"Для ChatGPT выберите OpenAI Responses в Flecten.");return;}
     try{ChatGPT.Prepare(body);}catch(LoginError e){await Error(400,e.Message);return;}
    }
    if(path=="/v1/chat/completions"&&a?.Url==ChatGPT.Api&&body["stream"]?.GetValue<bool>()==true){
     body["stream_options"]??=new JsonObject();
     body["stream_options"]!["include_usage"]??=true;
    }
    content=new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(body));
    content.Headers.ContentType=new("application/json");
   }
   using var payload=content;
   if(a==null){await Error(503,"Выберите аккаунт и настройте модель в шлюзе");return;}
   name=a.Name;
   using var req=await Request(a,path[3..],ct,payload);
   using var r=await Client.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,ct);
   ReadLimits(a,r);
   foreach(var h in r.Headers.Where(p=>Limit(p.Key)))resp.Headers[h.Key]=h.Value.ToArray();
   status=(int)r.StatusCode;
   if(status is >=300 and <400){await Error(502,"Перенаправление провайдера отклонено");return;}
   if(status>=400)detail=Reason(status);
   resp.StatusCode=status;
   resp.ContentType=r.Content.Headers.ContentType?.ToString()??"application/json";
   await using var stream=await r.Content.ReadAsStreamAsync(ct);
   var buf=new byte[32768];
   int n=await stream.ReadAsync(buf,ct);
   // Some Responses streams arrive with a JSON or missing media type.
   bool events=resp.ContentType.StartsWith("text/event-stream",StringComparison.OrdinalIgnoreCase);
   if(r.IsSuccessStatusCode&&path!="/v1/files"&&!events){
    int i=0;
    while(i<n){
     byte ch=buf[i];
     if(ch is not (9 or 10 or 13 or 32 or 0xef or 0xbb or 0xbf)){
      events=ch is (byte)'d' or (byte)'e' or (byte)':' or (byte)'i' or (byte)'r';
      break;
     }
     if(++i==n&&n<buf.Length){
      int more=await stream.ReadAsync(buf.AsMemory(n),ct);
      if(more==0)break;
      n+=more;
     }
    }
    if(events)resp.ContentType="text/event-stream; charset=utf-8";
   }
   var watch=events?new QuotaStream((week,sample)=>Record(a,week,sample)):null;
   var reader=r.IsSuccessStatusCode&&path!="/v1/files"?new TokenReader(watch!=null):null;
   if(!r.IsSuccessStatusCode)policy=null;
   bool ended=false;
   try{
    while(n>0){
     reader?.Push(buf.AsSpan(0,n));
     watch?.Push(buf.AsSpan(0,n));
     ReadOnlyMemory<byte> chunk=policy==null?buf.AsMemory(0,n):policy.Push(buf,n,events);
     if(!chunk.IsEmpty){await resp.Body.WriteAsync(chunk,ct);await resp.Body.FlushAsync(ct);}
     n=await stream.ReadAsync(buf,ct);
    }
    if(policy!=null)await resp.Body.WriteAsync(policy.Push(buf,0,events),ct);
    ended=true;
   }finally{
    if(reader!=null){
     var usage=reader.Finish();
     if(ended||usage!=null)Tokens.Add(name,routeName,model,usage,t.ElapsedMilliseconds);
    }
   }
  }catch(LoginError e){await Error(401,e.Message);}
  catch(BadHttpRequestException e){await Error(e.StatusCode,Reason(e.StatusCode));}
  catch(Exception e) when(e is JsonException or InvalidOperationException or ArgumentException){await Error(400,"Проверьте JSON и параметры модели");}
  catch(OperationCanceledException){if(c.RequestAborted.IsCancellationRequested){status=499;detail=Reason(499);}else await Error(504,Reason(504));}
  catch{await Error(502,Reason(502));}
  finally{
   lock(History){
    Total++;if(status>=400)Failed++;
    History.Insert(0,new(DateTime.Now,path switch{"/v1/models"=>"Модели","/v1/files"=>"Файлы","/v1/responses"=>"Responses","/v1/chat/completions"=>"Chat",_=>"Другое"},name,model,status,t.ElapsedMilliseconds,detail));
    if(History.Count>500)History.RemoveAt(500);
   }
  }
 }
}



