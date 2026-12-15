#if UNITY_EDITOR
using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using UnityEditor;
using UnityEngine;
using Debug=UnityEngine.Debug;

public static class CacheHashBenchmark
{
    public static void Run()
    {
        try
        {
            var data=new byte[4*1048576];new System.Random(24).NextBytes(data);var report=new System.Text.StringBuilder("PASS - Unity checksum profiling.\n");
            foreach(string kind in new[]{"default","CSP","CNG"})
            {
                try
                {
                    using(var sha=kind=="default"?SHA256.Create():kind=="CSP"?(SHA256)new SHA256CryptoServiceProvider():SHA256.Create("System.Security.Cryptography.SHA256Cng"))
                    {if(sha==null){report.AppendLine(kind+": unavailable");continue;}var watch=Stopwatch.StartNew();byte[] result=sha.ComputeHash(data);watch.Stop();report.AppendLine(kind+" "+sha.GetType().FullName+": "+watch.Elapsed.TotalSeconds.ToString("F4")+" s for 4 MiB; "+BitConverter.ToString(result));}
                }
                catch(Exception error){report.AppendLine(kind+": unavailable - "+error.GetType().Name);}
            }
            Directory.CreateDirectory("ParticlePersistenceVerification");File.WriteAllText("ParticlePersistenceVerification/HashProfile.txt",report.ToString());Debug.Log("GALACTICDISK_HASH_PROFILE_PASSED");
        }
        catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);}
    }
}
#endif
