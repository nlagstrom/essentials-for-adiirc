using System;
using E=Essentials.Essentials;
class Checks{
 static void Check(bool v){if(!v)throw new Exception("check failed");}
 [STAThread] static void Main(){
  Check(E.ValidRepository("owner/project-1"));
  Check(!E.ValidRepository("https://example.org/a/b"));
  Check(!E.ValidRepository("a/../b"));
  Check(E.LatestTag("a/b","/a/b/releases/tag/v1.2.3")==new Version(1,2,3));
  Check(E.LatestTag("a/b","/other/b/releases/tag/v1.2.3")==null);
  Check(E.LatestTag("a/b","/a/b/releases/tag/v2.0.0-rc")==null);
  Check(typeof(E).Assembly.GetType("Essentials.Session")==null);
  Check(typeof(E).Assembly.GetType("Essentials.Chat")==null);
  Check(E.Tagged9("#test","a12","hello",false)=="@+reply=a12 PRIVMSG #test :hello");
  Check(E.Tagged9("Bob","id-2","👍",true)=="@+reply=id-2;+draft/react=👍 TAGMSG Bob");
  Check(!E.ValidId9("bad;id")&&!E.ValidId9("abc\r\n"));
  bool rejected=false;try{E.Tagged9("#x","x","a\r\nQUIT",false);}catch(ArgumentException){rejected=true;}Check(rejected);
  for(int n=0;n<5;n++){
   Essentials.Lang.Current=n;
   var sealed9=E.Seal9(new byte[]{1,2,3},true);Check(E.Seal9(sealed9,false)[2]==3);var e=new E();
   using(var p=new E.Dashboard(e)){p.Bind(null);for(int i=0;i<12;i++)p.SelectPage(i);}
   Check(E.Inspect("https://example.org/")!=E.Inspect("http://example.org/"));
   Check(E.Flatten(" /test\r\nnext")=="> /test next");
  }
  Console.WriteLine("PASS 5 languages / 12 views / release tags / no test-chat types");
 }
}


