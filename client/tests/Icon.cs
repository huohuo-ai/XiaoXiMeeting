using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
class IconArt {
 public static void Main(){
  int[] sizes={16,32,48,64,128,256};
  using(var stream=File.Create(@"desktop\App.ico"))using(var writer=new BinaryWriter(stream)){
   writer.Write((ushort)0);writer.Write((ushort)1);writer.Write((ushort)sizes.Length);
   int off=6+16*sizes.Length;
   foreach(var n in sizes){
    using(var bitmap=new Bitmap(n,n))using(var g=Graphics.FromImage(bitmap))using(var p=new GraphicsPath())using(var data=new MemoryStream()){
     g.SmoothingMode=SmoothingMode.AntiAlias;g.ScaleTransform(n/64f,n/64f);
     p.AddArc(1,1,34,34,180,90);p.AddArc(29,1,34,34,270,90);p.AddArc(29,29,34,34,0,90);p.AddArc(1,29,34,34,90,90);
     p.CloseFigure();g.FillPath(new SolidBrush(Color.FromArgb(16,70,63)),p);
     using(var pen=new Pen(Color.FromArgb(136,231,202),5)){
      pen.StartCap=pen.EndCap=LineCap.Round;var len=new[]{4,11,18,9,4};
      for(int i=0;i<5;i++)g.DrawLine(pen,14+i*9,32-len[i],14+i*9,32+len[i]);
     }
     bitmap.Save(data,ImageFormat.Png);
     writer.Write((byte)n);writer.Write((byte)n);writer.Write((short)0);writer.Write((ushort)1);writer.Write((ushort)32);
     writer.Write((int)data.Length);writer.Write(off);
     long current=stream.Position;stream.Position=off;writer.Write(data.ToArray());off+=(int)data.Length; stream.Position=current;
    }
   }
  }
 }
}
