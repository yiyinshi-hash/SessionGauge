using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

// x64 only. Load exactly the pinned embedded BSD-licensed decoder. Nothing from PATH.
// No archive content is written to disk. The DLL file is removed after decoding.
sealed class Zstandard : IDisposable
{
    const string ExpectedSha = "B13D4F30B93C96823473D742DDA0075F7334CBA03A40C33D8A7DC282E37B1500";
    const int Block = 128 * 1024, Tail = 4 * 1024 * 1024;
    internal const long MaxCompressed = 512L << 20;
    const long MaxDecoded = 1024L << 20;

    [StructLayout(LayoutKind.Sequential)]
    struct Buffer { internal IntPtr Bytes; internal ulong Size, Position; }
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern IntPtr LoadLibraryEx(string path, IntPtr reserved, uint flags);
    [DllImport("kernel32.dll",CharSet=CharSet.Ansi,ExactSpelling=true)]
    static extern IntPtr GetProcAddress(IntPtr library, string name);
    [DllImport("kernel32.dll")] static extern bool FreeLibrary(IntPtr library);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr Create();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate ulong Ctx(IntPtr stream);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate ulong Param(IntPtr stream,int id,int value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate uint Check(ulong size);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate ulong Decompress(IntPtr stream,ref Buffer output,ref Buffer input);
    IntPtr module;
    string temporary;
    FileStream locked;
    Create create;
    Ctx init,release;
    Param configure;
    Check error;
    Decompress decompress;

    T Export<T>(string name) where T:class {
        var address=GetProcAddress(module,"ZSTD_"+name);
        if(address==IntPtr.Zero) throw new InvalidDataException("Zstandard function missing");
        return (T)(object)Marshal.GetDelegateForFunctionPointer(address,typeof(T));
    }
    internal Zstandard() {
        try {
            if(IntPtr.Size!=8) throw new PlatformNotSupportedException("x64 required");
            string file=Path.Combine(Path.GetTempPath(),"SessionGauge-"+Guid.NewGuid().ToString("N")+".dll");
            using(var src=Assembly.GetExecutingAssembly().GetManifestResourceStream("zstd.x64")){
                if(src==null)throw new FileNotFoundException("Missing Zstandard resource");
                using(var dst=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    temporary=file;
                    src.CopyTo(dst);
                }
            }
            locked=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read);
            using(var hash=SHA256.Create()){
                if(BitConverter.ToString(hash.ComputeHash(locked)).Replace("-","")!=ExpectedSha)
                    throw new InvalidDataException("Unexpected decoder hash");
            }
            module=LoadLibraryEx(file,IntPtr.Zero,0x800); // LOAD_LIBRARY_SEARCH_SYSTEM32
            if(module==IntPtr.Zero) throw new IOException("Zstandard load failed");
            create=Export<Create>("createDStream");
            init=Export<Ctx>("initDStream"); release=Export<Ctx>("freeDStream");
            configure=Export<Param>("DCtx_setParameter"); error=Export<Check>("isError");
            decompress=Export<Decompress>("decompressStream");
        } catch {Dispose();throw;}
    }
    void Require(ulong n){if(error(n)!=0)throw new InvalidDataException("Invalid or oversized Zstandard frame");}

    // Limit both decoder working set (64 MiB history) and rolling tail. Concatenated
    // frames are allowed. Never treat a partial decode as a valid last measurement.
    internal MemoryStream ReadTail(Stream file) {
        if(file.Length>MaxCompressed)throw new InvalidDataException("Compressed size limit");
        var input=new byte[Block];var output=new byte[Block];var ring=new byte[Tail];
        var ctx=create();
        if(ctx==IntPtr.Zero)throw new InvalidOperationException("Decoder unavailable");
        GCHandle src=new GCHandle(),dst=new GCHandle();
        try {
            Require(init(ctx));
            Require(configure(ctx,100,26)); // ZSTD_d_windowLogMax
            src=GCHandle.Alloc(input,GCHandleType.Pinned);
            dst=GCHandle.Alloc(output,GCHandleType.Pinned);
            ulong next=1;
            long total=0;
            int pos=0,read;
            while((read=file.Read(input,0,Block))>0){
                var ib=new Buffer{Bytes=src.AddrOfPinnedObject(),Size=(ulong)read};
                while(ib.Position<ib.Size){
                    ulong before=ib.Position;
                    var ob=new Buffer{Bytes=dst.AddrOfPinnedObject(),Size=Block};
                    next=decompress(ctx,ref ob,ref ib);
                    Require(next);
                    if(before==ib.Position && ob.Position==0)throw new InvalidDataException("Stalled decode");
                    int n=(int)ob.Position;
                    total+=n;
                    if(total>MaxDecoded)throw new InvalidDataException("Decoded size limit");
                    int take=Math.Min(n,Tail-pos);
                    System.Buffer.BlockCopy(output,0,ring,pos,take);
                    if(n>take)System.Buffer.BlockCopy(output,take,ring,0,n-take);
                    pos=(pos+n)%Tail;
                }
            }
            if(next!=0 || total==0)throw new InvalidDataException("Incomplete archive");
            if(total<=Tail)return new MemoryStream(ring,0,(int)total,false);
            var ordered=new byte[Tail];
            System.Buffer.BlockCopy(ring,pos,ordered,0,Tail-pos);
            System.Buffer.BlockCopy(ring,0,ordered,Tail-pos,pos);
            // Make the first partial record unparseable.
            ordered[0]=0;
            return new MemoryStream(ordered,false);
        } finally {
            if(src.IsAllocated)src.Free();
            if(dst.IsAllocated)dst.Free();
            release(ctx);
        }
    }
    public void Dispose(){
        if(module!=IntPtr.Zero){FreeLibrary(module);module=IntPtr.Zero;}
        if(locked!=null){locked.Dispose();locked=null;}
        if(temporary!=null){try{File.Delete(temporary);}catch(IOException){}catch(UnauthorizedAccessException){}temporary=null;}
    }
}
