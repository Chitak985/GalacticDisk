// Test-only KSP API substitutes. The production DLL is built against the actual KSP assemblies.
using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

public class KSPAddon : Attribute
{
    public enum Startup { Instantly, SpaceCentre, MainMenu }
    public KSPAddon(Startup startup, bool once) { }
}
public enum GameScenes { LOADING, MAINMENU, SPACECENTER, FLIGHT, TRACKSTATION }
public static class HighLogic { public static GameScenes LoadedScene = GameScenes.SPACECENTER; }
public class MainMenuEnvLogic : MonoBehaviour { public Camera landscapeCamera; }
public class GalaxyCubeControl : MonoBehaviour { }
public class GalaxyCameraControl : MonoBehaviour { }
public static class KSPUtil { public static string ApplicationRootPath {get;set;} }
public class Planetarium { public static Planetarium fetch = new Planetarium(); public static double time; public static Quaternion Rotation = Quaternion.identity; public static double GetUniversalTime() { return time; } }
public class Orbit { public Vector3 normal = Vector3.forward; public Vector3 GetOrbitNormal() { return normal; } }
public class CelestialBody : MonoBehaviour
{
    public GameObject scaledBody; public Orbit orbit = new Orbit();
    public bool atmosphere, isStar; public double Radius, atmosphereDepth;
    public Vector3d position;
}
public struct Vector3d
{
    public double x, y, z;
    public Vector3d(double x, double y, double z) { this.x = x; this.y = y; this.z = z; }
    public double sqrMagnitude { get { return x*x+y*y+z*z; } }
    public double magnitude { get { return Math.Sqrt(sqrMagnitude); } }
    public static implicit operator Vector3d(Vector3 v) { return new Vector3d(v.x,v.y,v.z); }
    public static Vector3d operator -(Vector3d a, Vector3d b) { return new Vector3d(a.x-b.x,a.y-b.y,a.z-b.z); }
    public static double Dot(Vector3d a, Vector3d b) { return a.x*b.x+a.y*b.y+a.z*b.z; }
}
public static class ScaledSpace
{
    public static Vector3d ScaledToLocalSpace(Vector3d v) { return new Vector3d(v.x*6000,v.y*6000,v.z*6000); }
}
public class FlightCamera : MonoBehaviour { public static FlightCamera fetch; public Camera mainCamera; }
public static class MapView { public static bool MapIsEnabled; }
public class Sun : MonoBehaviour { public static Sun Instance; public CelestialBody sun; }
public static class FlightGlobals
{
    public static List<CelestialBody> Bodies = new List<CelestialBody>();
    public static CelestialBody GetBodyByName(string name) { return Bodies.Find(body => body.name == name); }
}
public class ConfigNode
{
    public string name;
    public sealed class Value { public string name,value; }
    public readonly List<Value> values=new List<Value>();
    private readonly Dictionary<string, string> storedValues = new Dictionary<string, string>();
    private readonly List<ConfigNode> nodes = new List<ConfigNode>();
    public ConfigNode(string name = "") { this.name = name; }
    public void AddValue(string key, object value) { string raw=Convert.ToString(value,CultureInfo.InvariantCulture);storedValues[key]=raw;values.Add(new Value{name=key,value=raw}); }
    public bool HasValue(string key) { return storedValues.ContainsKey(key); }
    public string GetValue(string key) { string value; return storedValues.TryGetValue(key, out value) ? value : null; }
    public ConfigNode GetNode(string key) { return nodes.Find(node => node.name == key); }
    public ConfigNode[] GetNodes(string key) { return nodes.FindAll(node => node.name == key).ToArray(); }
    public ConfigNode[] GetNodes() { return nodes.ToArray(); }
    public void AddNode(ConfigNode node) { nodes.Add(node); }
    public void RemoveNodes(string key) { nodes.RemoveAll(node=>node.name==key); }
    public void RemoveValue(string key) { storedValues.Remove(key);values.RemoveAll(v=>v.name==key); }
    public override string ToString()
    {
        var text=new System.Text.StringBuilder();if(name.Length>0)text.Append(name).Append("\n{\n");
        foreach(var entry in values)text.Append("    ").Append(entry.name).Append(" = ").Append(entry.value).Append('\n');
        foreach(var node in nodes)text.Append(node.ToString());if(name.Length>0)text.Append("}\n");return text.ToString();
    }
    public static ConfigNode Parse(string text)
    {
        var root = new ConfigNode();
        var stack = new Stack<ConfigNode>(); stack.Push(root);
        string pending = "";
        foreach (string original in text.Split('\n'))
        {
            string line = original.Split(new[] { "//" }, StringSplitOptions.None)[0].Trim();
            if (line.Length == 0) continue;
            if (line == "{") { var child = new ConfigNode(pending); stack.Peek().nodes.Add(child); stack.Push(child); }
            else if (line == "}") stack.Pop();
            else if (line.Contains("=")) { int i = line.IndexOf('='); stack.Peek().AddValue(line.Substring(0,i).Trim(), line.Substring(i+1).Trim()); }
            else pending = line;
        }
        return root;
    }
}
[Flags] public enum ControlTypes {All=1}
public static class InputLockManager
{
    public static readonly HashSet<string> locks=new HashSet<string>();
    public static void SetControlLock(ControlTypes controls,string name){locks.Add(name);}
    public static void RemoveControlLock(string name){locks.Remove(name);}
}
public class UrlDir
{
    public class UrlFile {public string url;}
    public class UrlConfig {public ConfigNode config;public UrlFile parent;}
}
public class GameDatabase
{
    public bool ready=true;
    public bool IsReady(){return ready;}
    public static GameDatabase Instance = new GameDatabase();
    public readonly List<ConfigNode> nodes = new List<ConfigNode>();
    public ConfigNode[] GetConfigNodes(string name) { return nodes.FindAll(node => node.name == name).ToArray(); }
    public readonly List<UrlDir.UrlConfig> sources=new List<UrlDir.UrlConfig>();
    public UrlDir.UrlConfig[] GetConfigs(string name)
    {
        var result=new List<UrlDir.UrlConfig>();
        foreach(var node in nodes)if(node.name==name)result.Add(new UrlDir.UrlConfig{config=node,parent=new UrlDir.UrlFile{url="OtherMod/Definition"}});
        foreach(var source in sources)if(source.config.name==name)result.Add(source);
        return result.ToArray();
    }
    public Texture2D GetTexture(string path, bool normal) { return null; }
}
public class LoadingSystem:MonoBehaviour
{
    public virtual bool IsReady(){return true;}public virtual void StartLoad(){}public virtual float LoadWeight(){return 1;}public virtual float ProgressFraction(){return 1;}public virtual string ProgressTitle(){return "Loading";}
}
public class LoadingScreen:MonoBehaviour
{
    public static LoadingScreen Instance;public readonly List<LoadingSystem> loaders=new List<LoadingSystem>();
}
public class TestEvent { public void Add(Action callback) { } public void Remove(Action callback) { } }
public class TestEvent<T>
{
    private event Action<T> callbacks;
    // Match the real KSP EventData constructor, including its rejection of static callbacks.
    public void Add(Action<T> callback) { callback.Target.GetType(); callbacks += callback; }
    public void Remove(Action<T> callback) { callbacks -= callback; }
    public void Fire(T value) { if (callbacks != null) callbacks(value); }
}
public static class GameEvents
{
    public static TestEvent onGUIApplicationLauncherReady = new TestEvent();
    public static TestEvent onGUIApplicationLauncherDestroyed = new TestEvent();
    public static TestEvent<GameScenes> onGameSceneLoadRequested = new TestEvent<GameScenes>();
    public static TestEvent<GameScenes> onLevelWasLoaded = new TestEvent<GameScenes>();
    public static TestEvent<GameScenes> onLevelWasLoadedGUIReady = new TestEvent<GameScenes>();
}
namespace KSP.UI.Screens
{
    public class ApplicationLauncherButton { public void SetTrue(bool call) { } public void SetFalse(bool call) { } }
    public class ApplicationLauncher
    {
        public enum AppScenes { ALWAYS }
        public static ApplicationLauncher Instance = new ApplicationLauncher();
        public ApplicationLauncherButton AddModApplication(Action onTrue, Action onFalse, Action onHover, Action onHoverOut,
            Action onEnable, Action onDisable, AppScenes visibleInScenes, Texture texture) { return new ApplicationLauncherButton(); }
        public void RemoveModApplication(ApplicationLauncherButton button) { }
    }
}
