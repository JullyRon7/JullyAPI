using System.Net;
using System.Net.Http;
using System.Text.Json.Nodes;
static partial class ChatGPT {
 public static async Task<string> Bearer(Config cfg,Account a,CancellationToken ct){
  if(a.Plan==null)return a.Key;
  await a.Gate.WaitAsync(ct);
  try{
   var r=a.Plan;
   Check(a.Url==Api&&r.Access!="","Требуется вход в ChatGPT.");
   if(r.Expires>Now+120)return r.Access;
   var next=Tokens(await Exchange(new(){["grant_type"]="refresh_token",["client_id"]=r.Client,["refresh_token"]=r.Refresh},ct),r);
   lock(cfg){Check(cfg.Accounts.Contains(a));a.Plan=next;cfg.Save();}
   return next.Access;
  }finally{a.Gate.Release();}
 }
 public static async Task Logout(Config cfg,Account a){
  await a.Gate.WaitAsync();
  try{
   var r=a.Plan!;
   if(r.Refresh!=""){
    for(int attempt=0;attempt<3;attempt++){
     try{
      using var res=await http.PostAsync(Issuer+"/api/accounts/oauth/revoke",new FormUrlEncodedContent(new Dictionary<string,string>{{"token",r.Refresh},{"token_type_hint","refresh_token"},{"client_id",r.Client}}));
      if(res.StatusCode==HttpStatusCode.OK)break;
      Check((int)res.StatusCode>=500 && attempt<2,"Не удалось отозвать сессию в OpenAI.");
     }catch(HttpRequestException) when(attempt<2){}
     await Task.Delay(500<<attempt);
    }
   }
   lock(cfg){a.Plan=r with{Access="",Refresh="",IdToken="",Expires=0,Scopes=""};a.Models=[];a.Labels=[];a.Limits="";a.Usage=new();a.Check="Выполнен выход";cfg.Save();}
  }finally{a.Gate.Release();}
 }
 internal static void Prepare(JsonObject body){
  Check(body["stream"]?.GetValue<bool>()==true,"Для ChatGPT нужен потоковый режим stream=true.");
  Check(body["previous_response_id"]==null,"Передайте историю в input вместо previous_response_id.");
  if(body["input"] is JsonValue text)body["input"]=new JsonArray(new JsonObject{["role"]="user",["content"]=text.GetValue<string>()});
  Check(body["input"] is JsonArray,"Укажите историю в input.");
  body["store"]=false;
  foreach(string field in "background conversation max_output_tokens max_tool_calls metadata moderation multi_agent prompt prompt_cache_retention safety_identifier temperature top_logprobs top_p truncation user".Split(' '))body.Remove(field);
  foreach(var item in body["input"]!.AsArray()){
   if(Read(item,"role")=="system")item!["role"]="developer";
  }
  if(body["tools"] is JsonArray tools){
   var group=new JsonArray();var result=new JsonArray();
   foreach(var tool in tools){
    if(Read(tool,"type") is "function" or "custom")group.Add(tool!.DeepClone());
    else if(Read(tool,"type") is "web_search" or "namespace" or "clock")result.Add(tool!.DeepClone());
    else throw new LoginError("Инструмент не поддерживается планом ChatGPT.");
   }
   if(group.Count>0){
    result.Add(new JsonObject{["type"]="namespace",["name"]="flecten",["description"]="Flecten tools",["tools"]=group});
    foreach(var item in body["input"]!.AsArray())
     if(Read(item,"type") is "function_call" or "custom_tool_call" && item!["namespace"]==null && group.Any(x=>Read(x,"name")==Read(item,"name")))item["namespace"]="flecten";
   }
   body["tools"]=result;
  }
 }
}

