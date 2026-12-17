using System.Runtime.InteropServices;

namespace CutPro;

/// <summary>
/// In-process VST3 host: LoadLibrary on the bundle's x86_64-win module, factory → IComponent + IAudioProcessor,
/// stereo 48 kHz float32 process. No NuGet bridge — COM vtables via P/Invoke. Prefer working insert FX over UI.
/// IIDs use Steinberg's Windows COM_COMPATIBLE INLINE_UID layout.
/// </summary>
public static class Vst3Host
{
    public const int SampleRate = AudioCache.Rate;
    public const int MaxBlock = 4800;
    const string AudioEffectClass = "Audio Module Class";
    const ulong Stereo = 0x3; // kSpeakerL | kSpeakerR

    // ---------------- public API ----------------
    public sealed record ClassInfo(string Name, string Vendor, string SubCategories, byte[] Cid, bool IsInstrument);

    /// <summary>Resolve the native DLL inside a .vst3 bundle (or return a bare .vst3/.dll path).</summary>
    public static string? ModulePath(string bundleOrDll)
    {
        if (string.IsNullOrWhiteSpace(bundleOrDll)) return null;
        if (File.Exists(bundleOrDll) && !Directory.Exists(bundleOrDll)) return bundleOrDll;
        if (!Directory.Exists(bundleOrDll)) return null;
        string name = Path.GetFileName(bundleOrDll);
        foreach (var arch in new[] { "x86_64-win", "x86_64-win_x86_64", "arm64-win", "x86-win" })
        {
            var p = Path.Combine(bundleOrDll, "Contents", arch, name);
            if (File.Exists(p)) return p;
            // some vendors drop the arch folder's file without repeating the bundle name
            if (Directory.Exists(Path.Combine(bundleOrDll, "Contents", arch)))
            {
                var hit = Directory.EnumerateFiles(Path.Combine(bundleOrDll, "Contents", arch), "*.vst3")
                    .Concat(Directory.EnumerateFiles(Path.Combine(bundleOrDll, "Contents", arch), "*.dll"))
                    .FirstOrDefault();
                if (hit != null) return hit;
            }
        }
        return Directory.EnumerateFiles(bundleOrDll, "*.vst3", SearchOption.AllDirectories)
            .Concat(Directory.EnumerateFiles(bundleOrDll, "*.dll", SearchOption.AllDirectories))
            .FirstOrDefault(f => f.Contains($"{Path.DirectorySeparatorChar}Contents{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>List Audio Module Class entries from a module (empty on failure). Does not keep the module loaded.</summary>
    public static IReadOnlyList<ClassInfo> Probe(string bundleOrDll)
    {
        var list = new List<ClassInfo>();
        if (!OperatingSystem.IsWindows()) return list;
        string? mod = ModulePath(bundleOrDll);
        if (mod == null) return list;
        var lib = NativeLib.TryLoad(mod);
        if (lib == null) return list;
        try
        {
            using var fac = PluginFactory.Open(lib);
            if (fac == null) return list;
            for (int i = 0; i < fac.Count; i++)
            {
                if (!fac.TryClass(i, out var ci) || ci.Category != AudioEffectClass) continue;
                bool instr = ci.SubCategories.Contains("Instrument", StringComparison.OrdinalIgnoreCase)
                             && !ci.SubCategories.Contains("Fx", StringComparison.OrdinalIgnoreCase);
                list.Add(new ClassInfo(ci.Name, string.IsNullOrEmpty(ci.Vendor) ? fac.Vendor : ci.Vendor, ci.SubCategories, ci.Cid, instr));
            }
        }
        catch { /* bad plug-in */ }
        finally { lib.Dispose(); }
        return list;
    }

    /// <summary>Open a stereo insert effect. <paramref name="cidHex"/> null = first non-instrument Audio Module Class.</summary>
    public static Instance? Open(string bundleOrDll, string? cidHex = null, int maxBlock = MaxBlock)
    {
        if (!OperatingSystem.IsWindows()) return null;
        string? mod = ModulePath(bundleOrDll);
        if (mod == null) return null;
        var lib = NativeLib.TryLoad(mod);
        if (lib == null) return null;
        try
        {
            var fac = PluginFactory.Open(lib);
            if (fac == null) { lib.Dispose(); return null; }
            byte[]? want = ParseCid(cidHex);
            byte[]? chosen = null; string name = Path.GetFileNameWithoutExtension(bundleOrDll);
            for (int i = 0; i < fac.Count; i++)
            {
                if (!fac.TryClass(i, out var ci) || ci.Category != AudioEffectClass) continue;
                bool instr = ci.SubCategories.Contains("Instrument", StringComparison.OrdinalIgnoreCase)
                             && !ci.SubCategories.Contains("Fx", StringComparison.OrdinalIgnoreCase);
                if (instr) continue;
                if (want != null && !CidEq(want, ci.Cid)) continue;
                chosen = ci.Cid; name = ci.Name; break;
            }
            if (chosen == null) { fac.Dispose(); lib.Dispose(); return null; }
            var inst = Instance.Create(lib, fac, chosen, name, maxBlock);
            if (inst == null) { fac.Dispose(); lib.Dispose(); return null; }
            return inst;
        }
        catch { lib.Dispose(); return null; }
    }

    public static string CidHex(byte[] cid) => Convert.ToHexString(cid);
    static byte[]? ParseCid(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex) || hex.Length != 32) return null;
        try { return Convert.FromHexString(hex); } catch { return null; }
    }
    static bool CidEq(byte[] a, byte[] b) { if (a.Length != b.Length) return false; for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false; return true; }

    // ---------------- live instance ----------------
    public sealed class Instance : IDisposable
    {
        readonly NativeLib lib;
        readonly PluginFactory factory;
        readonly HostApp host;
        readonly IntPtr comp, proc;
        readonly CompApi cApi;
        readonly ProcApi pApi;
        readonly float[] chL, chR;
        readonly IntPtr pL, pR, pChannels, pInBus, pOutBus, pData;
        bool active, processing, disposed;
        public string Name { get; }
        public string BundlePath { get; }
        public string CidHex { get; }
        public int Latency { get; private set; }

        Instance(NativeLib lib, PluginFactory factory, HostApp host, IntPtr comp, CompApi cApi, IntPtr proc, ProcApi pApi,
                 string name, string bundle, string cidHex, int maxBlock)
        {
            this.lib = lib; this.factory = factory; this.host = host;
            this.comp = comp; this.cApi = cApi; this.proc = proc; this.pApi = pApi;
            Name = name; BundlePath = bundle; CidHex = cidHex;
            chL = new float[maxBlock]; chR = new float[maxBlock];
            pL = Marshal.AllocHGlobal(maxBlock * 4); pR = Marshal.AllocHGlobal(maxBlock * 4);
            pChannels = Marshal.AllocHGlobal(IntPtr.Size * 2);
            Marshal.WriteIntPtr(pChannels, 0, pL);
            Marshal.WriteIntPtr(pChannels, IntPtr.Size, pR);
            pInBus = Marshal.AllocHGlobal(32); pOutBus = Marshal.AllocHGlobal(32); pData = Marshal.AllocHGlobal(96);
            WriteBus(pInBus); WriteBus(pOutBus);
        }

        void WriteBus(IntPtr bus)
        {
            // AudioBusBuffers @ pack(16): int32 numChannels @0, pad, uint64 silenceFlags @8, void** channels @16
            Marshal.WriteInt32(bus, 0, 2);
            Marshal.WriteInt64(bus, 8, 0);
            Marshal.WriteIntPtr(bus, 16, pChannels);
        }

        internal static Instance? Create(NativeLib lib, PluginFactory factory, byte[] cid, string name, int maxBlock)
        {
            var host = HostApp.Create();
            IntPtr comp = factory.Create(cid, Iids.IComponent);
            if (comp == IntPtr.Zero) comp = factory.Create(cid, Iids.FUnknown);
            if (comp == IntPtr.Zero) { host.Dispose(); return null; }
            var cApi = CompApi.From(comp);
            // initialize with host context (many plugs need IHostApplication)
            int ir = cApi.Initialize(comp, host.Ptr);
            if (ir != Vst.kOk && ir != Vst.kFalse) { cApi.Release(comp); host.Dispose(); return null; }

            IntPtr proc = Query(comp, Iids.IAudioProcessor) is { } p0 && p0 != IntPtr.Zero ? p0
                : Query(comp, Iids.IAudioProcessorAlt);
            if (proc == IntPtr.Zero) { cApi.Terminate(comp); cApi.Release(comp); host.Dispose(); return null; }
            var pApi = ProcApi.From(proc);

            // buses: activate main audio in/out
            int nIn = cApi.GetBusCount(comp, 0, 0), nOut = cApi.GetBusCount(comp, 0, 1);
            for (int i = 0; i < nIn; i++) cApi.ActivateBus(comp, 0, 0, i, true);
            for (int i = 0; i < nOut; i++) cApi.ActivateBus(comp, 0, 1, i, true);

            // prefer stereo / stereo
            var ins = new ulong[Math.Max(1, nIn)];
            var outs = new ulong[Math.Max(1, nOut)];
            for (int i = 0; i < ins.Length; i++) ins[i] = Stereo;
            for (int i = 0; i < outs.Length; i++) outs[i] = Stereo;
            unsafe
            {
                fixed (ulong* pi = ins, po = outs)
                    pApi.SetBusArrangements(proc, (IntPtr)pi, nIn > 0 ? nIn : 0, (IntPtr)po, nOut > 0 ? nOut : 0);
            }

            var setup = new ProcessSetup { ProcessMode = 0, SymbolicSampleSize = 0, MaxSamplesPerBlock = maxBlock, SampleRate = SampleRate };
            if (pApi.SetupProcessing(proc, ref setup) != Vst.kOk && pApi.SetupProcessing(proc, ref setup) != Vst.kFalse)
            { pApi.Release(proc); cApi.Terminate(comp); cApi.Release(comp); host.Dispose(); return null; }

            if (cApi.SetActive(comp, true) != Vst.kOk && cApi.SetActive(comp, true) != Vst.kFalse)
            { pApi.Release(proc); cApi.Terminate(comp); cApi.Release(comp); host.Dispose(); return null; }

            pApi.SetProcessing(proc, true);
            int lat = (int)pApi.GetLatencySamples(proc);
            var inst = new Instance(lib, factory, host, comp, cApi, proc, pApi, name, lib.Path, Vst3Host.CidHex(cid), maxBlock)
            { Latency = Math.Max(0, lat), active = true, processing = true };
            return inst;
        }

        /// <summary>Process interleaved stereo ±1 float in place (LRLR…).</summary>
        public void Process(float[] interleaved, int frames)
        {
            if (disposed || frames <= 0) return;
            if (frames > chL.Length) frames = chL.Length;
            for (int i = 0; i < frames; i++) { chL[i] = interleaved[i * 2]; chR[i] = interleaved[i * 2 + 1]; }
            Marshal.Copy(chL, 0, pL, frames); Marshal.Copy(chR, 0, pR, frames);
            WriteBus(pInBus); WriteBus(pOutBus);
            // ProcessData @ pack(16): 5×int32 @0..16, pad to 24, then 6 pointers
            Marshal.WriteInt32(pData, 0, 0);   // realtime
            Marshal.WriteInt32(pData, 4, 0);   // sample32
            Marshal.WriteInt32(pData, 8, frames);
            Marshal.WriteInt32(pData, 12, 1);  // numInputs
            Marshal.WriteInt32(pData, 16, 1);  // numOutputs
            Marshal.WriteIntPtr(pData, 24, pInBus);
            Marshal.WriteIntPtr(pData, 24 + IntPtr.Size, pOutBus);
            Marshal.WriteIntPtr(pData, 24 + IntPtr.Size * 2, IntPtr.Zero);
            Marshal.WriteIntPtr(pData, 24 + IntPtr.Size * 3, IntPtr.Zero);
            Marshal.WriteIntPtr(pData, 24 + IntPtr.Size * 4, IntPtr.Zero);
            Marshal.WriteIntPtr(pData, 24 + IntPtr.Size * 5, IntPtr.Zero);
            Marshal.WriteIntPtr(pData, 24 + IntPtr.Size * 6, IntPtr.Zero);
            pApi.Process(proc, pData);
            Marshal.Copy(pL, chL, 0, frames); Marshal.Copy(pR, chR, 0, frames);
            for (int i = 0; i < frames; i++) { interleaved[i * 2] = chL[i]; interleaved[i * 2 + 1] = chR[i]; }
        }

        public void Dispose()
        {
            if (disposed) return; disposed = true;
            try
            {
                if (processing) pApi.SetProcessing(proc, false);
                if (active) cApi.SetActive(comp, false);
                cApi.Terminate(comp);
                pApi.Release(proc); cApi.Release(comp);
            }
            catch { /* plug-in teardown */ }
            Marshal.FreeHGlobal(pL); Marshal.FreeHGlobal(pR); Marshal.FreeHGlobal(pChannels);
            Marshal.FreeHGlobal(pInBus); Marshal.FreeHGlobal(pOutBus); Marshal.FreeHGlobal(pData);
            host.Dispose(); factory.Dispose(); lib.Dispose();
        }
    }

    // ---------------- COM helpers ----------------
    static IntPtr Query(IntPtr obj, byte[] iid)
    {
        var vt = Marshal.ReadIntPtr(obj);
        var qi = Marshal.GetDelegateForFunctionPointer<Qi>(Marshal.ReadIntPtr(vt, 0));
        IntPtr outp = IntPtr.Zero;
        return qi(obj, iid, ref outp) == Vst.kOk ? outp : IntPtr.Zero;
    }

    [UnmanagedFunctionPointer(CallingConvention.ThisCall)] delegate int Qi(IntPtr thiz, byte[] iid, ref IntPtr obj);

    static class Vst
    {
        public const int kOk = 0, kFalse = 1, kNoInterface = unchecked((int)0x80004002);
    }

    /// <summary>Windows COM_COMPATIBLE INLINE_UID byte order.</summary>
    static class Iids
    {
        public static readonly byte[] FUnknown = Uid(0x00000000, 0x00000000, 0xC0000000, 0x00000046);
        public static readonly byte[] IPluginFactory = Uid(0x7A4D811C, 0x52114A1F, 0xAED9D2EE, 0x0B43BF9F);
        public static readonly byte[] IPluginFactory2 = Uid(0x0007B650, 0xF24B4C0B, 0xA464EDB9, 0xF00B2ABB);
        public static readonly byte[] IComponent = Uid(0xE831FF31, 0xF2D54301, 0x928EBBEE, 0x25697802);
        public static readonly byte[] IAudioProcessor = Uid(0x42043F99, 0xB7DA453C, 0xA569E79D, 0x9AAEC33C);
        public static readonly byte[] IAudioProcessorAlt = Uid(0x42043F99, 0xB7DA453C, 0xA569E79D, 0x9AAEC33D);
        public static readonly byte[] IHostApplication = Uid(0x58E595CC, 0xDB2D4969, 0x8B6AAF8C, 0x36A664E5);
        public static readonly byte[] IPluginBase = Uid(0x22888DDB, 0x156E45AE, 0x835BD1C9, 0x4BCEF4A1);

        public static byte[] Uid(uint a, uint b, uint c, uint d) => new byte[]
        {
            (byte)a, (byte)(a >> 8), (byte)(a >> 16), (byte)(a >> 24),
            (byte)(b >> 16), (byte)(b >> 24), (byte)b, (byte)(b >> 8),
            (byte)(c >> 24), (byte)(c >> 16), (byte)(c >> 8), (byte)c,
            (byte)(d >> 24), (byte)(d >> 16), (byte)(d >> 8), (byte)d,
        };
    }

    [StructLayout(LayoutKind.Sequential)]
    struct ProcessSetup
    {
        public int ProcessMode, SymbolicSampleSize, MaxSamplesPerBlock;
        public double SampleRate;
    }

    internal sealed class NativeLib : IDisposable
    {
        public IntPtr Handle { get; }
        public string Path { get; }
        readonly Action? exit;
        NativeLib(IntPtr h, string path, Action? exit) { Handle = h; Path = path; this.exit = exit; }
        public static NativeLib? TryLoad(string path)
        {
            var h = LoadLibraryW(path);
            if (h == IntPtr.Zero) return null;
            var init = GetProc(h, "InitDll");
            if (init != IntPtr.Zero)
            {
                var initFn = Marshal.GetDelegateForFunctionPointer<InitDll>(init);
                if (!initFn()) { FreeLibrary(h); return null; }
            }
            Action? exit = null;
            var ep = GetProc(h, "ExitDll");
            if (ep != IntPtr.Zero)
            {
                var exitFn = Marshal.GetDelegateForFunctionPointer<ExitDll>(ep);
                exit = () => { try { exitFn(); } catch { } };
            }
            return new NativeLib(h, path, exit);
        }
        public IntPtr Proc(string name) => GetProc(Handle, name);
        public void Dispose() { try { exit?.Invoke(); } catch { } FreeLibrary(Handle); }

        [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr LoadLibraryW(string path);
        [DllImport("kernel32", SetLastError = true)] static extern bool FreeLibrary(IntPtr h);
        [DllImport("kernel32", CharSet = CharSet.Ansi, ExactSpelling = true, SetLastError = true)]
        static extern IntPtr GetProcAddress(IntPtr h, string name);
        static IntPtr GetProc(IntPtr h, string name) => GetProcAddress(h, name);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate bool InitDll();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate bool ExitDll();
    }

    internal sealed class PluginFactory : IDisposable
    {
        readonly IntPtr ptr;
        readonly FactoryApi api;
        bool released;
        public string Vendor { get; private set; } = "";
        public int Count { get; private set; }
        PluginFactory(IntPtr p, FactoryApi api) { ptr = p; this.api = api; }
        public static PluginFactory? Open(NativeLib lib)
        {
            var pGet = lib.Proc("GetPluginFactory");
            if (pGet == IntPtr.Zero) return null;
            var get = Marshal.GetDelegateForFunctionPointer<GetFactory>(pGet);
            IntPtr fac = get();
            if (fac == IntPtr.Zero) return null;
            // detect IPluginFactory2 without keeping an extra ref (QI addRefs; we Release immediately)
            bool has2 = false;
            IntPtr fac2 = Query(fac, Iids.IPluginFactory2);
            if (fac2 != IntPtr.Zero)
            {
                has2 = true;
                var rel = Marshal.GetDelegateForFunctionPointer<ReleaseDlg>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(fac2), IntPtr.Size * 2));
                rel(fac2);
            }
            var api = FactoryApi.From(fac, has2);
            var f = new PluginFactory(fac, api);
            var info = new PFactoryInfo();
            api.GetFactoryInfo(fac, ref info);
            f.Vendor = info.Vendor ?? "";
            f.Count = api.CountClasses(fac);
            return f;
        }
        public bool TryClass(int i, out ClassRow row)
        {
            row = default;
            var c2 = new PClassInfo2();
            if (api.GetClassInfo2 != null && api.GetClassInfo2(ptr, i, ref c2) == Vst.kOk)
            {
                row = new ClassRow(c2.Cid ?? Array.Empty<byte>(), c2.Category ?? "", c2.Name ?? "", c2.Vendor ?? "", c2.SubCategories ?? "");
                return row.Cid.Length == 16;
            }
            var c1 = new PClassInfo();
            if (api.GetClassInfo(ptr, i, ref c1) == Vst.kOk)
            {
                row = new ClassRow(c1.Cid ?? Array.Empty<byte>(), c1.Category ?? "", c1.Name ?? "", "", "");
                return row.Cid.Length == 16;
            }
            return false;
        }
        public IntPtr Create(byte[] cid, byte[] iid)
        {
            IntPtr obj = IntPtr.Zero;
            api.CreateInstance(ptr, cid, iid, ref obj);
            return obj;
        }
        public void Dispose() { if (!released) { released = true; api.Release(ptr); } }
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr GetFactory();
    }

