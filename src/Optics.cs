using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// A shared scene in normalized window coordinates. Never samples the Windows desktop.
static class Optics {
 const int W=1200,H=900;
 static readonly int[] clear=new int[W*H],frost=new int[W*H];
 static int Pixel(double r,double g,double b)=>
  unchecked((int)0xff000000)|(Math.Clamp((int)r,0,255)<<16)|(Math.Clamp((int)g,0,255)<<8)|Math.Clamp((int)b,0,255);
 static double Bell(double x)=>Math.Exp(-x*x);
 internal static readonly Lazy<ImageBrush> scene=new(Build);
 internal static ImageBrush Background=>scene.Value;
 static ImageBrush Build(){
  Parallel.For(0,W,i=>{
   double x=i/(double)W;
   double crest=.44+.28*Math.Cos(x*4.9-.3)-.32*x;
   double fold=.85-.26*Math.Sin(x*4.7-2.8);
   for(int j=0;j<H;j++){
    double y=j/(double)H;
    double d=y-crest;
    double ribbon=Bell(d/(d<0?.16:.042))*(.65+.35*Math.Cos(x*8));
    double sky=Bell((x-.82)*3.2)*Bell((y-.06)*4);
    double violet=Bell((d+.12)*3);
    double pink=Bell((y-fold)/(y<fold?.052:.17))*Bell((x-.61)*2);
    double azure=Bell((x-.08)*4)*Bell((y-.7)*3.5);
    clear[j*W+i]=Pixel(26+29*violet+31*ribbon+110*pink+8*sky,22+26*violet+62*ribbon+30*pink+30*sky+49*azure,51+51*violet+104*ribbon+63*pink+57*sky+65*azure);
   }
  });
  var tmp=new int[clear.Length];
  Blur(clear,tmp,1,W,H);Blur(tmp,frost,W,H,W);
  Blur(frost,tmp,1,W,H);Blur(tmp,frost,W,H,W);
  var brush=new ImageBrush(Bitmap(W,H,clear));brush.Freeze();return brush;
 }
 static void Blur(int[] src,int[] dest,int stride,int n,int rows){
  const int radius=15,width=31;
  Parallel.For(0,rows,y=>{
   int start=stride==1?y*n:y;
   int rr=0,gg=0,bb=0;
   void Add(int x,int sign){
    int rgb=src[start+stride*Math.Clamp(x,0,n-1)];
    rr+=((rgb>>16)&255)*sign;gg+=((rgb>>8)&255)*sign;bb+=(rgb&255)*sign;
   }
   for(int k=-radius;k<=radius;k++)Add(k,1);
   for(int x=0;x<n;x++){
    dest[start+x*stride]=Pixel(rr/width,gg/width,bb/width);
    Add(x-radius,-1);Add(x+radius+1,1);
   }
  });
 }
 static BitmapSource Bitmap(int w,int h,int[] pixels){
  var img=BitmapSource.Create(w,h,96,96,PixelFormats.Bgr32,null,pixels,w*4);img.Freeze();return img;
 }
 public static BitmapSource Lens(int w,int h,Point origin,Size size,double radius){
  var pixels=new int[w*h];
  double sx=W/size.Width,sy=H/size.Height;
  double rx=w*.5-radius,ry=h*.5-radius;
  Parallel.For(0,h,y=>{
   double py=y+.5-h*.5,dy=Math.Abs(py)-ry;
   for(int x=0;x<w;x++){
    double px=x+.5-w*.5,dx=Math.Abs(px)-rx;
    double ax=Math.Max(dx,0),ay=Math.Max(dy,0);
    double len=Math.Sqrt(ax*ax+ay*ay);
    double edge=radius-len-Math.Min(0,Math.Max(dx,dy));
    double bend=Math.Clamp(1-edge/15,0,1);
    double nx=len>0?ax/len*Math.Sign(px):0,ny=len>0?ay/len*Math.Sign(py):0;
    double shift=bend*bend*28;
    int ix=Math.Clamp((int)((origin.X+x-nx*shift)*sx),0,W-1);
    int iy=Math.Clamp((int)((origin.Y+y-ny*shift)*sy),0,H-1);
    int k=iy*W+ix,raw=clear[k],blurred=frost[k];
    double shine=bend*bend*(9+54*Math.Pow(Math.Abs(nx*.62+ny*.78),6));
    double glint=shine+7*Bell((edge-4)/2.6);
    double a=.64*bend,b=.76-a;
    pixels[y*w+x]=Pixel(((raw>>16)&255)*a+((blurred>>16)&255)*b+glint+11,((raw>>8)&255)*a+((blurred>>8)&255)*b+glint+11,(raw&255)*a+(blurred&255)*b+glint+17);
   }
  });
  return Bitmap(w,h,pixels);
 }
}

