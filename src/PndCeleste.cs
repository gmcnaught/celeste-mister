// PndCeleste: Pinedra's agent for playing Celeste (mono --agent=PKG/PndCeleste.exe Celeste.exe, in the game's folder). Once
// the game's loader runs it loads CelestePatches.dll, beside this file (PortMaster's patches and Pinedra's faster drawing; their options
// are in the game's menu): their long part on this thread, the rest on the game's, and removes the overlay's full-size buffer, so the game draws its overlay straight to the screen
// (HiresRenderer.DrawToBuffer), on the game's own thread too, in place of one update of the scene
using System; using System.Reflection; using System.Threading; using Monocle;
static class PndCeleste {
  static void Log(string s){ Console.Error.WriteLine("PndCeleste: "+s); }
  static void OnGame(Action a){ var done=new ManualResetEvent(false); Exception err=null;
    Engine.OverloadGameLoop=()=>{ Engine.OverloadGameLoop=null; try{ a(); }catch(Exception e){ err=e; } done.Set(); };
    if(!done.WaitOne(60000)) throw new Exception("the game's thread did not answer"); if(err!=null) throw err; }
  // The game's Main returned while this thread still worked: an error at its start, which the game has written itself. Mono
  // aborts this thread then, wherever it is, so what it was doing (Harmony's first use, most of the time) is not the error
  static bool Ended(Exception e){ if(Environment.HasShutdownStarted) return true;
    for(;e!=null;e=e.InnerException) if(e is ThreadAbortException) return true; return false; }
  static bool IsLoader(){ try{ return Engine.Instance!=null&&Engine.Scene is Celeste.GameLoader; }catch(Exception){ return false; } }
  static void Start(){ try{
    while(Assembly.GetEntryAssembly()==null) Thread.Sleep(20);
    try{ Textures.Install(); Loading.Install(); }catch(Exception e) when(!Ended(e)){ Log("loading as the game does it: "+e); }
    // Harmony's first use while the game's thread starts the game on the first CPU
    MethodInfo main=null,prepare=null;
    if(Environment.GetEnvironmentVariable("CEL_PATCH")!="0"){ Loading.On(2);
      var patches=Assembly.LoadFrom(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(typeof(PndCeleste).Assembly.Location),"CelestePatches.dll")).GetType("CelestePatches");
      main=patches.GetMethod("Main"); prepare=patches.GetMethod("Prepare"); patches.GetMethod("First").Invoke(null,null); Loading.On(3); }
    // Engine.Scene reads Engine.Instance, which the game creates after this starts
    for(int i=0;!IsLoader();i++){ if(i>15000){ Log("no GameLoader after 300 s"); return; } Thread.Sleep(20); }
    if(main!=null){ prepare.Invoke(null,null); Loading.Ready.Set(); Log("CelestePatches ready"); OnGame(()=>main.Invoke(null,null)); Log("CelestePatches loaded"); }
    if(Environment.GetEnvironmentVariable("CEL_HUDBUF")!="1"){
      OnGame(()=>{ var b=Celeste.Celeste.HudTarget; Celeste.Celeste.HudTarget=null; if(b!=null) b.Dispose(); }); Log("overlay buffer removed"); }
    for(int i=0;i<4;i++){ var c=Microsoft.Xna.Framework.Input.GamePad.GetCapabilities((Microsoft.Xna.Framework.PlayerIndex)i);
      if(c.IsConnected) Log("gamepad "+(i+1)+": "+Microsoft.Xna.Framework.Input.GamePad.GetGUIDEXT((Microsoft.Xna.Framework.PlayerIndex)i)); }
    // the rest of the intro: the menus' textures in its pictures' spare time
    Textures.Warm(true); while(IsLoader()) Thread.Sleep(50); Textures.Warm(false);
  }catch(Exception e){ Log(Ended(e)?"the game ended during its start; its error, if it had one, is above and in home/Celeste/errorLog.txt":e.ToString()); } finally{ Loading.Ready.Set(); } }
  // The console's writers before there is a second thread: with both threads making Mono's TextWriter at once, the game's could
  // be left without its newline, and the first line written ended the game (NullReferenceException in StreamWriter.WriteSpan)
  static void Main(string[] args){ Console.Out.Flush(); Console.Error.Flush(); var t=new Thread(Start); t.IsBackground=true; t.Start(); } }