    internal readonly record struct ClassRow(byte[] Cid, string Category, string Name, string Vendor, string SubCategories);

    sealed class FactoryApi
    {
        public required CountClassesDlg CountClasses { get; init; }
        public required GetFactoryInfoDlg GetFactoryInfo { get; init; }
        public required GetClassInfoDlg GetClassInfo { get; init; }
        public GetClassInfo2Dlg? GetClassInfo2 { get; init; }
        public required CreateInstanceDlg CreateInstance { get; init; }
        public required ReleaseDlg Release { get; init; }
        public static FactoryApi From(IntPtr fac, bool hasFactory2)
        {
            var vt = Marshal.ReadIntPtr(fac);
            // FUnknown: 0 qi, 1 addRef, 2 release; IPluginFactory: 3 getFactoryInfo, 4 count, 5 getClassInfo, 6 create; +7 getClassInfo2
            return new FactoryApi
            {
                Release = Marshal.GetDelegateForFunctionPointer<ReleaseDlg>(Marshal.ReadIntPtr(vt, IntPtr.Size * 2)),
                GetFactoryInfo = Marshal.GetDelegateForFunctionPointer<GetFactoryInfoDlg>(Marshal.ReadIntPtr(vt, IntPtr.Size * 3)),
                CountClasses = Marshal.GetDelegateForFunctionPointer<CountClassesDlg>(Marshal.ReadIntPtr(vt, IntPtr.Size * 4)),
                GetClassInfo = Marshal.GetDelegateForFunctionPointer<GetClassInfoDlg>(Marshal.ReadIntPtr(vt, IntPtr.Size * 5)),
                CreateInstance = Marshal.GetDelegateForFunctionPointer<CreateInstanceDlg>(Marshal.ReadIntPtr(vt, IntPtr.Size * 6)),
                GetClassInfo2 = hasFactory2
                    ? Marshal.GetDelegateForFunctionPointer<GetClassInfo2Dlg>(Marshal.ReadIntPtr(vt, IntPtr.Size * 7))
                    : null,
            };
        }
    }

