using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
static class PlanTests {
 static void Assert(bool value){if(!value)throw new Exception("OAuth check failed");}
 static void Reject(Action f){try{f();}catch(LoginError){return;}throw new Exception("Invalid input accepted");}
 public static async Task Run(){
  using var timer=new CancellationTokenSource(10000);
  using var http=new HttpClient(new HttpClientHandler{UseProxy=false});
  var ready=new TaskCompletionSource<string>();
  var flow=ChatGPT.Callback("random-state",null,timer.Token,uri=>ready.SetResult(uri));
  var u=await ready.Task;
  Assert((int)(await http.GetAsync(u+"?state=wrong&code=a&client_id=b")).StatusCode==400);
  await http.GetAsync(u+"?state=random-state&code=a&client_id=b");
  Assert(await flow==("a","b"));
  ready=new();
  flow=ChatGPT.Callback("state2","b",timer.Token,uri=>ready.SetResult(uri));
  await http.GetAsync(await ready.Task+"?state=state2&code=a&client_id=c");
  try{await flow;throw new Exception("Wrong client accepted");}catch(LoginError){}
  using var rsa=RSA.Create(2048);
  string Encode(byte[] b)=>Convert.ToBase64String(b).TrimEnd('=').Replace('+','-').Replace('/','_');
  var key=rsa.ExportParameters(false);
  var keys=new JsonArray(new JsonObject{["kid"]="one",["alg"]="RS256",["kty"]="RSA",["n"]=Encode(key.Modulus!),["e"]=Encode(key.Exponent!)});
  var header=Encode(Encoding.UTF8.GetBytes("""{"alg":"RS256","kid":"one"}"""));
  var claims=new JsonObject{["iss"]="https://auth.openai.com",["aud"]="b",["sub"]="user1",["nonce"]="n",["exp"]=DateTimeOffset.UtcNow.ToUnixTimeSeconds()+300};
  var data=header+"."+Encode(Encoding.UTF8.GetBytes(claims.ToJsonString()));
  var jwt=data+"."+Encode(rsa.SignData(Encoding.ASCII.GetBytes(data),HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1));
  Assert(ChatGPT.Verify(jwt,"b","n",keys).Item1=="user1");
  Reject(()=>ChatGPT.Verify(jwt,"b","bad",keys));
  Reject(()=>ChatGPT.Verify(jwt,"other","n",keys));
  Reject(()=>ChatGPT.Verify(data+"."+Encode(new byte[256]),"b","n",keys));
  var r=new Registration("b","user1","","","","",0,"");
  var grant=JsonNode.Parse("""{"scope":"openid","expires_in":3600,"access_token":"sample1","refresh_token":"sample2"}""")!;
  Reject(()=>ChatGPT.Tokens(grant,r));
  grant["scope"]="openid resource.invoke chatgpt.tokens.use.direct";
  var first=ChatGPT.Tokens(grant,r);
  grant["refresh_token"]="new";grant["access_token"]="sample3";
  var next=ChatGPT.Tokens(grant,first);
  Assert(next.Refresh=="new");
  var cfg=new Config();
  cfg.Accounts.Add(new Account("ChatGPT 1",ChatGPT.Api,""){Plan=next});
  cfg.Accounts.Add(new Account("ChatGPT 2",ChatGPT.Api,""){Plan=first with{Client="c",Subject="user2"}});
  cfg.Save();var saved=Config.Load();
  Assert(saved.Host==cfg.Host&&saved.Accounts.Count==2);
  Assert(await ChatGPT.Bearer(saved,saved.Accounts[0],timer.Token)=="sample3");
  Assert(await ChatGPT.Bearer(saved,saved.Accounts[1],timer.Token)=="sample1");
  var body=JsonNode.Parse("""{"stream":true,"max_output_tokens":400,"input":[{"role":"system","content":"Hi"}],"tools":[{"type":"function","name":"read"}]}""")!.AsObject();
  ChatGPT.Prepare(body);
  Assert(body["store"]!.GetValue<bool>()==false&&body["max_output_tokens"]==null&&body["tools"]![0]!["type"]!.ToString()=="namespace"&&body["input"]![0]!["role"]!.ToString()=="developer");
  body["stream"]=false;Reject(()=>ChatGPT.Prepare(body));
  var astra=JsonNode.Parse("""{"model":"gpt-6.3-astra","stream":true,"input":"test","reasoning":{"effort":"high"},"tools":[{"type":"function","name":"read"}]}""")!.AsObject();
  Reject(()=>Astra.Apply(astra,"persistent",false));
  Astra.Apply(astra,"persistent",true);
  Astra.Apply(astra,"persistent",true);
  ChatGPT.Prepare(astra);
  Assert(astra["reasoning"]!["effort"]==null&&astra["tools"]!.AsArray().Count==2&&astra["tools"]![0]!["type"]!.ToString()=="clock"&&astra["tools"]![1]!["type"]!.ToString()=="namespace");
  astra["model"]="gpt-6.1-sol";Reject(()=>Astra.Apply(astra,"persistent",true));
  Console.WriteLine("OAuth loopback, state, client, signature, nonce, audience, scopes, 2 profiles, rotation parsing and Responses adaptation OK");
 }
}
