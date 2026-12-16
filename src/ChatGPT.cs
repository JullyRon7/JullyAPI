using System.Net;
using System.Net.Http;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

record Registration(string Client,string Subject,string Email,string IdToken,string Access,string Refresh,long Expires,string Scopes);
class LoginError(string message):Exception(message);
static partial class ChatGPT {
 public const string Api="https://api.openai.com/v1";
 const string Issuer="https://auth.openai.com",Dynamic="dynamic_agent_client";
 static readonly HttpClient http=new(new SocketsHttpHandler{UseCookies=false,AllowAutoRedirect=false}){Timeout=TimeSpan.FromSeconds(30),MaxResponseContentBufferSize=1024*1024};
 static string Encode(byte[] b)=>Convert.ToBase64String(b).TrimEnd('=').Replace('+','-').Replace('/','_');
 static byte[] Decode(string s)=>Convert.FromBase64String(s.Replace('-','+').Replace('_','/')+new string('=',(4-s.Length%4)%4));
 static string RandomValue()=>Encode(RandomNumberGenerator.GetBytes(32));
 static long Now=>DateTimeOffset.UtcNow.ToUnixTimeSeconds();
 static string Read(JsonNode? n,string key)=>n?[key]?.GetValue<string>()??"";
 static void Check(bool ok,string msg="Не удалось подтвердить личность аккаунта."){if(!ok)throw new LoginError(msg);}
 internal static (string,string) Verify(string jwt,string client,string nonce,JsonArray keys){
  var p=jwt.Split('.');Check(p.Length==3);
  var header=JsonNode.Parse(Decode(p[0]));
  string kid=Read(header,"kid");Check(kid!=""&&Read(header,"alg")=="RS256");
  var key=keys.FirstOrDefault(x=>Read(x,"kid")==kid&&Read(x,"kty")=="RSA"&&Read(x,"alg")=="RS256");
  Check(key!=null);
  using var rsa=RSA.Create();
  rsa.ImportParameters(new RSAParameters{Modulus=Decode(Read(key,"n")),Exponent=Decode(Read(key,"e"))});
  Check(rsa.VerifyData(Encoding.ASCII.GetBytes(p[0]+"."+p[1]),Decode(p[2]),HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1));
  var claims=JsonNode.Parse(Decode(p[1]))!;
  Check(Read(claims,"iss")==Issuer&&Read(claims,"nonce")==nonce&&Read(claims,"sub")!="");
  Check(claims["aud"] is JsonArray arr?arr.Count==1&&arr[0]?.GetValue<string>()==client:Read(claims,"aud")==client);
  Check(claims["exp"]?.GetValue<long>()>Now && (claims["nbf"]?.GetValue<long>()??0)<=Now+30);
  return (Read(claims,"sub"),Read(claims,"email"));
 }
 static async Task<JsonNode> Exchange(Dictionary<string,string> form,CancellationToken ct){
  form["resource"]=Api;
  using var response=await http.PostAsync(Issuer+"/api/accounts/oauth/token",new FormUrlEncodedContent(form),ct);
  Check(response.IsSuccessStatusCode,"OpenAI отклонил обмен кода или обновление сессии. Войдите повторно.");
  return JsonNode.Parse(await response.Content.ReadAsStringAsync(ct))!;
 }
 internal static Registration Tokens(JsonNode json,Registration prior){
  var scope=Read(json,"scope");if(json["scope"]==null)scope=prior.Scopes;
  Check(scope.Split(' ').Contains("chatgpt.tokens.use.direct"),"OpenAI не предоставил разрешение использовать план ChatGPT.");
  var refresh=Read(json,"refresh_token");if(refresh=="")refresh=prior.Refresh;
  long ttl=json["expires_in"]?.GetValue<long>()??0;
  Check(ttl>0&&Read(json,"access_token")!=""&&refresh!="","OpenAI вернул неполные данные сессии.");
  return prior with{Access=Read(json,"access_token"),Refresh=refresh,Expires=Now+ttl,Scopes=scope};
 }
 internal static async Task<(string,string)> Callback(string state,string? client,CancellationToken ct,Action<string> open){
  var b=WebApplication.CreateSlimBuilder(new WebApplicationOptions{Args=[],ContentRootPath=AppContext.BaseDirectory});
  b.Configuration.Sources.Clear();b.Logging.ClearProviders();
  b.WebHost.ConfigureKestrel(k=>k.Listen(IPAddress.Loopback,0));
  await using var callback=b.Build();
  var result=new TaskCompletionSource<(string,string)>(TaskCreationOptions.RunContinuationsAsynchronously);
  callback.Run(async c=>{
   var q=c.Request.Query;
   c.Response.Headers.CacheControl="no-store";c.Response.Headers["Referrer-Policy"]="no-referrer";
   if(c.Request.Method!="GET"||c.Request.Host.Host!="127.0.0.1"||c.Request.Path!="/auth/callback"||q["state"].ToString()!=state){c.Response.StatusCode=400;return;}
   string id=q["client_id"].ToString();if(id=="")id=client??"";
   string code=q["code"].ToString();
   bool ok=!q.ContainsKey("error")&&code!=""&&id!=""&&id!=Dynamic&&(client==null||client==id);
   c.Response.ContentType="text/plain; charset=utf-8";
   await c.Response.WriteAsync(ok?"Вернитесь в JullyApi для проверки входа. Эту вкладку можно закрыть.":"Вход не выполнен. Вернитесь в JullyApi.");
   if(ok)result.TrySetResult((code,id));else result.TrySetException(new LoginError("Вход отменён или регистрация не подтверждена."));
  });
  await callback.StartAsync(ct);
  try{open(callback.Urls.Single()+"/auth/callback");return await result.Task.WaitAsync(ct);}
  finally{await callback.StopAsync();}
 }
 public static async Task<Registration> Login(string host,Registration? old,CancellationToken ct){
  string state=RandomValue(),nonce=RandomValue(),verifier=RandomValue(),redirect="";
  var (code,id)=await Callback(state,old?.Client,ct,uri=>{
   redirect=uri;
   var query=new Dictionary<string,string>{
    ["client_id"]=old?.Client??Dynamic,["ext_agent_host_id"]=host,["response_type"]="code",
    ["redirect_uri"]=uri,["scope"]="openid profile email offline_access resource.invoke chatgpt.tokens.use.direct",
    ["resource"]=Api,["state"]=state,["nonce"]=nonce,["code_challenge_method"]="S256",
    ["code_challenge"]=Encode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)))
   };
   if(old==null)query["agent_name_hint"]="JullyApi";
   else if(old.IdToken!="")query["id_token_hint"]=old.IdToken;
   var url=Issuer+"/api/accounts/authorize?"+string.Join("&",query.Select(x=>x.Key+"="+Uri.EscapeDataString(x.Value)));
   Process.Start(new ProcessStartInfo(url){UseShellExecute=true});
  });
  var token=await Exchange(new(){["grant_type"]="authorization_code",["client_id"]=id,["code"]=code,["code_verifier"]=verifier,["redirect_uri"]=redirect},ct);
  var jwt=Read(token,"id_token");
  var jwks=JsonNode.Parse(await http.GetStringAsync(Issuer+"/.well-known/jwks.json",ct))!;
  var (sub,email)=Verify(jwt,id,nonce,jwks["keys"]!.AsArray());
  Check(old==null||old.Subject==sub,"Выбран другой аккаунт. Добавьте его отдельно.");
  return Tokens(token,new(id,sub,email,jwt,"","",0,""));
 }
}

