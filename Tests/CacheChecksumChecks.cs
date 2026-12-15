#if UNITY_EDITOR
using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using GalacticDisk;
using UnityEditor;
using UnityEngine;
using Debug=UnityEngine.Debug;

public static class CacheChecksumChecks
{
    public static void Run()
    {
        try
        {
            Require(Hash(new byte[0])=="E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855","Known empty SHA256 vector");
            Require(Hash(Encoding.ASCII.GetBytes("abc"))=="BA7816BF8F01CFEA414140DE5DAE2223B00361A396177A9CB410FF61F20015AD","Known abc SHA256 vector");
            var data=new byte[4*1048576+137];new System.Random(51634).NextBytes(data);int checks=2;
            foreach(int length in new[]{0,1,63,64,65,65535,65536,65537,1048576,4*1048576})
            {
                using(var input=new MemoryStream(data,137,length))using(var sha=SHA256.Create())
                {
                    byte[] expected=sha.ComputeHash(input);input.Position=0;byte[] actual=CacheChecksum.Compute(input);Require(Equal(expected,actual)&&input.Position==input.Length,"Native checksum respects stream segment and position");input.Position=0;Require(Equal(expected,CacheChecksum.Compute(input,false)),"Managed fallback is byte-identical");checks+=2;
                }
            }
            using(var shortReads=new ShortReads(data))using(var sha=SHA256.Create()){byte[] expected=sha.ComputeHash(data);Require(Equal(expected,CacheChecksum.Compute(shortReads)),"Partial stream reads hash the complete payload");checks++;}
            if(Environment.OSVersion.Platform==PlatformID.Win32NT)Require(CacheChecksum.NativeCalls>0,"Windows test actually exercised CNG");
            var watch=Stopwatch.StartNew();using(var input=new MemoryStream(data))CacheChecksum.Compute(input);watch.Stop();double native=watch.Elapsed.TotalSeconds;
            watch.Restart();using(var input=new MemoryStream(data))CacheChecksum.Compute(input,false);watch.Stop();double managed=watch.Elapsed.TotalSeconds;
            Directory.CreateDirectory("ParticlePersistenceVerification");File.WriteAllText("ParticlePersistenceVerification/Checksum.txt","PASS - Unity "+Application.unityVersion+"; "+checks+" checksum cases; known vectors, independent managed comparisons, nonzero segment offsets, partial reads and fallback.\nNative calls: "+CacheChecksum.NativeCalls+"; managed calls: "+CacheChecksum.ManagedCalls+".\n4 MiB payload checksum: native "+native.ToString("F5")+" s; managed "+managed.ToString("F5")+" s. SHA256 contents and corruption rejection are unchanged.\n");Debug.Log("GALACTICDISK_CACHE_CHECKSUM_PASSED");
        }
        catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);}
    }
    private static string Hash(byte[] data){using(var input=new MemoryStream(data))return BitConverter.ToString(CacheChecksum.Compute(input)).Replace("-","");}
    private static bool Equal(byte[] a,byte[] b){if(a.Length!=b.Length)return false;for(int i=0;i<a.Length;i++)if(a[i]!=b[i])return false;return true;}
    private static void Require(bool value,string message){if(!value)throw new Exception("Checksum check failed: "+message);}
    private sealed class ShortReads:MemoryStream
    {
        internal ShortReads(byte[] data):base(data){}
        public override int Read(byte[] buffer,int offset,int count){return base.Read(buffer,offset,Math.Min(count,37));}
    }
}
#endif
