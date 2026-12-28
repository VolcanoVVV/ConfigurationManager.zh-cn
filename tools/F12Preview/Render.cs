using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.IO;
using System.Text.RegularExpressions;
namespace ConfigurationManagerZhCn;

// A measured approximation of Unity's GUILayout. It uses the real theme and records both
// the available scroll viewport and the complete content so tall pages can be inspected.
static class Render
{
    static readonly Dictionary<(int,bool),Font> Fonts=new();
    static Font Face(PreviewGUIStyle s)
    {
        var key=(Math.Max(10,s.fontSize), s.fontStyle==UnityEngine.FontStyle.Bold);
        if(!Fonts.TryGetValue(key,out var f))
            Fonts[key]=f=new Font("Microsoft YaHei UI",key.Item1,key.Item2?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);
        return f;
    }
    static Color Ink(UnityEngine.Color c)=>Color.FromArgb((int)(255*c.r),(int)(255*c.g),(int)(255*c.b));
    static void Box(Graphics g,Rectangle r,Color c)
    {
        if(r.Width<1||r.Height<1)return;
        using var brush=new SolidBrush(c);
        using var path=new GraphicsPath();
        int d=Math.Min(10,Math.Min(r.Width,r.Height));
        path.AddArc(r.X,r.Y,d,d,180,90);path.AddArc(r.Right-d,r.Y,d,d,270,90);
        path.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);path.AddArc(r.X,r.Bottom-d,d,d,90,90);
        path.CloseFigure();g.FillPath(brush,path);
    }
    static int FullWidth(Graphics g,Node n)
    {
        if(n.W>0)return n.W;
        if(n.Style==null)return 0;
        return (int)Math.Ceiling(g.MeasureString(n.Text,Face(n.Style),10000,StringFormat.GenericTypographic).Width)
            +n.Style.padding.left+n.Style.padding.right+4;
    }
    static int Gap(Node a,Node b,bool row)
    {
        var m=a.Style?.margin;var k=b.Style?.margin;
        return row?Math.Max(m?.right??0,k?.left??0):Math.Max(m?.bottom??0,k?.top??0);
    }
    static readonly List<string> Warnings=new();
    static int Layout(Graphics g, Node n,int x,int y,int w,int h,bool paint)
    {
        var s=n.Style;
        var pad=s?.padding??new PreviewRectOffset();
        var state=n.On?s?.onNormal:s?.normal;
        var width=Math.Max(1,w-pad.left-pad.right);
        var height=h-pad.top-pad.bottom;
        if(paint && state?.background!=null) Box(g,new Rectangle(x,y,w,h),Ink(state.background.Tint));
        x+=pad.left; y+=pad.top;
        if(n.Kind is "h" or "v" or "scroll")
        {
            bool row=n.Kind=="h";
            var items=n.Children;
            var gaps=items.Skip(1).Select((b,i)=>Gap(items[i],b,row)).Append(0).ToArray();
            int remaining=width-gaps.Sum();
            int[] widths=new int[items.Count], heights=new int[items.Count];
            int free=0;
            for(int i=0;i<items.Count;i++)
            {
                var child=items[i];
                int fixedW=child.Fit?FullWidth(g,child):child.W;
                if(row && fixedW==0) free++;
                widths[i]=row?fixedW:(fixedW>0?Math.Min(width,fixedW):width);
                remaining-=widths[i];
            }
            if(row && paint && remaining<0)Warnings.Add("row overflow "+(-remaining));
            int fill=0;
            for(int i=0;i<items.Count;i++)
            {
                var child=items[i];
                if(widths[i]==0 && row)
                {
                    widths[i]=Math.Max(1,remaining/free--);
                    remaining-=widths[i];
                }
                if(!row&&child.Grow&&child.H==0&&h>0)fill++;
                else heights[i]=Layout(g,child,0,0,widths[i],0,false);
            }
            int used=row?heights.DefaultIfEmpty().Max():heights.Sum()+gaps.Sum();
            int desired=used+pad.top+pad.bottom;
            if(n.Kind=="scroll" && paint && used>height+3)
            {
                Box(g,new Rectangle(x+width-5,y,4,Math.Max(12,height*height/used)),Color.FromArgb(91,108,126));
                Warnings.Add("scroll "+height+"/"+used);
            }
            if(paint)
            {
                var restore=g.Save();
                g.SetClip(new Rectangle(x,y,width,Math.Max(1,height)),CombineMode.Intersect);
                for(int i=0;i<items.Count;i++)
                {
                    var child=items[i];
                    int ch=child.Grow && child.H==0?(row?height:Math.Max(1,(height-used)/Math.Max(1,fill))):heights[i];
                    Layout(g,child,x,y,widths[i],ch,true);
                    if(row)x+=widths[i]+gaps[i];else y+=ch+gaps[i];
                }
                g.Restore(restore);
            }
            return n.H>0?n.H:Math.Clamp(desired,n.Min,n.Max);
        }
        if(s==null)
        {
            if(paint && (n.Kind=="meter"||n.Kind=="slider"))
            {
                Box(g,new Rectangle(x,y+h/2-2,w,4),Color.FromArgb(76,90,107));
                Box(g,new Rectangle(x,y+h/2-2,(int)(w*n.Fraction),4),Ink(TranslationPanelTheme.PickerOutlineColor));
            }
            return n.H;
        }
        var text=s.richText?Regex.Replace(n.Text,"<[^>]*>",""):n.Text;
        var font=Face(s);
        if(n.Kind=="toggle"&&s==PreviewGUI.skin.toggle)
        {
            if(paint)Box(g,new Rectangle(x,y+3,14,14),n.On?Ink(TranslationPanelTheme.PickerOutlineColor):Color.SlateGray);
            width=Math.Max(1,width-20);x+=20;
        }
        using var fmt=new StringFormat(StringFormat.GenericTypographic);
        fmt.Trimming=StringTrimming.EllipsisCharacter;
        if(!s.wordWrap)fmt.FormatFlags|=StringFormatFlags.NoWrap;
        if(s.alignment==UnityEngine.TextAnchor.MiddleCenter)fmt.Alignment=StringAlignment.Center;
        if(s.alignment is UnityEngine.TextAnchor.MiddleLeft or UnityEngine.TextAnchor.MiddleCenter)fmt.LineAlignment=StringAlignment.Center;
        var size=g.MeasureString(text.Length==0?"汉":text,font,width,fmt);
        var natural=(int)Math.Ceiling(size.Height)+pad.top+pad.bottom;
        if(paint)
        {
            if(n.Kind=="button" && (size.Height>height+3||!s.wordWrap && FullWidth(g,n)>w+5))
                Warnings.Add("clip "+text);
            var c=Ink(state.textColor);
            using var brush=new SolidBrush(n.Enabled?c:Color.FromArgb(110,c));
            g.DrawString(text,font,brush,new RectangleF(x,y,width,Math.Max(1,height)),fmt);
        }
        return n.H>0?n.H:Math.Clamp(s.fixedHeight>0?(int)s.fixedHeight:natural,n.Min,n.Max);
    }
    public static readonly List<string> Report=new();
    static readonly List<string> Files=new();
    public static void Sheets(string folder,int count)
    {
        using var font=new Font("Microsoft YaHei UI",12,FontStyle.Bold,GraphicsUnit.Pixel);
        for(int i=0;i<count;i+=10)
        {
            using var bitmap=new Bitmap(1450,1130);
            using var g=Graphics.FromImage(bitmap);
            g.Clear(Color.FromArgb(12,16,22));
            g.InterpolationMode=InterpolationMode.HighQualityBicubic;
            for(int j=0;j<Math.Min(count-i,10);j++)
            {
                var path=Files[i+j];
                using var img=Image.FromFile(path);
                int x=290*(j%5),y=565*(j/5);
                float k=Math.Min(280f/img.Width,534f/img.Height);
                g.DrawString(Path.GetFileNameWithoutExtension(path),font,Brushes.White,x+6,y+3);
                g.DrawImage(img,x+5,y+25,img.Width*k,img.Height*k);
            }
            bitmap.Save(Path.Combine(folder,"sheet"+(i/10+1)+".png"),ImageFormat.Png);
        }
    }
    public static void Save(string path,Node root,int width,int height)
    {
        using var bmp=new Bitmap(width,height);
        using var g=Graphics.FromImage(bmp);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        g.Clear(Color.FromArgb(15,20,26));
        Warnings.Clear();
        Layout(g,root,0,0,width,height,true);
        bmp.Save(path,ImageFormat.Png);
        Files.Add(path);
        if(Warnings.Any(message=>message.StartsWith("clip ")||message.StartsWith("row overflow ")))
            Console.WriteLine(Path.GetFileName(path)+" "+string.Join("; ",Warnings));
        Report.Add(Path.GetFileName(path)+" "+string.Join("; ",Warnings));
        // Use a taller viewport to inspect below the fold without replacing the original image.
        var full=Layout(g,root,0,0,width,0,false);
        if(full>height+3 && Warnings.Any(w=>w.StartsWith("scroll ")))
        {
            using var tall=new Bitmap(width,full+4);
            using var canvas=Graphics.FromImage(tall);
            canvas.SmoothingMode=g.SmoothingMode;
            canvas.TextRenderingHint=g.TextRenderingHint;
            canvas.Clear(Color.FromArgb(15,20,26));
            Layout(canvas,root,0,0,width,tall.Height,true);
            var folder=Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(path),"full"));
            tall.Save(Path.Combine(folder.FullName,Path.GetFileName(path)),ImageFormat.Png);
        }
    }
}
