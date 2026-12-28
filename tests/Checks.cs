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
  for(int n=0;n<5;n++){
   Essentials.Lang.Current=n;
   var e=new E();
   using(var p=new E.Dashboard(e)){p.Bind(null);for(int i=0;i<11;i++)p.SelectPage(i);}
   Check(E.Inspect("https://example.org/")!=E.Inspect("http://example.org/"));
   Check(E.Flatten(" /test\r\nnext")=="> /test next");
  }
  Console.WriteLine("PASS 5 languages / 11 views / release tags / no test-chat types");
 }
}
