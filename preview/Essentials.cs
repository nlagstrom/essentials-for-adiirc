using System;
using System.IO;using Windows.Media.Control;
using System.Text;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Drawing;
using AdiIRCAPIv2.Interfaces;
using AdiIRCAPIv2.Arguments.Aliasing;
using AdiIRCAPIv2.Arguments.PrivateMessages;

[assembly:System.Reflection.AssemblyVersion("0.9.5.0")] namespace Essentials {public class Essentials:IPlugin {
 public string PluginName{get{return "Essentials for AdiIRC";}}
 public string PluginAuthor{get{return "Essentials";}}
 public string PluginVersion{get{return "0.9.5";}}
 public string PluginEmail{get{return "";}}
 public string PluginDescription{get{return Lang.T("/ess • TLS, PM-statistik och experimentell krypterad chatt","/ess • TLS, PM statistics and experimental encrypted chat","/ess • IRC-Werkzeuge","/ess • Herramientas IRC","/ess • Outils IRC");}}
 IPluginHost host;
 readonly List<Chat> chats=new List<Chat>();
 Chat FindChat(IServer server,string peer){lock(gate)return chats.Find(delegate(Chat c){return c.Server==server&&c.Peer==peer;});}
 Chat[] AllChats(){lock(gate)return chats.ToArray();}
 readonly List<Room> rooms=new List<Room>();
 Room[] Rooms(){lock(gate)return rooms.ToArray();}
 internal Room CreateRoom(IChannel ch){
  if(ch==null||!Room.Valid(ch.Name))throw new InvalidOperationException();
  foreach(var old in Rooms())if(old.Server==ch.Server&&old.NameIRC==ch.Name&&!old.IsDisposed)return old;
  var list=new List<Chat>();
  foreach(string n in Room.Names(ch)){
   if(n==ch.Server.Nick)continue;
   var c=FindChat(ch.Server,n);if(c==null||!c.Active)throw new InvalidOperationException();
   list.Add(c);
  }
  var room=new Room(ch,list.ToArray());lock(gate)rooms.Add(room);
  room.FormClosed+=delegate{lock(gate)rooms.Remove(room);};return room;
 }
 void FreezeRooms(IChannel ch){
  if(ch==null)return;
  foreach(var room in Rooms())if(room.Server==ch.Server&&room.NameIRC==ch.Name)try{room.InvalidateRoster();room.BeginInvoke((Action)room.Freeze);}catch(InvalidOperationException){}
 }
 void StopPeers(IServer s,string n){
  foreach(var c in AllChats())if(c.Server==s&&(n==null||n==s.Nick||c.Peer==n))try{c.CancelPeer();c.BeginInvoke((Action)c.Close);}catch(InvalidOperationException){}
 }
 void Joined4(AdiIRCAPIv2.Arguments.Channel.ChannelJoinArgs a){FreezeRooms(a.Channel);}
 void Part4(AdiIRCAPIv2.Arguments.Channel.ChannelPartArgs a){FreezeRooms(a.Channel);}
 void Kick4(AdiIRCAPIv2.Arguments.Channel.ChannelKickArgs a){FreezeRooms(a.Channel);}
 void Quit4(AdiIRCAPIv2.Arguments.Contextless.QuitArgs a){if(a.User!=null)StopPeers(a.Server,a.User.Nick);}
 void Nick4(AdiIRCAPIv2.Arguments.Contextless.NickArgs a){if(a.User!=null)StopPeers(a.Server,a.User.Nick);StopPeers(a.Server,a.NewNick);}

 int count,duplicates;
 
 DateTime last;
 bool sound;
 public void Initialize(IPluginHost h){
  SessionLocation.Folder=Path.GetFullPath(Path.Combine(h.ConfigFolder,"Plugins","Essentials"));
  if(!h.HookCommand("ess",Command))throw new InvalidOperationException(Lang.T("Kommandot ess är upptaget.","The ess command is already in use.","Der Befehl ess ist bereits belegt.","El comando ess ya está en uso.","La commande ess est déjà utilisée."));
  roomRegistered=h.HookCommand("essc",delegate(RegisteredCommandArgs a){ShowPanel(a.Window);panel.OpenChannel();});deskRegistered=h.HookCommand("essw",delegate(RegisteredCommandArgs a){ShowPanel(a.Window);panel.SelectPage(11);});quickRegistered=h.HookCommand("essp",QuickCommand);host=h;nextLanguage=Lang.Index(System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);ReadOptions();Lang.Current=nextLanguage;StartFeatures();h.OnPrivateNormalMessage+=Receive;h.OnChannelNormalMessage+=ChannelMessage;h.OnMenu+=MenuEvent;
  toolbar=new Timer();toolbar.Interval=1500;int tries=0;
  toolbar.Tick+=delegate{if(++tries>8)toolbar.Stop();else InstallButton();};toolbar.Start();
 }
 public void Dispose(){
  if(host!=null){EndFeatures();toolbar.Dispose();host.OnMenu-=MenuEvent;host.OnChannelNormalMessage-=ChannelMessage;
   try{if(buttonAdded&&host.ActiveIWindow!=null)host.ActiveIWindow.ExecuteCommand("/toolbar -d EssPanel03");}catch(Exception){}
   host.OnPrivateNormalMessage-=Receive;if(roomRegistered)host.UnHookCommand("essc");if(deskRegistered)host.UnHookCommand("essw");if(quickRegistered)host.UnHookCommand("essp");host.UnHookCommand("ess");host=null;}
  if(panel!=null&&!panel.IsDisposed)panel.Close();foreach(var room in Rooms())room.Close();foreach(var chat in AllChats())chat.Close();
 }
 [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h,int attr,ref int value,int size);
 internal static void BlackFrame(Form f,bool black){
  try{int v=black?1:0;DwmSetWindowAttribute(f.Handle,20,ref v,4);v=black?0:-1;DwmSetWindowAttribute(f.Handle,35,ref v,4);}catch(Exception){}
 }
 internal class MatchRow{
  internal readonly int Id,Index;
  internal readonly string Name,Text,Connection,Network;
  public MatchRow(IWindow w,int i,string text){Id=w.WindowId;Name=w.Name;Index=i;Text=text;Connection=w.Server.ConnectionId.ToString();Network=w.Server.Network;}
  public override string ToString(){return Network+"   /   "+Name+"     "+Text;}
 }
 readonly List<MatchRow> pins=new List<MatchRow>();

 readonly Dictionary<string,string> cards=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
 readonly List<string> channels=new List<string>();
 readonly Dictionary<string,int[]> hourly=new Dictionary<string,int[]>(StringComparer.OrdinalIgnoreCase);
 readonly Dictionary<string,int> missed=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
 DateTime since=DateTime.Now;
 bool collecting;
 int paletteBg=-1,paletteFg=-1,paletteAccent=-1;
 static string Pack(string s){return Convert.ToBase64String(Encoding.UTF8.GetBytes(s));}
 static string Unpack(string s){return Encoding.UTF8.GetString(Convert.FromBase64String(s));}
 static string Identity(IServer s){return String.IsNullOrEmpty(s.Network)?s.Host:s.Network;}
 static string PlaceId(IServer s,string name){return Identity(s)+"  /  "+name;}
 void RestoreExtra(string line){
  try{
   if(line.StartsWith("pin64:")){var v=Unpack(line.Substring(6));if(!channels.Contains(v))channels.Add(v);}
   if(line.StartsWith("card64:")){
    var p=line.Substring(7).Split(':');if(p.Length==2)cards[Unpack(p[0])]=Unpack(p[1]);
   }
   if(line.StartsWith("colors6:")){
    var c=line.Substring(8).Split(',');if(c.Length==3){int x=int.Parse(c[0]),y=int.Parse(c[1]),z=int.Parse(c[2]);if(x>=0&&x<=16777215&&y>=0&&y<=16777215&&z>=0&&z<=16777215){paletteBg=x;paletteFg=y;paletteAccent=z;}}
   }
  }catch(FormatException){}catch(OverflowException){}
 }
 void StoreExtra(List<string> lines){
  foreach(string id in channels)lines.Add("pin64:"+Pack(id));
  foreach(var pair in cards)lines.Add("card64:"+Pack(pair.Key)+":"+Pack(pair.Value));
  if(paletteBg>=0)lines.Add("colors6:"+paletteBg+","+paletteFg+","+paletteAccent);
 }
 void Record(IServer s,string name,string message,bool pm){
  try{
   string id=PlaceId(s,name);
   lock(gate){
    if(!pm){
     int[] bins;
     if(!hourly.TryGetValue(id,out bins)){if(hourly.Count>=512)return;hourly[id]=bins=new int[24];}
     bins[DateTime.Now.Hour]++;
    }
    if(!collecting&&!s.Away)return;
    if(!pm&&(String.IsNullOrEmpty(s.Nick)||message.StartsWith("+EG1 ")||!System.Text.RegularExpressions.Regex.IsMatch(message,@"(?<![\w-])"+System.Text.RegularExpressions.Regex.Escape(s.Nick)+@"(?![\w-])",System.Text.RegularExpressions.RegexOptions.IgnoreCase)))return;
    id=(pm?"PM   ":Lang.T("Omnämnande   ","Mention   ","Erwähnung   ","Mención   ","Mention   "))+id;
    int val;if(missed.TryGetValue(id,out val)||missed.Count<500)missed[id]=val+1;
   }
  }catch(Exception){}
 }
 void Privacy(){
  quietUntil=DateTime.UtcNow.AddMinutes(30);
  foreach(var r in Rooms())if(!r.IsDisposed)r.WindowState=FormWindowState.Minimized;foreach(var chat in AllChats())if(!chat.IsDisposed)chat.WindowState=FormWindowState.Minimized;
  if(panel!=null&&!panel.IsDisposed)panel.WindowState=FormWindowState.Minimized;
  try{var main=Control.FromHandle(host.MainWindowHandle) as Form;if(main!=null)main.WindowState=FormWindowState.Minimized;
   else ShowWindowAsync(host.MainWindowHandle,6);
  }catch(Exception){}
 }
 [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr handle,int command);
 [DllImport("kernel32.dll")] static extern ulong GetTickCount64();
 [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref Mem mem);
 [StructLayout(LayoutKind.Sequential)] struct Mem{public uint size,load;public ulong total,available,p1,p2,p3,p4,p5;}
 internal static string SystemSummary(){
  var m=new Mem();m.size=(uint)Marshal.SizeOf(m);bool ram=GlobalMemoryStatusEx(ref m);
  var uptime=TimeSpan.FromMilliseconds(GetTickCount64());
  string cpu=Convert.ToString(Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0","ProcessorNameString","CPU")).Trim();
  var build=Convert.ToString(Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion","CurrentBuildNumber",""));
  return "Windows build "+build+"   /   "+(Environment.Is64BitOperatingSystem?"64":"32")+" bit\r\n"+cpu+"   /   "+Environment.ProcessorCount+Lang.T(" logiska processorer\r\n"," logical processors\r\n"," logische Prozessoren\r\n"," procesadores lógicos\r\n"," processeurs logiques\r\n")+(ram?"RAM   "+((m.total-m.available)/1073741824.0).ToString("0.0")+Lang.T(" av "," of "," von "," de "," sur ")+(m.total/1073741824.0).ToString("0.0")+" GB":Lang.T("RAM okänt","RAM unknown","RAM unbekannt","RAM desconocida","RAM inconnue"))+Lang.T("   /   Upptid ","   /   Uptime ","   /   Laufzeit ","   /   Tiempo de actividad ","   /   Durée de fonctionnement ")+uptime.Days+" d "+uptime.Hours+" h "+uptime.Minutes+" min";
 }

 Dashboard panel;
 DateTime quietUntil,lastSound;
 int nextLanguage;bool quickRegistered,deskRegistered,roomRegistered;
 void QuickCommand(RegisteredCommandArgs a){ShowPanel(a.Window);panel.SelectPage(10);}
 void Command(RegisteredCommandArgs a){ShowPanel(a.Window);} void ShowPanel(IWindow w){
  if(panel==null||panel.IsDisposed)panel=new Dashboard(this);
  panel.Bind(w);
  if(!panel.Visible)panel.Show();
  if(panel.WindowState==FormWindowState.Minimized)panel.WindowState=FormWindowState.Normal;
  panel.Activate();
 }
 internal sealed class Dashboard:Form{
  readonly Essentials owner;
  IServer server;
  Label status,context,stats,info;
  TextBox nick;
  Button chatButton,mute;
  Timer timer=new Timer();
  Color ink=Color.FromArgb(229,237,248),soft=Color.FromArgb(165,186,210),mint=Color.FromArgb(91,222,193);
  T Add<T>(T c,string text,int x,int y,int w,int h) where T:Control{
   c.SetBounds(x,y,w,h);c.Text=text;c.ForeColor=ink;(hostPage??this).Controls.Add(c);return c;
  }
  Label Line(string t,int y,int size,Color color,int height){
   var l=Add(new Label(),t,24,y,502,height);l.UseMnemonic=false;l.AutoEllipsis=true;l.ForeColor=color;
   l.Font=new Font(Font.FontFamily,size,FontStyle.Regular);return l;
  }
  Button Btn(string t,int x,int y,int w){
   var b=Add(new ShadeButton(),t,x,y,w,36);b.FlatStyle=FlatStyle.Flat;b.FlatAppearance.BorderSize=0;b.BackColor=Color.FromArgb(44,66,92);return b;
  }
  public Dashboard(Essentials e){
   owner=e;Text="Essentials for AdiIRC   /   0.9.5";Font=new Font("Segoe UI",10);
   AutoScaleMode=AutoScaleMode.Dpi;FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;
   StartPosition=FormStartPosition.CenterScreen;ClientSize=new Size(906,494);BackColor=Color.FromArgb(18,30,46);
   Line(Lang.T("Översikt","Overview","Übersicht","Resumen","Aperçu"),15,19,ink,39);
   var pin=Add(new CheckBox(),Lang.T("Alltid överst","Always on top","Im Vordergrund","Siempre visible","Au premier plan"),394,20,134,30);pin.Checked=TopMost=e.pinned;pin.CheckedChanged+=delegate{TopMost=owner.pinned=pin.Checked;owner.Save();};
   status=Line("",62,12,mint,28);context=Line("",94,10,soft,27);
   Line(Lang.T("Privat testchatt","Private test chat","Privater Testchat","Chat privado de prueba","Discussion privée de test"),138,13,ink,30);
   Line(Lang.T("Mottagarens nick på valt nätverk","Recipient nickname on the selected network","Nick im gewählten Netzwerk","Apodo en la red elegida","Pseudo sur le réseau choisi"),171,10,soft,24);
   nick=Add(new TextBox(),"",24,202,240,30);nick.BackColor=Color.FromArgb(34,52,75);nick.MaxLength=40;
   nick.AccessibleName=Lang.T("Mottagarens nick","Recipient nickname","Empfänger","Destinatario","Destinataire");nick.TextChanged+=delegate{RefreshState();};
   chatButton=Btn(Lang.T("Öppna chatt","Open chat","Chat öffnen","Abrir chat","Ouvrir"),279,198,247);chatButton.BackColor=Color.FromArgb(13,111,101);
   chatButton.Click+=delegate{OpenChat();};
   info=Line("",245,10,soft,51);
   Line(Lang.T("PM och dubbletter","PMs and duplicates","Privatnachrichten und Duplikate","Mensajes privados y duplicados","MP et doublons"),302,13,ink,30);
   stats=Line("",339,10,ink,43);
   var sound=Add(new CheckBox(),Lang.T("Ljud för PM","PM sounds","PM-Töne","Sonidos de MP","Sons des MP"),24,389,134,36);sound.Checked=e.sound;
   sound.CheckedChanged+=delegate{e.sound=sound.Checked;e.Save();RefreshState();};
   mute=Btn(Lang.T("Pausa 30 min","Mute for 30 min","30 Min. stumm","Silenciar 30 min","Couper 30 min"),164,389,180);mute.Click+=delegate{owner.quietUntil=owner.quietUntil>DateTime.UtcNow?DateTime.MinValue:DateTime.UtcNow.AddMinutes(30);RefreshState();};
   Btn(Lang.T("Nollställ statistik","Reset statistics","Zurücksetzen","Restablecer","Réinitialiser"),355,389,171).Click+=delegate{lock(owner.gate)owner.hourly.Clear();rooms.Items.Clear();owner.count=owner.duplicates=owner.links=owner.mentions=owner.floods=0;owner.last=DateTime.MinValue;lock(owner.gate){owner.bursts.Clear();owner.recent.Clear();owner.activity.Clear();}RefreshState();};
   Line(Lang.T("Kör /ess i ett annat fönster för att byta nätverk eller kontakt.","Run /ess in another window to switch networks or contacts.","Mit /ess in einem anderen Fenster wechseln.","Escribe /ess en otra ventana para cambiar de red o contacto.","Tapez /ess dans une autre fenêtre pour changer de réseau ou de contact."),448,10,soft,34);
   Extra();SetupPages();timer.Interval=1000;timer.Tick+=delegate{RefreshState();UpdatePage();};timer.Start();
   FormClosed+=delegate{timer.Dispose();scan.Dispose();Lang.Current=owner.nextLanguage;};
  }
  IWindow source;DateTime savedAt;
  Panel[] pages=new Panel[12];
  Button[] nav=new Button[12];
  TextBox history,network,editor,query,watchwords;
  Label detail,summary,linkResult,feedback;
  int active;
  Control hostPage;
  Color BaseColor{get{return owner.paletteBg>=0?Rgb(owner.paletteBg):owner.black?Color.Black:owner.light?Color.FromArgb(239,244,249):Color.FromArgb(18,30,46);}}
  Color Tile{get{return owner.paletteBg>=0?BaseColor:owner.black?Color.FromArgb(22,22,22):owner.light?Color.FromArgb(213,226,238):Color.FromArgb(44,66,92);}}
  Color Tone{get{return owner.paletteBg>=0?Rgb(owner.paletteAccent):owner.black?Color.FromArgb(55,55,55):owner.accent=="Iris"?Color.FromArgb(102,79,177):owner.accent=="Blå"?Color.FromArgb(35,91,170):Color.FromArgb(13,111,101);}}
  void PaintTheme(Control parent){
   foreach(Control c in parent.Controls){
    if(c is CheckBox)((CheckBox)c).FlatStyle=owner.black?FlatStyle.Flat:FlatStyle.Standard;if(c is ComboBox){var cb=(ComboBox)c;cb.FlatStyle=FlatStyle.Flat;cb.BackColor=owner.black?Color.FromArgb(21,21,21):Color.White;cb.ForeColor=owner.black?Color.White:Color.Black;continue;}
    if(c is Button){c.BackColor=Tile;c.ForeColor=ink;var btn=(Button)c;btn.FlatAppearance.MouseOverBackColor=owner.black?Color.FromArgb(62,62,62):Color.Empty;btn.FlatAppearance.BorderSize=owner.black||owner.paletteBg>=0?1:0;btn.FlatAppearance.BorderColor=Color.FromArgb(66,66,66);}
    else if(c is TextBox||c is ListBox){c.BackColor=owner.paletteBg>=0?BaseColor:owner.black?Color.Black:owner.light?Color.White:Color.FromArgb(28,47,68);c.ForeColor=ink;}
    else if(c is Panel)c.BackColor=c==graph&&!owner.black?Color.FromArgb(29,48,68):BaseColor;
    else c.ForeColor=ink;
    PaintTheme(c);
   }
  }
  void Theme(){
   mint=owner.black?Color.White:Color.FromArgb(91,222,193);ink=owner.paletteBg>=0?Rgb(owner.paletteFg):owner.black?Color.FromArgb(234,234,234):owner.light?Color.FromArgb(25,40,61):Color.FromArgb(229,237,248);
   soft=owner.light?Color.FromArgb(62,84,108):Color.FromArgb(165,186,210);
   BackColor=BaseColor;PaintTheme(this);foreach(var c in owner.AllChats())c.Style(owner.black);BlackFrame(this,owner.black);graph.Invalidate();
   chatButton.BackColor=Tone;chatButton.ForeColor=Color.White;SelectPage(active);
  }
  internal void SelectPage(int n){
   if(n!=5&&scan.Enabled)StopSearch(Lang.T("Pausad","Paused","Pausiert","En pausa","En pause"));active=n;
   for(int i=0;i<pages.Length;i++){
    pages[i].Visible=i==n;nav[i].BackColor=i==n?Tone:Tile;nav[i].ForeColor=i==n?Color.White:ink;
   }
   Arrive(n);if(n==5)term.Focus();if(n==3&&editor!=null){CountText();editor.Focus();}
   UpdatePage();
  }
  Label Note(string t,int x,int y,int width,int h){
   var c=Add(new Label(),t,x,y,width,h);c.UseMnemonic=false;return c;
  }
  TextBox Box(int x,int y,int w,int h,bool read){
   var t=new TextBox{Multiline=true,ReadOnly=read,BorderStyle=BorderStyle.FixedSingle,ScrollBars=ScrollBars.Vertical};
   return Add(t,"",x,y,w,h);
  }
  void Switch(string title,int x,int y,bool initial,Action<bool> apply){
   var b=Add(new CheckBox(),title,x,y,420,32);b.Checked=initial;b.CheckedChanged+=delegate{apply(b.Checked);owner.Save();UpdatePage();};
  }
  TextBox term,preview;
  ComboBox scope;
  ListBox hits;
  Label outcome;
  Button go,mark;
  Timer scan=new Timer();
  Queue<IWindow> waiting=new Queue<IWindow>();
  IWindow current;
  string needle;
  int row,limit,scanned,skipped;
  bool showingPins;
  void BuildSearch(){
   hostPage=pages[5];
   Line(Lang.T("Sök i samtal","Search conversations","Gespräche durchsuchen","Buscar en conversaciones","Rechercher dans les discussions"),14,19,ink,39);
   Note(Lang.T("Söker i de senaste 2 000 raderna per öppet fönster. Bokmärken gäller tills Essentials laddas ur.","Search the last 2,000 lines in each open window. Bookmarks last until Essentials is unloaded.","Die letzten 2.000 Zeilen je Fenster. Lesezeichen bleiben bis zum Entladen erhalten.","Busca en las últimas 2000 líneas por ventana. Los marcadores duran hasta que se descargue el complemento.","Recherche parmi les 2 000 dernières lignes par fenêtre. Les signets durent pendant la session."),24,57,856,30);
   term=Add(new TextBox(),"",24,95,404,30);term.MaxLength=150;term.AccessibleName=Lang.T("Söktext","Search text","Suchtext","Texto de búsqueda","Texte recherché");
   scope=Add(new ShadeBox(),"",440,94,219,30);scope.DropDownStyle=ComboBoxStyle.DropDownList;
   scope.Items.AddRange(new string[]{Lang.T("Aktuellt fönster","Current window","Aktuelles Fenster","Ventana actual","Fenêtre active"),Lang.T("Alla kanaler","All channels","Alle Kanäle","Todos los canales","Tous les salons"),Lang.T("Alla PM","All PMs","Alle PMs","Todos los MP","Tous les MP"),Lang.T("Kanaler och PM","Channels and PMs","Kanäle und PMs","Canales y MP","Salons et MP")});scope.SelectedIndex=0;
   go=Btn(Lang.T("Sök","Search","Suchen","Buscar","Chercher"),670,90,90);go.Click+=delegate{if(scan.Enabled)StopSearch(Lang.T("Avbruten","Stopped","Gestoppt","Detenido","Arrêt"));else StartSearch();};
   Btn(Lang.T("Bokmärken","Bookmarks","Lesezeichen","Marcadores","Signets"),769,90,110).Click+=delegate{ShowPins();};
   term.KeyDown+=delegate(object o,KeyEventArgs e){if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;StartSearch();}};
   hits=Add(new ListBox(),"",24,139,855,155);hits.IntegralHeight=false;hits.HorizontalScrollbar=true;hits.AccessibleName=Lang.T("Sökresultat","Search results","Suchergebnisse","Resultados","Résultats");
   hits.SelectedIndexChanged+=delegate{PreviewHit();};
   hits.DoubleClick+=delegate{Jump();};
   preview=Box(24,304,855,80,true);
   Btn(Lang.T("Gå till rad","Go to line","Zur Zeile","Ir a la línea","Voir la ligne"),24,397,143).Click+=delegate{Jump();};
   mark=Btn(Lang.T("Bokmärk","Bookmark","Merken","Marcar","Ajouter un signet"),179,397,155);mark.Click+=delegate{Bookmark();};
   Btn(Lang.T("Citera i utkast","Quote in draft","Als Entwurf zitieren","Citar en borrador","Citer en brouillon"),346,397,187).Click+=delegate{Quote();};
   Btn(Lang.T("Rensa sökning","Clear search","Suche löschen","Borrar búsqueda","Effacer"),696,397,183).Click+=delegate{ResetResults();term.Clear();outcome.Text=Lang.T("Sökningen rensad. Bokmärken finns kvar.","Search cleared. Bookmarks kept.","Suche gelöscht. Lesezeichen behalten.","Búsqueda borrada. Se conservan los marcadores.","Recherche effacée. Signets conservés.");};
   outcome=Note(Lang.T("Skriv en söktext och tryck Enter. Dubbelklicka på en träff för att gå till raden.","Enter a search term and press Enter. Double-click a result to go to the line.","Suchtext eingeben und Enter drücken. Doppelklick springt zur Zeile.","Escribe el texto y pulsa Intro. Haz doble clic para ir a la línea.","Saisissez un terme et appuyez sur Entrée. Double-cliquez pour aller à la ligne."),24,448,856,47);
   scan.Interval=20;scan.Tick+=delegate{Step();};
  }
  void StopSearch(string text){
   scan.Stop();go.Text=Lang.T("Sök","Search","Suchen","Buscar","Chercher");waiting.Clear();current=null;
   outcome.Text=text+"   ·   "+hits.Items.Count+Lang.T(" träffar   ·   "," matches   ·   "," Treffer   ·   "," resultados   ·   "," résultats   ·   ")+scanned+Lang.T(" granskade rader"," lines checked"," Zeilen geprüft"," líneas revisadas"," lignes vérifiées")+(skipped>0?"   ·   "+skipped+Lang.T(" otillgängliga fönster"," unavailable windows"," Fenster nicht verfügbar"," ventanas no disponibles"," fenêtres indisponibles"):"");
   if(hits.Items.Count>0&&hits.SelectedIndex<0)hits.SelectedIndex=0;
  }
  void ResetResults(){
   StopSearch("");hits.Items.Clear();preview.Clear();scanned=skipped=0;showingPins=false;mark.Text=Lang.T("Bokmärk","Bookmark","Merken","Marcar","Ajouter un signet");
  }
  void StartSearch(){
   ResetResults();needle=term.Text.Trim();if(needle.Length==0){outcome.Text=Lang.T("Ange en söktext.","Enter a search term.","Suchtext eingeben.","Introduce un texto.","Saisissez un texte.");return;}
   try{
    if(scope.SelectedIndex==0){if(source!=null)waiting.Enqueue(source);}
    else foreach(IWindow w in owner.host.GetWindows){
     if((w is IChannel&&scope.SelectedIndex!=2)||(w is IPrivateWindow&&scope.SelectedIndex!=1))waiting.Enqueue(w);
    }
   }catch(Exception){outcome.Text=Lang.T("Kunde inte läsa listan över fönster.","Could not read the window list.","Fensterliste nicht lesbar.","No se pudieron leer las ventanas.","Liste des fenêtres indisponible.");return;}
   if(waiting.Count==0){outcome.Text=Lang.T("Inga öppna fönster i detta urval.","No open windows in this scope.","Keine passenden Fenster geöffnet.","No hay ventanas abiertas para esta selección.","Aucune fenêtre ouverte pour ce choix.");return;}
   go.Text=Lang.T("Avbryt","Cancel","Abbruch","Cancelar","Annuler");scan.Start();Step();
  }
  string Plain(ITextView view,int n){
   var line=view.GetLine(n);return String.IsNullOrEmpty(line)?"":owner.host.Tools.Strip(line)??"";
  }
  void Step(){
   var watch=System.Diagnostics.Stopwatch.StartNew();
   for(int k=0;k<200&&watch.ElapsedMilliseconds<9;k++){
    if(hits.Items.Count>=250){StopSearch(Lang.T("Visar högst 250 träffar","Showing up to 250 results","Maximal 250 Treffer","Máximo 250 resultados","250 résultats maximum"));return;}
    try{
     if(current==null||row<limit){
      if(waiting.Count==0){StopSearch(Lang.T("Klar","Done","Fertig","Listo","Terminé"));return;}
      current=waiting.Dequeue();row=current.TextView.Lines.Count-1;limit=Math.Max(0,row-1999);
      if(row<0)continue;
     }
     int n=row--;var s=Plain(current.TextView,n);scanned++;
     if(s.IndexOf(needle,StringComparison.OrdinalIgnoreCase)<0||s.Contains("+EC4 ")||s.Contains("+EP4 ")||s.Contains("+EK4")||s.Contains("+EP1 ")||s.Contains("+EG1 ")||s.Contains("EP1.")||s.Contains("EG1."))continue;
     hits.Items.Add(new MatchRow(current,n,s));
    }catch(Exception){current=null;skipped++;}
   }
   outcome.Text=Lang.T("Söker … ","Searching … ","Suche … ","Buscando … ","Recherche … ")+scanned+Lang.T(" rader   ·   "," lines   ·   "," Zeilen   ·   "," líneas   ·   "," lignes   ·   ")+hits.Items.Count+Lang.T(" träffar"," matches"," Treffer"," resultados"," résultats");
  }
  void ShowPins(){
   ResetResults();showingPins=true;mark.Text=Lang.T("Ta bort","Remove","Entfernen","Quitar","Retirer");
   foreach(var p in owner.pins)hits.Items.Add(p);
   if(hits.Items.Count>0)hits.SelectedIndex=0;
   outcome.Text=hits.Items.Count+Lang.T(" av 100 bokmärken i minnet."," of 100 bookmarks in memory."," von 100 Lesezeichen gespeichert."," de 100 marcadores en memoria."," signets sur 100 en mémoire.");
  }
  void Bookmark(){
   var p=hits.SelectedItem as MatchRow;if(p==null)return;
   if(showingPins){owner.pins.Remove(p);ShowPins();return;}
   foreach(var x in owner.pins)if(x.Id==p.Id&&x.Text==p.Text&&x.Index==p.Index){outcome.Text=Lang.T("Raden är redan bokmärkt.","This line is already bookmarked.","Bereits als Lesezeichen gespeichert.","La línea ya está marcada.","Signet déjà présent.");return;}
   if(owner.pins.Count>=100){outcome.Text=Lang.T("Ta bort ett bokmärke först.","Remove a bookmark first.","Zuerst ein Lesezeichen entfernen.","Quita primero un marcador.","Retirez un signet au préalable.");return;}
   owner.pins.Insert(0,p);outcome.Text=Lang.T("Sparat i Bokmärken för den här sessionen.","Bookmarked for this session.","Für diese Sitzung gespeichert.","Marcador guardado para esta sesión.","Signet ajouté pour cette session.");
  }
  IWindow Locate(MatchRow p){
   foreach(IWindow w in owner.host.GetWindows){
    if(w.WindowId==p.Id&&w.Name==p.Name&&w.Server.ConnectionId.ToString()==p.Connection)return w;
   }return null;
  }
  void PreviewHit(){
   var p=hits.SelectedItem as MatchRow;preview.Text=p==null?"":p.Text;
  }
  void Jump(){
   var p=hits.SelectedItem as MatchRow;if(p==null)return;
   try{
    var w=Locate(p);if(w==null)throw new InvalidOperationException();
    var t=w.TextView;int at=p.Index;int size=t.Lines.Count;
    if(at>=size||Plain(t,at)!=p.Text){
     at=-1;
     for(int i=size-1;i>=Math.Max(0,size-2000);i--)if(Plain(t,i)==p.Text){at=i;break;}
    }
    if(at<0){outcome.Text=Lang.T("Raden finns inte kvar i fönstret.","This line is no longer in the window.","Zeile nicht mehr im Fenster.","La línea ya no está en la ventana.","Cette ligne a disparu de la fenêtre.");return;}
    var f=Control.FromHandle(w.WindowHandle) as Form;
    if(f!=null){if(f.WindowState==FormWindowState.Minimized)f.WindowState=FormWindowState.Normal;f.Activate();}
    else if(w!=owner.host.ActiveIWindow){outcome.Text=Lang.T("Välj ","Select ","Wähle ","Selecciona ","Sélectionnez ")+p.Name+Lang.T(" i AdiIRC och försök igen."," in AdiIRC and try again."," in AdiIRC und versuche es erneut."," en AdiIRC e inténtalo otra vez."," dans AdiIRC et réessayez.");return;}
    t.ScrollTo(at);outcome.Text=Lang.T("Rad ","Line ","Zeile ","Línea ","Ligne ")+(at+1)+Lang.T(" i "," in "," in "," en "," dans ")+p.Name;WindowState=FormWindowState.Minimized;
   }catch(Exception){outcome.Text=Lang.T("Fönstret har stängts eller ändrats.","The window was closed or changed.","Fenster geschlossen oder geändert.","Ventana cerrada o modificada.","Fenêtre fermée ou modifiée.");}
  }
  void Quote(){
   var p=hits.SelectedItem as MatchRow;if(p==null)return;
   try{
    var w=Locate(p);if(w==null||(!(w is IChannel)&&!(w is IPrivateWindow))){outcome.Text=Lang.T("Öppna originalkonversationen först.","Open the original conversation first.","Zuerst das ursprüngliche Gespräch öffnen.","Abre primero la conversación original.","Ouvrez la discussion initiale.");return;}
    string line="> "+Flatten(p.Text);
    if(Encoding.UTF8.GetByteCount(line)>350){outcome.Text=Lang.T("Raden är för lång för ett citat på 350 byte.","This line exceeds the 350-byte quote limit.","Zitat überschreitet 350 Byte.","La cita supera los 350 bytes.","La citation dépasse 350 octets.");return;}
    var edit=w.Editbox;if(!String.IsNullOrEmpty(edit.Text)){outcome.Text=Lang.T("Det finns redan ett utkast i ","There is already a draft in ","Es gibt bereits einen Entwurf in ","Ya existe un borrador en ","Brouillon déjà présent dans ")+p.Name+".";return;}
    edit.Text=line;outcome.Text=Lang.T("Citat i skrivrutan för ","Quote in the input box for ","Zitat im Eingabefeld für ","Cita en el cuadro de texto de ","Citation dans la zone de saisie de ")+p.Name+Lang.T(". Inget skickades.",". Nothing sent.",". Nichts gesendet.",". No se envió nada.",". Aucun envoi.");
   }catch(Exception){outcome.Text=Lang.T("Kunde inte infoga citatet.","Could not insert the quote.","Zitat konnte nicht eingefügt werden.","No se pudo insertar la cita.","Insertion impossible.");}
  }

  TextBox digest,cardName,cardAlias,cardMemo,machine,command;
  Label inboxInfo,contactInfo,mediaInfo,themeInfo,busiest;
  ListBox pinList,actions;
  ComboBox rooms,savedCards;
  Panel histogram,example;
  Button collect,fetch;
  IWindow boundSource;string song="",boundNet="";
  string[] titles={Lang.T("Översikt","Overview","Übersicht","Resumen","Aperçu"),Lang.T("Nätverk","Networks","Netzwerke","Redes","Réseaux"),Lang.T("Bevakning","Watchlist","Beobachtung","Alertas","Suivi"),Lang.T("Verktyg","Tools","Werkzeuge","Herramientas","Outils"),Lang.T("Inställningar","Settings","Einstellungen","Ajustes","Réglages"),Lang.T("Sök och citat","Search & quote","Suche & Zitate","Buscar y citar","Recherche"),Lang.T("Missat & aktivitet","Away & activity","Abwesenheit","Ausencias","Absences"),Lang.T("Kontakter","Contacts","Kontakte","Contactos","Contacts"),Lang.T("Musik & dator","Music & PC","Musik & PC","Música y PC","Musique et PC"),Lang.T("Färgstudio","Color studio","Farbstudio","Colores","Couleurs"),Lang.T("Snabbval","Quick actions","Schnellwahl","Accesos rápidos","Actions rapides")};
  Color[] colors=new Color[3];
  Button[] pickers=new Button[3];
  bool changing;
  static Color Rgb(int n){return Color.FromArgb(255,(n>>16)&255,(n>>8)&255,n&255);}
  void MorePages(){
   hostPage=pages[6];Line(Lang.T("Missat & aktivitet","Away & activity","Abwesenheit","Ausencias","Absences"),13,18,ink,39);
   inboxInfo=Note("",24,57,843,42);
   collect=Btn(Lang.T("Starta insamling","Start tracking","Erfassung starten","Iniciar recuento","Démarrer le suivi"),24,101,214);
   collect.Click+=delegate{owner.collecting=!owner.collecting;RefreshInbox();};
   Btn(Lang.T("Nollställ missat","Reset counts","Zähler löschen","Reiniciar conteo","Remettre à zéro"),251,101,178).Click+=delegate{lock(owner.gate)owner.missed.Clear();owner.since=DateTime.Now;RefreshInbox();};
   Note(Lang.T("Vid AWAY räknas missade händelser även utan manuell start.","While away, events are counted even if manual tracking is off.","Bei AWAY wird automatisch gezählt.","Con AWAY se cuenta automáticamente.","Le mode AWAY active le suivi automatiquement."),450,101,431,48);
   digest=Box(24,152,850,113,true);
   rooms=Add(new ShadeBox(),"",24,284,375,30);rooms.DropDownStyle=ComboBoxStyle.DropDownList;
   busiest=Note("",418,283,462,44);
   histogram=Add(new Panel(),"",24,335,850,140);histogram.Paint+=DrawHours;
   rooms.SelectedIndexChanged+=delegate{histogram.Invalidate();};
   hostPage=pages[7];Line(Lang.T("Kontakter & kanaler","Contacts & channels","Kontakte & Kanäle","Contactos y canales","Contacts et salons"),13,18,ink,39);
   Note(Lang.T("Kontaktkort på valt nätverk","Contact cards on this network","Kontaktkarten im Netzwerk","Contactos de esta red","Fiches du réseau"),24,60,394,29);
   savedCards=Add(new ShadeBox(),"",24,94,389,28);savedCards.DropDownStyle=ComboBoxStyle.DropDownList;
   savedCards.SelectedIndexChanged+=delegate{if(!changing&&savedCards.SelectedIndex>=0)LoadCard(savedCards.Text);};
   Note("Nick",24,141,100,26);Note(Lang.T("Eget namn","Alias","Alias","Alias","Alias"),198,141,200,26);
   cardName=Add(new TextBox(),"",24,166,162,28);cardName.MaxLength=40;
   cardAlias=Add(new TextBox(),"",198,166,215,28);cardAlias.MaxLength=80;
   Note(Lang.T("Anteckningar • sparas lokalt i klartext","Notes • stored locally in plain text","Notizen • lokal im Klartext","Notas • texto sin cifrar local","Notes • en clair sur cet appareil"),24,204,413,26);
   cardMemo=Box(24,232,389,103,false);cardMemo.MaxLength=900;
   Btn(Lang.T("Spara","Save","Speichern","Guardar","Enregistrer"),24,348,119).Click+=delegate{EditCard(false);};
   Btn(Lang.T("Nytt kort","New card","Neue Karte","Nueva ficha","Nouvelle"),153,348,123).Click+=delegate{LoadCard("");};
   Btn(Lang.T("Ta bort","Remove","Entfernen","Quitar","Retirer"),286,348,127).Click+=delegate{EditCard(true);};
   Note(Lang.T("Fästa kanaler på alla nätverk","Pinned channels across all networks","Angeheftete Kanäle aller Netzwerke","Canales fijados en todas las redes","Salons épinglés sur tous les réseaux"),455,60,415,30);
   pinList=Add(new ListBox(),"",455,94,417,187);pinList.IntegralHeight=false;pinList.HorizontalScrollbar=true;
   pinList.DoubleClick+=delegate{Visit();};
   Btn(Lang.T("Fäst aktuell kanal","Pin current channel","Kanal anheften","Fijar canal actual","Épingler ce salon"),455,295,205).Click+=delegate{PinChannel();};
   Btn(Lang.T("Öppna","Open","Öffnen","Abrir","Ouvrir"),671,295,201).Click+=delegate{Visit();};
   Btn(Lang.T("Lossa vald kanal","Unpin selected","Kanal lösen","Desfijar canal","Détacher le salon"),455,348,205).Click+=delegate{if(pinList.SelectedIndex>=0){owner.channels.Remove(pinList.SelectedItem.ToString());pinList.Items.RemoveAt(pinList.SelectedIndex);owner.Save();contactInfo.Text=owner.saveError?Lang.T("Sparfel.","Save failed.","Speicherfehler.","Error al guardar.","Échec de sauvegarde."):Lang.T("Kanalen är lossad.","Channel unpinned.","Kanal gelöst.","Canal desfijado.","Salon détaché."); }};
   contactInfo=Note("",24,405,850,72);
   hostPage=pages[8];Line(Lang.T("Musik & dator","Music & PC","Musik & PC","Música y PC","Musique et PC"),13,18,ink,39);
   Note(Lang.T("Spotify på den här datorn","Spotify on this computer","Spotify auf diesem PC","Spotify en este equipo","Spotify sur ce PC"),24,69,809,28);
   mediaInfo=Note(Lang.T("Hämta artist och titel från Windows när du vill dela en låt.","Get the artist and track title from Windows when you want to share a song.","Titel und Interpret bei Bedarf aus Windows laden.","Obtén de Windows el título y el artista para compartir una canción.","Récupérez le titre et l’artiste via Windows pour partager un morceau."),24,106,842,81);mediaInfo.Font=new Font(Font.FontFamily,12);
   fetch=Btn(Lang.T("Hämta låt","Get track","Titel laden","Obtener canción","Lire le titre"),24,195,186);fetch.Click+=delegate{ReadSong();};
   Btn(Lang.T("Till skrivrutan","Insert draft","Als Entwurf","Crear borrador","Insérer le brouillon"),223,195,185).Click+=delegate{if(song.Length>0)Draft(Lang.T("Lyssnar på ","Listening to ","Ich höre ","Escuchando ","J’écoute ")+song);else mediaInfo.Text=Lang.T("Hämta en låt först.","Get a track first.","Zuerst Titel laden.","Obtén primero una canción.","Récupérez d’abord le titre.");};
   Note(Lang.T("Datorinformation","System information","Systeminformationen","Información del sistema","Informations système"),24,268,811,26);
   machine=Box(24,301,849,95,true);
   Btn(Lang.T("Uppdatera","Refresh","Aktualisieren","Actualizar","Actualiser"),24,411,186).Click+=delegate{SystemInfo();};
   Btn(Lang.T("Till skrivrutan","Insert draft","Als Entwurf","Crear borrador","Insérer le brouillon"),223,411,185).Click+=delegate{if(machine.Text.Length>0)Draft(machine.Text);};
   Note(Lang.T("Bara utkast. Du väljer själv om du vill skicka.","Draft only. You choose whether to send it.","Nur ein Entwurf. Du entscheidest, ob du ihn sendest.","Solo es un borrador. Tú decides si lo envías.","Brouillon uniquement. Vous décidez de l’envoyer."),428,413,437,55);
   hostPage=pages[9];Line(Lang.T("Färgstudio","Color studio","Farbstudio","Colores","Couleurs"),13,18,ink,39);
   Note(Lang.T("Välj tre färger för Essentials. Förhandsvisningen ändras direkt.","Choose three colors for Essentials. Preview changes immediately.","Drei Farben auswählen. Die Vorschau wird sofort aktualisiert.","Elige tres colores. La vista previa se actualiza al instante.","Choisissez trois couleurs. L’aperçu change immédiatement."),24,64,844,37);
   var names=new[]{Lang.T("Bakgrund","Background","Hintergrund","Fondo","Fond"),"Text",Lang.T("Markerad knapp","Selected button","Aktive Schaltfläche","Botón seleccionado","Bouton sélectionné")};
   for(int i=0;i<3;i++){int j=i;pickers[i]=Btn(names[i],24,119+i*56,233);pickers[i].Click+=delegate{
     using(var dialog=new ColorDialog{FullOpen=true,Color=colors[j]})if(dialog.ShowDialog(this)==DialogResult.OK){colors[j]=dialog.Color;example.Invalidate();}
   };}
   example=Add(new Panel(),"",281,116,590,216);example.Paint+=delegate(object o,PaintEventArgs e){
    e.Graphics.Clear(colors[0]);using(var brush=new SolidBrush(colors[1]))using(var accent=new SolidBrush(colors[2])){
     e.Graphics.DrawString(Lang.T("Essentials   /   Förhandsvisning","Essentials   /   Preview","Essentials   /   Vorschau","Essentials   /   Vista previa","Essentials   /   Aperçu"),Font,brush,18,18);
     e.Graphics.DrawString(Lang.T("19:45   <Nova>  Vi ses i kanalen!","19:45   <Nova>  See you in the channel!","19:45   <Nova>  Bis gleich im Kanal!","19:45   <Nova>  ¡Nos vemos en el canal!","19:45   <Nova>  À bientôt dans le salon !"),Font,brush,18,65);
     e.Graphics.FillRectangle(accent,18,120,204,42);e.Graphics.DrawString(Lang.T("Aktiv flik","Active tab","Aktiver Tab","Pestaña activa","Onglet actif"),Font,Brushes.White,36,131);
    }
   };
   Btn(Lang.T("Använd färger","Apply colors","Farben anwenden","Aplicar colores","Appliquer"),24,358,201).Click+=delegate{ApplyColors();};
   Btn(Lang.T("Återställ Black","Restore Black","Black wiederherstellen","Restaurar Black","Rétablir Black"),238,358,201).Click+=delegate{owner.paletteBg=-1;owner.black=true;owner.light=false;themeChoice.SelectedIndex=0;Theme();owner.Save();ResetSample();themeInfo.Text=Lang.T("Black är aktivt.","Black is active.","Black ist aktiv.","Black está activo.","Black est actif.");};
   themeInfo=Note(Lang.T("Välj ett standardtema under Inställningar för att lämna egna färger.","Select a standard theme in Settings to exit custom colors.","Unter Einstellungen ein Standarddesign wählen, um eigene Farben zu verlassen.","Elige un tema predeterminado en Ajustes para salir del modo personalizado.","Choisissez un thème prédéfini dans Réglages pour quitter les couleurs personnalisées."),24,415,850,68);
   hostPage=pages[10];Line(Lang.T("Snabbval","Quick actions","Schnellwahl","Accesos rápidos","Actions rapides"),13,18,ink,39);
   Note(Lang.T("Ctrl + Skift + J eller /essp   /   Skriv en del av namnet och tryck Enter.","Ctrl + Shift + J or /essp   /   Type part of a name and press Enter.","Strg + Umschalt + J oder /essp   /   Namen eingeben und Enter drücken.","Ctrl + Mayús + J o /essp   /   Escribe parte del nombre y pulsa Intro.","Ctrl + Maj + J ou /essp   /   Tapez une partie du nom et appuyez sur Entrée."),24,60,833,29);
   command=Add(new TextBox(),"",24,97,846,28);
   actions=Add(new ListBox(),"",24,140,846,253);actions.IntegralHeight=false;
   command.TextChanged+=delegate{FilterActions();};
   command.KeyDown+=delegate(object o,KeyEventArgs e){
    if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;RunAction();}
    if(e.KeyCode==Keys.Down||e.KeyCode==Keys.Up){e.SuppressKeyPress=true;if(actions.Items.Count>0)actions.SelectedIndex=Math.Max(0,Math.Min(actions.Items.Count-1,actions.SelectedIndex+(e.KeyCode==Keys.Down?1:-1)));}
   };
   actions.DoubleClick+=delegate{RunAction();};
   actions.KeyDown+=delegate(object o,KeyEventArgs e){if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;RunAction();}};
   Btn(Lang.T("Öppna","Open","Öffnen","Abrir","Ouvrir"),24,408,163).Click+=delegate{RunAction();};
   Btn(Lang.T("Dölj fönster","Hide windows","Fenster verbergen","Ocultar ventanas","Masquer"),199,408,185).Click+=delegate{owner.Privacy();};
   Note(Lang.T("Ctrl + Skift + H minimerar IRC och Essentials och pausar Essentials-notiser i 30 minuter.","Ctrl + Shift + H minimizes IRC and Essentials and mutes Essentials alerts for 30 minutes.","Strg + Umschalt + H minimiert IRC und Essentials und pausiert Hinweise für 30 Minuten.","Ctrl + Mayús + H minimiza IRC y Essentials y silencia las alertas de Essentials 30 minutos.","Ctrl + Maj + H réduit IRC et Essentials et suspend les alertes Essentials pendant 30 minutes."),402,405,469,69);
  }
  internal ComboBox language;ComboBox themeChoice;
  void FilterActions(){
   actions.Items.Clear();
   var list=new List<string>(titles);list.Add(nav[11].Text);list.AddRange(new[]{Lang.T("Bokmärken","Bookmarks","Lesezeichen","Marcadores","Signets"),Lang.T("Hämta Spotify-låt","Get Spotify track","Spotify-Titel laden","Obtener canción de Spotify","Lire le titre Spotify"),Lang.T("Dölj fönster","Hide windows","Fenster verbergen","Ocultar ventanas","Masquer"),Lang.T("Fäst aktuell kanal","Pin current channel","Kanal anheften","Fijar canal actual","Épingler ce salon"),Lang.T("Pausa notiser 30 minuter","Mute alerts for 30 minutes","30 Minuten stummschalten","Silenciar alertas 30 minutos","Couper les alertes 30 minutes")});
   foreach(string id in owner.channels)list.Add(Lang.T("Kanal • ","Channel • ","Kanal • ","Canal • ","Salon • ")+id);
   if(server!=null)foreach(var pair in owner.cards){
    string prefix=Identity(server)+"\n";
    if(pair.Key.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))list.Add(Lang.T("Kort • ","Card • ","Karte • ","Ficha • ","Fiche • ")+pair.Key.Substring(prefix.Length)+" • "+pair.Value.Split('\n')[0]);
   }
   foreach(var title in list)if(title.IndexOf(command.Text.Trim(),StringComparison.OrdinalIgnoreCase)>=0)actions.Items.Add(title);
   if(actions.Items.Count>0)actions.SelectedIndex=0;
  }
  void RunAction(){
   string s=actions.SelectedItem as string;if(s==null)return;if(s==nav[11].Text){SelectPage(11);return;}int n=Array.IndexOf(titles,s);if(n>=0){SelectPage(n);return;}
   if(s.StartsWith(Lang.T("Kanal • ","Channel • ","Kanal • ","Canal • ","Salon • "))){SelectPage(7);pinList.SelectedItem=s.Substring(Lang.T("Kanal • ","Channel • ","Kanal • ","Canal • ","Salon • ").Length);Visit();return;}
   if(s.StartsWith(Lang.T("Kort • ","Card • ","Karte • ","Ficha • ","Fiche • "))){SelectPage(7);LoadCard(s.Substring(Lang.T("Kort • ","Card • ","Karte • ","Ficha • ","Fiche • ").Length).Split(' ')[0]);return;}
   if(s==Lang.T("Bokmärken","Bookmarks","Lesezeichen","Marcadores","Signets")){SelectPage(5);ShowPins();}
   if(s==Lang.T("Hämta Spotify-låt","Get Spotify track","Spotify-Titel laden","Obtener canción de Spotify","Lire le titre Spotify")){SelectPage(8);ReadSong();}
   if(s==Lang.T("Dölj fönster","Hide windows","Fenster verbergen","Ocultar ventanas","Masquer"))owner.Privacy();
   if(s==Lang.T("Fäst aktuell kanal","Pin current channel","Kanal anheften","Fijar canal actual","Épingler ce salon")){SelectPage(7);PinChannel();}
   if(s==Lang.T("Pausa notiser 30 minuter","Mute alerts for 30 minutes","30 Minuten stummschalten","Silenciar alertas 30 minutos","Couper les alertes 30 minutes")){owner.quietUntil=DateTime.UtcNow.AddMinutes(30);SelectPage(0);RefreshState();}
  }
  void Arrive(int n){if(n==11){FillDesk();List9();}
   if(n==6)RefreshInbox();
   if(n==7){RefreshCards();pinList.Items.Clear();foreach(var id in owner.channels)pinList.Items.Add(id);}
   if(n==8)SystemInfo();
   if(n==9)ResetSample();
   if(n==10){command.Clear();FilterActions();command.Focus();}
  }
  void RefreshInbox(){
   collect.Text=owner.collecting?Lang.T("Stoppa insamling","Stop tracking","Erfassung beenden","Detener recuento","Arrêter le suivi"):Lang.T("Starta insamling","Start tracking","Erfassung starten","Iniciar recuento","Démarrer le suivi");
   var list=new StringBuilder();int total=0;
   lock(owner.gate){
    foreach(var p in owner.missed){total+=p.Value;list.AppendLine(p.Value.ToString().PadLeft(3)+"    "+p.Key);}
    foreach(var id in owner.hourly.Keys)if(!rooms.Items.Contains(id))rooms.Items.Add(id);
   }
   if(rooms.Items.Count>0&&rooms.SelectedIndex<0)rooms.SelectedIndex=0;
   inboxInfo.Text=total+Lang.T(" missade händelser sedan "," missed events since "," verpasste Ereignisse seit "," eventos perdidos desde "," événements manqués depuis ")+owner.since.ToString("dd MMM HH:mm")+Lang.T("   •   Endast antal, inga meddelandetexter","   •   Counts only, no message text","   •   Nur Anzahl, keine Texte","   •   Solo recuentos, sin texto","   •   Totaux uniquement");
   string result=total==0?Lang.T("Inga missade PM eller omnämnanden hittills.","No missed PMs or mentions yet.","Keine verpassten PMs oder Erwähnungen.","Sin MP ni menciones perdidos.","Aucun MP ni mention manqué."):list.ToString();
   if(digest.Text!=result)digest.Text=result;
   histogram.Invalidate();
  }
  void DrawHours(object sender,PaintEventArgs e){
   int[] bins;lock(owner.gate){if(!owner.hourly.TryGetValue(rooms.Text,out bins)){busiest.Text=Lang.T("Väntar på inkommande kanalmeddelanden.","Waiting for incoming channel messages.","Warte auf Kanalnachrichten.","Esperando mensajes del canal.","En attente de messages du salon.");return;}bins=(int[])bins.Clone();}
   int high=0,total=0;for(int i=0;i<24;i++){if(bins[i]>bins[high])high=i;total+=bins[i];}
   busiest.Text=total+Lang.T(" rader sedan start   •   Topp kl. "," lines since startup   •   Peak at "," Zeilen seit Start   •   Spitze um "," líneas desde el inicio   •   Pico a las "," lignes depuis le début   •   Pic à ")+high.ToString("00")+" ("+bins[high]+")";
   float w=histogram.Width/24f;using(var pen=new SolidBrush(ink))for(int j=0;j<24;j++){
    float h=(histogram.Height-39)*bins[j]/(float)Math.Max(1,bins[high]);
    e.Graphics.FillRectangle(pen,j*w+3,histogram.Height-27-h,w-6,h);
    if(j%2==0)e.Graphics.DrawString(j.ToString("00"),Font,pen,j*w,histogram.Height-24);
   }
  }
  void RefreshCards(){
   string n=server==null?"":Identity(server);
   if(boundNet!=n||boundSource!=source){boundSource=source;boundNet=n;cardName.Clear();cardAlias.Clear();cardMemo.Clear();}
   changing=true;savedCards.Items.Clear();
   foreach(string key in owner.cards.Keys)if(key.StartsWith(n+"\n",StringComparison.OrdinalIgnoreCase))savedCards.Items.Add(key.Substring(n.Length+1));
   changing=false;
   contactInfo.Text=n.Length==0?Lang.T("Kör /ess på ett nätverk för att hantera kontaktkort.","Run /ess on a network to manage contacts.","Für Kontakte /ess in einem Netzwerk ausführen.","Usa /ess en una red para gestionar contactos.","Tapez /ess sur un réseau pour gérer les contacts."):Lang.T("Valt nätverk: ","Selected network: ","Netzwerk: ","Red elegida: ","Réseau sélectionné : ")+n+Lang.T("   •   Ett nick bevisar inte vem användaren är.","   •   A nickname does not prove identity.","   •   Ein Nick bestätigt keine Identität.","   •   Un apodo no verifica la identidad.","   •   Un pseudo ne prouve pas l’identité.");
   if(source is IPrivateWindow&&cardName.Text.Length==0)LoadCard(((IPrivateWindow)source).Nick);
  }
  void LoadCard(string name){
   cardName.Text=name;string v;cardAlias.Clear();cardMemo.Clear();
   if(owner.cards.TryGetValue(boundNet+"\n"+name,out v)){
    var a=v.Split(new[]{'\n'},2);cardAlias.Text=a[0];if(a.Length>1)cardMemo.Text=a[1];
   }
  }
  void EditCard(bool remove){
   string name=cardName.Text.Trim();
   if(boundNet.Length==0||!Chat.ValidNick(name)){contactInfo.Text=Lang.T("Välj ett nätverk och ange ett giltigt nick.","Select a network and enter a valid nickname.","Netzwerk wählen und gültigen Nick eingeben.","Elige una red e introduce un apodo válido.","Choisissez un réseau et un pseudo valide.");return;}
   string key=boundNet+"\n"+name;
   if(remove){
    if(!owner.cards.ContainsKey(key))return;
    if(MessageBox.Show(this,Lang.T("Ta bort kortet för ","Remove the card for ","Karte entfernen für ","Eliminar ficha de ","Supprimer la fiche de ")+name+"?",Lang.T("Kontakter","Contacts","Kontakte","Contactos","Contacts"),MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
    owner.cards.Remove(key);LoadCard("");
   }else owner.cards[key]=cardAlias.Text.Trim()+"\n"+cardMemo.Text;
   owner.Save();RefreshCards();contactInfo.Text=owner.saveError?Lang.T("Kunde inte spara på disk.","Could not save to disk.","Speichern nicht möglich.","No se pudo guardar.","Sauvegarde impossible."):remove?Lang.T("Kortet togs bort.","Card removed.","Karte entfernt.","Ficha eliminada.","Fiche supprimée."):Lang.T("Sparade ","Saved ","Gespeichert: ","Guardado: ","Enregistré : ")+name+Lang.T(" på "," on "," auf "," en "," sur ")+boundNet+".";
  }
  void PinChannel(){
   if(!(source is IChannel)||server==null){contactInfo.Text=Lang.T("Kör /ess i kanalen som du vill fästa.","Run /ess in the channel you want to pin.","/ess im gewünschten Kanal ausführen.","Usa /ess en el canal que quieres fijar.","Tapez /ess dans le salon à épingler.");return;}
   string id=PlaceId(server,source.Name);
   if(!owner.channels.Contains(id)){owner.channels.Add(id);pinList.Items.Add(id);owner.Save();}
   pinList.SelectedItem=id;contactInfo.Text=owner.saveError?Lang.T("Kunde inte spara på disk.","Could not save to disk.","Speichern nicht möglich.","No se pudo guardar.","Sauvegarde impossible."):Lang.T("Fäst kanal: ","Pinned channel: ","Angeheftet: ","Canal fijado: ","Salon épinglé : ")+id;
  }
  void Visit(){
   try{
    foreach(IWindow w in owner.host.GetWindows)if(w is IChannel&&PlaceId(w.Server,w.Name)==pinList.SelectedItem as string){
     var form=Control.FromHandle(w.WindowHandle) as Form;
     if(form!=null){if(form.WindowState==FormWindowState.Minimized)form.WindowState=FormWindowState.Normal;form.Activate();WindowState=FormWindowState.Minimized;return;}
    }
   }catch(Exception){}
   contactInfo.Text=Lang.T("Välj en fäst kanal som redan är öppen i AdiIRC.","Select a pinned channel that is already open in AdiIRC.","Einen angehefteten, geöffneten Kanal wählen.","Elige un canal fijado que esté abierto.","Choisissez un salon épinglé déjà ouvert.");
  }
  void SystemInfo(){try{machine.Text=SystemSummary();}catch(Exception){machine.Text="";mediaInfo.Text=Lang.T("Systeminformationen är inte tillgänglig.","System information unavailable.","Systeminformationen nicht verfügbar.","Información del sistema no disponible.","Informations système indisponibles.");}}
  async void ReadSong(){
   if(!fetch.Enabled)return;
   fetch.Enabled=false;song="";mediaInfo.Text=Lang.T("Hämtar från Windows …","Getting track from Windows …","Lade von Windows …","Consultando Windows …","Lecture via Windows …");
   try{
    var t=await LocalMedia.Read();if(IsDisposed)return;
    song=String.IsNullOrEmpty(t)?"":Flatten(t);
    mediaInfo.Text=song.Length==0?Lang.T("Ingen aktiv Spotify-session hittades i Windows.","No active Spotify session found in Windows.","Keine aktive Spotify-Sitzung gefunden.","No se encontró una sesión activa de Spotify.","Aucune session Spotify active."):song;
   }catch(Exception){if(!IsDisposed)mediaInfo.Text=Lang.T("Windows kunde inte läsa låten. Kontrollera att Spotify spelar på datorn.","Windows could not read the track. Check that Spotify is playing on this computer.","Titel nicht lesbar. Läuft Spotify auf diesem PC?","No se pudo leer la canción. Comprueba Spotify en este equipo.","Titre indisponible. Vérifiez la lecture Spotify sur ce PC.");}
   finally{if(!IsDisposed)fetch.Enabled=true;}
  }
  void Draft(string text){
   try{
    if(!(source is IChannel||source is IPrivateWindow)||source.Editbox==null){mediaInfo.Text=Lang.T("Kör /ess i en kanal eller ett PM först.","Run /ess in a channel or PM first.","Zuerst /ess in einem Kanal oder einer PM ausführen.","Usa /ess en un canal o MP primero.","Tapez /ess dans un salon ou un MP.");return;}
    if(!String.IsNullOrEmpty(source.Editbox.Text)){mediaInfo.Text=Lang.T("Det finns redan ett utkast. Ingen text ändrades.","A draft already exists. No text was changed.","Entwurf vorhanden. Keine Änderung.","Ya existe un borrador. Sin cambios.","Brouillon existant préservé.");return;}
    string line=Flatten(text);if(Encoding.UTF8.GetByteCount(line)>350){mediaInfo.Text=Lang.T("Texten är för lång.","Text is too long.","Text zu lang.","Texto demasiado largo.","Texte trop long.");return;}
    source.Editbox.Text=line;mediaInfo.Text=Lang.T("Utkast för ","Draft for ","Entwurf für ","Borrador para ","Brouillon pour ")+source.Name+Lang.T(". Inget har skickats.",". Nothing has been sent.",". Nichts gesendet.",". No se ha enviado nada.",". Aucun envoi.");
   }catch(Exception){mediaInfo.Text=Lang.T("Målet har stängts. Kör /ess igen.","The target has closed. Run /ess again.","Zielfenster geschlossen. /ess erneut ausführen.","Destino cerrado. Vuelve a usar /ess.","Fenêtre fermée. Relancez /ess.");}
  }
  void ResetSample(){
   colors[0]=BaseColor;colors[1]=ink;colors[2]=Tone;example.Invalidate();
  }
  static double Luma(Color c){
   double sum=0;var f=new[]{.2126,.7152,.0722};var bytes=new[]{c.R,c.G,c.B};
   for(int i=0;i<3;i++){double x=bytes[i]/255d;sum+=f[i]*(x<=.04045?x/12.92:Math.Pow((x+.055)/1.055,2.4));}return sum;
  }
  void ApplyColors(){
   double a=Luma(colors[0])+.05,b=Luma(colors[1])+.05;
   if(Math.Max(a,b)/Math.Min(a,b)<4.5||1.05/(Luma(colors[2])+.05)<4.5){themeInfo.Text=Lang.T("För låg kontrast. Öka skillnaden mellan text och bakgrund eller välj en mörkare knapp.","Low contrast. Increase the contrast between text and background or choose a darker button.","Kontrast zu gering. Text stärker abheben oder dunklere Schaltfläche wählen.","Contraste bajo. Aumenta el contraste del texto o elige un botón más oscuro.","Contraste trop faible. Augmentez le contraste ou assombrissez le bouton.");return;}
   owner.paletteBg=colors[0].ToArgb()&0xffffff;owner.paletteFg=colors[1].ToArgb()&0xffffff;owner.paletteAccent=colors[2].ToArgb()&0xffffff;
   owner.black=false;owner.light=a>.35;themeChoice.SelectedIndex=3;Theme();owner.Save();themeInfo.Text=owner.saveError?Lang.T("Kunde inte spara på disk.","Could not save to disk.","Speichern nicht möglich.","No se pudo guardar.","Sauvegarde impossible."):Lang.T("Din färgpalett är aktiv i kontrollpanelen.","Your color palette is active in the dashboard.","Eigene Farben sind aktiv.","Paleta aplicada al panel.","Palette appliquée au panneau.");
  }
  internal void ContactCard(string n){SelectPage(7);LoadCard(n);}
  protected override bool ProcessCmdKey(ref Message m,Keys keys){
   if(keys==(Keys.Control|Keys.Shift|Keys.J)){SelectPage(10);return true;}
   if(keys==(Keys.Control|Keys.Shift|Keys.H)){owner.Privacy();return true;}
   return base.ProcessCmdKey(ref m,keys);
  }


  ListBox queue9,alarms9;
  Label status9;
  TextBox answer9,filter9;
  CheckBox unread9;
  readonly List<IWindow> targets9=new List<IWindow>();
  static string L9(string sv,string en,string de,string es,string fr){return Lang.T(sv,en,de,es,fr);}
  void Options9(){
   var menu=new ContextMenuStrip();queue9.ContextMenuStrip=menu;
   queue9.MouseDown+=delegate(object o,MouseEventArgs e){if(e.Button==MouseButtons.Right)queue9.SelectedIndex=queue9.IndexFromPoint(e.Location);};
   menu.Opening+=delegate(object o,System.ComponentModel.CancelEventArgs e){
    menu.Items.Clear();e.Cancel=true;if(queue9.SelectedIndex<0)return;
    try{
     var w=targets9[queue9.SelectedIndex];var s=w.Server;string dest=w.Name;
     string id=PlaceId(s,dest);bool mute=owner.Muted9(s,dest);
     menu.Items.Add((mute?"✓  ":"")+L9("Tysta under sessionen","Mute for session","Stumm bis Ende","Silenciar sesión","Couper pour la session"),null,delegate{
      lock(owner.gate){if(mute)owner.muted9.Remove(id);else owner.muted9.Add(id);}FillDesk();
     });
     if(w is IPrivateWindow)menu.Items.Add(L9("Kontaktkort","Contact card","Kontakt","Contacto","Contact"),null,delegate{Bind(w);ContactCard(dest);});
     if(w is IChannel)menu.Items.Add(L9("Fäst kanal","Pin channel","Kanal anheften","Fijar canal","Épingler"),null,delegate{Bind(w);PinChannel();});
     int n=0;
     lock(owner.gate)foreach(var entry in owner.recent9){
      if(entry.Server!=s||entry.Destination!=dest||entry.Connected!=s.ConnectedAt)continue;
      var r=entry;
      var sub=new ToolStripMenuItem("IRCv3   "+r.At.ToString("HH:mm:ss")+"   "+r.From);
      sub.DropDownItems.Add(L9("Svara med utkast","Reply with draft","Mit Entwurf antworten","Responder con borrador","Répondre avec brouillon"),null,delegate{TaggedSend9(w,r,answer9.Text.Trim(),false);});
      foreach(var emoji in new[]{"👍","❤️","😂"}){var tag=emoji;sub.DropDownItems.Add(tag,null,delegate{TaggedSend9(w,r,tag,true);});}
      menu.Items.Add(sub);if(++n==5)break;
     }
     if(n==0)menu.Items.Add("IRCv3  ·  msgid —").Enabled=false;
     e.Cancel=false;
    }catch{e.Cancel=true;}
   };
   queue9.Disposed+=delegate{menu.Dispose();};
  }
  void TaggedSend9(IWindow w,Ref9 r,string body,bool reaction){
   try{
    string raw=Tagged9(r.Destination,r.Id,body,reaction);
    if(MessageBox.Show(this,PlaceId(r.Server,r.Destination)+"  ·  "+r.From+"  "+r.At.ToString("HH:mm:ss")+"\r\n\r\n"+body,
      L9("Skicka i klartext?","Send as plain text?","Klartext senden?","¿Enviar sin cifrar?","Envoyer en clair ?"),MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
    bool exists=false;foreach(IWindow live in owner.host.GetWindows)if(live==w)exists=true;
    if(!exists||w.Name!=r.Destination||w.Server!=r.Server||!r.Server.IsConnected||!r.Server.IsUsingSsl||r.Server.ConnectedAt!=r.Connected||!r.Server.SendRaw(raw))throw new InvalidOperationException();
    if(!reaction)answer9.Clear();
    status9.Text=L9("Lämnat till klienten. Leverans ej bekräftad.","Passed to client. Delivery unconfirmed.","An Client übergeben.","Enviado al cliente.","Transmis au client.");
   }catch{status9.Text=L9("Ej skickat. Kontrollera TLS, nätverk och text (1–240 byte).","Not sent. Check TLS, network and text (1–240 bytes).","TLS und Text prüfen.","Revisa TLS y texto.","Vérifiez TLS et texte.");}
  }

  [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr SendMessageW(IntPtr hwnd,int msg,IntPtr wp,string text);
  void BuildDesk(){
   hostPage=pages[11];
   Line(L9("Arbetsyta","Workspace","Arbeitsbereich","Espacio","Espace"),14,18,ink,39);
   filter9=Add(new TextBox(),"",24,65,215,30);
   filter9.AccessibleName=L9("Filtrera","Filter","Filter","Filtro","Filtre");
   unread9=Add(new CheckBox(),L9("Olästa","Unread","Ungelesen","Sin leer","Non lus"),250,63,120,31);
   filter9.TextChanged+=delegate{FillDesk();};unread9.CheckedChanged+=delegate{FillDesk();};
   Btn("↻",377,60,48).Click+=delegate{FillDesk();};
   Btn(L9("Öppna","Open","Öffnen","Abrir","Ouvrir"),434,60,103).Click+=delegate{Go9(false);};
   queue9=Add(new ListBox(),"",24,105,514,201);queue9.IntegralHeight=false;Options9();
   queue9.DoubleClick+=delegate{Go9(false);};
   answer9=Add(new TextBox(),"",24,318,341,32);answer9.MaxLength=280;
   answer9.AccessibleName=L9("Okrypterat utkast","Plaintext draft","Klartext","Texto sin cifrar","Texte en clair");
   Btn(L9("Utkast • klartext","Plaintext draft","Klartext-Entwurf","Borrador sin cifrar","Brouillon en clair"),373,313,165).Click+=delegate{Go9(true);};
   Note(L9("Påminnelser · denna session","Reminders · this session","Timer · diese Sitzung","Avisos · esta sesión","Rappels · cette session"),561,16,317,35);
   var mins=Add(new NumericUpDown(),"10",561,65,77,30);mins.Minimum=1;mins.Maximum=1440;mins.Value=10;
   Note("min",645,65,45,28);
   Btn(L9("Lägg till","Add","Neu","Añadir","Ajouter"),698,59,101).Click+=delegate{
    if(owner.alarms.Count<32&&memo9.Text.Trim().Length>0){owner.alarms.Add(new Alarm9{Due=DateTime.UtcNow.AddMinutes((double)mins.Value),Title=memo9.Text.Trim()});memo9.Clear();List9();}
   };
   Btn("−",810,59,65).Click+=delegate{var a=alarms9.SelectedItem as Alarm9;if(a!=null)owner.alarms.Remove(a);List9();};
   memo9=Add(new TextBox(),"",561,105,314,30);memo9.MaxLength=100;memo9.AccessibleName="Timer";
   alarms9=Add(new ListBox(),"",561,146,314,163);alarms9.IntegralHeight=false;
   Btn(L9("Tyst läge","Privacy","Privat","Privacidad","Confidentialité"),561,313,146).Click+=delegate{owner.Privacy();};
   Btn(L9("Kontakter","Contacts","Kontakte","Contactos","Contacts"),716,313,159).Click+=delegate{SelectPage(7);};
   var presets=Add(new ShadeBox(),"",24,369,207,36);presets.DropDownStyle=ComboBoxStyle.DropDownList;
   presets.Items.AddRange(new object[]{"True Black","Midnight","Graphite","OLED Green","Neon Purple"});
   presets.Items.Insert(0,L9("Välj färgprofil","Color preset","Farbprofil","Perfil de color","Profil de couleur"));presets.SelectedIndex=0;
   SendMessageW(filter9.Handle,0x1501,IntPtr.Zero,filter9.AccessibleName);
   SendMessageW(memo9.Handle,0x1501,IntPtr.Zero,L9("Påminnelsetext","Reminder text","Erinnerung","Recordatorio","Rappel"));
   SendMessageW(answer9.Handle,0x1501,IntPtr.Zero,answer9.AccessibleName);
   presets.SelectedIndexChanged+=delegate{if(presets.SelectedIndex<=0)return;
    int[][] rgb={new[]{0,0xeeeeee,0x343434},new[]{0x081329,0xd7e6ff,0x23488d},new[]{0x202124,0xf5f5f5,0x505054},new[]{0,0x77ffa9,0x08633e},new[]{0x10071b,0xeccfff,0x6a2bad}};
    var t=rgb[presets.SelectedIndex-1];for(int i=0;i<3;i++)colors[i]=Rgb(t[i]);ApplyColors();
   };
   Btn(L9("Teman","Themes","Design","Temas","Thèmes"),241,364,124).Click+=delegate{SelectPage(9);};
   Btn(L9("Säkerhetskopiera","Back up","Sichern","Respaldar","Sauvegarder"),377,364,161).Click+=delegate{Backup9(false);};
   Btn(L9("Återställ","Restore","Laden","Restaurar","Restaurer"),561,364,146).Click+=delegate{Backup9(true);};
   Btn(L9("Nätverk","Networks","Netze","Redes","Réseaux"),716,364,159).Click+=delegate{SelectPage(1);};
   status9=Note(L9("Högerklicka för IRCv3 och tyst läge. Utkast skickas aldrig automatiskt.","Right-click for IRCv3 and mute. Drafts are not sent automatically.","Entwürfe werden nicht automatisch gesendet.","Los borradores no se envían automáticamente.","Les brouillons ne sont jamais envoyés automatiquement."),24,422,852,60);
   hostPage=null;
  }
  TextBox memo9;
  internal void List9(){
   var old=alarms9.SelectedItem;alarms9.Items.Clear();foreach(var a in owner.alarms)alarms9.Items.Add(a);
   if(old!=null&&alarms9.Items.Contains(old))alarms9.SelectedItem=old;
  }
  void FillDesk(){
   if(queue9==null)return;
   int n=queue9.SelectedIndex;IWindow old=n<0?null:targets9[n];
   queue9.Items.Clear();targets9.Clear();if(owner.host==null)return;
   try{
    var all=new List<IWindow>();foreach(IWindow w in owner.host.GetWindows)
     if((w is IPrivateWindow||w is IChannel)&&(!unread9.Checked||w.UnreadMessages>0)&&PlaceId(w.Server,w.Name).IndexOf(filter9.Text,StringComparison.OrdinalIgnoreCase)>=0)all.Add(w);
    all.Sort(delegate(IWindow a,IWindow b){return b.UnreadMessages.CompareTo(a.UnreadMessages);});
    foreach(var w in all){
     string label=(owner.Muted9(w.Server,w.Name)?"×  ":"")+w.UnreadMessages.ToString().PadLeft(3)+"    "+(w is IPrivateWindow?"PM   ":"#     ")+PlaceId(w.Server,w.Name);
     string presence;lock(owner.gate)if(w is IPrivateWindow&&owner.friends9.TryGetValue(w.Name,out presence))label+="   "+presence;targets9.Add(w);queue9.Items.Add(label);if(w==old)queue9.SelectedIndex=targets9.Count-1;
    }
   }catch{queue9.Items.Clear();targets9.Clear();}
  }
  void Go9(bool write){
   try{
    if(queue9.SelectedIndex<0)throw new InvalidOperationException();
    var w=targets9[queue9.SelectedIndex];bool found=false;foreach(IWindow live in owner.host.GetWindows)if(live==w)found=true;
    if(!found||!w.Server.IsConnected)throw new InvalidOperationException();
    var f=Control.FromHandle(w.WindowHandle) as Form;
    if(f==null)throw new InvalidOperationException();
    if(write){
     var t=answer9.Text.Trim();if(t.Length==0||t.StartsWith("/")||t.Contains("EP1.")||t.Contains("EG1.")||Array.Exists(t.ToCharArray(),Char.IsControl)||!String.IsNullOrEmpty(w.Editbox.Text))throw new InvalidOperationException();
     w.Editbox.Text=t;answer9.Clear();
    }
    if(f.WindowState==FormWindowState.Minimized)f.WindowState=FormWindowState.Normal;f.Activate();WindowState=FormWindowState.Minimized;
   }catch{status9.Text=L9("Välj ett aktivt fönster med tom skrivruta. Endast vanlig text.","Select a live window with an empty edit box. Plain text only.","Aktives Fenster mit leerer Eingabe wählen.","Elige una ventana activa con entrada vacía.","Choisissez une fenêtre active avec saisie vide.");}
  }
  void Backup9(bool restore){
   try{
    if(!restore){
     owner.Save();if(owner.saveError)throw new IOException();
     using(var d=new SaveFileDialog{Filter="Essentials (*.ess9)|*.ess9",FileName="Essentials-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".ess9"}){
      if(d.ShowDialog(this)!=DialogResult.OK)return;
      File.WriteAllBytes(d.FileName,Seal9(File.ReadAllBytes(Path.Combine(owner.folder,"preferences.txt")),true));
     }
     status9.Text=L9("Sparad för detta Windows-konto.","Saved for this Windows account.","Für dieses Windows-Konto gespeichert.","Guardado para esta cuenta de Windows.","Enregistré pour ce compte Windows.");
    }else{
     using(var d=new OpenFileDialog{Filter="Essentials (*.ess9)|*.ess9"}){
      if(d.ShowDialog(this)!=DialogResult.OK)return;
      if(new FileInfo(d.FileName).Length>2097152)throw new IOException();
      var raw=Seal9(File.ReadAllBytes(d.FileName),false);
      if(MessageBox.Show(this,L9("Ersätt inställningarna vid nästa start av AdiIRC?","Replace preferences on next AdiIRC startup?","Beim nächsten Start Einstellungen ersetzen?","¿Restaurar al reiniciar?","Restaurer au redémarrage ?"),"Essentials",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
      File.WriteAllBytes(Path.Combine(owner.folder,"restore.ess9"),Seal9(raw,true));
      status9.Text=L9("Starta om AdiIRC.","Restart AdiIRC.","AdiIRC neu starten.","Reinicia AdiIRC.","Redémarrez AdiIRC.");
     }
    }
   }catch{status9.Text=L9("Filfel eller fel Windows-konto.","File error or different Windows account.","Datei- oder Kontofehler.","Error de archivo o cuenta.","Erreur de fichier ou de compte.");}
  }

  void SetupPages(){
   SuspendLayout();
   var first=new List<Control>();foreach(Control c in Controls)first.Add(c);
   ClientSize=new Size(1076,510);AutoScroll=true;MinimumSize=new Size(520,360);
   MaximizeBox=true;FormBorderStyle=FormBorderStyle.Sizable;
   
   Note("ESSENTIALS",16,14,144,31).Font=new Font(Font.FontFamily,12,FontStyle.Bold);
   for(int i=0;i<11;i++){
    int k=i;nav[i]=Btn(titles[i],12,54+37*i,144);nav[i].UseMnemonic=false;nav[i].Height=33;nav[i].Click+=delegate{SelectPage(k);};
    pages[i]=Add(new Panel(),"",166,4,906,499);
   }
   foreach(Control c in first)pages[0].Controls.Add(c);
      pages[11]=Add(new Panel(),"",166,4,906,499);
   nav[11]=Btn(L9("Arbetsyta","Workspace","Arbeitsbereich","Espacio","Espace"),12,461,144);nav[11].Height=33;nav[11].Click+=delegate{SelectPage(11);};
   hostPage=pages[1];
   Line(Lang.T("Nätverk","Networks","Netzwerke","Redes","Réseaux"),15,19,ink,40);
   summary=Note("",24,65,850,40);
   network=Box(24,113,851,240,true);network.Font=new Font("Consolas",10);
   Note(Lang.T("TLS gäller förbindelsen med servern. Vanliga meddelanden kan läsas av servern.","TLS protects your connection to the server. The server can read ordinary messages.","TLS schützt die Verbindung zum Server. Der Server kann normale Nachrichten lesen.","TLS protege la conexión con el servidor. El servidor puede leer mensajes normales.","TLS protège la connexion au serveur. Le serveur peut lire les messages ordinaires."),24,371,840,49);
   Note(Lang.T("Kör /ess från det fönster du vill arbeta i. Statusen uppdateras varje sekund.","Run /ess in the window you want to use. Status updates every second.","/ess im gewünschten Fenster ausführen. Aktualisierung jede Sekunde.","Usa /ess en la ventana deseada. El estado se actualiza cada segundo.","Tapez /ess dans la fenêtre voulue. Actualisation chaque seconde."),24,426,843,50);
   hostPage=pages[2];
   Line(Lang.T("Bevakning","Watchlist","Beobachtung","Alertas","Suivi"),15,19,ink,42);
   Note(Lang.T("Ord och fraser, separerade med kommatecken. Träffar gäller både PM och kanaler.","Separate words and phrases with commas. Matches include both PMs and channels.","Begriffe mit Kommas trennen. Die Suche gilt für PMs und Kanäle.","Separa las frases con comas. Se incluyen MP y canales.","Séparez les expressions par des virgules. Recherche dans les MP et les salons."),24,66,850,33);
   watchwords=Add(new TextBox(),owner.keywords,24,106,661,30);watchwords.MaxLength=250;
   Btn(Lang.T("Spara bevakning","Save watchlist","Liste speichern","Guardar alertas","Enregistrer"),701,101,175).Click+=delegate{owner.keywords=watchwords.Text.Trim();owner.Save();savedAt=DateTime.UtcNow;feedback.Text=owner.saveError?Lang.T("Kunde inte spara.","Could not save.","Speichern fehlgeschlagen.","Error al guardar.","Échec de sauvegarde."):Lang.T("Bevakningen sparades.","Watchlist saved.","Liste gespeichert.","Alertas guardadas.","Suivi enregistré.");};
   feedback=Note("",24,143,847,26);
   history=Box(24,178,852,211,true);
   Btn(Lang.T("Rensa händelser","Clear events","Ereignisse löschen","Borrar eventos","Effacer le suivi"),24,410,178).Click+=delegate{lock(owner.gate)owner.journal.Clear();UpdatePage();};
   Note(Lang.T("De senaste 100 händelserna finns bara i minnet. Inga meddelandetexter sparas.","Only the last 100 events are kept in memory. Message text is not stored.","Die letzten 100 Ereignisse bleiben im Speicher. Keine Nachrichtentexte.","Solo los últimos 100 eventos en memoria, sin el texto de los mensajes.","Seuls les 100 derniers événements restent en mémoire, sans le texte des messages."),223,407,645,64);
   hostPage=pages[3];
   Line(Lang.T("Granska innan du skickar","Review before sending","Vor dem Senden prüfen","Revisar antes de enviar","Vérifier avant l’envoi"),15,19,ink,44);
   Note(Lang.T("Ctrl + Skift + V i AdiIRC öppnar förhandsvisningen. Flera rader blir en enda rad.","Ctrl + Shift + V opens a preview in AdiIRC. Multiple lines are combined into one.","Strg + Umschalt + V zeigt die Vorschau. Mehrere Zeilen werden verbunden.","Ctrl + Mayús + V abre la vista previa. Se unen las líneas.","Ctrl + Maj + V ouvre l’aperçu. Les lignes sont regroupées."),24,65,855,33);
   editor=Box(24,105,850,116,false);editor.MaxLength=32000;
   detail=Note("",24,232,852,31);
   editor.TextChanged+=delegate{CountText();};
   Btn(Lang.T("Läs urklipp","Read clipboard","Einfügen","Pegar","Coller"),24,270,169).Click+=delegate{Paste();};
   Btn(Lang.T("Till skrivrutan","Insert draft","Als Entwurf","Crear borrador","Insérer le brouillon"),205,270,181).Click+=delegate{InsertText();};
   Btn(Lang.T("Rensa","Clear","Leeren","Limpiar","Effacer"),398,270,110).Click+=delegate{editor.Clear();query.Clear();linkResult.Text="";};
   Note(Lang.T("Inget skickas automatiskt.","Nothing is sent automatically.","Kein automatischer Versand.","Nada se envía automáticamente.","Aucun envoi automatique."),526,278,325,35);
   Note(Lang.T("Kontrollera en webbadress lokalt","Check a web address locally","Webadresse lokal prüfen","Comprobar una URL localmente","Vérifier une URL en local"),24,330,803,29);
   query=Add(new TextBox(),"",24,366,655,30);
   Btn(Lang.T("Granska länk","Check link","Link prüfen","Verificar enlace","Vérifier le lien"),696,361,178).Click+=delegate{linkResult.Text=Inspect(query.Text.Trim());};
   linkResult=Note(Lang.T("Ingen nätverksförfrågan görs.","No network request is made.","Keine Netzwerkanfrage.","Sin solicitudes de red.","Aucune requête réseau."),24,413,842,71);
   hostPage=pages[4];
   Line(Lang.T("Inställningar","Settings","Einstellungen","Ajustes","Réglages"),15,19,ink,43);
   Note(Lang.T("Tema","Theme","Design","Tema","Thème"),24,82,69,28);var mode=Add(new ShadeBox(),"",98,79,213,30);mode.DropDownStyle=ComboBoxStyle.DropDownList;themeChoice=mode;mode.Items.AddRange(new string[]{"Black",Lang.T("Mörkblått","Dark blue","Dunkelblau","Azul oscuro","Bleu nuit"),Lang.T("Ljust","Light","Hell","Claro","Clair"),Lang.T("Egen","Custom","Eigenes","Personalizado","Personnalisé")});mode.SelectedIndex=owner.paletteBg>=0?3:owner.black?0:owner.light?2:1;
   mode.SelectedIndexChanged+=delegate{if(mode.SelectedIndex==3){if(owner.paletteBg<0){mode.SelectedIndex=owner.black?0:owner.light?2:1;SelectPage(9);}return;}owner.paletteBg=-1;owner.black=mode.SelectedIndex==0;owner.light=mode.SelectedIndex==2;Theme();RefreshState();owner.Save();};
   var color=Add(new ShadeBox(),"",480,79,210,30);color.DropDownStyle=ComboBoxStyle.DropDownList;color.Items.AddRange(new string[]{Lang.T("Hav","Ocean","Meer","Océano","Océan"),Lang.T("Blå","Blue","Blau","Azul","Bleu"),"Iris"});color.SelectedIndex=Array.IndexOf(new[]{"Hav","Blå","Iris"},owner.accent);
   color.SelectedIndexChanged+=delegate{owner.accent=new[]{"Hav","Blå","Iris"}[color.SelectedIndex];Theme();owner.Save();};
   var accentLabel=Note(Lang.T("Accentfärg","Accent color","Akzentfarbe","Color de acento","Couleur d’accent"),708,82,182,29);accentLabel.Visible=!owner.black;mode.SelectedIndexChanged+=delegate{accentLabel.Visible=!owner.black;};color.Visible=!owner.black;mode.SelectedIndexChanged+=delegate{color.Visible=!owner.black;};
   Switch(Lang.T("Pausa notiser vid helskärm","Mute alerts in full screen","Hinweise bei Vollbild pausieren","Silenciar avisos en pantalla completa","Couper les alertes en plein écran"),24,135,owner.gaming,delegate(bool x){owner.gaming=x;if(!x)owner.full=false;});
   Switch(Lang.T("Windows-notiser vid bevakningsträff","Windows alerts for watchlist matches","Windows-Hinweise bei Treffern","Avisos de Windows para coincidencias","Notifications Windows pour le suivi"),480,135,owner.desktop,delegate(bool x){owner.desktop=x;if(!x&&owner.notice!=null)owner.notice.Visible=false;});
   Switch(Lang.T("Länkvarningar i Bevakning","Link warnings in Watchlist","Linkwarnungen anzeigen","Avisos de enlaces en Alertas","Alertes de liens dans Suivi"),24,181,owner.guard,delegate(bool x){owner.guard=x;});
   Switch(Lang.T("Favoriter online via AdiIRC Notify","Favorite status via AdiIRC Notify","Favoritenstatus über AdiIRC Notify","Estado de favoritos vía AdiIRC Notify","Statut des favoris via AdiIRC Notify"),480,181,owner.showOnline,delegate(bool x){owner.showOnline=x;});
   Switch(Lang.T("Dölj fler än 8 rader på 8 s per avsändare","Hide lines beyond 8 in 8 seconds per sender","Ab der 9. Zeile in 8 s je Absender ausblenden","Ocultar tras 8 líneas en 8 s por usuario","Masquer après 8 lignes en 8 s par auteur"),24,227,owner.flood,delegate(bool x){owner.flood=x;});
   Switch(Lang.T("Automatisk AWAY efter 15 min","Auto AWAY after 15 minutes","Auto-AWAY nach 15 Minuten","AWAY automático tras 15 minutos","AWAY automatique après 15 minutes"),480,227,owner.autoAway,delegate(bool x){owner.autoAway=x;owner.Service();});
   Note(Lang.T("AWAY skickar statusen ”Inaktiv (Essentials)” på anslutna nätverk. Vid aktivitet återställs bara den status som tillägget själv satte. Närvarolarm kräver att kontakten finns i AdiIRC:s Notify-lista.","AWAY sets your status to “Idle (Essentials)” on connected networks. Only a status set by Essentials is cleared when you return. Presence alerts require contacts in the AdiIRC Notify list.","AWAY meldet die Abwesenheit auf allen verbundenen Netzwerken. Bei Rückkehr setzt Essentials nur den eigenen Status zurück. Kontakte für Anwesenheitshinweise in AdiIRC Notify eintragen.","AWAY indica ausencia en las redes conectadas. Al volver, Essentials solo retira su propio estado. Añade los contactos a AdiIRC Notify para recibir avisos de presencia.","AWAY indique votre absence sur les réseaux connectés. Seul le statut créé par Essentials est retiré au retour. Ajoutez vos contacts à AdiIRC Notify pour les alertes de présence."),24,274,846,79);
   var check=Btn(Lang.T("Uppdateringar","Updates","Updates","Versiones","Mises à jour"),24,355,165);
   var versionInfo=Note(owner.updateStatus,203,358,647,59);
   check.Click+=delegate{
    using(var f=new Form{Text="Essentials • GitHub",Font=Font,ClientSize=new Size(525,246),StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false}){
     var caption=new Label{Text=Lang.T("Ange ett betrott GitHub-projekt (ägare/projekt). Endast versionskontroll. Inget installeras.","Enter a trusted GitHub owner/repository. Checks versions only. Nothing is installed.","Vertrauenswürdiges GitHub-Projekt (Inhaber/Projekt). Nur Prüfung, keine Installation.","Indica un repositorio de confianza (usuario/proyecto). Solo consulta, sin instalación.","Projet GitHub de confiance (auteur/projet). Vérification uniquement, sans installation."),Left=16,Top=15,Width=490,Height=63};
     var repo=new TextBox{Left=16,Top=79,Width=488,Text=owner.repository,MaxLength=140};
     var auto=new CheckBox{Left=16,Top=119,Width=488,Height=46,Checked=owner.checkDaily,Text=Lang.T("Kontrollera dagligen via GitHub","Check GitHub daily","Täglich auf GitHub prüfen","Consultar GitHub cada día","Vérifier sur GitHub chaque jour")};
     var ok=new Button{Text=Lang.T("Spara och kontrollera","Save and check","Speichern und prüfen","Guardar y comprobar","Enregistrer et vérifier"),Left=251,Top=184,Width=253,Height=40};
     var off=new Button{Text=Lang.T("Stäng av","Disable","Ausschalten","Desactivar","Désactiver"),Left=16,Top=184,Width=207,Height=40};
     ok.Click+=delegate{if(!ValidRepository(repo.Text.Trim())){caption.Text="GitHub • owner/repository";return;}owner.repository=repo.Text.Trim();owner.checkDaily=auto.Checked;owner.Save();owner.CheckReleases();f.Close();};
     off.Click+=delegate{owner.checkDaily=false;owner.repository="";owner.updateStatus="";owner.Save();f.Close();};
     f.Controls.AddRange(new Control[]{caption,repo,auto,ok,off});f.ShowDialog(this);
    }
   };
   timer.Tick+=delegate{if(active==4)versionInfo.Text=owner.saveError?"Save error":owner.updateStatus;};

   Note(Lang.T("Språk","Language","Sprache","Idioma","Langue"),24,429,158,30);
   language=Add(new ShadeBox(),"",182,425,159,31);
   language.DropDownStyle=ComboBoxStyle.DropDownList;
   language.Items.AddRange(Lang.Names);
   language.SelectedIndex=owner.nextLanguage;
   var msg=Note(Lang.T("Ändringen gäller när panelen öppnas igen.","Changes apply when you reopen the panel.","Gilt beim erneuten Öffnen des Fensters.","Se aplica al volver a abrir el panel.","Le changement prend effet à la réouverture."),360,425,520,62);
   language.SelectedIndexChanged+=delegate{
    owner.nextLanguage=language.SelectedIndex;owner.Save();
    msg.Text=owner.saveError?"Save error":new[]{"Stäng panelen och skriv /ess igen.","Close the panel and type /ess again.","Fenster schließen und /ess erneut eingeben.","Cierra el panel y vuelve a escribir /ess.","Fermez le panneau et retapez /ess."}[owner.nextLanguage];   };

   BuildSearch();MorePages();BuildDesk();hostPage=null;Theme();ResumeLayout(true);
  }
  void CountText(){
   var raw=editor.Text;string t=Flatten(raw);
   detail.Text=editor.Lines.Length+Lang.T(" rader   •   "," lines   •   "," Zeilen   •   "," líneas   •   "," lignes   •   ")+Encoding.UTF8.GetByteCount(t)+Lang.T(" byte efter sammanfogning   •   Mål: "," bytes after joining   •   Target: "," Byte nach Zusammenführen   •   Ziel: "," bytes al unir   •   Destino: "," octets après fusion   •   Cible : ")+TargetName();
  }
  string TargetName(){try{return source==null?Lang.T("inget","none","keins","ninguno","aucune"):source.Name;}catch(Exception){return Lang.T("stängt fönster","closed window","geschlossenes Fenster","ventana cerrada","fenêtre fermée");}}
  public void Paste(){
   SelectPage(3);
   try{var s=Clipboard.GetText();if(s.Contains("EP1.")||s.Contains("EG1.")){detail.Text=Lang.T("Urklippet verkar innehålla en chattkod. Texten lästes inte in.","The clipboard may contain a chat key. Text was not imported.","Möglicher Chatschlüssel. Kein Text eingefügt.","Posible clave de chat. No se importó el texto.","Clé de discussion possible. Texte non importé.");return;}if(s.Length>32000){detail.Text=Lang.T("Texten är för lång. Gränsen är 32 000 tecken.","Text too long. Maximum 32,000 characters.","Maximal 32.000 Zeichen.","Máximo 32 000 caracteres.","32 000 caractères maximum.");return;}editor.Text=s;CountText();}
   catch(Exception){detail.Text=Lang.T("Kunde inte läsa urklipp.","Could not read clipboard.","Zwischenablage nicht lesbar.","No se pudo leer el portapapeles.","Presse-papiers inaccessible.");}
  }
  void InsertText(){
   try{
    string t=Flatten(editor.Text);
    if(!(source is IChannel||source is IPrivateWindow)){detail.Text=Lang.T("Öppna /ess i en kanal eller ett PM först.","Open /ess in a channel or PM first.","Zuerst /ess im Kanal oder PM-Fenster öffnen.","Abre /ess en un canal o un MP.","Ouvrez /ess dans un salon ou un MP.");return;}
    if(t.Contains("EP1.")||t.Contains("EG1.")){detail.Text=Lang.T("Möjlig hemlig chattkod. Den ska inte skickas i IRC.","Possible secret chat key. Do not send it over IRC.","Möglicher Chatschlüssel. Nicht über IRC senden.","Posible clave secreta. No la envíes por IRC.","Clé secrète possible. Ne pas envoyer sur IRC.");return;}
    if(t.Length==0||Encoding.UTF8.GetByteCount(t)>350){detail.Text=Lang.T("Ange 1–350 UTF-8-byte. Korta texten vid behov.","Enter 1–350 UTF-8 bytes. Shorten the text if needed.","1–350 UTF-8-Byte eingeben.","Introduce de 1 a 350 bytes UTF-8.","Saisissez 1 à 350 octets UTF-8.");return;}
    var ed=source.Editbox;if(ed==null||!String.IsNullOrEmpty(ed.Text)){detail.Text=Lang.T("Skrivrutan är inte tom. Ditt utkast har lämnats orört.","The input box is not empty. Your draft was preserved.","Eingabefeld belegt. Entwurf erhalten.","Ya hay texto. Se conserva el borrador.","La zone de saisie contient déjà un brouillon.");return;}
    ed.Text=t;editor.Clear();detail.Text=Lang.T("Infogat i ","Inserted into ","Eingefügt in ","Insertado en ","Inséré dans ")+TargetName()+Lang.T(". Kontrollera texten i AdiIRC innan du skickar.",". Check the text in AdiIRC before sending.",". Vor dem Senden prüfen.",". Revisa antes de enviar.",". Vérifiez avant d’envoyer.");
   }catch(Exception){detail.Text=Lang.T("Fönstret är inte tillgängligt. Kör /ess igen.","Window unavailable. Run /ess again.","Fenster nicht verfügbar. /ess erneut ausführen.","Ventana no disponible. Repite /ess.","Fenêtre indisponible. Relancez /ess.");}
  }
  internal void UpdatePage(){if(active==11&&!queue9.Focused&&!queue9.ContextMenuStrip.Visible&&answer9.Text.Length==0)FillDesk();if(active==6)RefreshInbox();
   if(active==1){
    var b=new StringBuilder();int n=0,c=0,tls=0,unread=0;
    try{foreach(IServer s in owner.host.GetServers){
     if(!s.IsConnected){b.AppendLine("Offline   "+s.Network);continue;}
     n++;if(s.IsUsingSsl)tls++;int channels=s.Channels.Count;c+=channels;
     b.AppendLine((s.IsUsingSsl?"TLS       ":Lang.T("UTAN TLS  ","NO TLS    ","OHNE TLS    ","SIN TLS    ","SANS TLS    "))+s.Network+"   "+s.Nick+"   "+channels+Lang.T(" kanaler   "," channels   "," Kanäle   "," canales   "," salons   ")+Math.Round(s.Lag.TotalMilliseconds)+" ms   "+s.Uptime.ToString(@"d\.hh\:mm")+"   "+(s.Away?"Away":"Online"));
    }
    var pending=new List<KeyValuePair<int,string>>();
    foreach(IWindow w in owner.host.GetWindows){
     if(!(w is IPrivateWindow||w is IChannel)||w.UnreadMessages<=0)continue;
     int u=w.UnreadMessages;unread+=u;pending.Add(new KeyValuePair<int,string>(u,w.Name+"   /   "+w.Server.Network));
    }
    pending.Sort(delegate(KeyValuePair<int,string> a,KeyValuePair<int,string> v){return v.Key.CompareTo(a.Key);});
    b.AppendLine().AppendLine(Lang.T("OLÄSTA MEDDELANDEN","UNREAD MESSAGES","UNGELESENE NACHRICHTEN","MENSAJES SIN LEER","MESSAGES NON LUS"));
    if(pending.Count==0)b.AppendLine(Lang.T("Inga olästa PM eller kanalmeddelanden.","No unread PMs or channel messages.","Keine ungelesenen Nachrichten.","No hay mensajes sin leer.","Aucun message non lu."));
    foreach(var p in pending)b.AppendLine(p.Key.ToString().PadLeft(4)+"   "+p.Value);
    }catch(Exception){b.AppendLine(Lang.T("Nätverksinformation är tillfälligt otillgänglig.","Network information is temporarily unavailable.","Netzwerkdaten vorübergehend nicht verfügbar.","Datos de red no disponibles temporalmente.","Données réseau temporairement indisponibles."));}
    summary.Text=n+Lang.T(" anslutna nätverk     /     "," connected networks     /     "," Netzwerke verbunden     /     "," redes conectadas     /     "," réseaux connectés     /     ")+tls+Lang.T(" med TLS     /     "," using TLS     /     "," mit TLS     /     "," con TLS     /     "," avec TLS     /     ")+c+Lang.T(" kanaler     /     "," channels     /     "," Kanäle     /     "," canales     /     "," salons     /     ")+owner.count+Lang.T(" PM     /     "," PMs     /     "," PMs     /     "," MP     /     "," MP     /     ")+unread+Lang.T(" olästa"," unread"," ungelesen"," sin leer"," non lus");
    if(network.Text!=b.ToString())network.Text=b.ToString();
   }
   if(active==2){
    string log;lock(owner.gate)log=String.Join("\r\n",owner.journal.ToArray());
    if(history.Text!=log)history.Text=log;
    if((DateTime.UtcNow-savedAt).TotalSeconds>3)feedback.Text=Lang.T("Träffar ","Matches ","Treffer ","Resultados ","Résultats ")+owner.mentions+Lang.T("   /   Länkvarningar ","   /   Link warnings ","   /   Linkwarnungen ","   /   Avisos de enlaces ","   /   Alertes de liens ")+owner.links+Lang.T("   /   Dolda flödesrader ","   /   Hidden lines ","   /   Ausgeblendet ","   /   Líneas ocultas ","   /   Lignes masquées ")+owner.floods+(owner.full?Lang.T("   /   Helskärm","   /   Full screen","   /   Vollbild","   /   Pantalla completa","   /   Plein écran"):"");
   }
  }


  

  Label saved;
  Panel graph;
  void Extra(){
   Btn("EC4   /   #",366,139,160).Click+=delegate{OpenChannel();};
   Add(new Label(),Lang.T("Aktivitet  /  60 minuter","Activity  /  60 minutes","Aktivität  /  60 Minuten","Actividad  /  60 minutos","Activité  /  60 minutes"),557,23,310,30).Font=new Font(Font.FontFamily,13);
   graph=Add(new Panel(),"",557,60,324,103);
   graph.BackColor=Color.FromArgb(29,48,68);
   graph.Paint+=delegate(object sender,PaintEventArgs e){
    int[] bars=new int[60];int max=1,total=0;long minute=Minute();
    lock(owner.gate)for(int i=0;i<60;i++){owner.activity.TryGetValue(minute-59+i,out bars[i]);max=Math.Max(max,bars[i]);total+=bars[i];}
    float step=(graph.Width-16)/60f;
    using(var brush=new SolidBrush(mint)){
     for(int i=0;i<60;i++){float h=(graph.Height-40)*bars[i]/(float)max;e.Graphics.FillRectangle(brush,8+i*step,graph.Height-8-h,step-1,h);}
     e.Graphics.DrawString(total+Lang.T(" inkommande  ·  max "," incoming  ·  max "," eingegangen  ·  max "," recibidos  ·  máx "," reçus  ·  max ")+(total==0?0:max)+"/min",Font,brush,6,5);
    }
   };
   var check=Add(new CheckBox(),Lang.T("Dölj dubbletter inom 15 sekunder","Hide duplicates within 15 seconds","Duplikate in 15 Sekunden ausblenden","Ocultar duplicados durante 15 s","Masquer les doublons sur 15 s"),557,171,332,32);check.Checked=owner.filter;
   check.CheckedChanged+=delegate{owner.filter=check.Checked;owner.Save();};
   Add(new Label(),Lang.T("Favoriter  /  PM-ljud","Favorites  /  PM sounds","Favoriten / PM-Töne","Favoritos / Sonidos MP","Favoris / Sons des MP"),557,219,317,31).Font=new Font(Font.FontFamily,13);
   var who=Add(new ShadeBox(),"",557,260,184,30);who.ForeColor=Color.Black;who.MaxLength=40;
   var tone=Add(new ShadeBox(),"",749,260,132,30);tone.ForeColor=Color.Black;tone.DropDownStyle=ComboBoxStyle.DropDownList;
   tone.Items.AddRange(new string[]{"Ping",Lang.T("Klocka","Bell","Glocke","Campana","Cloche"),Lang.T("Tyst","Silent","Stumm","Silencio","Muet")});tone.SelectedIndex=0;
   foreach(string n in owner.favorites.Keys)who.Items.Add(n);
   who.SelectedIndexChanged+=delegate{string t;if(owner.favorites.TryGetValue(who.Text,out t))tone.SelectedIndex=Array.IndexOf(new[]{"Ping","Klocka","Tyst"},t);};
   var save=Btn(Lang.T("Spara nick","Save nick","Nick speichern","Guardar apodo","Enregistrer"),557,300,155);var remove=Btn(Lang.T("Ta bort","Remove","Entfernen","Quitar","Retirer"),724,300,157);
   saved=Add(new Label(),Lang.T("Ange ett nick eller välj en sparad favorit.","Enter a nickname or select a favorite.","Nick eingeben oder Favoriten wählen.","Escribe un apodo o elige un favorito.","Entrez un pseudo ou choisissez un favori."),557,347,329,46);saved.ForeColor=mint;
   save.Click+=delegate{
    string n=who.Text.Trim();if(!Chat.ValidNick(n)){saved.Text=Lang.T("Ange ett giltigt nick.","Enter a valid nickname.","Gültigen Nick eingeben.","Introduce un apodo válido.","Saisissez un pseudo valide.");return;}
    lock(owner.gate){if(!owner.favorites.ContainsKey(n))who.Items.Add(n);owner.favorites[n]=new[]{"Ping","Klocka","Tyst"}[tone.SelectedIndex];}
    owner.Save();saved.Text=owner.saveError?Lang.T("Kunde inte spara på disk.","Could not save to disk.","Speichern nicht möglich.","No se pudo guardar.","Sauvegarde impossible."):Lang.T("Sparat • ","Saved • ","Gespeichert • ","Guardado • ","Enregistré • ")+n+" / "+tone.Text;
   };
   remove.Click+=delegate{
    string n=who.Text.Trim();lock(owner.gate){if(!owner.favorites.Remove(n))return;}
    int i=who.FindStringExact(n);if(i>=0)who.Items.RemoveAt(i);who.Text="";owner.Save();saved.Text=owner.saveError?Lang.T("Kunde inte spara på disk.","Could not save to disk.","Speichern nicht möglich.","No se pudo guardar.","Sauvegarde impossible."):Lang.T("Favoriten borttagen.","Favorite removed.","Favorit entfernt.","Favorito eliminado.","Favori retiré.");
   };
   Add(new Label(),Lang.T("Favoritljud gäller på alla nätverk och går före standardljudet. Paus tystar alla PM. Nick är inte verifierade identiteter.","Favorite sounds apply across all networks and override the default. Mute silences all PMs. Nicknames are not verified identities.","Favoritentöne gelten netzwerkübergreifend und haben Vorrang. Stumm schaltet alle PMs stumm. Nicks sind nicht verifiziert.","Los sonidos de favoritos tienen prioridad en todas las redes. Silenciar afecta a todos los MP. Los apodos no se verifican.","Les sons des favoris sont prioritaires sur tous les réseaux. Le mode silencieux coupe tous les MP. Pseudos non vérifiés."),557,397,324,85).ForeColor=soft;
  }
  public void Contact(string n){nick.Text=n;RefreshState();if(chatButton.Enabled)OpenChat();}
  bool Eligible(){return Chat.ValidNick(nick.Text.Trim())&&server!=null&&!String.Equals(server.Nick,nick.Text.Trim(),StringComparison.OrdinalIgnoreCase);}

  public void Bind(IWindow w){
   source=w;SelectPage(0);server=null;string target="";
   try{if(w!=null)server=w.Server;var p=w as IPrivateWindow;if(p!=null)target=p.Nick;}catch(Exception){server=null;}
   nick.Text=target;RefreshState();
  }
  void RefreshState(){
   bool ready=false;
   try{
    bool online=server!=null&&server.IsConnected;
    ready=online&&server.IsUsingSsl;
    status.Text=!online?Lang.T("Frånkopplad","Disconnected","Getrennt","Desconectado","Déconnecté"):ready?Lang.T("TLS aktivt till servern","TLS active to server","TLS zum Server aktiv","TLS activo con el servidor","TLS actif vers le serveur"):Lang.T("Anslutningen saknar TLS","Connection has no TLS","Verbindung ohne TLS","Conexión sin TLS","Connexion sans TLS");
    context.Text=online?(String.IsNullOrEmpty(server.Network)?server.Host:server.Network)+"  ·  "+server.Nick+"  ·  Port "+server.Port:Lang.T("Statistik och notiser är tillgängliga även offline.","Statistics and notifications are available offline.","Statistik und Hinweise sind auch offline verfügbar.","Estadísticas y alertas disponibles sin conexión.","Statistiques et alertes disponibles hors ligne.");
   }catch(Exception){status.Text=Lang.T("Ingen aktiv anslutning","No active connection","Keine aktive Verbindung","Sin conexión activa","Aucune connexion active");context.Text=Lang.T("Kör /ess igen efter anslutning.","Run /ess again after connecting.","Nach dem Verbinden /ess erneut ausführen.","Usa /ess al conectarte.","Relancez /ess après connexion.");ready=false;}
   status.ForeColor=owner.black?Color.White:ready?(owner.light?Tone:mint):(owner.light?Color.Maroon:Color.FromArgb(255,195,118));
   var c=owner.FindChat(server,nick.Text.Trim());
   nick.Enabled=ready;
   chatButton.Text=c==null?Lang.T("Öppna testchatt","Open test chat","Testchat öffnen","Abrir chat de prueba","Ouvrir le test"):Lang.T("Visa chatt med ","Show chat with ","Chat anzeigen mit ","Mostrar chat con ","Voir la discussion avec ")+c.Peer;
   chatButton.Enabled=c!=null||(ready&&Eligible());
   info.Text=!ready?Lang.T("För testchatt krävs en TLS-anslutning. Kör /ess på ett anslutet nätverk.","Test chat requires TLS. Run /ess on a connected network.","TLS erforderlich. /ess im verbundenen Netzwerk ausführen.","Se requiere TLS. Usa /ess en una red conectada.","TLS requis. Tapez /ess sur un réseau connecté."):Lang.T("Båda behöver Essentials. Endast text i testchatten krypteras. Vanliga PM går fortfarande att läsa på servern.","Both users need Essentials. Only test chat text is encrypted. The server can still read ordinary PMs.","Beide brauchen Essentials. Nur der Testchat ist verschlüsselt. Normale PMs bleiben für den Server lesbar.","Ambos necesitan Essentials. Solo se cifra el chat de prueba. El servidor puede leer los MP normales.","Essentials requis des deux côtés. Seul le test est chiffré. Le serveur peut lire les MP ordinaires.");
   stats.Text=owner.count+Lang.T(" PM  ·  "," PMs  ·  "," PMs  ·  "," MP  ·  "," MP  ·  ")+owner.duplicates+Lang.T(" dubbletter inkl. kanaler  ·  Alla nätverk"," duplicates including channels  ·  All networks"," Duplikate inkl. Kanälen  ·  Alle Netzwerke"," duplicados con canales  ·  Todas las redes"," doublons avec salons  ·  Tous réseaux")+(owner.last==DateTime.MinValue?"":Lang.T("\r\nSenaste PM ","\r\nLast PM ","\r\nLetzte PM ","\r\nÚltimo MP ","\r\nDernier MP ")+owner.last.ToLocalTime().ToString("HH:mm:ss"));
   var left=(owner.quietUntil-DateTime.UtcNow).TotalMinutes;
   mute.Enabled=true;graph.Invalidate();if(owner.saveError)saved.Text=Lang.T("Inställningarna kunde inte sparas.","Could not save settings.","Einstellungen nicht gespeichert.","No se guardaron los ajustes.","Réglages non enregistrés.");mute.Text=left>0?Lang.T("Återuppta (","Resume (","Fortsetzen (","Reanudar (","Reprendre (")+Math.Ceiling(left)+" min)":Lang.T("Pausa 30 min","Mute for 30 min","30 Min. stumm","Silenciar 30 min","Couper 30 min");
  }
  internal void OpenChannel(){
   var ch=source as IChannel;
   string[] names;
   try{
    if(ch==null||!Room.Valid(ch.Name)||!ch.Server.IsUsingSsl||!ch.Server.IsConnected)throw new InvalidOperationException();
    names=Room.Names(ch);
   }catch{
    MessageBox.Show(this,Lang.T("Kör /essc i en TLS-ansluten #kanal med 2–6 personer. Namnet får innehålla A–Z, 0–9, punkt, bindestreck och understreck.","Use /essc in a TLS #channel with 2–6 people. Use letters A–Z, digits, dot, dash or underscore.","/essc in einem TLS-Kanal mit 2–6 Personen verwenden. Einfache Kanalnamen verwenden.","Usa /essc en un #canal TLS con 2–6 personas y nombre sencillo.","Utilisez /essc dans un #salon TLS avec 2 à 6 personnes et un nom simple."),"EC4");return;
   }
   var missing=new List<string>();
   foreach(var name in names)if(name!=ch.Server.Nick){
    var peer=owner.FindChat(ch.Server,name);if(peer==null||!peer.Active)missing.Add(name);
   }
   if(missing.Count==0){
    try{
     var r=owner.CreateRoom(ch);if(!r.Visible)r.Show();
     if(r.WindowState==FormWindowState.Minimized)r.WindowState=FormWindowState.Normal;r.Activate();return;
    }catch{MessageBox.Show(this,"EC4 · "+Lang.T("Kontrollera deltagarna och försök igen.","Check members and retry.","Teilnehmer prüfen.","Revisa los participantes.","Vérifiez les participants."));return;}
   }
   using(var f=new Form{Text="EC4   /   "+ch.Name,ClientSize=new Size(500,354),Font=Font,BackColor=BaseColor,ForeColor=ink,StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false}){
    var title=new Label{Text=Lang.T("Verifiering krävs","Verification needed","Prüfung erforderlich","Verificación necesaria","Vérification requise")+"   ·   "+missing.Count,Font=new Font(Font.FontFamily,15,FontStyle.Bold),AutoEllipsis=true};
    var note=new Label{Text=Lang.T("Öppna PM4 med var och en nedan. Alla måste verifiera varandra. Behåll PM4-fönstren och kör /essc igen.","Open PM4 with each person below. Everyone must verify each other. Keep PM4 open and run /essc again.","Alle müssen einander per PM4 prüfen. Fenster offen lassen und /essc wiederholen.","Verifica a todos por PM4. Deja las ventanas abiertas y vuelve a usar /essc.","Vérifiez chaque participant via PM4. Gardez les fenêtres ouvertes et relancez /essc.")};
    var box=new ListBox{BackColor=Tile,ForeColor=ink,IntegralHeight=false};
    foreach(var n in missing)box.Items.Add(n);box.SelectedIndex=0;
    var open=new Button{Text=Lang.T("Öppna PM4","Open PM4","PM4 öffnen","Abrir PM4","Ouvrir PM4"),BackColor=Tone,ForeColor=Color.White,DialogResult=DialogResult.OK,FlatStyle=FlatStyle.Flat};
    title.SetBounds(18,14,466,40);note.SetBounds(18,59,466,66);box.SetBounds(18,129,464,149);open.SetBounds(18,293,464,41);
    f.Controls.AddRange(new Control[]{title,note,box,open});f.AcceptButton=open;box.DoubleClick+=delegate{f.DialogResult=DialogResult.OK;};
    BlackFrame(f,owner.black);
    if(f.ShowDialog(this)==DialogResult.OK&&box.SelectedItem!=null&&source==ch)Contact((string)box.SelectedItem);
   }
  }

  void OpenChat(){
   RefreshState();if(!chatButton.Enabled)return;
   var c=owner.FindChat(server,nick.Text.Trim());
   if(c==null){if(!Eligible()||!server.IsConnected||!server.IsUsingSsl)return;
    try{c=new Chat(server,nick.Text.Trim());}catch{RefreshState();return;}c.Style(owner.black);lock(owner.gate)owner.chats.Add(c);
    c.FormClosed+=delegate{lock(owner.gate)owner.chats.Remove(c);};c.Show();
   }
   if(c.WindowState==FormWindowState.Minimized)c.WindowState=FormWindowState.Normal;c.Activate();RefreshState();
  }
 }
 string folder;
 bool black=true;bool gaming=true,showOnline=true,guard=true,flood,desktop,light,full,autoAway;
 string keywords="",accent="Hav";
 Timer pulse;
 NotifyIcon notice;
 DateTime lastPopup;
 int floods,links,mentions;
 readonly List<string> journal=new List<string>();
 readonly Dictionary<string,Queue<DateTime>> bursts=new Dictionary<string,Queue<DateTime>>();
 readonly Dictionary<IServer,Tuple<DateTime,string>> awaySet=new Dictionary<IServer,Tuple<DateTime,string>>();
 static string AwayText{get{return Lang.T("Inaktiv (Essentials)","Idle (Essentials)","Inaktiv (Essentials)","Inactivo (Essentials)","Inactif (Essentials)");}}
 [StructLayout(LayoutKind.Sequential)] struct IdleInfo { public uint Size,Time; }
 [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref IdleInfo i);
 [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
 [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out Rectangle r);
 static bool Fullscreen(){
  var h=GetForegroundWindow();Rectangle r;
  if(h==IntPtr.Zero||h==GetShellWindow()||!GetWindowRect(h,out r))return false;
  var b=Screen.FromHandle(h).Bounds;
  return r.X<=b.Left&&r.Y<=b.Top&&r.Width>=b.Right&&r.Height>=b.Bottom;
 }
 string repository="";
 bool checkDaily,checking;
 DateTime lastCheck;
 string updateStatus="";
 internal static bool ValidRepository(string value){
  return System.Text.RegularExpressions.Regex.IsMatch(value,@"\A[A-Za-z0-9][A-Za-z0-9-]{0,38}/[A-Za-z0-9][A-Za-z0-9_.-]{0,99}\z");
 }
 internal static Version LatestTag(string project,string path){
  var prefix="/"+project+"/releases/tag/";
  if(!path.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))return null;
  var tag=path.Substring(prefix.Length).TrimStart('v','V');
  Version version;
  if(!System.Text.RegularExpressions.Regex.IsMatch(tag,@"\A\d+\.\d+\.\d+\z")||!Version.TryParse(tag,out version))return null;
  return version;
 }
 internal async void CheckReleases(){
  if(checking||!ValidRepository(repository))return;
  string project=repository;checking=true;lastCheck=DateTime.UtcNow;
  updateStatus=Lang.T("Kontrollerar …","Checking …","Prüfung …","Comprobando …","Vérification …");
  try{
   var version=await System.Threading.Tasks.Task.Run(delegate{
    var req=(System.Net.HttpWebRequest)System.Net.WebRequest.Create("https://github.com/"+project+"/releases/latest");
    req.AllowAutoRedirect=false;req.Timeout=9000;req.ReadWriteTimeout=9000;req.UserAgent="Essentials-for-AdiIRC";req.Method="GET";
    using(var response=(System.Net.HttpWebResponse)req.GetResponse()){
     Uri uri;if(!Uri.TryCreate(req.RequestUri,response.Headers["Location"]??"",out uri)||uri.Scheme!="https"||uri.Host!="github.com")return null;
     return LatestTag(project,uri.AbsolutePath);
    }
   });
   if(project!=repository)return;
   if(version==null)throw new FormatException();
   updateStatus=(version>new Version(PluginVersion)?Lang.T("Ny version","New version","Neue Version","Nueva versión","Nouvelle version"):Lang.T("Senaste stabila","Latest stable","Letzte stabile Version","Última estable","Dernière stable"))+" • "+version;
   if(version>new Version(PluginVersion))Journal(updateStatus,false);
  }catch(Exception){updateStatus=Lang.T("Ingen stabil version hittades eller GitHub kunde inte nås.","No stable release found or GitHub unavailable.","Keine stabile Version oder GitHub nicht erreichbar.","Sin versión estable o GitHub no disponible.","Aucune version stable ou GitHub inaccessible.");}
  finally{checking=false;}
 }

 internal class Ref9{
  internal IServer Server;internal DateTime Connected,At;internal string Destination,From,Id;
 }
 readonly List<Ref9> recent9=new List<Ref9>();
 readonly HashSet<string> muted9=new HashSet<string>();
 readonly Dictionary<string,string> friends9=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
 bool Muted9(IServer s,string name){lock(gate)return muted9.Contains(PlaceId(s,name));}
 internal static bool ValidId9(string id){return id!=null&&System.Text.RegularExpressions.Regex.IsMatch(id,@"\A[a-zA-Z0-9_./+=-]{1,128}\z");}
 internal static string Tagged9(string target,string id,string body,bool reaction){
  if(!ValidId9(id)||String.IsNullOrEmpty(target)||!System.Text.RegularExpressions.Regex.IsMatch(target,@"\A[#&]?[a-zA-Z0-9_+.\[\]\\^{}~|-]{1,50}\z")||
   String.IsNullOrWhiteSpace(body)||Encoding.UTF8.GetByteCount(body)>240||body.StartsWith("/")||body.Contains("EP1.")||body.Contains("EG1.")||
   Array.Exists(body.ToCharArray(),Char.IsControl)||(reaction&&body!="👍"&&body!="❤️"&&body!="😂"))throw new ArgumentException();
  return "@+reply="+id+(reaction?";+draft/react="+body+" TAGMSG "+target:" PRIVMSG "+target+" :"+body);
 }
 void Capture9(IServer s,string dest,string from,string text,IDictionary<string,string> tags){
  try{
   string id;if(tags==null||!tags.TryGetValue("msgid",out id)||!ValidId9(id)||text.StartsWith("+EP")||text.StartsWith("+EK")||text.StartsWith("+EG"))return;
   var item=new Ref9{Server=s,Connected=s.ConnectedAt,Destination=dest,From=from,Id=id,At=DateTime.Now};
   lock(gate){recent9.Insert(0,item);if(recent9.Count>200)recent9.RemoveAt(200);}
  }catch{}
 }

 internal static byte[] Seal9(byte[] data,bool save){
  var salt=Encoding.UTF8.GetBytes("Essentials preferences 9");
  return save?ProtectedData.Protect(data,salt,DataProtectionScope.CurrentUser):ProtectedData.Unprotect(data,salt,DataProtectionScope.CurrentUser);
 }
 internal class Alarm9{
  internal string Title;internal DateTime Due;internal bool Done;
  public override string ToString(){return (Done?"✓  ":"")+Due.ToLocalTime().ToString("HH:mm")+"   "+Title;}
 }
 readonly List<Alarm9> alarms=new List<Alarm9>();
 void Alarms9(){
  foreach(var a in alarms)if(!a.Done&&DateTime.UtcNow>=a.Due){
   a.Done=true;Journal("⏰  "+a.Title,true);if(panel!=null&&!panel.IsDisposed)panel.List9();
  }
 }
 void Restore9(){
  var path=Path.Combine(folder,"restore.ess9");
  if(!File.Exists(path))return;
  if(new FileInfo(path).Length>2097152)throw new IOException();
  var bytes=Seal9(File.ReadAllBytes(path),false);
  using(var r=new StreamReader(new MemoryStream(bytes),Encoding.UTF8)){
   var lines=new List<string>();while(!r.EndOfStream)lines.Add(r.ReadLine());WriteSettings(lines.ToArray());
  }
  File.Delete(path);
 }

 void Service(){Alarms9();if(checkDaily&&ValidRepository(repository)&&(DateTime.UtcNow-lastCheck).TotalHours>=24)CheckReleases();
  try{
   full=gaming&&Fullscreen();
   if(!autoAway&&awaySet.Count==0)return;
   var i=new IdleInfo{Size=8};if(!GetLastInputInfo(ref i))return;
   bool idle=autoAway&&unchecked((uint)Environment.TickCount-i.Time)>=900000;
   foreach(IServer s in host.GetServers){
    if(!s.IsConnected){awaySet.Remove(s);continue;}
    Tuple<DateTime,string> at;
    if(awaySet.TryGetValue(s,out at)){
     if(s.ConnectedAt!=at.Item1||(s.Away&&s.AwayMessage!=at.Item2)){awaySet.Remove(s);continue;}
     if(!idle){if(s.Away&&s.AwayMessage==at.Item2)s.SendRaw("AWAY");awaySet.Remove(s);}
    }else if(idle&&!s.Away&&s.SendRaw("AWAY :"+AwayText))awaySet[s]=Tuple.Create(s.ConnectedAt,AwayText);
   }
  }catch(Exception){autoAway=false;}
 }
 void StartFeatures(){
  host.OnChannelPart+=Part4;host.OnChannelKick+=Kick4;host.OnChannelJoin+=Joined4;host.OnQuit+=Quit4;host.OnNick+=Nick4; pulse=new Timer();pulse.Interval=4000;pulse.Tick+=delegate{Service();};pulse.Start();
  host.OnNotifyUserOnline+=Online;host.OnNotifyUserOffline+=Offline;
  host.OnDisconnect+=Lost;host.OnConnectionLogonSuccess+=Connected;host.OnEditboxKeyDown+=KeyDown;
 }
 void EndFeatures(){
  host.OnChannelPart-=Part4;host.OnChannelKick-=Kick4;host.OnChannelJoin-=Joined4;host.OnQuit-=Quit4;host.OnNick-=Nick4; pulse.Dispose();autoAway=false;Service();
  host.OnNotifyUserOnline-=Online;host.OnNotifyUserOffline-=Offline;
  host.OnDisconnect-=Lost;host.OnConnectionLogonSuccess-=Connected;host.OnEditboxKeyDown-=KeyDown;
  if(notice!=null){notice.Visible=false;notice.Dispose();}
 }
 void Journal(string text,bool alert){
  lock(gate){journal.Insert(0,DateTime.Now.ToString("HH:mm:ss")+"   "+text);if(journal.Count>100)journal.RemoveAt(100);}
  var now=DateTime.UtcNow;
  if(!alert||full||now<quietUntil)return;
  if((now-lastSound).TotalSeconds>=5){lastSound=now;System.Media.SystemSounds.Asterisk.Play();}
  if(desktop&&(now-lastPopup).TotalSeconds>12){
   lastPopup=now;
   try{if(notice==null)notice=new NotifyIcon{Icon=SystemIcons.Information,Text="Essentials",Visible=true};
    notice.Visible=true;notice.ShowBalloonTip(3500,"Essentials for AdiIRC",text.StartsWith("⏰")?Lang.T("Påminnelse • /ess","Reminder • /ess","Erinnerung • /ess","Aviso • /ess","Rappel • /ess"):Lang.T("Ny bevakningsträff. Öppna /ess för detaljer.","New watchlist match. Open /ess for details.","Neuer Treffer. Details mit /ess.","Nueva coincidencia. Detalles en /ess.","Nouveau résultat. Détails avec /ess."),ToolTipIcon.Info);
   }catch(Exception){}
  }
 }
 void Presence(string nick,bool up){
  lock(gate){if(favorites.ContainsKey(nick))friends9[nick]=(up?"● ":"○ ")+DateTime.Now.ToString("HH:mm");}if(!showOnline)return;string t;lock(gate)if(!favorites.TryGetValue(nick,out t))return;
  Journal(nick+(up?Lang.T(" är online"," is online"," ist online"," está en línea"," est en ligne"):Lang.T(" är offline"," is offline"," ist offline"," está desconectado"," est hors ligne")),up&&t!="Tyst");
 }
 void Online(AdiIRCAPIv2.Arguments.Contextless.NotifyUserOnlineArgs a){if(a.User!=null)Presence(a.User.Nick,true);}
 void Offline(AdiIRCAPIv2.Arguments.Contextless.NotifyUserOfflineArgs a){if(a.User!=null)Presence(a.User.Nick,false);}
 void Connected(AdiIRCAPIv2.Arguments.Connection.ConnectionLogonSuccessArgs a){if(a.Server!=null)Journal(Lang.T("Ansluten • ","Connected • ","Verbunden • ","Conectado • ","Connecté • ")+a.Server.Network,false);}
 void Lost(AdiIRCAPIv2.Arguments.Connection.DisconnectArgs a){if(a.Server!=null){StopPeers(a.Server,null);awaySet.Remove(a.Server);Journal(Lang.T("Frånkopplad • ","Disconnected • ","Getrennt • ","Desconectado • ","Déconnecté • ")+a.Server.Network,false);}}
 internal static string Inspect(string link){
  Uri u;
  if(!Uri.TryCreate(link,UriKind.Absolute,out u)||(u.Scheme!="https"&&u.Scheme!="http"))return Lang.T("Ogiltig HTTP(S)-adress","Invalid HTTP(S) address","Ungültige HTTP(S)-Adresse","Dirección HTTP(S) no válida","Adresse HTTP(S) invalide");
  try{
   var reasons=new List<string>();string h=u.IdnHost.ToLowerInvariant();
   if(u.Scheme=="http")reasons.Add(Lang.T("HTTP utan TLS","HTTP without TLS","HTTP ohne TLS","HTTP sin TLS","HTTP sans TLS"));
   if(u.UserInfo.Length!=0)reasons.Add(Lang.T("användarinfo före värdnamnet","user information before the hostname","Benutzerinfo vor dem Hostnamen","usuario antes del dominio","identifiant avant le domaine"));
   if(h.Contains("xn--"))reasons.Add(Lang.T("internationaliserat domännamn","internationalized domain name","internationalisierter Domainname","dominio internacionalizado","nom de domaine internationalisé"));
   if(u.HostNameType==UriHostNameType.IPv4||u.HostNameType==UriHostNameType.IPv6)reasons.Add(Lang.T("IP-adress","IP address","IP-Adresse","dirección IP","adresse IP"));
   if(!u.IsDefaultPort)reasons.Add(Lang.T("ovanlig port","unusual port","ungewöhnlicher Port","puerto inusual","port inhabituel"));
   if(Array.IndexOf(new[]{"t.co","bit.ly","tinyurl.com","is.gd","cutt.ly","rb.gy","shorturl.at"},h.TrimEnd('.'))>=0)reasons.Add(Lang.T("kortlänk","short link","Kurzlink","enlace corto","lien raccourci"));
   if(System.Text.RegularExpressions.Regex.IsMatch(u.AbsolutePath,@"\.(exe|msi|cmd|bat|scr|ps1|vbs|lnk|hta|js)$",System.Text.RegularExpressions.RegexOptions.IgnoreCase))reasons.Add(Lang.T("körbar fil","executable file","ausführbare Datei","archivo ejecutable","fichier exécutable"));
   return h+"   •   "+(reasons.Count==0?Lang.T("Inga lokala varningssignaler. Säkerhet okänd.","No local warning signs. Safety unknown.","Keine lokalen Warnzeichen. Sicherheit unbekannt.","Sin alertas locales. Seguridad desconocida.","Aucun indice local. Sécurité inconnue."):String.Join(", ",reasons.ToArray()));
  }catch(Exception){return Lang.T("Ogiltig adress","Invalid address","Ungültige Adresse","Dirección no válida","Adresse invalide");}
 }
 internal bool Watch(string id,string where,string text,bool repeat){
  if(text.StartsWith("+EP1 ",StringComparison.Ordinal)||text.StartsWith("+EG1 ",StringComparison.Ordinal)||text.StartsWith("+EK4",StringComparison.Ordinal)||text.StartsWith("+EP4 ",StringComparison.Ordinal))return false;
  if(flood){
   var now=DateTime.UtcNow;bool stop=false,first=false;
   lock(gate){
    Queue<DateTime> q;
    if(bursts.Count>=1024)bursts.Clear();
    if(!bursts.TryGetValue(id,out q))bursts[id]=q=new Queue<DateTime>();
    while(q.Count>0&&(now-q.Peek()).TotalSeconds>8)q.Dequeue();
    first=q.Count==8;stop=q.Count>=8;if(q.Count>=10)q.Dequeue();q.Enqueue(now);
   }
   if(first)Journal(Lang.T("Många rader • ","High volume • ","Viele Zeilen • ","Muchas líneas • ","Nombreuses lignes • ")+where,false);
   if(stop){floods++;return true;}
  }
  if(repeat)return false;
  if(guard&&text.IndexOf("http",StringComparison.OrdinalIgnoreCase)>=0){
   foreach(System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(text,@"https?://[^\s<>]+",System.Text.RegularExpressions.RegexOptions.IgnoreCase)){
    string result=Inspect(m.Value.TrimEnd('.',',',')'));
    if(!result.Contains(Lang.T("•   Inga lokala","•   No local","•   Keine lokalen","•   Sin alertas","•   Aucun indice"))){links++;Journal(Lang.T("Länkvarning • ","Link warning • ","Linkwarnung • ","Aviso de enlace • ","Alerte de lien • ")+where+" • "+result,false);break;}
   }
  }
  foreach(string word in keywords.Split(',')){
   string key=word.Trim();if(key.Length>0&&text.IndexOf(key,StringComparison.OrdinalIgnoreCase)>=0){mentions++;Journal(Lang.T("Bevakning • ","Watchlist • ","Treffer • ","Coincidencia • ","Suivi • ")+where,true);break;}
  }
  return false;
 }
 void KeyDown(AdiIRCAPIv2.Arguments.WindowInteraction.EditboxKeyDownArgs a){
  var e=a.KeyEventArgs;if(e!=null&&e.Control&&e.Shift&&!e.Alt&&(e.KeyCode==Keys.H||e.KeyCode==Keys.J)){e.Handled=e.SuppressKeyPress=true;if(e.KeyCode==Keys.H)Privacy();else{ShowPanel(a.Window);panel.SelectPage(10);}return;}if(e!=null&&e.Control&&e.Shift&&!e.Alt&&e.KeyCode==Keys.F){e.Handled=e.SuppressKeyPress=true;ShowPanel(a.Window);panel.SelectPage(5);return;}if(e==null||!e.Control||!e.Shift||e.Alt||e.KeyCode!=Keys.V)return;
  e.SuppressKeyPress=true;e.Handled=true;
  try{ShowPanel(a.Window);panel.Paste();}catch(Exception){}
 }
 internal static string Flatten(string text){
  var clean=System.Text.RegularExpressions.Regex.Replace(text,@"[\s\p{Cc}]+"," ").Trim();
  if(clean.StartsWith("/")||clean.StartsWith("!"))clean="> "+clean;
  return clean;
 }
 void WriteSettings(string[] lines){
  string dest=Path.Combine(folder,"preferences.txt"),tmp=Path.Combine(folder,Guid.NewGuid().ToString("N")+".tmp");
  File.WriteAllLines(tmp,lines,Encoding.UTF8);
  if(File.Exists(dest)){
   string backup=Path.Combine(folder,"preferences.previous");
   File.Replace(tmp,dest,backup);
  }else File.Move(tmp,dest);
 }

 bool filter=true,pinned,saveError;
 readonly Dictionary<string,string> favorites=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
 readonly Dictionary<string,DateTime> recent=new Dictionary<string,DateTime>();
 readonly Dictionary<long,int> activity=new Dictionary<long,int>();
 readonly object gate=new object();
 Timer toolbar;
 bool buttonAdded;
 static long Minute(){return DateTime.UtcNow.Ticks/TimeSpan.TicksPerMinute;}
 void ReadOptions(){
  try{
   folder=Path.Combine(host.ConfigFolder,"Plugins","Essentials");
   Directory.CreateDirectory(folder);try{Restore9();}catch{saveError=true;}
   string file=Path.Combine(folder,"preferences.txt");
   if(!File.Exists(file))return;
   foreach(string line in File.ReadAllLines(file)){
    if(line.StartsWith("ui:"))nextLanguage=Lang.Index(line.Substring(3));if(line.StartsWith("updates:")&&ValidRepository(line.Substring(8)))repository=line.Substring(8);if(line=="daily")checkDaily=true;RestoreExtra(line);if(line=="sound")sound=true;
    if(line=="light")light=true;if(line=="theme:classic")black=false;if(line=="theme:black"){black=true;light=false;}
    if(line=="desktop")desktop=true;
    if(line=="no-game")gaming=false;
    if(line=="no-online")showOnline=false;
    if(line=="no-guard")guard=false;
    if(line=="flood")flood=true;
    if(line=="away15")autoAway=true;
    if(line=="accent:Blå"||line=="accent:Iris")accent=line.Substring(7);
    if(line.StartsWith("watch:")&&line.Length<=256)keywords=line.Substring(6);
    if(line=="no-filter")filter=false;
    if(line=="pinned")pinned=true;
    var pair=line.Split('=');
    if(pair.Length==2&&Chat.ValidNick(pair[0])&&(pair[1]=="Ping"||pair[1]=="Klocka"||pair[1]=="Tyst"))favorites[pair[0]]=pair[1];
   }
  }catch(Exception){saveError=true;}
  if(paletteBg>=0)black=false;if(black)light=false;
 }
 void Save(){
  try{
   var lines=new List<string>();
   lines.Add("ui:"+Lang.Codes[nextLanguage]);if(ValidRepository(repository))lines.Add("updates:"+repository);if(checkDaily)lines.Add("daily");StoreExtra(lines);if(light)lines.Add("light");lines.Add(black?"theme:black":"theme:classic");if(desktop)lines.Add("desktop");
   if(!gaming)lines.Add("no-game");if(!showOnline)lines.Add("no-online");if(!guard)lines.Add("no-guard");
   if(flood)lines.Add("flood");if(autoAway)lines.Add("away15");
   lines.Add("accent:"+accent);lines.Add("watch:"+keywords.Replace("\r"," ").Replace("\n"," "));
   if(sound)lines.Add("sound");if(!filter)lines.Add("no-filter");if(pinned)lines.Add("pinned");
   lock(gate)foreach(var p in favorites)lines.Add(p.Key+"="+p.Value);
   WriteSettings(lines.ToArray());saveError=false;
  }catch(Exception){saveError=true;}
 }
 void InstallButton(){
  try{
   var w=host.ActiveIWindow;if(w==null)return;
   var path=Path.Combine(folder,"essentials.png");
   if(!File.Exists(path)){
    using(var b=new Bitmap(24,24))using(var g=Graphics.FromImage(b)){
     g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
     g.FillEllipse(Brushes.Teal,0,0,23,23);
     using(var pen=new Pen(Color.White,2.4f)){
      g.DrawLines(pen,new Point[]{new Point(16,6),new Point(8,6),new Point(8,17),new Point(16,17)});
      g.DrawLine(pen,8,11,15,11);
     }
     b.Save(path,System.Drawing.Imaging.ImageFormat.Png);
    }
   }
   buttonAdded=w.ExecuteCommand("/toolbar -a EssPanel03 \"Essentials\" \""+path+"\" \"/ess\"");
   if(buttonAdded)toolbar.Stop();
  }catch(Exception){toolbar.Stop();}
 }
 void MenuEvent(AdiIRCAPIv2.Arguments.WindowInteraction.MenuEventArgs a){
  if(a.MenuItems==null||a.Window==null)return;
  var w=a.Window;
  bool list=a.MenuType==AdiIRCAPIv2.Enumerators.MenuType.Nicklist;
  if(!list&&a.MenuType!=AdiIRCAPIv2.Enumerators.MenuType.Private&&a.MenuType!=AdiIRCAPIv2.Enumerators.MenuType.Channel)return;
  string target=null;
  if(list){
   var n=w.Nicklist==null?null:w.Nicklist.SelectedNicks;
   target=n!=null&&n.Count==1?n[0]:a.Text;
   if(String.IsNullOrEmpty(target)||!Chat.ValidNick(target))target=null;
  }
  var item=new ToolStripMenuItem(target==null?"Essentials":Lang.T("Essentials · Testchatt med ","Essentials · Test chat with ","Essentials · Testchat mit ","Essentials · Chat de prueba con ","Essentials · Test avec ")+target);
  item.Click+=delegate{ShowPanel(w);if(target!=null)panel.Contact(target);};
  a.MenuItems.Add(item);
  if(target!=null){
   var card=new ToolStripMenuItem(Lang.T("Essentials · Kontaktkort för ","Essentials · Contact card for ","Essentials · Kontaktkarte für ","Essentials · Ficha de ","Essentials · Fiche de ")+target);card.Click+=delegate{ShowPanel(w);panel.ContactCard(target);};a.MenuItems.Add(card);
  }
 }
 internal bool Track(string source,string msg){
  var now=DateTime.UtcNow;long minute=Minute();
  string id;
  using(var h=SHA256.Create())id=Convert.ToBase64String(h.ComputeHash(Encoding.UTF8.GetBytes(source+"\n"+msg)));
  lock(gate){
   if(!activity.ContainsKey(minute)){
    foreach(long k in new List<long>(activity.Keys))if(k<minute-59)activity.Remove(k);
    activity[minute]=0;
   }
   activity[minute]++;
   if(recent.Count>=2048)recent.Clear();
   DateTime prev;bool repeat=recent.TryGetValue(id,out prev)&&(now-prev).TotalSeconds<15;
   recent[id]=now;if(repeat)duplicates++;return repeat;
  }
 }
 void ChannelMessage(AdiIRCAPIv2.Arguments.ChannelMessages.ChannelNormalMessageArgs a){
  if(a.User==null||a.Channel==null||a.Message==null)return;
  var s=a.Channel.Server;string name=a.Channel.Name,from=a.User.Nick,frame=a.Message;
  if(frame.StartsWith("+EC4 ",StringComparison.Ordinal)){
   if(frame.Length<=301&&from!=s.Nick)foreach(var room in Rooms())if(room.Server==s&&room.NameIRC==name)
    try{var r=room;r.BeginInvoke((Action)delegate{if(!r.IsDisposed)r.Receive(from,frame);});}catch(InvalidOperationException){}
   return;
  }
  Capture9(s,name,from,frame,a.MessageTags);Record(s,name,frame,false);bool repeat=Track(s.ConnectionId+"|"+name+"|"+from,frame);bool blocked=!Muted9(s,name)&&Watch(s.ConnectionId+"|"+name+"|"+from,name+" / "+from,frame,repeat);
  if(((filter&&repeat)||blocked)&&a.EatData==AdiIRCAPIv2.Enumerators.EatData.EatNone)a.EatData=AdiIRCAPIv2.Enumerators.EatData.EatText;

 }
 void Receive(PrivateNormalMessageArgs a){
  if(a.User==null||a.Message==null)return;
  if(a.Message.StartsWith("+EP4 ",StringComparison.Ordinal)||a.Message.StartsWith("+EK4I ",StringComparison.Ordinal)||a.Message.StartsWith("+EK4A ",StringComparison.Ordinal)){
   var c=FindChat(a.Server,a.User.Nick);string frame=a.Message;
   if(c!=null&&frame.Length<=301){
    try{c.BeginInvoke((Action)delegate{if(!c.IsDisposed)c.Incoming(frame);});}catch(InvalidOperationException){}
   }
   return;
  }

  count++;
  Capture9(a.Server,a.User.Nick,a.User.Nick,a.Message,a.MessageTags);Record(a.Server,a.User.Nick,a.Message,true);bool repeat=Track(a.Server.ConnectionId+"|PM|"+a.User.Nick,a.Message);bool blocked=!Muted9(a.Server,a.User.Nick)&&Watch(a.Server.ConnectionId+"|PM|"+a.User.Nick,a.User.Nick,a.Message,repeat);
  if(((filter&&repeat)||blocked)&&a.EatData==AdiIRCAPIv2.Enumerators.EatData.EatNone)a.EatData=AdiIRCAPIv2.Enumerators.EatData.EatText;
  var now=DateTime.UtcNow;
  string tone;lock(gate)favorites.TryGetValue(a.User.Nick,out tone);
  if(!Muted9(a.Server,a.User.Nick)&&(tone==null?sound:tone!="Tyst")&&!blocked&&!full&&!repeat&&now>=quietUntil&&(now-lastSound).TotalSeconds>=5){
   lastSound=now;(tone=="Klocka"?System.Media.SystemSounds.Exclamation:System.Media.SystemSounds.Asterisk).Play();
  }
  last=now;

 }
}
 internal class LocalMedia {
 static async System.Threading.Tasks.Task<T> Wait<T>(Windows.Foundation.IAsyncOperation<T> operation){for(int i=0;i<50;i++){if(operation.Status!=Windows.Foundation.AsyncStatus.Started)return operation.GetResults();await System.Threading.Tasks.Task.Delay(50);}throw new TimeoutException();} public static async System.Threading.Tasks.Task<string> Read(){
  var manager=await Wait(GlobalSystemMediaTransportControlsSessionManager.RequestAsync());
  foreach(var session in manager.GetSessions()){
   if(session.SourceAppUserModelId.IndexOf("spotify",StringComparison.OrdinalIgnoreCase)<0)continue;
   if(session.GetPlaybackInfo().PlaybackStatus!=GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)continue;
   var song=await Wait(session.TryGetMediaPropertiesAsync());
   if(song!=null&&!String.IsNullOrWhiteSpace(song.Title))return song.Artist+" — "+song.Title;
  }
  return null;
 }
}
 internal class ShadeButton:Button{
  protected override void OnPaint(PaintEventArgs e){
   if(Enabled||BackColor.GetBrightness()>0.3f){base.OnPaint(e);return;}
   e.Graphics.Clear(Color.FromArgb(15,15,15));
   e.Graphics.DrawRectangle(Pens.DimGray,0,0,Width-1,Height-1);
   TextRenderer.DrawText(e.Graphics,Text,Font,ClientRectangle,Color.DarkGray,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
  }
 }
 internal class ShadeBox:ComboBox{
  public ShadeBox(){DrawMode=DrawMode.OwnerDrawFixed;ItemHeight=20;FlatStyle=FlatStyle.Flat;}
  protected override void OnDrawItem(DrawItemEventArgs e){
   bool dark=BackColor.GetBrightness()<0.45f;
   var bg=dark?((e.State&DrawItemState.Selected)!=0?Color.FromArgb(57,57,57):Color.FromArgb(21,21,21)):Color.White;
   using(var b=new SolidBrush(bg))e.Graphics.FillRectangle(b,e.Bounds);
   var s=e.Index<0?Text:Items[e.Index].ToString();
   TextRenderer.DrawText(e.Graphics,s,Font,e.Bounds,dark?(Enabled?Color.White:Color.Silver):Color.Black,TextFormatFlags.Left|TextFormatFlags.VerticalCenter);
  }
  protected override void WndProc(ref Message m){
   base.WndProc(ref m);
   if(m.Msg!=15||BackColor.GetBrightness()>0.45f||Width<30||!IsHandleCreated)return;
   using(var g=Graphics.FromHwnd(Handle)){
    int w=SystemInformation.VerticalScrollBarWidth;int x=Width-w/2-2,y=Height/2;
    using(var b=new SolidBrush(Color.FromArgb(35,35,35)))g.FillRectangle(b,Width-w-2,0,w+2,Height);
    g.FillPolygon(Brushes.Silver,new[]{new Point(x-4,y-2),new Point(x+4,y-2),new Point(x,y+2)});
    g.DrawRectangle(Pens.DimGray,0,0,Width-1,Height-1);
   }
  }
 }

internal static class SessionLocation {internal static string Folder;}
internal sealed class Session : IDisposable {
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
 static extern IntPtr LoadLibraryExW(string file,IntPtr reserved,uint flags);
 [DllImport("kernel32.dll",CharSet=CharSet.Ansi,ExactSpelling=true)]
 static extern IntPtr GetProcAddress(IntPtr lib,string name);
 [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Init();
 [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Box([Out]byte[] dst,byte[] src,ulong len,byte[] nonce,byte[] key);
 static readonly Box seal,open;
 static Session(){
  string dir=Path.GetDirectoryName(typeof(Session).Assembly.Location)??AppDomain.CurrentDomain.BaseDirectory;string path=Path.Combine(SessionLocation.Folder??Path.Combine(dir,"Essentials"),"libsodium.dll");
  using(var f=File.OpenRead(path))using(var h=SHA256.Create()){
   if(BitConverter.ToString(h.ComputeHash(f)).Replace("-","")!="96D67B19CE1D28857FEFF5B58F59B817FFDCA723D95D7338B39B765510E06DE6") throw new InvalidDataException();
   IntPtr lib=LoadLibraryExW(path,IntPtr.Zero,0x900);
   if(lib==IntPtr.Zero || ((Init)Marshal.GetDelegateForFunctionPointer(GetProcAddress(lib,"sodium_init"),typeof(Init)))()<0)throw new InvalidOperationException();
   BindSign(lib);BindKx(lib);seal=(Box)Marshal.GetDelegateForFunctionPointer(GetProcAddress(lib,"crypto_secretbox_easy"),typeof(Box));
   open=(Box)Marshal.GetDelegateForFunctionPointer(GetProcAddress(lib,"crypto_secretbox_open_easy"),typeof(Box));
  }
 }
 [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Pair([Out]byte[] pk,[Out]byte[] sk);
 [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Derive([Out]byte[] rx,[Out]byte[] tx,byte[] pk,byte[] sk,byte[] peer);
 static Pair pair;
 static Derive client,server;
 static void BindKx(IntPtr lib){
  pair=(Pair)Marshal.GetDelegateForFunctionPointer(GetProcAddress(lib,"crypto_kx_keypair"),typeof(Pair));
  client=(Derive)Marshal.GetDelegateForFunctionPointer(GetProcAddress(lib,"crypto_kx_client_session_keys"),typeof(Derive));
  server=(Derive)Marshal.GetDelegateForFunctionPointer(GetProcAddress(lib,"crypto_kx_server_session_keys"),typeof(Derive));
 }
 internal sealed class Exchange:IDisposable {
  readonly byte[] pk=new byte[32],sk=new byte[32];
  bool done;
  public Exchange(){if(pair(pk,sk)!=0)throw new CryptographicException();}
  public string Public{get{return Convert.ToBase64String(pk);}}
  public Session Finish(string other,bool first,out string check){
   if(done)throw new InvalidOperationException();
   byte[] remote=Convert.FromBase64String(other);
   if(remote.Length!=32||other!=Convert.ToBase64String(remote)||other==Public)throw new FormatException();
   var s=new Session();
   try{
    if((first?client:server)(s.rx,s.tx,pk,sk,remote)!=0)throw new CryptographicException();
    using(var hash=SHA256.Create()){
     byte[] digest=hash.ComputeHash(Encoding.ASCII.GetBytes("Essentials PM4 "+(first?Public+other:other+Public)));
     check=BitConverter.ToString(digest,0,16).Replace("-","");
    }
    return s;
   }catch{s.Dispose();throw;}finally{Dispose();}
  }
  public void Dispose(){done=true;Array.Clear(sk,0,sk.Length);}
 }
 internal static Exchange Begin(){return new Exchange();}

 static byte[] RandomBytes(int n){var b=new byte[n];using(var r=RandomNumberGenerator.Create())r.GetBytes(b);return b;}
 readonly byte[] tx=new byte[32],rx=new byte[32];
 readonly HashSet<string> seen=new HashSet<string>();
 bool closed;
 Session(){}
 [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int SeedPair([Out]byte[] pk,[Out]byte[] sk,byte[] seed);
 [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int SignFn([Out]byte[] sig,IntPtr len,byte[] msg,ulong size,byte[] sk);
 [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int VerifyFn(byte[] sig,byte[] msg,ulong size,byte[] pk);
 static SeedPair signingPair;
 static SignFn sign;
 static VerifyFn verify;
 static void BindSign(IntPtr lib){
  signingPair=(SeedPair)Marshal.GetDelegateForFunctionPointer(GetProcAddress(lib,"crypto_sign_seed_keypair"),typeof(SeedPair));
  sign=(SignFn)Marshal.GetDelegateForFunctionPointer(GetProcAddress(lib,"crypto_sign_detached"),typeof(SignFn));
  verify=(VerifyFn)Marshal.GetDelegateForFunctionPointer(GetProcAddress(lib,"crypto_sign_verify_detached"),typeof(VerifyFn));
 }
 internal static string Digest(string input){
  using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(input)),0,16).Replace("-","");
 }
 static byte[] Protect(byte[] bytes,string context,bool write){
  var entropy=Encoding.UTF8.GetBytes("Essentials RC1 "+context);
  return write?ProtectedData.Protect(bytes,entropy,DataProtectionScope.CurrentUser):ProtectedData.Unprotect(bytes,entropy,DataProtectionScope.CurrentUser);
 }
 internal static string Location(string name){return Path.Combine(SessionLocation.Folder,name+".dpapi");}
 static void Store(string name,byte[] data){
  string file=Location(name),tmp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
  File.WriteAllBytes(tmp,Protect(data,name,true));
  if(File.Exists(file))File.Replace(tmp,file,null);else File.Move(tmp,file);
 }
 static byte[] Load(string name){
  var file=Location(name);
  if(new FileInfo(file).Length>4096)throw new InvalidDataException();
  var data=Protect(File.ReadAllBytes(file),name,false);
  if(data.Length!=32)throw new InvalidDataException();
  return data;
 }
 internal static string PinName(string network,string peer){return "contact-"+Digest(network.ToLowerInvariant()+"\n"+peer.ToLowerInvariant());}
 internal static int PinStatus(string name,string id){
  if(!File.Exists(Location(name)))return 0;
  return Convert.ToBase64String(Load(name))==id?1:2;
 }
 internal static void Remember(string name,string id,int previous){
  if(PinStatus(name,id)!=previous)throw new InvalidOperationException();
  if(previous!=1)Store(name,Convert.FromBase64String(id));
 }
 internal static string Proof(string network,string transcript,out string pub){
  string name="identity-"+Digest(network.ToLowerInvariant());
  byte[] seed=null,pk=new byte[32],sk=new byte[64],sig=new byte[64],msg=Encoding.ASCII.GetBytes("Essentials PM4 proof "+transcript);
  try{
   if(File.Exists(Location(name)))seed=Load(name);
   else{seed=RandomBytes(32);Store(name,seed);}
   if(signingPair(pk,sk,seed)!=0||sign(sig,IntPtr.Zero,msg,(ulong)msg.Length,sk)!=0)throw new CryptographicException();
   pub=Convert.ToBase64String(pk);return "P:"+pub+Convert.ToBase64String(sig);
  }finally{if(seed!=null)Array.Clear(seed,0,seed.Length);Array.Clear(sk,0,sk.Length);}
 }
 internal static string VerifyProof(string text,string transcript){
  if(text.Length!=134||!text.StartsWith("P:",StringComparison.Ordinal))throw new FormatException();
  byte[] pk=Convert.FromBase64String(text.Substring(2,44)),sig=Convert.FromBase64String(text.Substring(46)),msg=Encoding.ASCII.GetBytes("Essentials PM4 proof "+transcript);
  if(pk.Length!=32||sig.Length!=64||verify(sig,msg,(ulong)msg.Length,pk)!=0)throw new CryptographicException();
  return Convert.ToBase64String(pk);
 }

 public string Encode(string s){
  byte[] m=Encoding.UTF8.GetBytes(s);
  try{
   if(closed||m.Length<1||m.Length>182||Array.Exists(s.ToCharArray(),Char.IsControl))throw new ArgumentException();
   var n=RandomBytes(24);var c=new byte[m.Length+16];
   if(seal(c,m,(ulong)m.Length,n,tx)!=0)throw new CryptographicException();
   return "+EP4 "+Convert.ToBase64String(n)+Convert.ToBase64String(c);
  }finally{Array.Clear(m,0,m.Length);}
 }
 public string Decode(string frame){
  if(closed||frame==null||frame.Length>301||frame.Length<61||!frame.StartsWith("+EP4 ",StringComparison.Ordinal))return null;
  try{
   var n=Convert.FromBase64String(frame.Substring(5,32));var c=Convert.FromBase64String(frame.Substring(37));
   if(n.Length!=24||c.Length<17||c.Length>198)return null;
   string id=Convert.ToBase64String(n);
   if(seen.Contains(id)||seen.Count>=10000)return null;
   var m=new byte[c.Length-16];
   try{
    if(open(m,c,(ulong)c.Length,n,rx)!=0)return null;
    string s=new UTF8Encoding(false,true).GetString(m);
    if(Array.Exists(s.ToCharArray(),Char.IsControl))return null;
    seen.Add(id);return s;
   }finally{Array.Clear(m,0,m.Length);}
  }catch(FormatException){return null;}catch(DecoderFallbackException){return null;}
 }
 public void Dispose(){closed=true;Array.Clear(tx,0,32);Array.Clear(rx,0,32);seen.Clear();}
}

 internal static class Lang{
  internal static readonly string[] Codes={"sv","en","de","es","fr"};
  internal static readonly string[] Names={"Svenska","English","Deutsch","Español","Français"};
  internal static int Current;
  internal static int Index(string s){int i=Array.IndexOf(Codes,s);return i<0?1:i;}
  internal static string T(string sv,string en,string de,string es,string fr){
   switch(Current){case 0:return sv;case 2:return de;case 3:return es;case 4:return fr;default:return en;}
  }
 }


internal sealed class Delivery:IDisposable {
 sealed class Pieces {internal string[] Values;internal DateTime Started=DateTime.UtcNow;}
 readonly Dictionary<string,Pieces> parts=new Dictionary<string,Pieces>();
 readonly Queue<Func<bool>> pending=new Queue<Func<bool>>();
 readonly HashSet<Chat> waiting=new HashSet<Chat>();
 readonly Timer pulse=new Timer();
 readonly string scope,target;
 readonly Action<string,string> append;
 readonly Action<string> status;
 readonly Func<bool> live;
 readonly Chat[] peers;
 DateTime since;string id;int total;
 internal bool Busy{get{return waiting.Count!=0||pending.Count!=0;}}
 internal int Delivered;
 internal static string L(string sv,string en,string de,string es,string fr){return Lang.T(sv,en,de,es,fr);}
 internal Delivery(Chat[] list,string destination,string label,Func<bool> valid,Action<string,string> write,Action<string> note){
  scope=label;target=destination;append=write;status=note;live=valid;peers=list;
  foreach(var peer in peers)peer.Receipt+=Ack;
  pulse.Interval=1050;pulse.Tick+=delegate{try{Pump();}catch{Abort();}};pulse.Start();
 }
 internal static List<string> Split(string text,int limit){
  var utf=new UTF8Encoding(false,true);
  if(String.IsNullOrWhiteSpace(text)||utf.GetByteCount(text)>limit||Array.Exists(text.ToCharArray(),Char.IsControl))throw new ArgumentException();
  var result=new List<string>();int start=0,n=0;
  for(int i=0;i<text.Length;){
   int size=Char.IsHighSurrogate(text[i])?2:1,bytes=utf.GetByteCount(text.Substring(i,size));
   if(n+bytes>120){result.Add(text.Substring(start,i-start));start=i;n=0;}
   i+=size;n+=bytes;
  }
  result.Add(text.Substring(start));return result;
 }
 internal static string Token(){byte[] bytes=new byte[9];using(var r=RandomNumberGenerator.Create())r.GetBytes(bytes);return Convert.ToBase64String(bytes);}
 internal bool Send(string text){
  if(!live()||Busy)return false;
  var chunks=Split(text,scope=="-"?900:320);
  id=Token();total=peers.Length;since=DateTime.UtcNow;
  foreach(var p in peers){
   Chat dest=p;waiting.Add(p);
   for(int i=0;i<chunks.Count;i++){
    string packet="D:"+scope+":"+id+":"+i+":"+chunks.Count+":"+chunks[i];
    pending.Enqueue(delegate{return dest.Transmit(target,packet,scope!="-");});
   }
  }
  append(L("Du","You","Du","Tú","Vous"),text);
  status(L("Väntar på kvittens","Awaiting receipt","Warte auf Empfang","Esperando confirmación","En attente de réception")+" 0/"+total);
  Pump();return true;
 }
 void Pump(){
  if(!Busy)return;
  if(!live()||(DateTime.UtcNow-since).TotalSeconds>45||(pending.Count>0&&!pending.Dequeue()()))Abort();
 }
 void Abort(){pending.Clear();waiting.Clear();status(L("Leverans ej bekräftad. Kontrollera innan du skickar igen.","Delivery incomplete. Check before resending.","Empfang unbestätigt.","Entrega sin confirmar.","Livraison non confirmée."));}
 void Ack(Chat sender,string text){
  if(text!="A:"+scope+":"+id||!waiting.Remove(sender))return;
  if(waiting.Count==0)Delivered++;
  status(L("Mottaget av klienter","Received by clients","Von Clients empfangen","Clientes que recibieron","Clients ayant reçu")+" "+(total-waiting.Count)+"/"+total);
 }
 internal void Receive(Chat from,string payload){
  if(!live()||Array.IndexOf(peers,from)<0)return;
  string[] f=payload.Split(new[]{':'},6);int i,n;
  if(f.Length!=6||f[0]!="D"||f[1]!=scope||f[2].Length!=12||!System.Text.RegularExpressions.Regex.IsMatch(f[2],@"\A[A-Za-z0-9+/]{12}\z")||!int.TryParse(f[3],out i)||!int.TryParse(f[4],out n)||n<1||n>(scope=="-"?8:3)||i<0||i>=n||f[5].Length==0||Encoding.UTF8.GetByteCount(f[5])>120)return;
  string key=from.Peer+"|"+f[2];
  foreach(string old in new List<string>(parts.Keys))if((DateTime.UtcNow-parts[old].Started).TotalSeconds>45)parts.Remove(old);
  Pieces set;
  if(!parts.TryGetValue(key,out set)){if(parts.Count>=24)return;parts[key]=set=new Pieces{Values=new string[n]};}
  if(set.Values.Length!=n||set.Values[i]!=null)return;
  set.Values[i]=f[5];if(Array.IndexOf(set.Values,null)>=0)return;
  parts.Remove(key);string content=String.Concat(set.Values);
  if(Encoding.UTF8.GetByteCount(content)>(scope=="-"?900:320))return;
  append(from.Peer,content);from.Acknowledge("A:"+scope+":"+f[2]);
 }
 public void Dispose(){pulse.Dispose();foreach(var p in peers)p.Receipt-=Ack;parts.Clear();pending.Clear();waiting.Clear();}
}


internal sealed class Room:Form {
 internal readonly IChannel Channel;
 internal readonly IServer Server;
 internal readonly string NameIRC;
 readonly string roster,scope;
 readonly Chat[] peers;
 readonly Delivery delivery;
 readonly TextBox log=new TextBox(),draft=new TextBox();
 readonly Label status=new Label();
 readonly Button send=new Button();
 readonly Timer heartbeat=new Timer();
 volatile bool invalid;internal void InvalidateRoster(){invalid=true;}bool stopped;
 internal static bool Valid(string s){return s!=null&&System.Text.RegularExpressions.Regex.IsMatch(s,@"\A#[A-Za-z0-9._-]{1,48}\z");}
 internal static string[] Names(IChannel ch){
  var names=new List<string>();
  foreach(IChannelUser u in ch.Users){
   if(!Chat.ValidNick(u.Nick)||names.Contains(u.Nick))throw new InvalidOperationException();
   names.Add(u.Nick);
  }
  if(names.Count<2||names.Count>6||!names.Contains(ch.Server.Nick))throw new InvalidOperationException();
  names.Sort(StringComparer.Ordinal);return names.ToArray();
 }
 internal static string Scope(string channel,string members){return Session.Digest("EC4 "+channel+" "+members);}
 internal Room(IChannel ch,Chat[] participants){
  Channel=ch;Server=ch.Server;NameIRC=ch.Name;peers=participants;
  string[] names=Names(ch);
  roster=String.Join(" ",names);scope=Scope(NameIRC,roster);
  if(!Valid(NameIRC)||participants.Length!=names.Length-1||!ValidNow())throw new InvalidOperationException();
  foreach(string n in names)if(n!=Server.Nick&&Array.Find(peers,p=>p.Peer==n)==null)throw new InvalidOperationException();
  Text="Essentials  /  EC4   •   "+NameIRC+"   /   "+Server.Network;
  Font=new Font("Segoe UI",10);AutoScaleMode=AutoScaleMode.Dpi;BackColor=Color.Black;ForeColor=Color.White;
  ClientSize=new Size(650,480);MinimumSize=Size;
  var title=new Label{Text=Lang.T("Krypterad testkanal","Encrypted channel preview","Verschlüsselter Testkanal","Canal cifrado de prueba","Salon chiffré de test")+"   ·   "+NameIRC,ForeColor=Color.Aquamarine,Font=new Font("Segoe UI",14,FontStyle.Bold),UseMnemonic=false};
  var list=new TextBox{Text=String.Join("  ·  ",names),ReadOnly=true,Multiline=true,ScrollBars=ScrollBars.Vertical,BorderStyle=BorderStyle.None};
  title.SetBounds(18,13,610,33);list.SetBounds(18,51,610,59);
  log.SetBounds(18,116,614,239);log.Multiline=true;log.ReadOnly=true;log.ScrollBars=ScrollBars.Vertical;
  draft.SetBounds(18,371,465,32);draft.MaxLength=321;
  send.SetBounds(493,366,139,37);send.FlatStyle=FlatStyle.Flat;send.Text=Lang.T("Kryptera","Encrypt","Verschlüsseln","Cifrar","Chiffrer");
  status.SetBounds(18,418,614,54);status.UseMnemonic=false;
  status.Text=Lang.T("Endast detta fönster. Alla måste öppna EC4. Max 320 UTF-8-byte.","Only this window. Everyone must open EC4. Limit 320 UTF-8 bytes.","Nur hier. Alle müssen EC4 öffnen. 320 UTF-8-Bytes.","Todos deben abrir EC4. Máximo 320 bytes UTF-8.","Tous doivent ouvrir EC4. Limite de 320 octets UTF-8.");
  foreach(Control c in new Control[]{title,list,log,draft,send,status}){Controls.Add(c);if(c is TextBox){c.BackColor=Color.FromArgb(16,16,16);c.ForeColor=Color.White;}}
  log.Anchor=AnchorStyles.Left|AnchorStyles.Right|AnchorStyles.Top|AnchorStyles.Bottom;draft.Anchor=status.Anchor=AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right;send.Anchor=AnchorStyles.Bottom|AnchorStyles.Right;
  delivery=new Delivery(peers,NameIRC,scope,ValidNow,Append,t=>status.Text=t);
  send.Click+=delegate{SendText();};
  draft.KeyDown+=delegate(object o,KeyEventArgs e){if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;SendText();}};
  draft.TextChanged+=delegate{int n=Encoding.UTF8.GetByteCount(draft.Text);send.Enabled=!stopped&&n>0&&n<=320;Text="EC4 • "+NameIRC+" / "+Server.Network+"   "+n+"/320 B";};
  heartbeat.Interval=1000;heartbeat.Tick+=delegate{if(!ValidNow())Freeze();};heartbeat.Start();
  FormClosed+=delegate{stopped=true;heartbeat.Dispose();delivery.Dispose();log.Clear();draft.Clear();};
  Essentials.BlackFrame(this,true);
 }
 internal bool ValidNow(){
  try{
   if(stopped||invalid||!Server.IsConnected||!Server.IsUsingSsl||Channel.Name!=NameIRC||String.Join(" ",Names(Channel))!=roster)return false;
   foreach(Chat c in peers)if(!c.Active||c.Server!=Server)return false;
   return true;
  }catch{return false;}
 }
 internal void Freeze(){
  if(stopped)return;stopped=true;heartbeat.Stop();delivery.Dispose();draft.Enabled=send.Enabled=false;
  status.ForeColor=Color.Orange;status.Text=Lang.T("Stoppad • Deltagare eller session ändrad. Stäng och verifiera på nytt.","Stopped • Membership or session changed. Close and verify again.","Gestoppt. Schließen und neu prüfen.","Detenido. Cierra y verifica de nuevo.","Arrêt. Fermez et vérifiez de nouveau.");
 }
 void Append(string who,string text){if(log.TextLength>24000)log.Clear();log.AppendText(who+"   "+text+"\r\n");}
 void SendText(){
  if(!ValidNow()){Freeze();return;}
  try{
   foreach(var peer in peers)peer.Touch();
   if(delivery.Send(draft.Text))draft.Clear();else status.Text=Lang.T("Vänta på kvittens.","Awaiting receipt.","Warte auf Empfang.","Esperando confirmación.","En attente de réception.");
  }catch{status.Text="1–320 UTF-8 B";}
 }
 internal void Receive(string nick,string frame){
  if(!ValidNow()){Freeze();return;}
  var peer=Array.Find(peers,c=>c.Peer==nick);if(peer==null)return;
  string data=peer.ReadRoom(frame);if(data!=null)delivery.Receive(peer,data);
 }
}

internal sealed class Chat:Form {
 public readonly IServer Server;
 public readonly string Peer;
 readonly DateTime connected;
 Session session;
 TextBox key=new TextBox(),log=new TextBox(),draft=new TextBox();
 Button create=new ShadeButton(),join=new ShadeButton(),send=new ShadeButton();
 Label state=new Label();
 void Place(Control c,int y,int x,int width,int height,string text){
  c.SetBounds(x,y,width,height);c.Text=text;Controls.Add(c);
 }
 public Chat(IServer s,string nick){
  if(!ValidNick(nick)||!s.IsConnected||!s.IsUsingSsl)throw new InvalidOperationException();Server=s;Peer=nick;connected=s.ConnectedAt;ownNick=s.Nick;network=String.IsNullOrEmpty(s.Network)?s.Host:s.Network;
  Font=new Font("Segoe UI",10);AutoScaleMode=AutoScaleMode.Dpi;
  ClientSize=new Size(570,516);FormBorderStyle=FormBorderStyle.FixedDialog;MaximizeBox=false;
  Text="Essentials  •  "+nick+"  /  "+s.Network;
  BackColor=Color.FromArgb(240,245,249);
  Place(new Label(),14,16,540,48,"PM4  ·  "+nick+"  /  "+s.Network+"\r\n"+Lang.T("Endast testfönstret krypterar. Vanliga PM är i klartext.","Only this window encrypts. Normal PMs are plaintext.","Nur dieses Fenster verschlüsselt. Normale PMs sind Klartext.","Solo se cifra esta ventana. Los mensajes normales van en claro.","Seule cette fenêtre chiffre. Les MP ordinaires restent en clair."));
  Place(new Label(),66,16,540,26,"");

  Place(key,96,16,538,28,"");key.UseSystemPasswordChar=true;
  Place(create,130,16,244,34,"");Place(join,130,272,282,34,"");


  Place(state,175,16,538,44,Lang.T("Väntar på kod. Endast text som skickas här krypteras.","Waiting for a code. Only text sent here is encrypted.","Warte auf Code. Nur hier gesendeter Text wird verschlüsselt.","Esperando código. Solo el texto enviado aquí se cifra.","En attente du code. Seul le texte envoyé ici est chiffré."));
  log.Multiline=true;log.ReadOnly=true;log.ScrollBars=ScrollBars.Vertical;log.BackColor=Color.White;
  Place(log,220,16,538,190,"");
  Place(draft,426,16,426,30,"");Place(send,422,451,103,34,Lang.T("Kryptera","Encrypt","Verschlüsseln","Cifrar","Chiffrer"));send.Enabled=draft.Enabled=false;
  Place(new Label(),467,16,540,44,"");
  SetupPm();create.Click+=delegate{Handshake(true);};join.Click+=delegate{Handshake(false);};

  delivery=new Delivery(new[]{this},Peer,"-",Live,Append,t=>state.Text=t);FormClosed+=delegate{delivery.Dispose();};  send.Click+=delegate{SendText();};
  draft.KeyDown+=delegate(object o,KeyEventArgs e){if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;SendText();}};
  FormClosed+=delegate{if(session!=null)session.Dispose();key.Clear();draft.Clear();log.Clear();};
 }
 public void Style(bool black){
  BackColor=black?Color.Black:Color.FromArgb(240,245,249);
  foreach(Control c in Controls){
   c.ForeColor=black?Color.White:Color.Black;
   if(c is TextBox)c.BackColor=black?Color.Black:Color.White;
   if(c is Button){var b=(Button)c;b.FlatStyle=FlatStyle.Flat;b.BackColor=black?Color.FromArgb(26,26,26):Color.White;b.FlatAppearance.BorderColor=Color.DimGray;}
  }
  Essentials.BlackFrame(this,black);
 }
 Session.Exchange exchange;
 string offer,check;
 bool verified,failed9,localReady,remoteReady;
 void TryReady(){
  verified=localReady&&remoteReady&&!failed9;
  if(verified){try{Session.Remember(pin,remote,pinState);}catch{Fail();return;}state.ForeColor=BackColor==Color.Black?Color.White:Color.Black;}draft.Enabled=verified;
  if(verified){activity=DateTime.UtcNow;draft.Focus();state.Text=Lang.T("Båda bekräftade • krypterad testchatt","Both confirmed • encrypted test chat","Beide bestätigt • verschlüsselter Testchat","Ambos confirmaron • chat de prueba cifrado","Confirmation mutuelle • test chiffré");}
  else if(localReady)state.Text=Lang.T("Väntar på kontaktens bekräftelse.","Waiting for peer confirmation.","Bestätigung der Gegenstelle ausstehend.","Esperando confirmación del contacto.","En attente de confirmation du contact.");
 }
 DateTime activity=DateTime.UtcNow;
 Timer expiry=new Timer();

 volatile bool cancelled;internal void CancelPeer(){cancelled=true;} bool Connected(){return !cancelled&&Server.IsConnected&&Server.IsUsingSsl&&Server.ConnectedAt==connected&&Server.Nick==ownNick;}
 void SetupPm(){
  key.Font=new Font("Consolas",11,FontStyle.Bold);draft.MaxLength=901;
  key.ReadOnly=true;key.UseSystemPasswordChar=false;key.ShortcutsEnabled=false;
  create.Width=244;join.Left=272;join.Width=282;
  create.Text=Lang.T("Bjud in","Invite","Einladen","Invitar","Inviter");join.Text=Lang.T("Godkänn inbjudan","Accept invitation","Einladung annehmen","Aceptar invitación","Accepter l’invitation");join.Enabled=false;
  foreach(Control c in Controls){
   if(c.Top==66)c.Text=Lang.T("Båda öppnar detta fönster först. En av er trycker på Bjud in.","Both open this window first. One of you clicks Invite.","Beide öffnen das Fenster. Eine Person lädt ein.","Abrid esta ventana antes de invitar. Solo uno invita.","Ouvrez tous deux la fenêtre avant d’envoyer une invitation.");
   if(c.Top==467)c.Text=Lang.T("Endast testdata. Nytt fingeravtryck varje gång. 5 min att ansluta, sedan 15 min utan aktivitet. Max 900 UTF-8-byte.","Test data only. Fresh fingerprint each time. 5 min to pair, then 15 min idle timeout. Limit 900 UTF-8 bytes.","Nur Testdaten. Neuer Fingerabdruck pro Sitzung. 5 Min. zum Koppeln, 15 Min. Leerlauf. 900 UTF-8-Bytes.","Solo pruebas. Huella nueva en cada sesión. 5 min para enlazar y 15 min de inactividad. 900 bytes UTF-8.","Test uniquement. Nouvelle empreinte par session. 5 min pour confirmer, 15 min d’inactivité. 900 octets UTF-8.");
  }
  state.Text=Lang.T("Testläge · Identitet sparas på detta Windows-konto. Jämför koden varje gång.","Preview · Identity saved for this Windows account. Check every time.","Vorschau · Identität im Windows-Konto gespeichert. Jedes Mal prüfen.","Prueba · Identidad guardada en Windows. Comprueba siempre.","Test · Identité enregistrée sous Windows. Vérifiez chaque fois.");
  draft.TextChanged+=delegate{if((DateTime.UtcNow-activity).TotalMinutes>=15){Fail();return;}activity=DateTime.UtcNow;send.Enabled=verified&&Encoding.UTF8.GetByteCount(draft.Text)<=900&&draft.Text.Trim().Length>0;Text="Essentials PM4 • "+Peer+" / "+Server.Network+"   "+Encoding.UTF8.GetByteCount(draft.Text)+"/900 B";};
  expiry.Interval=3000;expiry.Tick+=delegate{try{if(!Connected()||(DateTime.UtcNow-activity).TotalMinutes>=(verified?15:5))Close();}catch{Close();}};expiry.Start();
  FormClosed+=delegate{expiry.Dispose();if(exchange!=null)exchange.Dispose();};
 }
 string transcript,personal,remote,pin,network,ownNick;
 bool initiator;
 int pinState;
 Delivery delivery;
 internal event Action<Chat,string> Receipt;
 DateTime lastAck=DateTime.MinValue;
 internal bool Active{get{return !IsDisposed&&!failed9&&Live();}}
 internal bool Transmit(string dest,string payload,bool room){
  try{
   if(!Active||(!room&&dest!=Peer)||(room&&!Room.Valid(dest)))return false;
   string frame=session.Encode(payload);
   return Server.SendRaw("PRIVMSG "+dest+" :"+(room?"+EC4 "+frame.Substring(5):frame));
  }catch{return false;}
 }
 internal string ReadRoom(string frame){
  if(!Active||!frame.StartsWith("+EC4 ",StringComparison.Ordinal))return null;
  return session.Decode("+EP4 "+frame.Substring(5));
 }
 internal void Acknowledge(string text){
  if((DateTime.UtcNow-lastAck).TotalMilliseconds<400)return;
  lastAck=DateTime.UtcNow;Transmit(Peer,text,false);
 }
 internal void Touch(){if(Active)activity=DateTime.UtcNow;}
 void Proof(){
  var text=Session.Proof(network,(initiator?"I:":"R:")+transcript,out personal);
  if(!Server.SendRaw("PRIVMSG "+Peer+" :"+session.Encode(text)))throw new InvalidOperationException();
 }
 void Identify(string proof){
  if(remote!=null||personal==null)return;
  remote=Session.VerifyProof(proof,(initiator?"R:":"I:")+transcript);
  if(remote==personal)throw new InvalidOperationException();
  check=Session.Digest("PM4 verify "+transcript+" "+(initiator?personal+remote:remote+personal));
  pin=Session.PinName(network,Peer);pinState=Session.PinStatus(pin,remote);
  key.Text=System.Text.RegularExpressions.Regex.Replace(check,"(.{4})(?!$)","$1 ");
  if(pinState==2){
   state.ForeColor=Color.OrangeRed;
   state.Text=Lang.T("VARNING • Identiteten har ändrats. Kontakta personen separat. Jämför hela koden innan byte.","WARNING • Identity changed. Call independently and compare the entire code before replacing.","Warnung: Identität geändert. Alle Gruppen telefonisch prüfen.","Identidad cambiada. Comprueba los grupos por teléfono.","Identité modifiée. Vérifiez tous les groupes par téléphone.");
  }else{
   state.Text=(pinState==0?Lang.T("Ny identitet","New identity","Neue Identität","Identidad nueva","Nouvelle identité"):Lang.T("Känd identitet","Known identity","Bekannte Identität","Identidad conocida","Identité connue"))+" · "+Lang.T("Jämför alla åtta grupper per telefon.","Compare all eight groups by phone.","Alle acht Gruppen telefonisch vergleichen.","Compara los ocho grupos por teléfono.","Comparez les huit groupes par téléphone.");
  }
  join.Enabled=true;join.Text=Lang.T("Hela koden stämmer","Entire code matches","Code stimmt überein","El código coincide","Le code correspond");
 }
 void ConfirmKeys(string peer,bool first){
  initiator=first;session=exchange.Finish(peer,first,out transcript);
  create.Enabled=join.Enabled=false;
  state.Text=Lang.T("Verifierar signatur…","Verifying signature…","Prüfe Signatur…","Verificando firma…","Vérification de la signature…");
  if(first)Proof();
 }
 void HandlePayload(string msg){
  if(msg.StartsWith("P:",StringComparison.Ordinal)){try{Identify(msg);}catch{Fail();}return;}
  if(check==null)return;
  if(msg=="C:"+check&&!remoteReady){remoteReady=true;TryReady();return;}
  if(!verified)return;
  if(msg.StartsWith("A:",StringComparison.Ordinal)){if(Receipt!=null)Receipt(this,msg);return;}
  if(msg.StartsWith("D:",StringComparison.Ordinal))delivery.Receive(this,msg);
 }
 void SendText(){
  if(!Active||!ValidNick(Peer))return;
  try{
   if(delivery.Send(draft.Text))draft.Clear();
   else state.Text=Lang.T("Vänta på kvittens.","Wait for receipt.","Empfang abwarten.","Espera la confirmación.","Attendez la confirmation.");
  }catch{state.Text=Lang.T("Ange 1–900 UTF-8-byte utan kontrolltecken.","Enter 1–900 UTF-8 bytes without control characters.","1–900 UTF-8-Bytes ohne Steuerzeichen.","1–900 bytes UTF-8 sin controles.","1–900 octets UTF-8 sans caractères de contrôle.");}
 }

 void Handshake(bool first){
  if(failed9)return;if(!Connected()||(DateTime.UtcNow-activity).TotalMinutes>=5){Close();return;}
  activity=DateTime.UtcNow;
  try{
   if(session!=null){
    if(first||localReady||check==null)return;
    if(pinState==2&&MessageBox.Show(this,Lang.T("Ersätt tidigare identitet? Gör detta endast om alla åtta grupper har verifierats per telefon.","Replace the previous identity only if all eight groups were verified by phone. Continue?","Alte Identität ersetzen? Nur nach telefonischer Prüfung.","¿Sustituir identidad? Solo tras verificar por teléfono.","Remplacer l’identité ? Uniquement après vérification par téléphone."),"PM4",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
    join.Enabled=false;
    if(!Server.SendRaw("PRIVMSG "+Peer+" :"+session.Encode("C:"+check)))throw new InvalidOperationException();
    localReady=true;TryReady();return;


   }
   if(exchange!=null||(!first&&offer==null))return;
   exchange=Session.Begin();create.Enabled=join.Enabled=false;
   string pub=exchange.Public;
   if(!first)ConfirmKeys(offer,false);
   if(!Server.SendRaw("PRIVMSG "+Peer+" :"+(first?"+EK4I ":"+EK4A ")+pub))throw new InvalidOperationException();
   if(!first)Proof();   if(first)state.Text=Lang.T("Inbjudan skickad. Väntar på svar.","Invitation sent. Waiting for reply.","Einladung gesendet. Warten auf Antwort.","Invitación enviada. Esperando respuesta.","Invitation envoyée. En attente de réponse.");
  }catch{Fail();}
 }
 void Fail(){failed9=true;
  if(exchange!=null)exchange.Dispose();if(session!=null)session.Dispose();
  verified=false;draft.Enabled=send.Enabled=create.Enabled=join.Enabled=false;key.Clear();
  state.Text=Lang.T("Kunde inte koppla ihop. Stäng och försök igen på båda sidor.","Pairing failed. Both parties must close and retry.","Kopplung fehlgeschlagen. Beide schließen und erneut versuchen.","Error al enlazar. Cerrad ambos y volved a intentarlo.","Échec de la liaison. Fermez tous deux et réessayez.");
 }
 internal void Incoming(string frame){
  if(failed9||!Connected()||(DateTime.UtcNow-activity).TotalMinutes>=(verified?15:5))return;
  if(frame.StartsWith("+EP4 ",StringComparison.Ordinal)){
   if(session==null)return;
   string msg=session.Decode(frame);
   if(msg==null){state.Text=Lang.T("Ogiltigt eller upprepat meddelande avvisat.","Rejected invalid or repeated message.","Ungültige oder wiederholte Nachricht abgelehnt.","Mensaje no válido o repetido rechazado.","Message incorrect ou déjà reçu rejeté.");return;}
   HandlePayload(msg);return;


  }

  if(frame.Length!=50||session!=null)return;
  if(frame.StartsWith("+EK4I ",StringComparison.Ordinal)&&offer==null){
   if(exchange!=null){Fail();return;}
   offer=frame.Substring(6);create.Enabled=false;join.Enabled=true;
   state.Text=Lang.T("Inbjudan mottagen. Godkänn endast om du väntar på den.","Invitation received. Accept only if expected.","Einladung erhalten. Nur annehmen, wenn erwartet.","Invitación recibida. Acepta solo si la esperabas.","Invitation reçue. Acceptez uniquement si elle était prévue.");
  }else if(frame.StartsWith("+EK4A ",StringComparison.Ordinal)&&exchange!=null&&offer==null){
   try{ConfirmKeys(frame.Substring(6),true);}catch{Fail();}
  }
 }

  void Append(string who,string msg){
   if(log.TextLength>24000)log.Clear();
   log.AppendText(who+"   "+msg+"\r\n");
  }
  bool Live(){return verified&&session!=null&&Connected()&&(DateTime.UtcNow-activity).TotalMinutes<15;}

 internal static bool ValidNick(string Peer){return System.Text.RegularExpressions.Regex.IsMatch(Peer,@"\A[A-Za-z_\[\]\\`^{}|~][A-Za-z0-9_\[\]\\`^{}|~-]{0,39}\z");}

}
}


