using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace GalacticDisk
{
    internal static class ConfigFiles
    {
        internal static string ModDirectory {get{return Path.Combine(KSPUtil.ApplicationRootPath,"GameData","GalacticDisk");}}
        internal static string SavedDirectory {get{return Path.Combine(ModDirectory,"SavedConfigs");}}
        internal static string InternalPath {get{return Path.Combine(ModDirectory,"configToLoad.cfg");}}
        internal static void EnsureDirectory(){Directory.CreateDirectory(SavedDirectory);}
        internal static string Save(string text,DateTime localTime)
        {
            var parsed=ConfigEditor.Read(text);
            if(!parsed.IsValid)throw new FormatException("Invalid config: "+string.Join("; ",parsed.errors.ToArray()));
            EnsureDirectory();string stem=localTime.ToString("MM-dd-yyyy-HH-mm",CultureInfo.InvariantCulture);
            for(int number=1;number<int.MaxValue;number++)
            {
                string path=Path.Combine(SavedDirectory,stem+(number==1?"":"-"+number.ToString(CultureInfo.InvariantCulture))+".cfg");
                FileStream stream;
                try{stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None);}
                catch(IOException){if(File.Exists(path)||Directory.Exists(path))continue;throw;}
                try{using(stream)using(var writer=new StreamWriter(stream,new UTF8Encoding(false))){writer.Write(text);writer.Flush();stream.Flush(true);}return path;}
                catch{try{File.Delete(path);}catch{}throw;}
            }
            throw new IOException("No available filename for this minute.");
        }
        internal static ConfigEditorResult Read(string path)
        {
            if(!string.Equals(Path.GetExtension(path),".cfg",StringComparison.OrdinalIgnoreCase))throw new FormatException("Choose a .cfg file.");
            return ConfigEditor.Read(File.ReadAllText(path));
        }
        internal static bool IsGuiSource(string fileUrl)
        {
            string url=(fileUrl??"").Replace('\\','/').Trim('/');
            if(url.StartsWith("GameData/",StringComparison.OrdinalIgnoreCase))url=url.Substring(9);
            return url.StartsWith("GalacticDisk/SavedConfigs/",StringComparison.OrdinalIgnoreCase)||
                string.Equals(url,"GalacticDisk/configToLoad",StringComparison.OrdinalIgnoreCase)||
                string.Equals(url,"GalacticDisk/configToLoad.cfg",StringComparison.OrdinalIgnoreCase);
        }
        internal static ConfigNode[] ActiveNodes(string name)
        {
            var nodes=new List<ConfigNode>();if(GameDatabase.Instance==null)return nodes.ToArray();
            foreach(var source in GameDatabase.Instance.GetConfigs(name))
                if(source!=null&&source.config!=null&&!IsGuiSource(source.parent==null?"":source.parent.url))nodes.Add(source.config);
            return nodes.ToArray();
        }
    }
}
