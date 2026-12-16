using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;

static class CodexUsage {
 internal static Account? Match(IEnumerable<Account> accounts,string email){
  if(string.IsNullOrWhiteSpace(email))return null;
  var candidates=accounts.Where(a=>a.Plan is {Access.Length:>0} p&&
    p.Email.Trim().Equals(email.Trim(),StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
  return candidates.Length==1?candidates[0]:null;
 }
 internal static Dictionary<bool,Snapshot> Parse(JsonNode result,DateTimeOffset now){
  Dictionary<bool,Snapshot> values=new();
  var bucket=result["rateLimitsByLimitId"]?["codex"]??result["rateLimits"];
  if(bucket==null||bucket["limitId"]?.ToString() is string id&&id!="codex")return values;
  foreach(var key in new[]{"primary","secondary"}){
   if(bucket[key] is not JsonObject window)continue;
   string? mins=window["windowDurationMins"]?.ToString();
   if(mins==null)continue;
   var snapshot=Quota.Parse(window["usedPercent"]?.ToString(),mins,window["resetsAt"]?.ToString(),null,key=="secondary",now,"Codex",out var weekly);
   if(snapshot!=null)values[weekly]=snapshot;
  }
  return values;
 }
 internal static async Task<string> Refresh(Config cfg,Gateway gateway){
  string cli=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","OpenAI","Codex","bin","codex.exe");
  if(!File.Exists(cli))return "Codex для Windows не найден. Проверьте расход в ChatGPT.";
  using var timer=new CancellationTokenSource(TimeSpan.FromSeconds(18));
  var ct=timer.Token;
  using var child=new Process{StartInfo=new ProcessStartInfo(cli,"app-server --listen stdio://"){
   WorkingDirectory=Path.GetDirectoryName(cli)!,CreateNoWindow=true,UseShellExecute=false,
   RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,
   StandardInputEncoding=new UTF8Encoding(false),StandardOutputEncoding=Encoding.UTF8
  }};
  child.Start();
  var drain=child.StandardError.BaseStream.CopyToAsync(Stream.Null);
  async Task Send(JsonObject message){
   await child.StandardInput.WriteLineAsync(message.ToJsonString().AsMemory(),ct);
   await child.StandardInput.FlushAsync(ct);
  }
  async Task<JsonNode> Call(int id,string method,JsonObject args){
   await Send(new(){["id"]=id,["method"]=method,["params"]=args});
   while(await child.StandardOutput.ReadLineAsync(ct) is {} line){
    var reply=JsonNode.Parse(line);
    if(reply?["id"]?.ToString()!=id.ToString()||reply["method"]!=null)continue;
    return reply["result"]??throw new InvalidOperationException();
   }
   throw new EndOfStreamException();
  }
  try{
   await Call(1,"initialize",new(){["clientInfo"]=new JsonObject{["name"]="jullyapi",["title"]="JullyApi",["version"]="1.5.1"}});
   await Send(new(){["method"]="initialized"});
   async Task<string> Identity(int id){
    var account=(await Call(id,"account/read",new(){["refreshToken"]=false}))["account"];
    return account?["type"]?.ToString()=="chatgpt"&&account["planType"]?.ToString()=="plus"?account["email"]?.ToString()??"":"";
   }
   string email=await Identity(2);
   if(email=="")return "Войдите в Codex с подпиской ChatGPT Plus.";
   var target=Match(cfg.Accounts,email);
   if(target==null)return "Не найдено однозначное совпадение почты Codex и JullyApi.";
   var registration=target.Plan;
   var result=await Call(3,"account/rateLimits/read",new());
   var samples=Parse(result,DateTimeOffset.Now);
   if(await Identity(4)!=email||Match(cfg.Accounts,email)!=target||target.Plan?.Client!=registration?.Client)
    return "Аккаунт изменился. Обновите лимиты ещё раз.";
   if(samples.Count==0)return "Codex не передал данные лимитов.";
   foreach(var pair in samples)gateway.Record(target,pair.Key,pair.Value);
   return "Codex · "+target.Name+" · "+DateTime.Now.ToString("HH:mm")+" · "+string.Join("    ",samples.OrderBy(p=>p.Key).Select(p=>(p.Key?"Неделя":"5 часов")+$" — {p.Value.Left:0.#}%"));
  }finally{
   try{child.StandardInput.Close();}catch(IOException){}
   using var wait=new CancellationTokenSource(1500);
   try{await child.WaitForExitAsync(wait.Token);}catch(OperationCanceledException){if(!child.HasExited)child.Kill();}
  }
 }
}