    sealed class CompApi
    {
        public required InitializeDlg Initialize { get; init; }
        public required TerminateDlg Terminate { get; init; }
        public required GetBusCountDlg GetBusCount { get; init; }
        public required ActivateBusDlg ActivateBus { get; init; }
        public required SetActiveDlg SetActive { get; init; }
        public required ReleaseDlg Release { get; init; }
        public static CompApi From(IntPtr comp)
        {
            var vt = Marshal.ReadIntPtr(comp);
            // IPluginBase: 3 init, 4 term; IComponent: 5 getControllerClassId … 10 activateBus, 11 setActive
            return new CompApi
            {
                // IPluginBase @3–4; IComponent: 5 getControllerClassId, 6 setIoMode, 7 getBusCount, … 10 activateBus, 11 setActive
                Release = Marshal.GetDelegateForFunctionPointer<ReleaseDlg>(Marshal.ReadIntPtr(vt, IntPtr.Size * 2)),
                Initialize = Marshal.GetDelegateForFunctionPointer<InitializeDlg>(Marshal.ReadIntPtr(vt, IntPtr.Size * 3)),
                Terminate = Marshal.GetDelegateForFunctionPointer<TerminateDlg>(Marshal.ReadIntPtr(vt, IntPtr.Size * 4)),
                GetBusCount = Marshal.GetDelegateForFunctionPointer<GetBusCountDlg>(Marshal.ReadIntPtr(vt, IntPtr.Size * 7)),
                ActivateBus = Marshal.GetDelegateForFunctionPointer<ActivateBusDlg>(Marshal.ReadIntPtr(vt, IntPtr.Size * 10)),
                SetActive = Marshal.GetDelegateForFunctionPointer<SetActiveDlg>(Marshal.ReadIntPtr(vt, IntPtr.Size * 11)),
            };
        }
    }

