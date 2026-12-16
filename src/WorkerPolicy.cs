using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

// One instance per Talker response. Only complete JSON tool arguments are edited.
sealed class WorkerPolicy(int seconds){
 readonly Dictionary<string,StringBuilder> calls=new();
 readonly Dictionary<string,(JsonObject Chunk,StringBuilder Args)> chat=new();
 static string S(JsonNode? n)=>n?.ToString()??"";
 static bool Worker(JsonNode? n)=>n is JsonObject && S(n["name"]) is "worker" or "flecten.worker";
 public string Args(string raw){
  try{
   if(JsonNode.Parse(raw) is not JsonObject args||S(args["operation"]) is not ("start" or "resume"))return raw;
   args["mode"]="standard";
   if(seconds==0)args.Remove("seconds");else args["seconds"]=seconds;
   return args.ToJsonString();
  }catch(Exception e) when(e is JsonException or ArgumentException){return raw;}
 }
 void Item(JsonNode? item){
  if(Worker(item)&&S(item!["type"])=="function_call"&&item["arguments"] is JsonValue v&&v.TryGetValue<string>(out var raw))
   item["arguments"]=Args(raw);
 }
 static string[] Keys(JsonObject ev){
  string id=S(ev["item_id"]??ev["item"]?["id"]);
  return [..(id!=""?new[]{"id:"+id}:Array.Empty<string>()),"i:"+S(ev["output_index"])];
 }
 public string Edit(string json){
  try{
   if(JsonNode.Parse(json) is not JsonObject ev)return json;
   var type=S(ev["type"]);
   if(ev["item"] is JsonObject item&&Worker(item)&&S(item["type"])=="function_call"){
    if(type=="response.output_item.added"){
     var buf=new StringBuilder(S(item["arguments"]));
     foreach(var key in Keys(ev))calls[key]=buf;
     item["arguments"]="";
    }else Item(item);
   }
   if(type is "response.function_call_arguments.delta" or "response.function_call_arguments.done"){
    var buf=Keys(ev).Select(k=>calls.GetValueOrDefault(k)).FirstOrDefault(b=>b!=null);
    if(buf!=null){
     if(type.EndsWith(".delta")){
      buf.Append(S(ev["delta"]));ev["delta"]="";
     }else ev["arguments"]=Args(S(ev["arguments"]) is {Length:>0} a?a:buf.ToString());
    }
   }
   if((ev["response"]?["output"]??ev["output"]) is JsonArray output)foreach(var x in output)Item(x);
   if(ev["choices"] is JsonArray choices)foreach(var choice in choices.OfType<JsonObject>()){
    bool delta=choice["delta"]!=null;
    if((choice["delta"]??choice["message"])?["tool_calls"] is not JsonArray list)continue;
    foreach(var tool in list.OfType<JsonObject>()){
     if(tool["function"] is not JsonObject fn)continue;
     var key=S(choice["index"])+":"+S(tool["index"]);
     if(!delta){if(Worker(fn))fn["arguments"]=Args(S(fn["arguments"]));continue;}
     if(Worker(fn)&&!chat.ContainsKey(key)){
      var chunk=new JsonObject{["choices"]=new JsonArray(new JsonObject{["index"]=choice["index"]?.DeepClone(),
       ["delta"]=new JsonObject{["tool_calls"]=new JsonArray(new JsonObject{["index"]=tool["index"]?.DeepClone(),["function"]=new JsonObject()})},["finish_reason"]=null})};
      foreach(var prop in new[]{"id","model","created","object"})chunk[prop]=ev[prop]?.DeepClone();
      chat[key]=(chunk,new());
     }
     if(chat.TryGetValue(key,out var pending)){
      pending.Args.Append(S(fn["arguments"]));fn["arguments"]="";
     }
    }
   }
   return ev.ToJsonString();
  }catch(Exception e) when(e is JsonException or InvalidOperationException or ArgumentException){return json;}
 }
 string FlushChat(){
  var prefix=new StringBuilder();
  foreach(var (chunk,args) in chat.Values){
   chunk["choices"]![0]!["delta"]!["tool_calls"]![0]!["function"]!["arguments"]=Args(args.ToString());
   prefix.Append("data: ").Append(chunk.ToJsonString()).Append("\n\n");
  }
  chat.Clear();return prefix.ToString();
 }
 string Line(string line){
  if(!line.StartsWith("data:",StringComparison.Ordinal))return line;
  string json=line[5..].Trim();
  if(json=="[DONE]")return FlushChat()+line;
  if(!json.Contains("function_call")&&!json.Contains("tool_calls")&&!json.Contains("finish_reason"))return line;
  string edited=Edit(json);
  if(chat.Count>0&&json.Contains("finish_reason")){
   try{
    if(JsonNode.Parse(edited)?["choices"] is JsonArray arr&&arr.Any(c=>c?["finish_reason"]!=null))
     return FlushChat()+"data: "+edited;
   }catch(JsonException){return line;}
  }
  return "data: "+edited;
 }
 readonly MemoryStream pending=new();
 public byte[] Push(byte[] bytes,int count,bool events){
  using var result=new MemoryStream();
  int pos=0;
  while(pos<count){
   int end=events?Array.IndexOf(bytes,(byte)10,pos,count-pos):-1;
   int size=(end<0?count:end)-pos;
   if(pending.Length+size>32*1024*1024)throw new IOException("Слишком большой ответ Talker");
   pending.Write(bytes,pos,size);
   if(end<0)break;
   Emit();pos=end+1;
  }
  if(count==0&&pending.Length>0)Emit();
  return result.ToArray();
  void Emit(){
   var raw=Encoding.UTF8.GetString(pending.GetBuffer(),0,(int)pending.Length);
   pending.SetLength(0);
   result.Write(Encoding.UTF8.GetBytes(events?Line(raw.TrimEnd('\r'))+"\n":Edit(raw)));
  }
 }
}
