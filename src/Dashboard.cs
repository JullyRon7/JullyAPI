using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Interop;

partial class Desktop {
 const string amber="#FFB340",danger="#FF6961";
 [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int value,int size);
 DateTime nextCheck=DateTime.MinValue;
 string quotaStatus="Нажмите «Обновить», чтобы проверить лимиты в Codex.";
 bool checking;
 Account? focus;
 static FrameworkElement Space(double h)=>new Border{Height=h};
 static Grid Pair(UIElement left,UIElement right){
  var g=new Grid();g.ColumnDefinitions.Add(new());g.ColumnDefinitions.Add(new(){Width=GridLength.Auto});
  Grid.SetColumn(right,1);g.Children.Add(left);g.Children.Add(right);return g;
 }
 static UniformGrid Split(params UIElement[] items){
  var p=new UniformGrid{Rows=1,Columns=items.Length};foreach(var i in items)p.Children.Add(i);return p;
 }
 static TextBlock Glyph(string s,string color,int size=18){
  var t=T(s,size,color);t.FontFamily=new("Segoe MDL2 Assets");return t;
 }
 static void WebUsage(){
  try{Process.Start(new ProcessStartInfo("https://chatgpt.com/settings/usage"){UseShellExecute=true});}
  catch{MessageBox.Show("Откройте https://chatgpt.com/settings/usage в браузере.");}
 }
 void Tick(){
  if(cfg.Poll&&api.App!=null&&!checking&&DateTime.Now>=nextCheck)_=CheckPlans(false);
  if(IsVisible)refresh?.Invoke();
 }
 async Task CheckPlans(bool manual){
  if(checking)return;
  checking=true;
  var plans=cfg.Accounts.Where(a=>a.Plan is {Access.Length:>0}).ToArray();
  quotaStatus="Проверяю лимиты через Codex…";
  if(manual)notice.Text=quotaStatus;
  try{
   quotaStatus=plans.Length==0?"Нет подключённых аккаунтов ChatGPT.":await CodexUsage.Refresh(cfg,api);
  }catch{quotaStatus="Не удалось получить лимиты Codex. Проверьте вход и подключение.";}
  finally{
   checking=false;nextCheck=DateTime.Now.AddMinutes(3);
   if(manual)notice.Text=quotaStatus;
   refresh?.Invoke();
  }
 }
 static Border Surface(UIElement element,double padding=20)=>new Glass{Child=element,Padding=new(padding),CornerRadius=new(21),Margin=new(0,0,0,18)};
 static Border Divider()=>new(){Height=1,Margin=new(0,15,0,15),Background=B("#29E4DAFF")};
 static Border Tile(string symbol,string color,double size=29){
  var icon=Glyph(symbol,white,(int)(size*.59));icon.HorizontalAlignment=HorizontalAlignment.Center;
  return new Border{Child=icon,Background=B(color),CornerRadius=new(size*.26),Width=size,Height=size,Margin=new(0,0,12,0)};
 }
 static Button Link(string s,Action click){
  var b=Btn(s,click);b.Foreground=B(blue);b.Background=Brushes.Transparent;b.FontWeight=FontWeights.Normal;b.FontSize=15;b.Margin=new(0);b.Padding=new(0,5,0,5);return b;
 }
 static Grid Section(string name,FrameworkElement? action=null){
  var t=T(name,19,white,true);var g=Pair(t,action??Space(0));g.Margin=new(4,4,4,10);return g;
 }
 static Border Rule(double left=0)=>new(){Height=1,Background=B("#29E4DAFF"),Margin=new(left,0,0,0)};
 static Grid Setting(string symbol,string color,string label,FrameworkElement trailing){
  var row=Pair(Row(Tile(symbol,color),T(label,16)),trailing);row.Margin=new(0,10,0,10);row.MinHeight=31;return row;
 }
 static Border Group(params UIElement[] rows){
  var p=Surface(Stack(rows),0);p.Padding=new(18,2,18,2);return p;
 }
 void Home(){
  var cols=new Grid();
  cols.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});
  cols.ColumnDefinitions.Add(new(){Width=new(21)});
  cols.ColumnDefinitions.Add(new(){Width=new(1.05,GridUnitType.Star)});
  var left=Stack();var right=Stack();Grid.SetColumn(right,2);cols.Children.Add(left);cols.Children.Add(right);body.Children.Add(cols);
  var accounts=cfg.Accounts.Where(a=>a.Plan!=null).ToArray();
  if(focus==null||!accounts.Contains(focus))focus=accounts.FirstOrDefault(x=>x.Name==cfg.Active)??accounts.FirstOrDefault();
  var target=focus;
  var name=T(target?.Name??"Подписка ChatGPT",23,white,true);
  name.TextTrimming=TextTrimming.CharacterEllipsis;name.TextWrapping=TextWrapping.NoWrap;
  var mark=Glyph("\uE8D7",white,25);
  var label=Pair(T("ChatGPT",15,white,true),mark);
  var status=target==null?"Аккаунт не подключён":target.Plan!.Access==""?"Нужен повторный вход":$"Доступно моделей   {target.Models.Length}";
  var cover=new Glass{Tint=1,CornerRadius=new(22),Padding=new(21,17,21,19),Child=Stack(label,Space(29),name,Space(5),T(status,14))};
  var meters=Stack();
  var action=Btn("Расход в ChatGPT  ↗",WebUsage,true);action.Margin=new(0,14,0,0);action.Height=43;
  var head=Pair(T("Лимиты",21,white,true),Row(Link("Обновить",async ()=>await CheckPlans(true)),T("    "),Link("Все аккаунты",()=>ShowPage(7))));
  var primary=Stack(cover,Space(17),head);
  if(target!=null){
   if(accounts.Length>1){
    var picker=Select(accounts.Select(x=>x.Name),target.Name);picker.Margin=new(0,9,0,0);
    picker.SelectionChanged+=(_,_)=>{if(picker.SelectedIndex>=0){focus=accounts[picker.SelectedIndex];ShowPage(0);}};
    primary.Children.Add(picker);
   }
   void Paint(){
    var now=DateTimeOffset.Now;meters.Children.Clear();
    foreach(bool weekly in new[]{false,true}){
     var snap=weekly?target.Usage.Week:target.Usage.Short;
     bool valid=snap!=null&&!snap.Expired(now);
     var tone=!valid?muted:snap!.Left<=10?danger:snap.Left<=20?amber:white;
     var heading=Pair(T(weekly?"Неделя":"5 часов",16,white,true),T(valid?$"{snap!.Left:0.#}% осталось":"Нет данных",15,tone,true));
     var bar=new Grid{Height=8};bar.Children.Add(new Border{Background=B("#29E8E5FF"),CornerRadius=new(5)});
     if(valid){
      var fill=new Grid();
      fill.ColumnDefinitions.Add(new(){Width=new(snap!.Left,GridUnitType.Star)});
      fill.ColumnDefinitions.Add(new(){Width=new(100-snap.Left,GridUnitType.Star)});
      fill.Children.Add(new Border{Background=snap.Left<=20?B(tone):Glass.Fade(0,weekly?"#C695FF":"#F799DB",weekly?"#7ECAFF":"#B494FF","#72F1FD"),CornerRadius=new(5)});
      bar.Children.Add(fill);
     }
     var detail=valid?snap!.Reset is {} end?"Сброс через "+Remaining(end,now):"Сброс неизвестен":snap==null?"Остаток не передан":"Нужны свежие данные";
     var source=snap==null?"":snap.Source+" · "+snap.At.LocalDateTime.ToString("HH:mm");
     meters.Children.Add(Stack(Space(17),heading,Space(9),bar,Space(7),Pair(T(detail,13,muted),T(source,12,muted))));
    }
    if(target.Usage.Last429!=null)meters.Children.Add(T("HTTP 429  ·  Проверьте лимиты",14,amber));
   }
   Paint();refresh+=Paint;
   primary.Children.Add(meters);primary.Children.Add(action);
  }else{
   primary.Children.Add(Space(14));primary.Children.Add(Hint("Подключите ChatGPT для отслеживания лимитов. Для других провайдеров используйте API-ключ."));
   primary.Children.Add(Btn("Продолжить с ChatGPT",async ()=>await SignIn(),true));
   primary.Children.Add(Btn("＋  Добавить аккаунт",Add));
  }
  left.Children.Add(Surface(primary));
  var addr=T(Gateway.Url,16,white,true);addr.FontFamily=new("Consolas");
  left.Children.Add(Surface(Stack(Pair(T("Локальный API",17,white,true),Glyph("\uE968",blue)),Space(10),addr,Space(10),Pair(Link("Копировать адрес",()=>Copy(Gateway.Url)),Link("Копировать ключ",()=>Copy(cfg.Secret))))));
  var calls=T("",34,white,true);var errors=T("",14,white,true);
  void Stats(){lock(api.History){calls.Text=api.Total.ToString("N0");errors.Text="Ошибки   "+api.Failed;}}
  Stats();refresh+=Stats;
  var stats=new Glass{Tint=2,CornerRadius=new(21),Margin=new(0,0,0,18),Padding=new(22,18,22,18),Child=Stack(Pair(T("Запросы за сеанс",16,white,true),Glyph("\uE9D9",white,21)),Space(8),calls,Space(14),Row(T("Аккаунты   "+cfg.Accounts.Count+"        ",14,white,true),errors))};
  if(cfg.Accounts.Count>1)right.Children.Add(Switcher());
  right.Children.Add(stats);
  Grid Role(string label,Route route,string color,string symbol){
   var details=Stack(T(label,14,muted),Space(3),T(route.Model==""?"Не настроено":route.Model,16,white,true));
   return Pair(Row(Tile(symbol,color,34),details),T(route.Account,14,muted));
  }
  right.Children.Add(Surface(Stack(Pair(T("Модели",19,white,true),Glyph("\uE8B1",blue)),Space(20),Role("Talker",cfg.Talker,"#7858B3","\uE8F2"),Divider(),Role("Worker",cfg.Worker,"#397CA7","\uE943"),Divider(),Link("Настроить модели",()=>ShowPage(2)))));
  var latest=Stack();
  long count=-1;
  void History(){
   lock(api.History){
    if(count==api.Total)return;count=api.Total;
    latest.Children.Clear();
    if(count==0)latest.Children.Add(Hint("Здесь появятся последние запросы Flecten."));
    foreach(var item in api.History.Take(3)){
     latest.Children.Add(Space(9));
     latest.Children.Add(Pair(Row(T(item.Time.ToString("HH:mm")+"     ",14,muted),T(item.Path,14,white,true)),T(item.Status+"   ·   "+item.Ms+" мс",13,item.Status>=400?danger:green)));
    }
   }
  }
  History();refresh+=History;
  right.Children.Add(Surface(Stack(Pair(T("Активность",18,white,true),Link("История",()=>ShowPage(4))),Space(7),latest)));
 }
 static string Remaining(DateTimeOffset until,DateTimeOffset now){
  var t=until-now;
  if(t.TotalDays>=1)return $"{t.Days} д {t.Hours} ч";
  if(t.TotalHours>=1)return $"{t.Hours} ч {t.Minutes} мин";
  if(t.TotalMinutes>=1)return $"{t.Minutes} мин";
  return $"{Math.Max(0,t.Seconds)} с";
 }
 static Border Meter(bool weekly,Snapshot? snap,DateTimeOffset now){
  bool expired=snap?.Expired(now)==true;
  bool valid=snap!=null&&!expired;
  string accent=weekly?"#79E6FF":"#F5A0DA";
  string color=!valid?muted:snap!.Left<=10?danger:snap.Left<=20?amber:accent;
  var ring=new Grid{Width=94,Height=94,Margin=new(0,0,16,0)};
  ring.Children.Add(new Ellipse{Stroke=B(valid?(weekly?"#1D3D47":"#584370"):"#373739"),StrokeThickness=9});
  if(valid&&snap!.Left>0){
   double angle=Math.Min(.99999,snap.Left/100)*2*Math.PI;
   var f=new PathFigure{StartPoint=new Point(47,4.5)};
   f.Segments.Add(new ArcSegment(new Point(47+42.5*Math.Sin(angle),47-42.5*Math.Cos(angle)),new Size(42.5,42.5),0,angle>Math.PI,SweepDirection.Clockwise,true));
   ring.Children.Add(new System.Windows.Shapes.Path{Data=new PathGeometry([f]),Stroke=B(color),StrokeThickness=9,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round});
  }
  var pct=T(valid?$"{snap!.Left:0.#}%":"—",valid&&snap!.Left%1!=0?17:21,white,true);pct.HorizontalAlignment=HorizontalAlignment.Center;ring.Children.Add(pct);
  var detail=!valid?(expired?"Ожидание обновления":"Нет данных о лимите"):snap!.Reset is {} end?"Сброс через "+Remaining(end,now):"Время сброса неизвестно";
  var info=T(detail,14,valid?white:muted);
  if(snap?.Reset is {} date)info.ToolTip=date.LocalDateTime.ToString("dd.MM.yyyy HH:mm:ss");
  string source=snap==null?"Сверьте с ChatGPT":snap.Source+"  ·  "+snap.At.LocalDateTime.ToString(snap.At.LocalDateTime.Date==DateTime.Today?"HH:mm":"dd.MM HH:mm");
  var title=T((weekly?"Неделя":"5 часов")+(valid?"  ·  остаток":""),16,white,true);
  var caption=Stack(title,Space(5),info,Space(5),T(source,13,muted));caption.VerticalAlignment=VerticalAlignment.Center;
  var row=new DockPanel();row.Children.Add(ring);row.Children.Add(caption);
  return new Border{Child=row,BorderBrush=B("#29E4DAFF"),BorderThickness=new(weekly?1:0,0,0,0),Padding=weekly?new(22,0,0,0):new(0,0,9,0)};
 }
 void Watch(StackPanel panel,Account a,bool detail=false){
  string? last=null;
  void Paint(){
   var now=DateTimeOffset.Now;
   var u=a.Usage;
   string key=$"{u.Short}|{u.Week}|{u.Last429}|{now.ToUnixTimeSeconds()/10}|{quotaStatus}";
   if(last==key)return;last=key;
   panel.Children.Clear();
   panel.Children.Add(Split(Meter(false,u.Short,now),Meter(true,u.Week,now)));
   if(u.Last429 is {} when429){
    var warning=T($"HTTP 429 в {when429.LocalDateTime:HH:mm}   ·   "+(u.Retry is {} end&&end>now?"Повтор через "+Remaining(end,now):"Проверьте квоту и частоту запросов"),13,amber);
    warning.Margin=new(0,10,0,0);panel.Children.Add(warning);
   }
   if(detail){
    var note=T(new[]{u.Short,u.Week}.Any(s=>s?.Source=="Codex")?"Источник — Codex. Время последнего замера указано у каждого периода.":"Если данных нет, проверьте, что в Codex выбран этот аккаунт.",13,muted);
    note.Margin=new(0,12,0,0);panel.Children.Add(note);
   }
  }
  Paint();refresh+=Paint;
 }
 void Limits(){
  var plans=cfg.Accounts.Where(a=>a.Plan!=null).ToArray();
  body.Children.Add(Row(Btn("Расход в ChatGPT  ↗",WebUsage,true),Btn("Обновить",async ()=>await CheckPlans(true)),Btn("Уведомления",()=>ShowPage(6))));
  var info=Hint(quotaStatus);body.Children.Add(info);refresh+=()=>info.Text=quotaStatus;
  body.Children.Add(Hint("Codex передаёт остаток только для своего текущего аккаунта Plus. "+(cfg.Poll?"Обновление каждые 3 минуты при работающем шлюзе.":"Фоновая проверка выключена.")));
  if(plans.Length==0)body.Children.Add(Card(H("Подключите ChatGPT"),Hint("Остаток подписки отслеживается отдельно от лимитов API-ключей."),Row(Btn("Продолжить с ChatGPT",async ()=>await SignIn(),true))));
  foreach(var a in plans){
   var panel=new StackPanel();
   string roles=string.Join("  +  ",new[]{cfg.Talker.Account==a.Name?"Talker":"",cfg.Worker.Account==a.Name?"Worker":""}.Where(x=>x!=""));
   var title=Stack(T(a.Name,18,white,true),T(a.Plan!.Access==""?"Выполнен выход":roles==""?"ChatGPT":roles,13,muted));
   body.Children.Add(Surface(Stack(Pair(title,Link("Внести остаток",()=>Manual(a))),Space(20),panel)));
   Watch(panel,a,true);
  }
  foreach(var a in cfg.Accounts.Where(x=>x.Plan==null)){
   var value=Hint("");
   void Paint()=>value.Text=a.Limits==""?"Нет данных о лимитах API":a.Limits;
   Paint();refresh+=Paint;
   body.Children.Add(Card(H(a.Name+"   ·   API"),value));
  }
 }
 void Manual(Account a){
  refresh=null;body.Children.Clear();scroll.ScrollToTop();
  var percentage=new TextBox();var reset=new TextBox();
  var which=Select(["5 часов","Неделя"],"5 часов");
  void Save(){
   if(!double.TryParse(percentage.Text.Replace(',','.'),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out double left)||left<0||left>100){notice.Text="Укажите остаток от 0 до 100.";return;}
   if(!DateTime.TryParseExact(reset.Text.Trim(),"dd.MM.yyyy HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.AssumeLocal,out var end)||end<=DateTime.Now||end>DateTime.Now.AddMinutes(which.SelectedIndex==0?301:10081)){notice.Text="Проверьте дату сброса. Она должна быть в пределах выбранного периода.";return;}
   api.Record(a,which.SelectedIndex==1,new(left,DateTimeOffset.Now,end,"Вручную"));ShowPage(7);
  }
  body.Children.Add(Card(H(a.Name+"   ·   Снимок лимита"),Hint("Укажите остаток из настроек ChatGPT. Снимок не учитывает последующий расход. Новые данные сервера заменят его автоматически."),Row(Btn("Открыть ChatGPT  ↗",WebUsage)),Space(12),T("Период"),which,T("Осталось, %"),percentage,T("Сброс по местному времени, ДД.ММ.ГГГГ ЧЧ:ММ"),reset,Row(Btn("Сохранить",Save,true),Btn("Отмена",()=>ShowPage(7)))));
 }
}