    sealed class ProcApi
    {
        public required SetBusArrangementsDlg SetBusArrangements { get; init; }
        public required SetupProcessingDlg SetupProcessing { get; init; }
        public required SetProcessingDlg SetProcessing { get; init; }
        public required ProcessDlg Process { get; init; }
        public required GetLatencyDlg GetLatencySamples { get; init; }
        public required ReleaseDlg Release { get; init; }
        public static ProcApi From(IntPtr proc)
        {
            var vt = Marshal.ReadIntPtr(proc);
            // IAudioProcessor extends FUnknown: 3 setBusArr, 4 getBusArr, 5 canProcessSampleSize, 6 getLatency, 7 setup, 8 setProcessing, 9 process
            return new ProcApi
            {
                Release = Marshal.GetDelegateForFunctionPointer<ReleaseDlg>(Marshal.ReadIntPtr(vt, IntPtr.Size * 2)),
                SetBusArrangements = Marshal.GetDelegateForFunctionPointer<SetBusArrangementsDlg>(Marshal.ReadIntPtr(vt, IntPtr.Size * 3)),
                GetLatencySamples = Marshal.GetDelegateForFunctionPointer<GetLatencyDlg>(Marshal.ReadIntPtr(vt, IntPtr.Size * 6)),
                SetupProcessing = Marshal.GetDelegateForFunctionPointer<SetupProcessingDlg>(Marshal.ReadIntPtr(vt, IntPtr.Size * 7)),
                SetProcessing = Marshal.GetDelegateForFunctionPointer<SetProcessingDlg>(Marshal.ReadIntPtr(vt, IntPtr.Size * 8)),
                Process = Marshal.GetDelegateForFunctionPointer<ProcessDlg>(Marshal.ReadIntPtr(vt, IntPtr.Size * 9)),
            };
        }
    }

