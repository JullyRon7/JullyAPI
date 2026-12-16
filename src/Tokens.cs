using System.Security.Cryptography;
using System.Text.Json;

record Counts(long Total,long Input,long Output,long Cached,long Reasoning);
sealed class TokenReader(bool stream){
 const int Max=16*1024*1024;
 readonly MemoryStream buffer=new();
 bool overflow;
 Counts? last;
 internal void Push(ReadOnlySpan<byte> bytes){
  while(!bytes.IsEmpty){
   int i=stream?bytes.IndexOf((byte)10):-1;
   var chunk=i<0?bytes:bytes[..i];
   if(buffer.Length+chunk.Length>Max)overflow=true;
   if(!overflow)buffer.Write(chunk);
   if(i<0)break;
   Flush();
   bytes=bytes[(i+1)..];
  }
 }
 internal Counts? Finish(){Flush();return last;}
 void Flush(){
  var data=buffer.GetBuffer().AsMemory(0,(int)buffer.Length);
  buffer.SetLength(0);
  if(overflow){overflow=false;return;}
  if(stream){
   if(!data.Span.StartsWith("data:"u8))return;
   data=data[5..];
  }
  if(data.Span.IndexOf("\"usage\""u8)<0)return;
  try{
   using var doc=JsonDocument.Parse(data);
   var root=doc.RootElement;
   if(root.ValueKind!=JsonValueKind.Object)return;
   if(root.TryGetProperty("response",out var inner)&&inner.ValueKind==JsonValueKind.Object)root=inner;
   if(!root.TryGetProperty("usage",out var u)||u.ValueKind!=JsonValueKind.Object)return;
   static long? Read(JsonElement e,string key)=>e.TryGetProperty(key,out var v)&&v.ValueKind==JsonValueKind.Number&&v.TryGetInt64(out long n)&&n>=0&&n<=10000000000?n:null;
   long Detail(string key,string alt,string field)=>
    (u.TryGetProperty(key,out var el)||u.TryGetProperty(alt,out el))&&el.ValueKind==JsonValueKind.Object?Read(el,field)??0:0;
   var input=Read(u,"input_tokens")??Read(u,"prompt_tokens");
   var output=Read(u,"output_tokens")??Read(u,"completion_tokens");
   var total=Read(u,"total_tokens")??(input+output);
   if(total is null||total==0&&last!=null)return;
   last=new(total.Value,input??0,output??0,Detail("input_tokens_details","prompt_tokens_details","cached_tokens"),Detail("output_tokens_details","completion_tokens_details","reasoning_tokens"));
  }catch(JsonException){}
 }
}

record TokenDay(DateOnly Day,string Account,string Role,string Model,long Total=0,long Input=0,long Output=0,long Cached=0,long Reasoning=0,long Longest=0,long Known=0,long Unknown=0);
sealed class TokenBook{
 readonly string file=Path.Combine(Config.Folder,"tokens.dat");
 readonly object gate=new();
 readonly List<TokenDay> rows=[];
 public string Warning {get;private set;}="";
 bool locked;
 public long Version {get;private set;}
 public TokenBook(){
  try{
   if(File.Exists(file))rows=JsonSerializer.Deserialize<List<TokenDay>>(ProtectedData.Unprotect(File.ReadAllBytes(file),null,DataProtectionScope.CurrentUser))??throw new JsonException();
  }catch{locked=true;Warning="Не удалось открыть историю. Новые данные останутся в памяти до выхода.";}
 }
 public TokenDay[] Rows(){lock(gate)return rows.ToArray();}
#if SMOKE
 internal void Fixture(IEnumerable<TokenDay> entries){rows.Clear();rows.AddRange(entries);Version++;}
#endif
 public void Add(string account,string role,string model,Counts? c,long ms){
  lock(gate){
   var today=DateOnly.FromDateTime(DateTime.Now);
   int i=rows.FindLastIndex(r=>r.Day==today&&r.Account==account&&r.Role==role&&r.Model==model);
   var r=i<0?new TokenDay(today,account,role,model):rows[i];
   var entry=r with{Longest=Math.Max(ms,r.Longest),Known=r.Known+(c==null?0:1),Unknown=r.Unknown+(c==null?1:0),
    Total=r.Total+(c?.Total??0),Input=r.Input+(c?.Input??0),Output=r.Output+(c?.Output??0),
    Cached=r.Cached+(c?.Cached??0),Reasoning=r.Reasoning+(c?.Reasoning??0)};
   if(i<0)rows.Add(entry);else rows[i]=entry;
   Version++;
   if(locked)return;
   try{
    Directory.CreateDirectory(Config.Folder);
    File.WriteAllBytes(file+".tmp",ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(rows),null,DataProtectionScope.CurrentUser));
    File.Move(file+".tmp",file,true);Warning="";
   }catch{Warning="Не удалось сохранить статистику токенов на диск.";}
  }
 }
 public static (int best,int current) Streak(IEnumerable<DateOnly> dates,DateOnly today){
  int best=0,n=0;
  DateOnly? prev=null;
  foreach(var d in dates.Where(d=>d<=today).Distinct().Order()){
   n=prev?.AddDays(1)==d?n+1:1;
   best=Math.Max(n,best);prev=d;
  }
  return (best,prev>=today.AddDays(-1)?n:0);
 }
}
