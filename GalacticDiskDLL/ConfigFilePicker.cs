using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;

namespace GalacticDisk
{
    // Portable in-game file picker: no editor-only APIs or Windows-only dialogs.
    internal sealed class ConfigFilePicker
    {
        private const int Id=985124;
        internal bool IsOpen{get;private set;}
        private Rect rect;
        private Vector2 scroll,windowScroll;
        private string directory="",directoryInput="",selection="",message="";
        private string[] directories=new string[0],files=new string[0];
        private Func<string,string> load;
        internal void Open(Func<string,string> callback)
        {
            InputLockManager.SetControlLock(ControlTypes.All,"GalacticDisk.ConfigFilePicker");
            load=callback;IsOpen=true;selection="";message="";scroll=Vector2.zero;
            rect=new Rect(Mathf.Max(0,(Screen.width-520)/2),Mathf.Max(0,(Screen.height-420)/2),Mathf.Min(520,Screen.width),Mathf.Min(420,Screen.height));
            string first=Directory.Exists(ConfigFiles.SavedDirectory)?ConfigFiles.SavedDirectory:Directory.Exists(ConfigFiles.ModDirectory)?ConfigFiles.ModDirectory:KSPUtil.ApplicationRootPath;
            Navigate(first);
        }
        internal void Close(){if(IsOpen)InputLockManager.RemoveControlLock("GalacticDisk.ConfigFilePicker");IsOpen=false;load=null;}
        private bool Navigate(string path)
        {
            try
            {
                string next=Path.GetFullPath(path);var folders=Directory.GetDirectories(next);var choices=new List<string>();
                foreach(string file in Directory.GetFiles(next))if(string.Equals(Path.GetExtension(file),".cfg",StringComparison.OrdinalIgnoreCase))choices.Add(file);
                Array.Sort(folders,StringComparer.OrdinalIgnoreCase);choices.Sort(StringComparer.OrdinalIgnoreCase);
                directory=directoryInput=next;directories=folders;files=choices.ToArray();selection="";scroll=Vector2.zero;message="";return true;
            }
            catch(Exception e){message="Warning: could not open folder: "+e.Message;return false;}
        }
        private bool OpenSelected()
        {
            if(string.IsNullOrWhiteSpace(selection)){message="Warning: choose a .cfg file.";return false;}
            try
            {
                string path=Path.GetFullPath(Path.IsPathRooted(selection)?selection:Path.Combine(directory,selection));
                if(Directory.Exists(path))return Navigate(path);
                string error=load==null?"Warning: file picker is no longer connected.":load(path);
                if(error==null){Close();return true;}message=error;
            }
            catch(Exception e){message="Warning: could not open file: "+e.Message;}
            return false;
        }
        internal void Draw()
        {
            if(!IsOpen)return;
            rect.width=Mathf.Min(520,Screen.width);rect.height=Mathf.Min(420,Screen.height);
            rect.x=Mathf.Clamp(rect.x,0,Mathf.Max(0,Screen.width-rect.width));rect.y=Mathf.Clamp(rect.y,0,Mathf.Max(0,Screen.height-rect.height));
            rect=GUILayout.Window(Id,rect,Window,"Open file...",GUILayout.Width(rect.width),GUILayout.Height(rect.height));GUI.BringWindowToFront(Id);
        }
        private void Window(int id)
        {
            windowScroll=GUILayout.BeginScrollView(windowScroll,false,true,GUILayout.Height(Mathf.Max(60,rect.height-32)));
            GUILayout.BeginHorizontal();directoryInput=GUILayout.TextField(directoryInput);
            if(GUILayout.Button("Go",GUILayout.Width(40)))Navigate(directoryInput);GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if(GUILayout.Button("Up")){try{var parent=Directory.GetParent(directory);if(parent!=null)Navigate(parent.FullName);}catch(Exception e){message="Warning: could not open parent folder: "+e.Message;}}
            if(GUILayout.Button("Saved configs"))Navigate(ConfigFiles.SavedDirectory);
            if(GUILayout.Button("Refresh"))Navigate(directory);
            GUILayout.EndHorizontal();
            scroll=GUILayout.BeginScrollView(scroll,GUILayout.Height(Mathf.Max(60,rect.height-185)));
            foreach(string folder in directories)if(GUILayout.Button("[Folder] "+Path.GetFileName(folder))){Navigate(folder);break;}
            foreach(string file in files)if(GUILayout.Button(Path.GetFileName(file)))selection=file;
            if(directories.Length==0&&files.Length==0)GUILayout.Label("No .cfg files or subfolders.");GUILayout.EndScrollView();
            GUILayout.Label("File (.cfg):");selection=GUILayout.TextField(selection);
            if(message.Length>0){Color old=GUI.contentColor;GUI.contentColor=new Color(1,.65f,.35f);GUILayout.Label(message,new GUIStyle(GUI.skin.label){wordWrap=true});GUI.contentColor=old;}
            GUILayout.BeginHorizontal();if(GUILayout.Button("Open"))OpenSelected();if(GUILayout.Button("Cancel"))Close();GUILayout.EndHorizontal();
            GUILayout.EndScrollView();
            GUI.DragWindow(new Rect(0,0,rect.width,20));
        }
    }
}
