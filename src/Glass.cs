using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;

sealed class Glass:Border {
 System.Windows.Media.Imaging.BitmapSource? lens;
 Rect bounds;
 Size lastSize;
 public void UpdateLens(){
  if(Parent==null||Window.GetWindow(this)?.Content is not FrameworkElement root)return;
  var origin=TranslatePoint(new Point(),root);
  if(origin.Y+ActualHeight<0||origin.Y>root.ActualHeight){lens=null;return;}
  if(lens==null||Math.Abs(bounds.Y-origin.Y)>1)InvalidateVisual();
 }
 public int Tint {get;init;}
 Point? pointer;
 static Color C(string value)=>(Color)ColorConverter.ConvertFromString(value);
 internal static LinearGradientBrush Fade(double angle,params string[] colors){
  var stops=new GradientStopCollection();
  for(int i=0;i<colors.Length;i++)stops.Add(new(C(colors[i]),(double)i/(colors.Length-1)));
  var brush=new LinearGradientBrush(stops,angle);brush.Freeze();return brush;
 }
 static RadialGradientBrush Glow(string color,double x,double y,double radius){
  var c=C(color);
  return new RadialGradientBrush(c,Color.FromArgb(0,c.R,c.G,c.B)){
   Center=new(x,y),GradientOrigin=new(x,y),RadiusX=radius,RadiusY=radius};
 }
 protected override void OnMouseMove(MouseEventArgs e){
  base.OnMouseMove(e);if(!SystemParameters.ClientAreaAnimation)return;
  var p=e.GetPosition(this);
  if(pointer==null||(p-pointer.Value).Length>5){pointer=p;InvalidateVisual();}
 }
 protected override void OnMouseLeave(MouseEventArgs e){base.OnMouseLeave(e);pointer=null;InvalidateVisual();}
 protected override void OnRender(DrawingContext dc){
  double w=ActualWidth,h=ActualHeight;
  if(w<4||h<4)return;
  double radius=Math.Min(CornerRadius.TopLeft,Math.Min(w,h)/2);
  var rect=new Rect(.65,.65,w-1.3,h-1.3);
  var shape=new RectangleGeometry(rect,radius,radius);
  dc.PushClip(shape);
  bool feature=Tint is 1 or 2;
  Brush fill=Tint switch{
   1=>Fade(28,"#6454B2","#A958AC","#6858B7","#376CAF"),
   2=>Fade(14,"#7A58B6","#AD57AB","#AB518D"),
   3=>Fade(85,"#A0242344","#98191737"),
   _=>Fade(65,"#643B365B","#88242143","#73282545")
  };
  if(!feature&&Window.GetWindow(this)?.Content is FrameworkElement root&&root.ActualWidth>0&&root.ActualHeight>0){
   var origin=TranslatePoint(new Point(),root);
   if(origin.Y+h>=0&&origin.Y<root.ActualHeight&&w*h<2300000){
    var next=new Rect(origin,RenderSize);
    if(lens==null||next!=bounds||lastSize!=root.RenderSize){
     bounds=next;lastSize=root.RenderSize;
     lens=Optics.Lens((int)Math.Ceiling(w),(int)Math.Ceiling(h),origin,lastSize,radius);
    }
    dc.DrawImage(lens,new Rect(0,0,w,h));
   }
  }
  dc.DrawRectangle(fill,null,rect);
  if(feature){
   dc.DrawRectangle(Glow(Tint==1?"#EE5EE7F7":"#A99A86FF",.44,-.16,.65),null,rect);
   dc.DrawRectangle(Glow("#C7FF86C6",.2,1.14,.68),null,rect);
   dc.DrawRectangle(Glow(Tint==1?"#9168F3FF":"#A6FF87C9",1,.69,.45),null,rect);
   for(int i=0;i<26;i++){
    double k=i/25d;
    double lens=pointer is {} pos?Math.Exp(-Math.Pow((pos.Y/h-k)*3,2))*(pos.X/w-.45)*.38:0;
    var pen=new Pen(new SolidColorBrush(C(Tint==1?"#4EE3F7FF":"#60562D8B")),.9);
    var path=new StreamGeometry();
    using(var ctx=path.Open()){
     ctx.BeginFigure(new(w*(.12+k*.43),h*1.14),false,false);
     ctx.BezierTo(new(w*(.89-lens),h*(.45+k*.88)),new(w*(.52+k*.5+lens),h*(-.07+k*.86-lens)),new(w*1.1,h*(.05+k*.8)),true,false);
    }
    dc.DrawGeometry(null,pen,path);
   }
   dc.DrawRectangle(Fade(0,"#6F352458","#35292854","#00292854"),null,rect);
  }
  dc.DrawRectangle(Fade(88,"#10FFFFFF","#02FFFFFF","#00000000","#0A111125"),null,rect);
  dc.Pop();
  var edge=Fade(54,feature?"#DDFFFFFF":"#A7EBF9FF","#24FFFFFF","#3CF1DFFF",feature?"#9AF2FEFF":"#86CEBDFF");
  dc.DrawGeometry(null,new Pen(edge,1.15),shape);
  if(pointer is {} point){
   var reflection=Glow("#C8EEFBFF",point.X,point.Y,115);reflection.MappingMode=BrushMappingMode.Absolute;
   dc.DrawGeometry(null,new Pen(reflection,1.25),shape);
  }
  if(feature)dc.DrawRoundedRectangle(null,new Pen(Fade(83,"#4AFFFFFF","#00FFFFFF","#19CAEEFF"),2),new Rect(2,2,w-4,h-4),radius-1,radius-1);
 }
}

