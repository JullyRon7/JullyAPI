using System.Globalization;
using System.Net.Http;
using System.Text;
using System.Text.Json;

record Snapshot(double Left,DateTimeOffset At,DateTimeOffset? Reset,string Source,int Warned=0){
 public bool Expired(DateTimeOffset now)=>Reset.HasValue?Reset<=now:now-At>=TimeSpan.FromHours(5);
 public int Band=>Left<=10?2:Left<=20?1:0;
}
class Quota {
 public Snapshot? Short {get;set;}
 public Snapshot? Week {get;set;}
 public DateTimeOffset? Last429 {get;set;}
 public DateTimeOffset? Retry {get;set;}
 public DateTimeOffset? Checked {get;set;}
 public static string? Update(ref Snapshot? old,Snapshot value,bool alerts){
  if(old!=null&&value.At<old.At)return null;
  bool next=old==null||old.Expired(value.At)||old.Reset is {} r&&value.Reset is {} t && t-r>TimeSpan.FromMinutes(3);
  int prior=next?0:old!.Warned;
  old=value with{Warned=Math.Max(prior,value.Band)};
  return alerts&&value.Band>prior?$"осталось {value.Left:0.#}%":null;
 }
 public string? Put(bool week,Snapshot value,bool alerts){
  var old=week?Week:Short;
  var message=Update(ref old,value,alerts);
  if(week)Week=old;else Short=old;
  return message==null?null:(week?"Неделя":"5 часов")+" · "+message;
 }
 internal static Snapshot? Parse(string? pct,string? minutes,string? epoch,string? after,bool secondary,DateTimeOffset now,string source,out bool weekly){
  weekly=secondary;
  if(minutes!=null){
   if(minutes!="300"&&minutes!="10080")return null;
   weekly=minutes=="10080";
  }
  if(!double.TryParse(pct,NumberStyles.Float,CultureInfo.InvariantCulture,out double used)||!double.IsFinite(used)||used<0||used>100)return null;
  DateTimeOffset? reset=null;
  if(long.TryParse(epoch,out var n)&&n>0&&n<4102444800000L)
   reset=DateTimeOffset.FromUnixTimeSeconds(n>100000000000?n/1000:n);
  if(reset==null&&long.TryParse(after,out var sec)&&sec is >=0 and <=691200)reset=now.AddSeconds(sec);
  if(reset<=now)return null;
  return new(Math.Round(100-used,2),now,reset,source);
 }
}
partial class Gateway {
 public event Action<string>? Alert;
 internal void Record(Account a,bool weekly,Snapshot value){
  string? msg;
  lock(cfg){
   if(!cfg.Accounts.Contains(a)||a.Plan is {Access:""})return;
   msg=a.Usage.Put(weekly,value,cfg.Alerts);
   try{cfg.Save();}catch(IOException){}catch(UnauthorizedAccessException){}
  }
  if(msg!=null)Alert?.Invoke(a.Name+"  ·  "+msg);
 }
 internal void Capture(Account a,HttpResponseMessage r){
  var now=DateTimeOffset.Now;
  string? Get(string name)=>r.Headers.TryGetValues(name,out var v)?v.FirstOrDefault():null;
  foreach(string key in new[]{"primary","secondary"}){
   string? Field(string k)=>Get("x-codex-"+key+"-"+k);
   var sample=Quota.Parse(Field("used-percent"),Field("window-minutes"),Field("reset-at"),Field("reset-after-seconds"),key=="secondary",now,"Сервер",out var week);
   if(sample!=null)Record(a,week,sample);
  }
  lock(cfg){
   a.Usage.Checked=now;
   if((int)r.StatusCode==429){
    bool notify=a.Usage.Last429==null||now-a.Usage.Last429>TimeSpan.FromMinutes(5);
    a.Usage.Last429=now;
    var retry=r.Headers.RetryAfter;
    a.Usage.Retry=retry?.Date??(retry?.Delta is {} d&&d<TimeSpan.FromDays(30)?now+d:null);
    if(notify&&cfg.Alerts)Alert?.Invoke(a.Name+" · Сервер вернул 429. Проверьте лимиты.");
   }else if(r.IsSuccessStatusCode&&r.RequestMessage?.Method==HttpMethod.Post){
    a.Usage.Last429=null;a.Usage.Retry=null;
   }
  }
 }
}

// Inspect only quota events. No generated text or request payload is logged.
class QuotaStream(Action<bool,Snapshot> onSample){
 readonly byte[] line=new byte[16384];
 int length;
 public void Push(ReadOnlySpan<byte> bytes){
  foreach(byte b in bytes){
   if(b==10){
    if(length<=line.Length)Read(line.AsSpan(0,length));
    length=0;
   }else if(length<line.Length)line[length++]=b;
   else length=line.Length+1;
  }
 }
 void Read(ReadOnlySpan<byte> data){
  if(!data.StartsWith("data:"u8)||data.IndexOf("codex.rate_limits"u8)<0)return;
  try{
   using var json=JsonDocument.Parse(data[5..].ToArray());
   var root=json.RootElement;
   if(root.GetProperty("type").GetString()!="codex.rate_limits"||!root.TryGetProperty("rate_limits",out var limits))return;
   if(root.TryGetProperty("limit_id",out var id)&&id.ValueKind==JsonValueKind.String&&id.GetString()!="codex")return;
   foreach(string key in new[]{"primary","secondary"}){
    if(!limits.TryGetProperty(key,out var item)||item.ValueKind!=JsonValueKind.Object)continue;
    string? Field(string name)=>item.TryGetProperty(name,out var v)?v.ToString():null;
    var sample=Quota.Parse(Field("used_percent"),Field("window_minutes"),Field("reset_at")??Field("resets_at"),Field("reset_after_seconds"),key=="secondary",DateTimeOffset.Now,"Поток",out bool week);
    if(sample!=null)onSample(week,sample);
   }
  }catch(Exception e) when(e is JsonException or InvalidOperationException or KeyNotFoundException){}
 }
}
