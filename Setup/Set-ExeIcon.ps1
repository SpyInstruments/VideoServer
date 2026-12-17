# Replace the icon of an exe file. Setup projects (.vdproj) cannot set the icon of setup.exe.
#   powershell -File Setup/Set-ExeIcon.ps1 -Exe Setup/Release/setup.exe -Icon UI_Form/ico/SpyInstruments.ico
param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [Parameter(Mandatory = $true)][string]$Icon
)
$ErrorActionPreference = 'Stop'

Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;

public static class ExeIcon
{
    const int RT_ICON = 3, RT_GROUP_ICON = 14;
    const uint LOAD_LIBRARY_AS_DATAFILE = 2;

    delegate bool EnumNameProc(IntPtr module, IntPtr type, IntPtr name, IntPtr param);
    delegate bool EnumLangProc(IntPtr module, IntPtr type, IntPtr name, ushort lang, IntPtr param);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr LoadLibraryEx(string file, IntPtr reserved, uint flags);
    [DllImport("kernel32.dll")]
    static extern bool FreeLibrary(IntPtr module);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern bool EnumResourceNames(IntPtr module, IntPtr type, EnumNameProc proc, IntPtr param);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern bool EnumResourceLanguages(IntPtr module, IntPtr type, IntPtr name, EnumLangProc proc, IntPtr param);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr BeginUpdateResource(string file, bool deleteExisting);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool UpdateResource(IntPtr update, IntPtr type, IntPtr name, ushort lang, byte[] data, int size);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool EndUpdateResource(IntPtr update, bool discard);

    static void Check(bool ok)
    {
        if (!ok) throw new Win32Exception(Marshal.GetLastWin32Error());
    }

    public static void Set(string exe, string ico)
    {
        // icon groups and images that are in the file now: {type, id, language}
        var old = new List<int[]>();
        IntPtr module = LoadLibraryEx(exe, IntPtr.Zero, LOAD_LIBRARY_AS_DATAFILE);
        Check(module != IntPtr.Zero);
        try
        {
            foreach (int type in new[] { RT_ICON, RT_GROUP_ICON })
                EnumResourceNames(module, (IntPtr)type, (m, t, name, p) =>
                {
                    if (((long)name >> 16) != 0)
                        throw new NotSupportedException("The exe has an icon with a text name");
                    return EnumResourceLanguages(m, t, name, (m2, t2, n2, lang, p2) =>
                    {
                        old.Add(new[] { (int)t2, (int)n2, (int)lang });
                        return true;
                    }, IntPtr.Zero);
                }, IntPtr.Zero);
        }
        finally { FreeLibrary(module); }

        // keep the id and language of the main icon (the first group)
        int[] main = old.Find(r => r[0] == RT_GROUP_ICON) ?? new[] { RT_GROUP_ICON, 1, 0 };

        byte[] file = File.ReadAllBytes(ico);
        int count = BitConverter.ToUInt16(file, 4);
        var group = new MemoryStream();
        group.Write(file, 0, 6);

        IntPtr update = BeginUpdateResource(exe, false);
        Check(update != IntPtr.Zero);
        bool done = false;
        try
        {
            foreach (int[] r in old)
                Check(UpdateResource(update, (IntPtr)r[0], (IntPtr)r[1], (ushort)r[2], null, 0));

            for (int i = 0; i < count; i++)
            {
                int entry = 6 + i * 16;
                var data = new byte[BitConverter.ToInt32(file, entry + 8)];
                Array.Copy(file, BitConverter.ToInt32(file, entry + 12), data, 0, data.Length);
                Check(UpdateResource(update, (IntPtr)RT_ICON, (IntPtr)(i + 1), (ushort)main[2], data, data.Length));

                // same entry as in the .ico file, with the image id instead of the offset
                group.Write(file, entry, 12);
                group.Write(BitConverter.GetBytes((ushort)(i + 1)), 0, 2);
            }
            Check(UpdateResource(update, (IntPtr)RT_GROUP_ICON, (IntPtr)main[1], (ushort)main[2], group.ToArray(), (int)group.Length));
            done = true;
        }
        finally
        {
            bool written = EndUpdateResource(update, !done);
            if (done) Check(written);
        }
    }
}
'@

[ExeIcon]::Set((Resolve-Path $Exe).ProviderPath, (Resolve-Path $Icon).ProviderPath)
Write-Host "Icon of $Exe replaced"