    // Host application COM object (IHostApplication)
    sealed class HostApp : IDisposable
    {
        readonly GCHandle self;
        readonly IntPtr mem; // [vtable*][gchandle-as-ptr]
        readonly IntPtr vtable;
        readonly Delegate[] keepAlive;
        public IntPtr Ptr => mem;
        HostApp(GCHandle self, IntPtr mem, IntPtr vtable, Delegate[] keep)
        { this.self = self; this.mem = mem; this.vtable = vtable; keepAlive = keep; }

        public static HostApp Create()
        {
            var host = new HostState();
            var gch = GCHandle.Alloc(host);
            // 5 methods: qi, addRef, release, getName, createInstance
            var qi = new QiDlg(Qi);
            var add = new RefDlg(AddRef);
            var rel = new RefDlg(Release);
            var getName = new GetNameDlg(GetName);
            var create = new HostCreateDlg(CreateInst);
            var keep = new Delegate[] { qi, add, rel, getName, create };
            IntPtr vt = Marshal.AllocHGlobal(IntPtr.Size * 5);
            Marshal.WriteIntPtr(vt, 0, Marshal.GetFunctionPointerForDelegate(qi));
            Marshal.WriteIntPtr(vt, IntPtr.Size, Marshal.GetFunctionPointerForDelegate(add));
            Marshal.WriteIntPtr(vt, IntPtr.Size * 2, Marshal.GetFunctionPointerForDelegate(rel));
            Marshal.WriteIntPtr(vt, IntPtr.Size * 3, Marshal.GetFunctionPointerForDelegate(getName));
            Marshal.WriteIntPtr(vt, IntPtr.Size * 4, Marshal.GetFunctionPointerForDelegate(create));
            IntPtr obj = Marshal.AllocHGlobal(IntPtr.Size * 2);
            Marshal.WriteIntPtr(obj, 0, vt);
            Marshal.WriteIntPtr(obj, IntPtr.Size, GCHandle.ToIntPtr(gch));
            host.Obj = obj; host.RefCount = 1;
            return new HostApp(gch, obj, vt, keep);
        }

