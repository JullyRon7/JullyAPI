using System.Globalization;
using System.Windows;
using System.Windows.Controls;

static class ApiEstimate {
 // Standard short-context USD per million, 16 Dec 2026.
 public static decimal? Price(TokenDay r){
  if(r.Known==0||r.Input+r.Output!=r.Total||r.Cached>r.Input)return null;
  (decimal input,decimal cached,decimal output)=r.Model switch{
   "gpt-6.1-sol" or "gpt-6.2-sol"=>(2m,.10m,10m),
   "gpt-6.3-astra"=>(8m,.40m,40m),
   "gpt-6.1-terra"=>(1m,.05m,5m),
   "gpt-6-luna"=>(.1m,.01m,.5m),
   _=>(0m,0m,0m)
  };
  if(input==0)return null;
  return ((r.Input-r.Cached)*input+r.Cached*cached+r.Output*output)/1000000m;
 }
}

partial class Desktop {
 void Preferences(){
  string[] options=["Без ограничений","30 минут","1 час","3 часа","Своё время","Как в Flecten"];
  int[] seconds=[0,1800,3600,10800,-2,-1];
  int index=Array.IndexOf(seconds,cfg.WorkerSeconds);
  var pick=Select(options,options[index<0?4:index]);
  var minutes=new TextBox{Text=(cfg.WorkerSeconds>0?cfg.WorkerSeconds/60:60).ToString(),ToolTip="От 1 до 1440 минут"};
  var custom=Stack(Space(10),Hint("Время в минутах от 1 до 1440"),minutes);
  void Toggle()=>custom.Visibility=pick.SelectedIndex==4?Visibility.Visible:Visibility.Collapsed;
  pick.SelectionChanged+=(_,_)=>Toggle();Toggle();
  var rate=new TextBox{Text=cfg.RubRate.ToString("0.####",Ru),ToolTip="Сколько рублей за доллар"};
  void Save(){
   int limit=seconds[pick.SelectedIndex];
   if(limit==-2){
    if(!int.TryParse(minutes.Text,out int count)||count<1||count>1440){notice.Text="Введите от 1 до 1440 минут";return;}
    limit=count*60;
   }
   if(!decimal.TryParse(rate.Text.Trim().Replace(',','.'),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var rub)||rub<=0||rub>100000){notice.Text="Проверьте курс доллара";return;}
   Change(()=>{cfg.WorkerSeconds=limit;cfg.RubRate=decimal.Round(rub,6);});
  }
  body.Children.Add(Card(H("Время работы Worker"),Hint("Действует при запуске и продолжении задачи через flecten-talker. Заменяет таймер, даже если его указали в чате. Остальные ограничения Flecten и провайдера сохраняются."),
   pick,custom,Divider(),H("Курс доллара для расчёта API"),Hint("Рублей за 1 доллар США. Начальное значение по ЦБ РФ на 16.12.2026. Курс обновляется вручную."),rate,Space(10),Row(Btn("Сохранить параметры",Save,true))));
 }
 void SwitchTo(Account account){
  try{
   Change(()=>{cfg.SwitchBoth(account);focus=account;});
   notice.Text=account.Name+"   ·   Talker + Worker";
  }catch(InvalidOperationException e){notice.Text=e.Message;}
 }
 Border Switcher(){
  var controls=new WrapPanel();
  foreach(var a in cfg.Accounts){
   bool both=cfg.Talker.Account==a.Name&&cfg.Worker.Account==a.Name&&cfg.Active==a.Name;
   var button=Btn((both?"✓   ":"")+a.Name,()=>SwitchTo(a),both);
   button.ToolTip=both?"Обе роли используют этот аккаунт":"Переключить Talker, Worker и прямые запросы";
   button.IsEnabled=a.Plan?.Access!="";
   controls.Children.Add(button);
  }
  return Surface(Stack(Pair(T("Аккаунт для обеих ролей",17,white,true),Link("Раздельно",()=>ShowPage(2))),Space(8),controls,
   T("Для новых запросов Talker, Worker и прямых вызовов. Модели и усилие сохраняются.",13,muted)),16);
 }
 Border Cost(TokenDay[] rows,DateOnly today){
  var priced=rows.Where(r=>ApiEstimate.Price(r)!=null).ToArray();
  string Money(decimal n,string unit)=>n.ToString(n>0&&n<.01m?"N6":"N2",Ru)+" "+unit;
  decimal Sum(IEnumerable<TokenDay> group)=>group.Sum(r=>ApiEstimate.Price(r)??0);
  Border Amount(string title,TokenDay[] group){
   var usd=Sum(group);
   return new Border{Padding=new(4),Child=Stack(T(title,14,muted),Space(5),T(group.Length==0?"—":Money(usd,"$"),23,blue,true),
    T(group.Length==0?"Нет данных":Money(usd*cfg.RubRate,"₽"),15,white))};
  }
  var panel=Stack(Pair(T("Эквивалент OpenAI API",18,white,true),Link("Курс доллара",()=>ShowPage(6))),Divider(),
   Split(Amount("Сегодня",priced.Where(x=>x.Day==today).ToArray()),Amount("За 30 дней",priced.Where(x=>x.Day>=today.AddDays(-29)&&x.Day<=today).ToArray()),Amount("За всё время",priced)));
  foreach(var group in priced.GroupBy(x=>x.Model).OrderByDescending(g=>Sum(g))){
   var usd=Sum(group);panel.Children.Add(Space(9));
   panel.Children.Add(Pair(T(group.Key,14),T(Money(usd,"$")+"    ·    "+Money(usd*cfg.RubRate,"₽"),14,white,true)));
  }
  long skipped=rows.Sum(r=>r.Unknown)+rows.Where(x=>ApiEstimate.Price(x)==null).Sum(r=>r.Known);
  panel.Children.Add(Divider());
  if(skipped>0)panel.Children.Add(T("Без тарифа или данных о расходе   "+Exact(skipped)+" запр.",14,amber));
  panel.Children.Add(T($"Оценка по стандартным тарифам на 16.12.2026 для короткого контекста. По моделям показан итог за всё время. Без доплат за инструменты и запись кэша. 1 $ ≈ {cfg.RubRate.ToString("0.####",Ru)} ₽.",13,muted));
  return Surface(panel);
 }
}
