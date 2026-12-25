#if UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using System.Globalization;
using GalacticDisk;
using UnityEditor;
using UnityEngine;

public static class ConfigFileChecks
{
    private static int checks;
    public static void Run(){try{Execute();Debug.Log("GALACTICDISK_CONFIG_FILES_PASSED: "+checks);}catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}}
    private static void Execute()
    {
        string original=KSPUtil.ApplicationRootPath;var culture=CultureInfo.CurrentCulture;
        string root=Path.Combine(Path.GetTempPath(),"GalacticDiskConfigFiles-"+Guid.NewGuid().ToString("N"));
        var a=new GameObject("FileBodyA").AddComponent<CelestialBody>();var b=new GameObject("FileBodyB").AddComponent<CelestialBody>();FlightGlobals.Bodies.Add(a);FlightGlobals.Bodies.Add(b);
        try
        {
            KSPUtil.ApplicationRootPath=root;ConfigFiles.EnsureDirectory();Check(Directory.Exists(ConfigFiles.SavedDirectory),"Creates SavedConfigs when missing");
            string text="GalacticDiskDefinition\n{\nplanet = FileBodyB\nstarCount = 8\ngalaxyRadius = 175\ncolorArms = 1, 0.5, 0.5\nrotationPeriod = 0\n}";
            CultureInfo.CurrentCulture=new CultureInfo("ar-SA");var time=new DateTime(2030,1,2,3,4,59);
            string first=ConfigFiles.Save(text,time),second=ConfigFiles.Save(text,time),third=ConfigFiles.Save(text,time);
            Check(Path.GetFileName(first)=="01-02-2030-03-04.cfg","Uses local minute timestamp with invariant digits and calendar");
            Check(Path.GetFileName(second)=="01-02-2030-03-04-2.cfg"&&Path.GetFileName(third)=="01-02-2030-03-04-3.cfg","Collision suffix starts at 2");Check(File.ReadAllText(first)==text,"Existing snapshots remain intact");
            Check(Path.GetFileName(ConfigFiles.Save(text,time.AddMinutes(1)))=="01-02-2030-03-05.cfg","Next minute restarts without suffix");
            var toolbar=new GalacticDiskToolbar();Check(typeof(GalacticDiskToolbar).GetField("configText",BindingFlags.NonPublic|BindingFlags.Instance)==null,"Raw config text buffer removed");
            Check((bool)Invoke(toolbar,"LoadConfigFile",first),"Loads a selected .cfg file");Check((string)Get(toolbar,"galaxyRadius")=="175"&&((System.Collections.Generic.Dictionary<string,string>)Invoke(toolbar,"CaptureFieldValues"))["planet"]==b.name,"Loads fields and selects the configured body");
            Check((string)Get(toolbar,"colorArmsA")=="1","RGB file colors retain backward-compatible alpha");
            Check(!(bool)Invoke(toolbar,"LoadConfigFile",Path.Combine(root,"missing.cfg"))&&((string)Get(toolbar,"operationMessage")).Contains("Warning:"),"Missing file gives an in-window warning");
            string invalid=Path.Combine(root,"invalid.cfg");File.WriteAllText(invalid,"GalacticDiskDefinition\n{\nplanet = FileBodyA\ngalaxyRadius = nope\n}");
            Check(!(bool)Invoke(toolbar,"LoadConfigFile",invalid)&&(string)Get(toolbar,"galaxyRadius")=="175","Invalid file preserves all previous fields");Check(((string)Get(toolbar,"operationMessage")).Contains("galaxyRadius"),"Invalid-file warning identifies the field");
            Check(!(bool)Invoke(toolbar,"LoadConfigFile",Path.ChangeExtension(first,"txt")),"Non-cfg selection is rejected");
            using(var locked=new FileStream(first,FileMode.Open,FileAccess.ReadWrite,FileShare.None))Check(!(bool)Invoke(toolbar,"LoadConfigFile",first),"Read failure is reported without replacing fields");
            Check(!(bool)Invoke(toolbar,"LoadConfigFile",ConfigFiles.InternalPath),"Missing configToLoad.cfg is reported");File.WriteAllText(ConfigFiles.InternalPath,text.Replace("175","185"));Check((bool)Invoke(toolbar,"LoadConfigFile",ConfigFiles.InternalPath)&&(string)Get(toolbar,"galaxyRadius")=="185","Internal load reads GalacticDisk/configToLoad.cfg");
            string unknown=Path.Combine(root,"unknown.cfg");File.WriteAllText(unknown,text.Replace("starCount = 8","starCount = 8\nunknownFileSetting = 1"));Invoke(toolbar,"LoadConfigFile",unknown);Check(((System.Collections.Generic.List<string>)Get(toolbar,"editorWarnings")).Exists(w=>w.Contains("unknownFileSetting")),"Import warnings remain visible");
            Check((bool)Invoke(toolbar,"SaveToConfig")&&((string)Get(toolbar,"operationMessage")).Contains(ConfigFiles.SavedDirectory),"Save button reports the saved file path");
            typeof(GalacticDiskToolbar).GetField("galaxyRadius",BindingFlags.NonPublic|BindingFlags.Instance).SetValue(toolbar,"bad");int count=Directory.GetFiles(ConfigFiles.SavedDirectory).Length;Check(!(bool)Invoke(toolbar,"SaveToConfig")&&Directory.GetFiles(ConfigFiles.SavedDirectory).Length==count,"Invalid GUI fields do not write a snapshot");
            Invoke(toolbar,"LoadConfigFile",first);string ring=Path.Combine(root,"ring.cfg");File.WriteAllText(ring,"GalacticDiskRingDefinition\n{\nplanet = FileBodyA\nringRadius = 100\ninnerRingRadius = 50\nparticleCount = 8\ncolor = 0.2, 0.4, 0.8, 0.6\n}");Check((bool)Invoke(toolbar,"LoadConfigFile",ring)&&(bool)Get(toolbar,"isRing")&&(string)Get(toolbar,"innerRingRadius")=="50","Ring files load shape and fields");Check((bool)Invoke(toolbar,"SaveToConfig"),"Ring fields save as a valid ring config");
            var p=PhysicalPerformanceChecks.Small();var v3=new GalaxyConfig{planet=a.name,renderMode=DiskRenderMode.Volumetric,physical=p};v3.volume.rendererVersion=3;
            string full=(string)Invoke(toolbar,"GenerateConfigText",v3,a.name);string v3Path=Path.Combine(root,"v3.cfg");File.WriteAllText(v3Path,full);Check((bool)Invoke(toolbar,"LoadConfigFile",v3Path),"V3 with nested physical model loads");string exported=(string)Invoke(toolbar,"GenerateConfigText",ConfigEditor.ReadValues(false,(System.Collections.Generic.Dictionary<string,string>)Invoke(toolbar,"CaptureFieldValues"),true,physical:(PhysicalGalaxyConfig)Get(toolbar,"physicalFields")).config,a.name);Check(ConfigEditor.Read(exported).config.physical.Key==p.Key,"Physical model survives GUI load/save serialization");
            var picker=new ConfigFilePicker();string chosen=null;picker.Open(path=>{chosen=path;return null;});Check(picker.IsOpen,"Load opens a file picker");Invoke(picker,"Navigate",root);var files=(string[])Get(picker,"files");Check(Array.TrueForAll(files,f=>Path.GetExtension(f).Equals(".cfg",StringComparison.OrdinalIgnoreCase)),"Picker lists only cfg files");Set(picker,"selection",v3Path);Check((bool)Invoke(picker,"OpenSelected")&&!picker.IsOpen&&chosen==v3Path,"Picker opens the chosen file and closes after success");picker.Open(path=>"Warning: invalid config");Set(picker,"selection",invalid);Check(!(bool)Invoke(picker,"OpenSelected")&&picker.IsOpen&&((string)Get(picker,"message")).Contains("invalid config"),"Picker keeps invalid-file warning visible");picker.Close();
            string badRoot=Path.Combine(root,"blocked");KSPUtil.ApplicationRootPath=badRoot;Directory.CreateDirectory(ConfigFiles.ModDirectory);File.WriteAllText(ConfigFiles.SavedDirectory,"blocking file");Check(!(bool)Invoke(toolbar,"SaveToConfig")&&((string)Get(toolbar,"operationMessage")).Contains("could not save"),"Filesystem save failure is shown in the GUI");
            foreach(string url in new[]{"GalacticDisk/SavedConfigs/a","GameData/GalacticDisk/SavedConfigs/a.cfg","GalacticDisk\\SavedConfigs\\a","GalacticDisk/configToLoad","GalacticDisk/configToLoad.cfg"})Check(ConfigFiles.IsGuiSource(url),"GUI-only source excluded: "+url);
            Check(!ConfigFiles.IsGuiSource("OtherMod/SavedConfigs/a")&&!ConfigFiles.IsGuiSource("GalacticDisk/ExampleConfig"),"Normal definitions remain active");
            var savedSource=new UrlDir.UrlConfig{config=new ConfigNode("GalacticDiskDefinition"),parent=new UrlDir.UrlFile{url="GalacticDisk/SavedConfigs/a"}};savedSource.config.AddValue("planet",a.name);savedSource.config.AddValue("randomMainMenuDisk",true);GameDatabase.Instance.sources.Add(savedSource);
            var active=new UrlDir.UrlConfig{config=new ConfigNode("GalacticDiskDefinition"),parent=new UrlDir.UrlFile{url="OtherMod/a"}};active.config.AddValue("planet",a.name);GameDatabase.Instance.sources.Add(active);
            Check(Array.Exists(ConfigFiles.ActiveNodes("GalacticDiskDefinition"),n=>ReferenceEquals(n,active.config))&&!Array.Exists(ConfigFiles.ActiveNodes("GalacticDiskDefinition"),n=>ReferenceEquals(n,savedSource.config)),"Startup source enumeration ignores snapshots while retaining ordinary configs");Check(!MainMenuGalaxy.EligibleDefinitions().Contains(savedSource.config),"Saved eligible disks cannot be picked for the main menu");
            Directory.CreateDirectory("ConfigFileVerification");File.WriteAllText("ConfigFileVerification/Checks.txt","PASS - "+checks+" checks. Timestamp/collision naming, non-overwrite writes, save/read failures, invalid-load preservation, internal load, ring/V3 roundtrips, file picker, validation warnings and GUI-source exclusion. Real filesystem and Unity; KSP APIs are substitutes.\n");
        }
        finally{CultureInfo.CurrentCulture=culture;KSPUtil.ApplicationRootPath=original;GameDatabase.Instance.sources.Clear();FlightGlobals.Bodies.Remove(a);FlightGlobals.Bodies.Remove(b);UnityEngine.Object.DestroyImmediate(a.gameObject);UnityEngine.Object.DestroyImmediate(b.gameObject);if(Path.GetFullPath(root).StartsWith(Path.GetFullPath(Path.GetTempPath()),StringComparison.OrdinalIgnoreCase))Directory.Delete(root,true);}
    }
    private static object Get(object target,string name){return target.GetType().GetField(name,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic).GetValue(target);}
    private static void Set(object target,string name,object value){target.GetType().GetField(name,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic).SetValue(target,value);}
    private static object Invoke(object target,string name,params object[] args){try{return target.GetType().GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public).Invoke(target,args);}catch(TargetInvocationException e){throw e.InnerException;}}
    private static void Check(bool value,string message){checks++;if(!value)throw new Exception("Config file check failed: "+message);}
}
#endif
