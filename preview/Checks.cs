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
  switch(call.MethodName){case "get_ConnectedAt":v=DateTime.Today;break;case "SendRaw":raw=(string)call.Args[0];sent.Add(raw);v=true;break;
   case "get_Server":v=server;break;
   case "get_Name":case "get_Nick":v=nick;break;case "get_Users":v=users;break;
   case "get_Network":v=network;break;
   case "get_Port":v=Convert.ChangeType(6697,((System.Reflection.MethodInfo)call.MethodBase).ReturnType);break;
   case "get_IsUsingSsl":v=tls;break;
   case "get_IsConnected":v=online;break;
  }
  return new ReturnMessage(v,null,0,call.LogicalCallContext,call);
 }
  public string nick="Anna",profile;public System.Collections.Generic.List<IChannelUser> users=null;public string network,raw;public System.Collections.Generic.List<string> sent=new System.Collections.Generic.List<string>();
 static void Assert(bool b){if(!b)throw new Exception("Test failed");}
 static T Field<T>(object target,string name){return (T)target.GetType().GetField(name,System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).GetValue(target);}
 static void Call(object target,string method,params object[] args){target.GetType().GetMethod(method,System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).Invoke(target,args);}
  static void CheckRound(string dir,int expected){
  var x=new Stub(typeof(IServer)){tls=true,online=true};var y=new Stub(typeof(IServer)){tls=true,online=true};
  x.network="A";y.network="B";
  using(var a=new Chat((IServer)x.GetTransparentProxy(),"Bob"))
  using(var b=new Chat((IServer)y.GetTransparentProxy(),"Anna")){
   Call(a,"Handshake",true); Assert(x.raw.StartsWith("PRIVMSG Bob :+EK4I "));
   b.Incoming(Frame(x));Call(b,"Handshake",false);
   var proofB=Frame(y);
   a.Incoming(y.sent[0].Split(':')[1]);
   b.Incoming(Frame(x));a.Incoming(proofB);
   var fp=Field<string>(a,"check");Assert(fp.Length==32&&fp==Field<string>(b,"check"));
   Assert(Field<int>(a,"pinState")==expected);
   if(expected==2){Assert(!a.Active);return;}
   Assert(!Field<TextBox>(a,"draft").Enabled);
   Call(a,"Handshake",false);Assert(!Field<TextBox>(a,"draft").Enabled);
   b.Incoming(Frame(x));Assert(!Field<TextBox>(b,"draft").Enabled);
   Call(b,"Handshake",false);a.Incoming(Frame(y));Assert(a.Active&&b.Active);
   string sample=new string('å',444)+"🌜🌜🌜";
   Field<TextBox>(a,"draft").Text=sample;Call(a,"SendText");
   var pipe=Field<Delivery>(a,"delivery");
   for(int i=1;i<8;i++)Call(pipe,"Pump");
   Assert(x.sent.Count==11);
   for(int i=10;i>=3;i--){string f=x.sent[i].Split(':')[1];Assert(f.Length<=301);b.Incoming(f);b.Incoming(f);}
   var log=Field<TextBox>(b,"log").Text;Assert(log.Contains(sample)&&log.IndexOf(sample)==log.LastIndexOf(sample));
   a.Incoming(Frame(y));Assert(pipe.Delivered==1);
   int sent=x.sent.Count;
   Field<TextBox>(a,"draft").Text=new string('a',901);Call(a,"SendText");Assert(x.sent.Count==sent);
   x.tls=false;Field<TextBox>(a,"draft").Text="test";Call(a,"SendText");Assert(x.sent.Count==sent);
  }
 }
 static string Frame(Stub s){return s.raw.Split(':')[1];}
  static Stub Fake(Type type,string n){
  return new Stub(type){nick=n,tls=true,online=true,network="TestNet"};
 }
 static Chat[] Pair(Stub x,Stub y){
  var a=new Chat((IServer)x.GetTransparentProxy(),y.nick);var b=new Chat((IServer)y.GetTransparentProxy(),x.nick);
  SessionLocation.Folder=x.profile;
  Call(a,"Handshake",true);b.Incoming(Frame(x));
  SessionLocation.Folder=y.profile;Call(b,"Handshake",false);
  var proof=Frame(y);var offer=y.sent[y.sent.Count-2].Split(':')[1];
  SessionLocation.Folder=x.profile;a.Incoming(offer);a.Incoming(proof);
  SessionLocation.Folder=y.profile;b.Incoming(Frame(x));
  Assert(Field<string>(a,"check")==Field<string>(b,"check"));
  Call(a,"Handshake",false);b.Incoming(Frame(x));Call(b,"Handshake",false);
  SessionLocation.Folder=x.profile;a.Incoming(Frame(y));Assert(a.Active&&b.Active);
  return new[]{a,b};
 }
 static Room MakeRoom(Stub s,Chat a,Chat b){
  var c=Fake(typeof(IChannel),"#lab");c.server=s.GetTransparentProxy();c.users=new System.Collections.Generic.List<IChannelUser>();
  foreach(string n in new[]{"One","Two","Three"})c.users.Add((IChannelUser)Fake(typeof(IChannelUser),n).GetTransparentProxy());
  return new Room((IChannel)c.GetTransparentProxy(),new[]{a,b});
 }
 static void Trio(string path){
  Stub x=Fake(typeof(IServer),"One"),y=Fake(typeof(IServer),"Two"),z=Fake(typeof(IServer),"Three");
  foreach(Stub s in new[]{x,y,z}){s.profile=System.IO.Path.Combine(path,s.nick);System.IO.Directory.CreateDirectory(s.profile);}
  var ab=Pair(x,y);var ac=Pair(x,z);var bc=Pair(y,z);
  using(var a=MakeRoom(x,ab[0],ac[0]))
  using(var b=MakeRoom(y,ab[1],bc[0]))
  using(var c=MakeRoom(z,ac[1],bc[1])){
   string sample="hello: group 🦊";
   Field<TextBox>(a,"draft").Text=sample;Call(a,"SendText");
   string f=Frame(x);Assert(f.StartsWith("+EC4 ")&&!f.Contains("hello"));
   c.Receive("One",f);Assert(Field<TextBox>(c,"log").Text=="");
   b.Receive("One",f);b.Receive("One",f);ab[0].Incoming(Frame(y));
   var pipe=Field<Delivery>(a,"delivery");Assert(pipe.Delivered==0);
   Call(pipe,"Pump");string g=Frame(x);Assert(f!=g);
   b.Receive("One",g);c.Receive("One",g);ac[0].Incoming(Frame(z));
   Assert(pipe.Delivered==1);
   foreach(Room room in new[]{b,c})Assert(Field<TextBox>(room,"log").Text=="One   "+sample+"\r\n");
   a.InvalidateRoster();Assert(!a.ValidNow());int count=x.sent.Count;
   Field<TextBox>(a,"draft").Text="blocked";Call(a,"SendText");Assert(x.sent.Count==count);
  }
  foreach(Chat chat in ab.Concat(ac).Concat(bc)){chat.Close();chat.Dispose();}
  Console.WriteLine("PASS 3 clients, individual ciphertexts, both receipts, duplicate rejection and roster stop");
 }

 [STAThread] static void Main(){
  var path=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"ess-test-"+Guid.NewGuid().ToString("N"));
  System.IO.Directory.CreateDirectory(path);using(var init=Session.Begin()){}SessionLocation.Folder=path;

  try{
   Trio(path); SessionLocation.Folder=path;CheckRound(path,0);CheckRound(path,1);
   System.IO.File.Delete(Session.Location("identity-"+Session.Digest("b")));
   CheckRound(path,2);
   Assert(Room.Valid("#lab")&&!Room.Valid("#lab,x")&&!Room.Valid("#lab\r\nQUIT"));
   Assert(Room.Scope("#a","A B")!=Room.Scope("#a","A C")&&Room.Scope("#a","A B")!=Room.Scope("#b","A B"));
   Assert(String.Concat(Delivery.Split(new string('f',119)+"🌜",320))==new string('f',119)+"🌜");
   Console.WriteLine("PASS PM4 new/known/changed identities, confirmation, 900 bytes, Unicode, reordered and duplicate packets, receipt, TLS loss, room scope");
  }finally{foreach(string f in System.IO.Directory.GetFiles(path,"*.dpapi",System.IO.SearchOption.AllDirectories))System.IO.File.Delete(f);foreach(string d in System.IO.Directory.GetDirectories(path))System.IO.Directory.Delete(d);System.IO.Directory.Delete(path);}
 }
}




