using System.Text.Json.Nodes;
static class Astra {
 public const string Id="gpt-6.3-astra",Persistent="jully-astra-persistent",Max="jully-astra-max";
 public static bool Available(Account[] accounts,Route worker)=>
  accounts.Any(a=>a.Name==worker.Account&&(worker.Model==Id||a.Models.Contains(Id)));
 public static void Apply(JsonObject body,string mode,bool responses){
  if(!responses&&mode=="max"&&body["model"]?.ToString()==Id)
   throw new LoginError("Для GPT-6.3 Astra Max выберите OpenAI Responses.");
  if(mode=="persistent"){
   if(!responses||body["model"]?.ToString()!=Id)
    throw new LoginError("Для ∞ Persistent выберите gpt-6.3-astra и OpenAI Responses.");
   if(body["previous_response_id"]!=null||body["conversation"]!=null||body["multi_agent"]!=null)
    throw new LoginError("Для ∞ передавайте историю в input без conversation, previous_response_id и multi_agent.");
   body.Remove("reasoning_effort");body.Remove("truncation");body.Remove("background");
   body["store"]=false;
   body["reasoning"]??=new JsonObject();
   var reasoning=body["reasoning"]!.AsObject();
   reasoning.Remove("effort");
   reasoning["experimental"]??=new JsonObject();
   reasoning["experimental"]!["persistent"]=new JsonObject{["deadline"]="24h"};
   body["include"]??=new JsonArray();
   var include=body["include"]!.AsArray();
   if(!include.Any(i=>i?.ToString()=="reasoning.encrypted_content"))include.Add("reasoning.encrypted_content");
   body["tools"]??=new JsonArray();
   var tools=body["tools"]!.AsArray();
   if(!tools.Any(t=>t?["type"]?.ToString()=="clock"))tools.Add(new JsonObject{["type"]="clock"});
  }else if(mode!=""){
   if(!responses){body["reasoning_effort"]=mode;return;}
   body["reasoning"]??=new JsonObject();
   if(body["reasoning"]!["experimental"] is JsonObject exp)exp.Remove("persistent");
   body["reasoning"]!["effort"]=mode;
  }
 }
}
