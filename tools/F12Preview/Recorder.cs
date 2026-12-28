using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
namespace ConfigurationManagerZhCn;

class PreviewTexture2D(Color color)
{
    public Color Tint = color;
    public static PreviewTexture2D whiteTexture = new(Color.white);
}
class PreviewRectOffset { public int left, top, right, bottom; }
class PreviewGUIStyle
{
    public class State
    {
        public Color textColor = Color.white;
        public PreviewTexture2D background;
        public State Copy() => (State)MemberwiseClone();
    }
    public State normal = new(), active = new(), focused = new(), hover = new(),
        onNormal = new(), onActive = new(), onHover = new(), onFocused = new();
    public PreviewRectOffset padding = new(), margin = new(), border = new();
    public object font;
    public int fontSize = 13;
    public float fixedHeight;
    public bool wordWrap, stretchWidth, richText;
    public FontStyle fontStyle;
    public TextClipping clipping;
    public TextAnchor alignment;
    public Vector2 contentOffset;
    public float CalcHeight(object o, float w) => 30;
    public PreviewGUIStyle() {}
    public PreviewGUIStyle(PreviewGUIStyle parent)
    {
        foreach (var f in typeof(PreviewGUIStyle).GetFields())
        {
            var value = f.GetValue(parent);
            f.SetValue(this, value is State state ? state.Copy() : value);
        }
    }
}
class PreviewGUISkin
{
    public PreviewGUIStyle label = new(), box = new(), window = new(), button = new(),
        textField = new(), textArea = new(), toggle = new();
    public object font;
    public HideFlags hideFlags;
}
class PreviewGUIContent(string value, object image=null, string help="")
{
    public string text=value, tooltip=help;
    public static PreviewGUIContent none = new("");
}
static class PreviewGUI
{
    public static PreviewGUISkin skin = new();
    public static bool enabled = true, changed;
    public static Color color = Color.white, contentColor = Color.white, backgroundColor = Color.white;
    public static Matrix4x4 matrix;
    public delegate void WindowFunction(int id);
    public static void DrawTexture(params object[] args) {}
    public static void Label(params object[] args) {}
}
static class PreviewGUILayoutUtility
{
    public static float Progress;
    public static Rect GetRect(float width, float height, params object[] args)
    {
        var node=PreviewGUILayout.Add("meter",null,null,args);
        node.Fraction=Progress;
        node.H=(int)height;
        return default;
    }
}
record PreviewGUILayoutOption(string Key,int Value);
static class PreviewGUILayout
{
    public static Node Root;
    static Stack<Node> stack = new();
    public static Node Record(Action draw)
    {
        PreviewGUI.enabled=true;
        Root=new Node { Kind="v", Style=PreviewGUI.skin.window };
        stack.Clear();
        stack.Push(Root);
        draw();
        if(stack.Count!=1) throw new Exception("Unbalanced layout");
        return Root;
    }
    public static Node Add(string kind,object label,PreviewGUIStyle fallback,params object[] args)
    {
        var node = new Node { Kind=kind, Style=fallback, Enabled=PreviewGUI.enabled,
            Text=label is PreviewGUIContent c ? c.text ?? "" : label?.ToString() ?? "" };
        foreach(var arg in args.SelectMany(a=>a is object[] list?list:new[]{a}))
        {
            if(arg is PreviewGUIStyle style) node.Style=style;
            if(arg is PreviewGUILayoutOption o)
                switch(o.Key)
                {
                    case "w": node.W=o.Value;break;
                    case "h": node.H=o.Value;break;
                    case "min": node.Min=o.Value;break;
                    case "max": node.Max=o.Value;break;
                    case "grow": node.Grow=o.Value>0;break;
                    case "fit": node.Fit=o.Value==0;break;
                }
        }
        stack.Peek().Children.Add(node);
        return node;
    }
    public static PreviewGUILayoutOption Width(float v)=>new("w",(int)v);
    public static PreviewGUILayoutOption Height(float v)=>new("h",(int)v);
    public static PreviewGUILayoutOption MinHeight(float v)=>new("min",(int)v);
    public static PreviewGUILayoutOption MaxHeight(float v)=>new("max",(int)v);
    public static PreviewGUILayoutOption MinWidth(float v)=>new("minWidth",(int)v);
    public static PreviewGUILayoutOption ExpandHeight(bool v)=>new("grow",v?1:0);
    public static PreviewGUILayoutOption ExpandWidth(bool v)=>new("fit",v?1:0);
    public static void BeginVertical(params object[] args)=>stack.Push(Add("v",null,null,args));
    public static void BeginHorizontal(params object[] args)=>stack.Push(Add("h",null,null,args));
    public static Vector2 BeginScrollView(Vector2 scroll,params object[] args)
    {
        stack.Push(Add("scroll",null,null,args));
        return scroll;
    }
    static void End(string kind) {if(stack.Pop().Kind!=kind)throw new Exception("Bad "+kind);}
    public static void EndScrollView()=>End("scroll");
    public static void EndHorizontal()=>End("h");
    public static void EndVertical()=>End("v");
    public static void FlexibleSpace()=>Add("flex",null,null);
    public static void Space(float v)=>Add("space",null,null,Width(v),Height(v));
    public static void Label(object label,params object[] args)=>Add("label",label,PreviewGUI.skin.label,args);
    public static string Click;
    public static bool Button(object label,params object[] args)
    {
        var button=Add("button",label,PreviewGUI.skin.button,args);
        if(!button.Enabled || Click==null || button.Text!=Click)return false;
        Click=null;
        return true;
    }
    public static bool Toggle(bool v,object label,params object[] args)
    { Add("toggle",label,PreviewGUI.skin.toggle,args).On=v;return v; }
    public static string TextArea(string v,params object[] args)
    { Add("field",v,PreviewGUI.skin.textArea,args);return v; }
    public static string TextField(string v,params object[] args)
    { Add("field",v,PreviewGUI.skin.textField,args);return v; }
    public static string PasswordField(string v,char c,params object[] args)
    { TextField(string.IsNullOrEmpty(v)?"":"●●●●",args);return v; }
    public static float HorizontalSlider(float v,float min,float max,params object[] args)
    { var node=Add("slider",null,null,args);node.H=16;node.Fraction=max==min?0:(v-min)/(max-min);return v; }
    public static Rect Window(int id,Rect rect,PreviewGUI.WindowFunction fn,params object[] args)=>rect;
}
class Node
{
    public string Kind, Text="";
    public PreviewGUIStyle Style;
    public List<Node> Children=new();
    public bool Enabled=true, Fit,Grow,On;
    public int W,H,Min,Max=100000;
    public float Fraction=.5f;
}
