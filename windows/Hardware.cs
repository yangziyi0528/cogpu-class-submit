using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace CoGpu
{
    internal sealed class GraphicsCard
    {
        public string model { get; set; }
        public long? dedicated_mib { get; set; }

        internal string Capacity()
        {
            if (!dedicated_mib.HasValue) return "待确认";
            long mib = dedicated_mib.Value;
            if (mib == 0) return "0 MiB";
            if (mib < 1024) return mib.ToString(CultureInfo.InvariantCulture) + " MiB";
            return (mib / 1024.0).ToString("0.#", CultureInfo.InvariantCulture) + " GiB";
        }
    }

    internal sealed class Student
    {
        public string name { get; set; }
        public string student_id { get; set; }
        internal bool Valid()
        {
            return !String.IsNullOrWhiteSpace(name) && name.Length<=48 && name==name.Trim()
                && Regex.IsMatch(name,@"\A[\p{L}\p{M} .·•'’\-]+\z") && Regex.IsMatch(name,@"\p{L}")
                && Regex.IsMatch(student_id??"",@"\A[A-Za-z0-9][A-Za-z0-9_-]{0,39}\z");
        }
    }

    // Either a code from the download or a manually entered identity, never both.
    internal sealed class Report
    {
        public int schema_version { get { return 4; } }
        public string report_id { get; set; }
        public string os { get; set; }
        public List<GraphicsCard> gpus { get; set; }
        internal string Pairing { get; set; }
        internal Student Student { get; set; }

        internal static string PairingFromFile(string path)
        {
            Match match=Regex.Match(Path.GetFileName(path)??"",
                @"\ACoGPU-Collect-([a-f0-9]{32})(?: ?\(\d+\))?\.exe\z",
                RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
            return match.Success ? match.Groups[1].Value.ToLowerInvariant() : null;
        }

        internal object Payload()
        {
            var data=new Dictionary<string,object>{
                {"schema_version",schema_version},{"report_id",report_id},{"os",os},{"gpus",gpus}
            };
            if(Student==null && Regex.IsMatch(Pairing??"", @"\A[a-f0-9]{32}\z"))data["pairing"]=Pairing;
            else if(Pairing==null && Student!=null && Student.Valid())data["student"]=Student;
            else throw new InvalidDataException("Missing or ambiguous student information.");
            return data;
        }
    }

    internal static class Hardware
    {
        // Only the DXGI methods used here are callable. Preceding methods reserve
        // the interface slots from IDXGIObject, IDXGIFactory and IDXGIAdapter.
        [ComImport, Guid("770AAE78-F26F-4DBA-A829-253C83D1B387"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IFactory1
        {
            void SetPrivateData(); void SetPrivateDataInterface(); void GetPrivateData(); void GetParent();
            void EnumAdapters(); void MakeWindowAssociation(); void GetWindowAssociation();
            void CreateSwapChain(); void CreateSoftwareAdapter();
            [PreserveSig] int EnumAdapters1(uint index, out IAdapter1 adapter);
        }

        [ComImport, Guid("29038F61-3839-4626-91FD-086879011A05"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAdapter1
        {
            void SetPrivateData(); void SetPrivateDataInterface(); void GetPrivateData(); void GetParent();
            void EnumOutputs(); void GetDesc(); void CheckInterfaceSupport();
            [PreserveSig] int GetDesc1(out Description desc);
        }

        [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
        private struct Description
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst=128)] public string Name;
            public uint VendorId, DeviceId, SubsystemId, Revision;
            public UIntPtr DedicatedVideoMemory, DedicatedSystemMemory, SharedSystemMemory;
            public uint LuidLow, LuidHigh, Flags;
        }

        [DllImport("dxgi.dll", ExactSpelling=true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern int CreateDXGIFactory1(ref Guid id, out IFactory1 factory);

        internal static bool IsHardwareName(string name)
        {
            return !String.IsNullOrWhiteSpace(name) &&
                !Regex.IsMatch(name, @"Virtual (Display|Monitor|Video|Graphics)|Indirect Display|Remote Display|Basic (Render|Display)|Software Adapter|RDP Display|DisplayLink|VMware SVGA|VirtualBox|Citrix (Display|Indirect)|Parsec Virtual|虚拟显示|远程显示|基本(显示|呈现)",
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }

        private static string Clean(string name)
        {
            return Regex.Replace(name ?? "", @"[\p{Cc}\s]+", " ").Trim();
        }

        private static List<GraphicsCard> ReadDxgi()
        {
            var cards = new List<GraphicsCard>();
            Guid iid = typeof(IFactory1).GUID;
            IFactory1 factory;
            Marshal.ThrowExceptionForHR(CreateDXGIFactory1(ref iid, out factory));
            try
            {
                for (uint i=0; i<32; i++)
                {
                    IAdapter1 adapter;
                    int result = factory.EnumAdapters1(i, out adapter);
                    if (result == unchecked((int)0x887A0002)) break; // DXGI_ERROR_NOT_FOUND
                    Marshal.ThrowExceptionForHR(result);
                    try
                    {
                        Description desc;
                        if (adapter.GetDesc1(out desc) < 0 || (desc.Flags & 3) != 0) continue;
                        string name = Clean(desc.Name);
                        if (!IsHardwareName(name)) continue;
                        // Keep the dedicated allocation separate from shared system RAM.
                        ulong bytes = desc.DedicatedVideoMemory.ToUInt64();
                        long? mib = (IntPtr.Size == 8 && bytes <= (1UL << 42)) ?
                            (long?)((bytes + 524288UL) / 1048576UL) : null;
                        cards.Add(new GraphicsCard { model = name, dedicated_mib = mib });
                    }
                    finally { Marshal.ReleaseComObject(adapter); }
                }
            }
            finally { Marshal.ReleaseComObject(factory); }
            return cards;
        }

        private static List<GraphicsCard> ReadNamesOnly()
        {
            // WMI's 32-bit AdapterRAM field can truncate large cards. Leave
            // capacity unknown if the graphics driver cannot provide DXGI data.
            var cards = new List<GraphicsCard>();
            var options = new EnumerationOptions { Timeout = TimeSpan.FromSeconds(4) };
            using (var search = new ManagementObjectSearcher(@"root\CIMV2",
                    "SELECT Name FROM Win32_VideoController", options))
            using (var rows = search.Get())
            {
                foreach (ManagementObject row in rows)
                using (row)
                {
                    string name = Clean(row["Name"] as string);
                    if (IsHardwareName(name) && name.Length <= 128)
                        cards.Add(new GraphicsCard { model = name, dedicated_mib = null });
                    if (cards.Count == 32) break;
                }
            }
            return cards;
        }

        internal static List<GraphicsCard> ParseNvidia(string output)
        {
            var cards = new List<GraphicsCard>();
            foreach (string line in output.Split(new char[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries))
            {
                int separator = line.LastIndexOf(',');
                if (separator < 1) continue;
                string name = Clean(line.Substring(0,separator)).Trim('"');
                long mib;
                if (!IsHardwareName(name) || name.Length > 128 || !Int64.TryParse(line.Substring(separator+1).Trim(),
                    NumberStyles.None,CultureInfo.InvariantCulture,out mib) || mib < 1 || mib > 4194304) continue;
                cards.Add(new GraphicsCard {model=name,dedicated_mib=mib});
            }
            return cards;
        }

        private static List<GraphicsCard> ReadNvidia()
        {
            // Only use the installed utility in Windows or the vendor installation
            // directory. Do not resolve an executable from the download folder.
            var paths = new [] {
                Path.Combine(Environment.SystemDirectory, "nvidia-smi.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                             @"NVIDIA Corporation\NVSMI\nvidia-smi.exe")
            };
            foreach (string path in paths.Where(File.Exists))
            {
                try
                {
                    var info = new ProcessStartInfo(path, "--query-gpu=name,memory.total --format=csv,noheader,nounits") {
                        WorkingDirectory=Path.GetDirectoryName(path), UseShellExecute=false,
                        RedirectStandardOutput=true, CreateNoWindow=true
                    };
                    using (var process = Process.Start(info))
                    {
                        var output = process.StandardOutput.ReadToEndAsync();
                        if (!process.WaitForExit(5500)) { process.Kill(); continue; }
                        if (process.ExitCode != 0 || !output.Wait(1500)) continue;
                        var cards = ParseNvidia(output.Result);
                        if (cards.Count > 0) return cards;
                    }
                }
                catch (System.ComponentModel.Win32Exception) { }
                catch (IOException) { }
                catch (InvalidOperationException) { }
                catch (AggregateException) { }
            }
            return new List<GraphicsCard>();
        }

        internal static List<GraphicsCard> Merge(List<GraphicsCard> graphics,
            List<GraphicsCard> windows, List<GraphicsCard> nvidia)
        {
            // Windows may enumerate the same mobile GPU once per display route.
            // Use independent device counts, never a simple distinct-model filter.
            var byName = StringComparer.OrdinalIgnoreCase;
            var result = new List<GraphicsCard>(nvidia);
            var names = windows.Concat(graphics).Select(x=>x.model).Distinct(byName);
            foreach (string name in names)
            {
                var matches = graphics.Where(x=>byName.Equals(x.model,name)).ToList();
                int count = windows.Count(x=>byName.Equals(x.model,name));
                if (nvidia.Count > 0 && (name.StartsWith("NVIDIA ",StringComparison.OrdinalIgnoreCase) ||
                    nvidia.Any(x=>byName.Equals(x.model,name)))) continue;
                if (count == 0) count = matches.Count;
                for (int i=0;i<count;i++)
                    result.Add(i<matches.Count ? matches[i] : new GraphicsCard {model=name,dedicated_mib=null});
            }
            return result.OrderByDescending(x=>x.dedicated_mib).Take(32).ToList();
        }

        private static string WindowsVersion()
        {
            try
            {
                using (var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                {
                    int build;
                    if (key == null || !Int32.TryParse(key.GetValue("CurrentBuildNumber") as string, out build))
                        return "Windows";
                    string version = build >= 22000 ? "Windows 11" : build >= 10240 ? "Windows 10" : "Windows";
                    string release = key.GetValue("DisplayVersion") as string;
                    if (Regex.IsMatch(release ?? "", @"^\d{2}H[12]$")) version += " " + release;
                    return version;
                }
            }
            catch (System.Security.SecurityException) { return "Windows"; }
            catch (UnauthorizedAccessException) { return "Windows"; }
        }

        internal static Report Read()
        {
            var cards = new List<GraphicsCard>();
            try { cards = ReadDxgi(); }
            catch (COMException) { }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
            var names = new List<GraphicsCard>();
            try { names = ReadNamesOnly(); }
            catch (ManagementException) { }
            catch (UnauthorizedAccessException) { }
            catch (COMException) { }
            return new Report {
                report_id = Guid.NewGuid().ToString("N"), os = WindowsVersion(),
                gpus = Merge(cards,names,ReadNvidia())
            };
        }
    }
}
