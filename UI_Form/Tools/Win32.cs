using System;
using System.Collections.Generic;
using System.Text;
using System.Runtime.InteropServices;

namespace VideoServer.Tools
{
    

    /// <summary>
    /// Some Win32 API functions
    /// </summary>
    public class Win32
    {
        // GetSystemMetrics - retrieve various system metrics and
        // system configuration settings
        [DllImport("user32.dll")]
        public static extern int GetSystemMetrics(
            [MarshalAs(UnmanagedType.I4)] SystemMetrics metric);

        // StrCmpLogicalW - case-insensitive compare used by Explorer,
        // numbers are compared by value (cam9 goes before cam10)
        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        public static extern int StrCmpLogicalW(string x, string y);

        // System metrics
        public enum SystemMetrics
        {
            CXSCREEN = 0,
            CYSCREEN = 1,
            CYCAPTION = 4,
            CYMENU = 15,
            CXFRAME = 32,
            CYFRAME = 33
        }
    }
}
