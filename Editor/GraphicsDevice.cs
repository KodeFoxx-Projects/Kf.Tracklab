using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Godot;
using Microsoft.Win32;

namespace TrackLab;

internal sealed record GraphicsDevice(string Name,string Vendor,string Method,string Api,string SystemVersion,
    string Driver,string Status,string Help)
{
    public string Summary=>$"{Name} · {Vendor} · {Method} · {Api} · {SystemVersion} · {Driver} · {Status}";
    internal readonly record struct Adapter(string Name,string Version,bool Started,uint Problem,bool StatusKnown=true);

    public static GraphicsDevice Current()
    {
        string Clean(string value)=>string.IsNullOrWhiteSpace(value)?"Unavailable":value.Trim();
        bool headless=DisplayServer.GetName()=="headless";
        string device=headless?"Unavailable":Clean(RenderingServer.GetVideoAdapterName());
        string vendor=headless?"Unavailable":Clean(RenderingServer.GetVideoAdapterVendor());
        string method=headless?"Headless":Clean(RenderingServer.GetCurrentRenderingMethod());
        string api=headless?"Unavailable":Clean(RenderingServer.GetCurrentRenderingDriverName()+" "+RenderingServer.GetVideoAdapterApiVersion());
        string os=OS.GetName()+" "+OS.GetVersion();
        string driver=OperatingSystem.IsMacOS()?"Included with "+os:"Version unavailable";
        return new(device,vendor,method,api,os,driver,headless?"No rendering device":"Checking device",
            "Driver currency cannot be determined from the version alone.");
    }

    internal GraphicsDevice Resolve(IEnumerable<Adapter> adapters,bool mac)
    {
        const string windowsHelp="Check Display adapters in Device Manager for warnings.";
        string hint=mac?"Check Software Update in macOS System Settings.":windowsHelp;
        if(Method=="Headless") return this;
        if(Name=="Unavailable" || Api=="Unavailable")
            return this with { Status="Device details unavailable", Help=hint };
        foreach(string sw in new[]{"llvmpipe","softpipe","SwiftShader","Microsoft Basic","GDI Generic","Software Rasterizer"})
            if(Name.Contains(sw,StringComparison.OrdinalIgnoreCase))
                return this with { Status="Software renderer detected", Help=hint };
        if(mac) return this with { Status="Rendering active · macOS manages drivers", Help=hint };
        // A laptop may enumerate a different device first, or several cards
        // with the same name. Never borrow another card's version or status.
        Adapter? match=null;
        foreach(var candidate in adapters)
        {
            if(!Name.Split('/')[0].Trim().Equals(candidate.Name.Trim(),StringComparison.OrdinalIgnoreCase)) continue;
            if(match!=null) return this with { Status="Multiple matches · driver unconfirmed", Help=hint };
            match=candidate;
        }
        if(match is not {} device) return this with { Status="Rendering active · driver unconfirmed", Help=hint };
        if(!device.StatusKnown) return this with { Status="Rendering active · device status unavailable", Help=hint };
        bool ok=device.Started && device.Problem==0;
        return this with {
            Driver=string.IsNullOrWhiteSpace(device.Version)?Driver:device.Version,
            Status=ok?"Rendering active · Windows reports no device problem":
                device.Problem>0?$"Windows reports device problem {device.Problem}":"Windows device not started",
            Help=ok?"Use Windows Update or your GPU vendor to check for updates.":hint
        };
    }

    // Called on a worker. Device instance identifiers are neither saved nor logged.
    public GraphicsDevice Inspect()
    {
        if(Method=="Headless") return this;
        if(OperatingSystem.IsWindows())
        {
            try { return Resolve(WindowsAdapters(),false); }
            catch(Exception e) when(e is System.IO.IOException or UnauthorizedAccessException or
                System.Security.SecurityException or DllNotFoundException or EntryPointNotFoundException) { }
        }
        return Resolve([],OperatingSystem.IsMacOS());
    }

    [SupportedOSPlatform("windows")]
    internal static List<Adapter> WindowsAdapters()
    {
        var display=new Guid("4d36e968-e325-11ce-bfc1-08002be10318");
        var devices=SetupDiGetClassDevsW(ref display,0,0,2); // DIGCF_PRESENT
        var result=new List<Adapter>();
        if(devices==-1) return result;
        try
        {
            var info=new DeviceInfo { Size=(uint)Marshal.SizeOf<DeviceInfo>() };
            var buffer=new byte[2048];
            for(uint i=0;SetupDiEnumDeviceInfo(devices,i,ref info);i++)
            {
                string Read(uint property)
                {
                    if(!SetupDiGetDeviceRegistryPropertyW(devices,ref info,property,out uint kind,buffer,
                        (uint)buffer.Length,out uint size) || kind!=1 || size>buffer.Length) return "";
                    return System.Text.Encoding.Unicode.GetString(buffer,0,(int)size).TrimEnd('\0');
                }
                string name=Read(0),driverKey=Read(9); // SPDRP_DEVICEDESC, SPDRP_DRIVER
                if(name.Length==0) continue;
                if(CM_Get_DevNode_Status(out uint flags,out uint code,info.Instance,0)!=0)
                {
                    // This card still counts towards an ambiguous name match.
                    result.Add(new(name,"",false,0,StatusKnown:false));
                    continue;
                }
                string version="";
                if(driverKey.StartsWith(display.ToString("B")+"\\",StringComparison.OrdinalIgnoreCase))
                {
                    using var key=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\"+driverKey);
                    if(key?.GetValue("DriverVersion") is string value && Version.TryParse(value,out _)) version=value;
                }
                result.Add(new(name,version,(flags&8)!=0,(flags&0x400)!=0?code:0));
            }
        }
        finally { SetupDiDestroyDeviceInfoList(devices); }
        return result;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct DeviceInfo { public uint Size; public Guid Class; public uint Instance; public nint Reserved; }
    [DllImport("setupapi.dll",ExactSpelling=true)]
    static extern nint SetupDiGetClassDevsW(ref Guid deviceClass,nint enumerator,nint window,uint flags);
    [DllImport("setupapi.dll")]
    static extern bool SetupDiEnumDeviceInfo(nint list,uint index,ref DeviceInfo info);
    [DllImport("setupapi.dll",ExactSpelling=true)]
    static extern bool SetupDiGetDeviceRegistryPropertyW(nint list,ref DeviceInfo info,uint property,
        out uint type,[Out] byte[] value,uint size,out uint required);
    [DllImport("setupapi.dll")]
    static extern bool SetupDiDestroyDeviceInfoList(nint list);
    [DllImport("cfgmgr32.dll")]
    static extern uint CM_Get_DevNode_Status(out uint flags,out uint problem,uint instance,uint options);
}