        static HostState State(IntPtr thiz) => (HostState)GCHandle.FromIntPtr(Marshal.ReadIntPtr(thiz, IntPtr.Size)).Target!;

        static int Qi(IntPtr thiz, IntPtr iid, ref IntPtr obj)
        {
            if (IidMatch(iid, Iids.FUnknown) || IidMatch(iid, Iids.IHostApplication))
            {
                AddRef(thiz); obj = thiz; return Vst.kOk;
            }
            obj = IntPtr.Zero; return Vst.kNoInterface;
        }
        static uint AddRef(IntPtr thiz) { var s = State(thiz); return (uint)Interlocked.Increment(ref s.RefCount); }
        static uint Release(IntPtr thiz) { var s = State(thiz); return (uint)Math.Max(0, Interlocked.Decrement(ref s.RefCount)); }
        static int GetName(IntPtr thiz, IntPtr name128)
        {
            // String128 = char16[128]
            string n = AppInfo.Name;
            var chars = n.ToCharArray();
            int len = Math.Min(chars.Length, 127);
            for (int i = 0; i < len; i++) Marshal.WriteInt16(name128, i * 2, chars[i]);
            Marshal.WriteInt16(name128, len * 2, 0);
            return Vst.kOk;
        }
        static int CreateInst(IntPtr thiz, IntPtr cid, IntPtr iid, ref IntPtr obj) { obj = IntPtr.Zero; return Vst.kNoInterface; }

