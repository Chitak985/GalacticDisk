using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace GalacticDisk
{
    // Same SHA256 bytes on every path. Windows CNG avoids Mono's expensive
    // managed payload hashing; unsupported platforms/providers use the original path.
    internal static class CacheChecksum
    {
        internal static int NativeCalls,ManagedCalls;
        private static bool unavailable;
        internal static byte[] Compute(Stream input,bool preferNative=true)
        {
            if(preferNative&&!unavailable&&input.CanSeek&&Environment.OSVersion.Platform==PlatformID.Win32NT)
            {
                long start=input.Position;
                try {byte[] hash=WindowsHash(input);System.Threading.Interlocked.Increment(ref NativeCalls);return hash;}
                catch(Exception error)
                {
                    if(!(error is DllNotFoundException||error is EntryPointNotFoundException||error is BadImageFormatException||error is CryptographicException||error is PlatformNotSupportedException))throw;
                    unavailable=true;input.Position=start;
                }
            }
            System.Threading.Interlocked.Increment(ref ManagedCalls);using(var sha=SHA256.Create())return sha.ComputeHash(input);
        }
        private static byte[] WindowsHash(Stream input)
        {
            IntPtr algorithm=IntPtr.Zero,hash=IntPtr.Zero;
            try
            {
                Check(BCryptOpenAlgorithmProvider(out algorithm,"SHA256",null,0));
                // Windows 7+ lets CNG own this object's storage until DestroyHash.
                Check(BCryptCreateHash(algorithm,out hash,IntPtr.Zero,0,IntPtr.Zero,0,0));
                var buffer=new byte[65536];int count;while((count=input.Read(buffer,0,buffer.Length))>0)Check(BCryptHashData(hash,buffer,count,0));
                var result=new byte[32];Check(BCryptFinishHash(hash,result,result.Length,0));return result;
            }
            finally {if(hash!=IntPtr.Zero)BCryptDestroyHash(hash);if(algorithm!=IntPtr.Zero)BCryptCloseAlgorithmProvider(algorithm,0);}
        }
        private static void Check(int status){if(status!=0)throw new CryptographicException("Cache SHA256 provider failed: "+status.ToString("X8"));}
        [DllImport("bcrypt.dll",CharSet=CharSet.Unicode)] private static extern int BCryptOpenAlgorithmProvider(out IntPtr algorithm,string name,string implementation,int flags);
        [DllImport("bcrypt.dll")] private static extern int BCryptCreateHash(IntPtr algorithm,out IntPtr hash,IntPtr storage,int storageLength,IntPtr secret,int secretLength,int flags);
        [DllImport("bcrypt.dll")] private static extern int BCryptHashData(IntPtr hash,byte[] data,int length,int flags);
        [DllImport("bcrypt.dll")] private static extern int BCryptFinishHash(IntPtr hash,byte[] result,int length,int flags);
        [DllImport("bcrypt.dll")] private static extern int BCryptDestroyHash(IntPtr hash);
        [DllImport("bcrypt.dll")] private static extern int BCryptCloseAlgorithmProvider(IntPtr algorithm,int flags);
    }
}
