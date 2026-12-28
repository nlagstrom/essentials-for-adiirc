using System;
using System.Windows.Forms;
using System.Linq;
using System.Runtime.Remoting.Proxies;
using System.Runtime.Remoting.Messaging;
using AdiIRCAPIv2.Interfaces;
using Essentials;
class Stub:RealProxy {
 public bool tls,online;public object server=null;
 public Stub(Type t):base(t){}
 public override IMessage Invoke(IMessage m){
  var call=(IMethodCallMessage)m;object v=null;
  switch(call.MethodName){case "get_ConnectedAt":v=DateTime.Today;break;case "SendRaw":raw=(string)call.Args[0];v=true;break;
   case "get_Server":v=server;break;
   case "get_Nick":v="Anna";break;
   case "get_Network":v="Test";break;
   case "get_Port":v=Convert.ChangeType(6697,((System.Reflection.MethodInfo)call.MethodBase).ReturnType);break;
   case "get_IsUsingSsl":v=tls;break;
   case "get_IsConnected":v=online;break;
  }
  return new ReturnMessage(v,null,0,call.LogicalCallContext,call);
 }
  public string raw;
 static void Assert(bool b){if(!b)throw new Exception("Test failed");}
 static T Field<T>(object target,string name){return (T)target.GetType().GetField(name,System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).GetValue(target);}
 static void Call(object target,string method,params object[] args){target.GetType().GetMethod(method,System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).Invoke(target,args);}
 [STAThread] static void Main(){
  var x=new Stub(typeof(IServer)){tls=true,online=true};var y=new Stub(typeof(IServer)){tls=true,online=true};
  using(var a=new Chat((IServer)x.GetTransparentProxy(),"Bob"))
  using(var b=new Chat((IServer)y.GetTransparentProxy(),"Anna")){
   Call(a,"Handshake",true); Assert(x.raw.StartsWith("PRIVMSG Bob :+EK3I "));
   b.Incoming(x.raw.Split(':')[1]);Call(b,"Handshake",false);
   Assert(y.raw.StartsWith("PRIVMSG Anna :+EK3A "));
   a.Incoming(y.raw.Split(':')[1]);
   var fp=Field<string>(a,"check");Assert(fp.Length==32&&fp==Field<string>(b,"check"));
   Assert(!Field<TextBox>(a,"draft").Enabled);
   Call(a,"Handshake",false);Assert(!Field<TextBox>(a,"draft").Enabled);
   b.Incoming(x.raw.Split(':')[1]);Assert(!Field<TextBox>(b,"draft").Enabled);
   Call(b,"Handshake",false);a.Incoming(y.raw.Split(':')[1]);
   Assert(Field<TextBox>(a,"draft").Enabled && Field<TextBox>(b,"draft").Enabled);
   Field<TextBox>(a,"draft").Text="Hej världen 🐸";Call(a,"SendText");
   Assert(x.raw.StartsWith("PRIVMSG Bob :+EP3 ")&&!x.raw.Contains("Hej"));
   b.Incoming(x.raw.Split(':')[1]);var log=Field<TextBox>(b,"log").Text;Assert(log.Contains("Hej världen 🐸"));
   b.Incoming(x.raw.Split(':')[1]);Assert(log==Field<TextBox>(b,"log").Text);
   Field<TextBox>(b,"draft").Text="Hej tillbaka";Call(b,"SendText");a.Incoming(y.raw.Split(':')[1]);Assert(Field<TextBox>(a,"log").Text.Contains("Hej tillbaka"));
   var before=x.raw;Field<TextBox>(a,"draft").Text=new string('a',181);Call(a,"SendText");Assert(x.raw==before);x.tls=false;Field<TextBox>(a,"draft").Text="test";Call(a,"SendText");Assert(x.raw==before);
  }
  Console.WriteLine("PASS PM3 / two chat windows / pair, compare, bidirectional, replay, TLS loss");
 }
}