        static bool IidMatch(IntPtr iid, byte[] want)
        {
            for (int i = 0; i < 16; i++) if (Marshal.ReadByte(iid, i) != want[i]) return false;
            return true;
        }

        public void Dispose()
        {
            Marshal.FreeHGlobal(vtable); Marshal.FreeHGlobal(mem); self.Free();
            GC.KeepAlive(keepAlive);
        }

        sealed class HostState { public IntPtr Obj; public int RefCount; }

        [UnmanagedFunctionPointer(CallingConvention.ThisCall)] delegate int QiDlg(IntPtr thiz, IntPtr iid, ref IntPtr obj);
        [UnmanagedFunctionPointer(CallingConvention.ThisCall)] delegate uint RefDlg(IntPtr thiz);
        [UnmanagedFunctionPointer(CallingConvention.ThisCall)] delegate int GetNameDlg(IntPtr thiz, IntPtr name);
        [UnmanagedFunctionPointer(CallingConvention.ThisCall)] delegate int HostCreateDlg(IntPtr thiz, IntPtr cid, IntPtr iid, ref IntPtr obj);
    }

    // ---------------- marshaled info structs ----------------
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
    struct PFactoryInfo
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string Vendor;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Url;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Email;
        public int Flags;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
    struct PClassInfo
    {
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)] public byte[] Cid;
        public int Cardinality;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Category;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string Name;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
    struct PClassInfo2
    {
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)] public byte[] Cid;
        public int Cardinality;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Category;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string Name;
        public int ClassFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string SubCategories;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string Vendor;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string Version;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string SdkVersion;
    }

    [UnmanagedFunctionPointer(CallingConvention.ThisCall)] delegate uint ReleaseDlg(IntPtr thiz);
    [UnmanagedFunctionPointer(CallingConvention.ThisCall)] delegate int GetFactoryInfoDlg(IntPtr thiz, ref PFactoryInfo info);
    [UnmanagedFunctionPointer(CallingConvention.ThisCall)] delegate int CountClassesDlg(IntPtr thiz);
    [UnmanagedFunctionPointer(CallingConvention.ThisCall)] delegate int GetClassInfoDlg(IntPtr thiz, int index, ref PClassInfo info);
    [UnmanagedFunctionPointer(CallingConvention.ThisCall)] delegate int GetClassInfo2Dlg(IntPtr thiz, int index, ref PClassInfo2 info);
    [UnmanagedFunctionPointer(CallingConvention.ThisCall)] delegate int CreateInstanceDlg(IntPtr thiz, byte[] cid, byte[] iid, ref IntPtr obj);
    [UnmanagedFunctionPointer(CallingConvention.ThisCall)] delegate int InitializeDlg(IntPtr thiz, IntPtr context);
    [UnmanagedFunctionPointer(CallingConvention.ThisCall)] delegate int TerminateDlg(IntPtr thiz);
    [UnmanagedFunctionPointer(CallingConvention.ThisCall)] delegate int GetBusCountDlg(IntPtr thiz, int media, int dir);
    [UnmanagedFunctionPointer(CallingConvention.ThisCall)] delegate int ActivateBusDlg(IntPtr thiz, int media, int dir, int index, [MarshalAs(UnmanagedType.I1)] bool state);
    [UnmanagedFunctionPointer(CallingConvention.ThisCall)] delegate int SetActiveDlg(IntPtr thiz, [MarshalAs(UnmanagedType.I1)] bool state);
    [UnmanagedFunctionPointer(CallingConvention.ThisCall)] delegate int SetBusArrangementsDlg(IntPtr thiz, IntPtr inputs, int numIns, IntPtr outputs, int numOuts);
    [UnmanagedFunctionPointer(CallingConvention.ThisCall)] delegate int SetupProcessingDlg(IntPtr thiz, ref ProcessSetup setup);
    [UnmanagedFunctionPointer(CallingConvention.ThisCall)] delegate int SetProcessingDlg(IntPtr thiz, [MarshalAs(UnmanagedType.I1)] bool state);
    [UnmanagedFunctionPointer(CallingConvention.ThisCall)] delegate int ProcessDlg(IntPtr thiz, IntPtr data);
    [UnmanagedFunctionPointer(CallingConvention.ThisCall)] delegate uint GetLatencyDlg(IntPtr thiz);
}
