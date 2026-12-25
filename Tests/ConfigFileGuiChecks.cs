#if UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using GalacticDisk;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class ConfigFileGuiChecks
{
    private const string Key="GalacticDisk.ConfigFileGuiChecks";
    private static GalacticDiskToolbar toolbar;private static ConfigFilePicker picker;private static GameObject driver,body;private static int frame,stage,start,checks;private static string valid,invalid;private static bool failed;
    static ConfigFileGuiChecks(){EditorApplication.playModeStateChanged+=Changed;EditorApplication.update+=Tick;}
    public static void Begin(){SessionState.SetBool(Key,true);EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);EditorApplication.isPlaying=true;}
    private static void Changed(PlayModeStateChange state)
    {
        if(!SessionState.GetBool(Key,false))return;
        if(state==PlayModeStateChange.EnteredPlayMode)
        {
            HighLogic.LoadedScene=GameScenes.SPACECENTER;KSPUtil.ApplicationRootPath=Path.GetFullPath("TestGame");body=new GameObject("GuiFileBody");FlightGlobals.Bodies.Add(body.AddComponent<CelestialBody>());
            toolbar=new GalacticDiskToolbar();toolbar.SetVisible(true);picker=(ConfigFilePicker)Field(toolbar,"filePicker");
            valid=ConfigFiles.Save("GalacticDiskDefinition\n{\nplanet = GuiFileBody\nstarCount = 8\n}",new DateTime(2040,1,2,3,4,0));invalid=Path.Combine(ConfigFiles.SavedDirectory,Guid.NewGuid().ToString("N")+".cfg");File.WriteAllText(invalid,"this is not a config");
            var view=EditorWindow.GetWindow(typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView"));view.Show();view.Focus();
            driver=new GameObject("File GUI smoke test");driver.AddComponent<Camera>().cullingMask=0;driver.AddComponent<ConfigFileGuiDriver>().toolbar=toolbar;start=Time.frameCount;frame=-1;stage=0;
        }
        if(state==PlayModeStateChange.EnteredEditMode){SessionState.SetBool(Key,false);EditorApplication.Exit(failed?1:0);}
    }
    private static object Field(object target,string name){return target.GetType().GetField(name,BindingFlags.Instance|BindingFlags.NonPublic).GetValue(target);}
    private static object Invoke(object target,string name,params object[] values){return target.GetType().GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic).Invoke(target,values);}
    private static void Tick()
    {
        if(!SessionState.GetBool(Key,false)||!Application.isPlaying||frame==Time.frameCount)return;frame=Time.frameCount;
        try
        {
            if(stage==0&&frame>start+10){picker.Open(path=>(bool)Invoke(toolbar,"LoadConfigFile",path)?null:(string)Field(toolbar,"operationMessage"));Require(picker.IsOpen&&InputLockManager.locks.Contains("GalacticDisk.ConfigFilePicker"),"Picker is modal and locks game controls");stage=1;}
            else if(stage==1&&frame>start+20){SetSelection(invalid);Invoke(picker,"OpenSelected");Require(picker.IsOpen&&((string)Field(picker,"message")).Contains("invalid config"),"Invalid-file warning remains in the popup");stage=2;}
            else if(stage==2&&frame>start+30){SetSelection(valid);Invoke(picker,"OpenSelected");Require(!picker.IsOpen&&!InputLockManager.locks.Contains("GalacticDisk.ConfigFilePicker"),"Successful load closes the popup and unlocks game controls");Require((string)Field(toolbar,"starCount")=="8","Successful load populates GUI fields");stage=3;}
            else if(stage==3&&frame>start+40){picker.Open(path=>null);toolbar.SetVisible(false);Require(!picker.IsOpen&&!InputLockManager.locks.Contains("GalacticDisk.ConfigFilePicker"),"Closing the toolbar also closes and unlocks its picker");Require(ConfigFileGuiDriver.draws>10,"Actual main window and picker render through GUILayout without errors");Directory.CreateDirectory("ConfigFileVerification");File.WriteAllText("ConfigFileVerification/GUI.txt","PASS - "+checks+" checks; "+ConfigFileGuiDriver.draws+" GUI events. Actual GUILayout main window, modal Open file popup, invalid-load warning, successful-load field update, close/hide input-lock cleanup. Native Unity with KSP substitutes.\n");Debug.Log("GALACTICDISK_CONFIG_FILE_GUI_PASSED: "+checks);Cleanup();EditorApplication.isPlaying=false;stage=4;}
        }
        catch(Exception e){Debug.LogException(e);failed=true;Cleanup();EditorApplication.isPlaying=false;}
    }
    private static void SetSelection(string path){picker.GetType().GetField("selection",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(picker,path);}
    private static void Cleanup(){if(toolbar!=null)toolbar.SetVisible(false);if(driver!=null)UnityEngine.Object.DestroyImmediate(driver);if(body!=null){FlightGlobals.Bodies.Remove(body.GetComponent<CelestialBody>());UnityEngine.Object.DestroyImmediate(body);}if(valid!=null)File.Delete(valid);if(invalid!=null)File.Delete(invalid);}
    private static void Require(bool result,string message){checks++;if(!result)throw new Exception(message);}
}
public sealed class ConfigFileGuiDriver:MonoBehaviour
{
    public GalacticDiskToolbar toolbar;public static int draws;
    private void OnGUI(){toolbar.OnClick();draws++;}
}
#endif
