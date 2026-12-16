using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Globalization;
using System.Windows.Media;

partial class Desktop {
 static readonly CultureInfo Ru=CultureInfo.GetCultureInfo("ru-RU");
 static string Exact(long n)=>n.ToString("N0",Ru);
 static string Compact(long n){
  foreach(var (factor,suffix) in new (long,string)[]{(1000000000," млрд"),(1000000," млн"),(10000," тыс.")})
   if(n>=factor)return (n/(factor==10000?1000d:factor)).ToString("0.##",Ru)+suffix;
  return Exact(n);
 }
 static string Elapsed(long ms){
  var ts=TimeSpan.FromMilliseconds(ms);
  return ms switch{0=>"—",<1000=>ms+" мс",<60000=>ts.Seconds+" с",_=>$"{(int)ts.TotalMinutes} мин {ts.Seconds} с"};
 }
 static Border Figure(string label,string value,string tip,string color=white){
  var number=T(value,19,color,true);
  var text=T(label,13,muted);
  return new Border{Child=Stack(number,Space(5),text),ToolTip=tip,Padding=new(4,2,4,2)};
 }
 int chartMode;
 string? filterAccount,filterRole,filterModel;
 void TokenPage(){
  var block=Stack();body.Children.Add(block);
  long previous=-1;var day=DateOnly.MinValue;
  void Draw(){
   var today=DateOnly.FromDateTime(DateTime.Now);
   if(previous==api.Tokens.Version&&day==today)return;
   previous=api.Tokens.Version;day=today;
   var all=api.Tokens.Rows();block.Children.Clear();
   ComboBox Filter(string title,IEnumerable<string> options,string? current,Action<string?> pick){
    string[] choices=options.Distinct().Order().ToArray();
    var combo=Select(new[]{title}.Concat(choices),current??title);
    combo.ToolTip=title;combo.Margin=new(0,0,9,16);
    combo.SelectionChanged+=(_,_)=>{if(combo.SelectedIndex<0)return;pick(combo.SelectedIndex==0?null:choices[combo.SelectedIndex-1]);previous=-1;Draw();};
    return combo;
   }
   block.Children.Add(Split(Filter("Все аккаунты",all.Select(x=>x.Account).Concat(cfg.Accounts.Select(x=>x.Name)),filterAccount,x=>filterAccount=x),
    Filter("Все роли",["Talker","Worker","Прямой"],filterRole,x=>filterRole=x),
    Filter("Все модели",all.Select(x=>x.Model),filterModel,x=>filterModel=x)));
   var rows=all.Where(r=>(filterAccount==null||r.Account==filterAccount)&&(filterRole==null||r.Role==filterRole)&&(filterModel==null||r.Model==filterModel)).ToArray();
   var days=rows.GroupBy(x=>x.Day).ToDictionary(g=>g.Key,g=>g.Sum(r=>r.Total));
   var (best,current)=TokenBook.Streak(days.Where(p=>p.Value>0).Select(p=>p.Key),today);
   long total=rows.Sum(r=>r.Total),peak=days.Values.DefaultIfEmpty().Max(),longest=rows.Select(r=>r.Longest).DefaultIfEmpty().Max();
   var band=Split(Figure("За всё время",Compact(total),Exact(total),blue),
    Figure("Рекорд за день",Compact(peak),peak==0?"—":days.First(p=>p.Value==peak).Key.ToString("dd.MM.yyyy")+" · "+Exact(peak)),
    Figure("Самый долгий запрос",Elapsed(longest),Exact(longest)+" мс"),
    Figure("Лучшая серия",best+" дн.","Дней подряд с расходом токенов"),
    Figure("Текущая серия",current+" дн.","Учитываются дни до сегодня или вчера",green));
   block.Children.Add(Surface(band,16));
   block.Children.Add(Cost(rows,today));
   var chart=Stack();var modes=Row();
   var card=Stack(Pair(T("Активность токенов",19,white,true),modes),Space(16),chart);
   void Render(){
    chart.Children.Clear();modes.Children.Clear();
    var names=new[]{"По дням","По неделям","Накопительно"};
    for(int i=0;i<3;i++){
     int mode=i;var btn=Btn(names[i],()=>{chartMode=mode;Render();},chartMode==i);
     btn.Padding=new(10,6,10,6);btn.FontSize=13;btn.Margin=new(4,0,0,0);modes.Children.Add(btn);
    }
    const int weeks=53;
    var start=today.AddDays(-((int)today.DayOfWeek+6)%7-7*(weeks-1));
    var totals=Enumerable.Range(0,weeks).Select(i=>Enumerable.Range(0,7).Sum(j=>days.GetValueOrDefault(start.AddDays(7*i+j)))).ToArray();
    var axis=new Grid();
    for(int i=0;i<weeks;i++)axis.ColumnDefinitions.Add(new());
    int lastMonth=-4;
    for(int i=0;i<weeks;i++){
     var d=start.AddDays(i*7);if(d.Day>7)continue;
     int position=Math.Min(i,weeks-3);
     if(position-lastMonth<3)continue;
     lastMonth=position;
     var month=T(d.ToString("MMM",Ru).TrimEnd('.'),12,muted);
     Grid.SetColumn(month,position);Grid.SetColumnSpan(month,3);axis.Children.Add(month);
    }
    string[] palette=["#403C59","#50598B","#566FA5","#588BD2","#64B9F0","#93ECFD"];
    if(chartMode==0){
     long max=days.Where(p=>p.Key>=start&&p.Key<=today).Select(p=>p.Value).DefaultIfEmpty().Max();
     var matrix=new UniformGrid{Columns=weeks,Rows=7,Height=105};
     for(int row=0;row<7;row++)for(int col=0;col<weeks;col++){
      var d=start.AddDays(col*7+row);var count=days.GetValueOrDefault(d);
      int level=count==0||max==0?0:Math.Clamp((int)Math.Ceiling(5*Math.Sqrt((double)count/max)),1,5);
      var cell=new Border{Margin=new(1.4),CornerRadius=new(3),Background=d>today?Brushes.Transparent:B(palette[level]),BorderBrush=B(white),BorderThickness=new(d==today?1:0)};
      if(d<=today)cell.ToolTip=d.ToString("dddd, d MMMM yyyy",Ru)+"  ·  "+Exact(count)+" ток.";
      ToolTipService.SetInitialShowDelay(cell,100);
      matrix.Children.Add(cell);
     }
     chart.Children.Add(matrix);
    }else{
     long sum=days.Where(p=>p.Key<start).Sum(p=>p.Value);
     if(chartMode==2)for(int i=0;i<weeks;i++)totals[i]=sum+=totals[i];
     long max=totals.DefaultIfEmpty().Max();
     var bars=new UniformGrid{Columns=weeks,Rows=1,Height=105};
     for(int i=0;i<weeks;i++){
      var d=start.AddDays(i*7);var end=d.AddDays(6);if(end>today)end=today;
      var bar=new Border{VerticalAlignment=VerticalAlignment.Bottom,Height=totals[i]==0?2:Math.Max(3,104d*totals[i]/max),Margin=new(1.5,0,1.5,0),CornerRadius=new(3),Background=totals[i]==0?B(palette[0]):Glass.Fade(90,"#85E5FD","#887CE3")};
      bars.Children.Add(new Border{Background=Brushes.Transparent,Child=bar,ToolTip=(chartMode==2?"По ":d.ToString("dd.MM")+" — ")+end.ToString("dd.MM.yyyy")+"  ·  "+Exact(totals[i])+" ток."});
     }
     chart.Children.Add(bars);
    }
    chart.Children.Add(Space(6));chart.Children.Add(axis);chart.Children.Add(Space(12));
    var scale=Row(T("Меньше  ",12,muted));
    foreach(var shade in palette)scale.Children.Add(new Border{Width=11,Height=11,CornerRadius=new(3),Margin=new(1,3,1,0),Background=B(shade)});
    scale.Children.Add(T("  Больше",12,muted));
    chart.Children.Add(Pair(T(start.ToString("dd.MM.yyyy")+"   —   "+today.ToString("dd.MM.yyyy"),13,muted),chartMode==0?scale:T(chartMode==1?"Сумма за неделю":"Итого к концу недели",13,muted)));
   }
   Render();block.Children.Add(Surface(card));
   var known=rows.Sum(r=>r.Known);var missing=rows.Sum(r=>r.Unknown);
   Border Item(string text,long n)=>Figure(text,Compact(n),Exact(n));
   block.Children.Add(Surface(Stack(Pair(T("Состав расхода",18,white,true),T("Сегодня   "+Exact(days.GetValueOrDefault(today)),15,blue,true)),Divider(),
    Split(Item("Входные",rows.Sum(x=>x.Input)),Item("Из них из кэша",rows.Sum(x=>x.Cached)),Item("Выходные",rows.Sum(x=>x.Output)),Item("Из них на рассуждения",rows.Sum(x=>x.Reasoning))),
    Divider(),T($"Запросы с данными   {Exact(known)}        Без данных   {Exact(missing)}",14,missing>0?amber:muted))));
   block.Children.Add(Hint(known==0?"Нет данных о токенах. Счётчик заполнится после первого ответа с полем usage.":"Только запросы через JullyApi с момента обновления. Кэш и рассуждения уже входят в итог. Наведите курсор для точных значений."));
   if(api.Tokens.Warning!="")block.Children.Add(T(api.Tokens.Warning,14,danger));
  }
  Draw();refresh=Draw;
 }
}
