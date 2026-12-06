#if DEBUG
// Dahua NetSDK (private protocol, port 37777) - Debug builds only.
// Dahua's DLLs are proprietary and are not in the repository or the installer: the user puts the
// x64 NetSDK DLLs (dhnetsdk.dll, dhplay.dll and their dependencies) next to VideoServer.exe,
// into a DahuaSDK subfolder, or into the folder named by the DAHUA_NETSDK_DIR environment variable.
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using Interfaces;

namespace Dahua
{
    internal sealed class NetSdkSource : IFrameSource
    {
        public event CameraEventHandler NewFrame;
        public event Action<string> Error;

        readonly string host, login, password, cameraName;
        readonly int port, channel, subtype;

        readonly ManualResetEvent stopEvent = new ManualResetEvent(false);
        volatile bool stopped;
        Thread thread;

        // keep delegates referenced while the SDK can call them
        Native.fRealDataCallBackEx2 realDataCallback;
        Native.fDecCBFun decodeCallback;

        int playPort = -1;
        Bitmap frame;

        public NetSdkSource(string host, int port, string login, string password, int channel, int subtype, string cameraName)
        {
            this.host = (host ?? "").Trim();
            this.port = port;
            this.login = login ?? "";
            this.password = password ?? "";
            this.channel = channel;
            this.subtype = subtype;
            this.cameraName = cameraName;
        }

        public void Start()
        {
            thread = new Thread(WorkerThread)
            {
                Name = String.Format("Dahua NetSDK[{0}]", cameraName),
                IsBackground = true,
            };
            thread.Start();
        }

        public void Stop()
        {
            stopped = true;
            stopEvent.Set();    // the worker releases everything; no join on the UI thread
        }

        void WorkerThread()
        {
            IntPtr loginId = IntPtr.Zero;
            IntPtr realHandle = IntPtr.Zero;
            try
            {
                string sdkError = Sdk.EnsureInitialized();
                if (sdkError != null)
                {
                    Error?.Invoke(sdkError);
                    return;
                }

                // login, retry until it works or the camera is stopped
                while (!stopped)
                {
                    var deviceInfo = Marshal.AllocHGlobal(1024);    // NET_DEVICEINFO_Ex, bigger than needed
                    try
                    {
                        for (int i = 0; i < 1024; i++) Marshal.WriteByte(deviceInfo, i, 0);
                        loginId = Native.CLIENT_LoginEx2(host, (ushort)port, login, password,
                                                         0 /* EM_LOGIN_SPEC_CAP_TCP */, IntPtr.Zero, deviceInfo, out int err);
                        if (loginId != IntPtr.Zero)
                            break;
                        Error?.Invoke(String.Format("Dahua {0}:{1}: {2}\nCamera[{3}]", host, port, LoginError(err), cameraName));
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(deviceInfo);
                    }
                    if (stopEvent.WaitOne(10000))
                        return;
                }
                if (stopped)
                    return;

                // decoder: stream in, YUV frames out
                if (!Native.PLAY_GetFreePort(out playPort))
                {
                    playPort = -1;
                    Error?.Invoke(Interfaces.L.T("dhplay: немає вільного порту декодера"));
                    return;
                }
                Native.PLAY_SetStreamOpenMode(playPort, 0 /* STREAME_REALTIME */);
                if (!Native.PLAY_OpenStream(playPort, IntPtr.Zero, 0, 2 * 1024 * 1024))
                {
                    Error?.Invoke(Interfaces.L.T("dhplay: PLAY_OpenStream не вдався"));
                    return;
                }
                decodeCallback = OnDecoded;
                Native.PLAY_SetDecCallBackEx(playPort, decodeCallback, IntPtr.Zero);
                Native.PLAY_Play(playPort, IntPtr.Zero);

                // live stream without a window, raw data goes to the decoder
                int playType = subtype == 1 ? 3 /* DH_RType_Realplay_1 */ : 0 /* DH_RType_Realplay */;
                realHandle = Native.CLIENT_RealPlayEx(loginId, channel - 1, IntPtr.Zero, playType);
                if (realHandle == IntPtr.Zero)
                {
                    Error?.Invoke(String.Format(Interfaces.L.T("Dahua: не вдалося відкрити канал {0} (код {1:X})\nCamera[{2}]"),
                                                channel, Native.CLIENT_GetLastError(), cameraName));
                    return;
                }
                realDataCallback = OnRealData;
                Native.CLIENT_SetRealDataCallBackEx2(realHandle, realDataCallback, IntPtr.Zero, 0x00000001 /* raw data */);

                // the SDK reconnects by itself (CLIENT_SetAutoReconnect)
                stopEvent.WaitOne();
            }
            catch (Exception ex)
            {
                Error?.Invoke("Dahua NetSDK: " + ex.Message);
            }
            finally
            {
                stopped = true;
                try
                {
                    if (realHandle != IntPtr.Zero)
                        Native.CLIENT_StopRealPlayEx(realHandle);
                    if (playPort >= 0)
                    {
                        Native.PLAY_Stop(playPort);
                        Native.PLAY_CloseStream(playPort);
                        Native.PLAY_ReleasePort(playPort);
                    }
                    if (loginId != IntPtr.Zero)
                        Native.CLIENT_Logout(loginId);
                }
                catch (Exception ex)
                {
                    Console.WriteLine(ex.Message);
                }
                lock (this)
                {
                    frame?.Dispose();
                    frame = null;
                }
            }
        }

        static string LoginError(int err)
        {
            switch (err)
            {
                case 1: return Interfaces.L.T("невірний пароль");
                case 2: return Interfaces.L.T("немає такого користувача");
                case 3: return Interfaces.L.T("немає відповіді (таймаут)");
                case 4: return Interfaces.L.T("користувач уже ввійшов");
                case 5: return Interfaces.L.T("обліковий запис заблоковано");
                case 6: return Interfaces.L.T("користувач у чорному списку");
                case 7: return Interfaces.L.T("пристрій зайнятий");
                case 9: return Interfaces.L.T("забагато підключень");
                default: return Interfaces.L.T("помилка входу, код ") + err;
            }
        }

        void OnRealData(IntPtr realHandle, uint dataType, IntPtr buffer, uint size, IntPtr param, IntPtr user)
        {
            if (stopped || dataType != 0 || playPort < 0)
                return;
            Native.PLAY_InputData(playPort, buffer, size);
        }

        /// <summary>
        /// Decoder thread: I420 (Y, U, V planes) to a 24 bpp bitmap
        /// </summary>
        unsafe void OnDecoded(int port, IntPtr buffer, int size, ref Native.FRAME_INFO info, IntPtr user, int reserved)
        {
            if (stopped || info.nType != 3 /* T_YV12 */)
                return;

            int w = info.nWidth, h = info.nHeight;
            if (w <= 0 || h <= 0 || size < w * h * 3 / 2)
                return;

            lock (this)
            {
                if (stopped)
                    return;
                if (frame == null || frame.Width != w || frame.Height != h)
                {
                    frame?.Dispose();
                    frame = new Bitmap(w, h, PixelFormat.Format24bppRgb);
                }

                BitmapData data = frame.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format24bppRgb);
                try
                {
                    byte* yPlane = (byte*)buffer;
                    byte* uPlane = yPlane + w * h;
                    byte* vPlane = uPlane + (w / 2) * (h / 2);
                    int cw = w / 2;

                    for (int y = 0; y < h; y++)
                    {
                        byte* dst = (byte*)data.Scan0 + y * data.Stride;
                        byte* yRow = yPlane + y * w;
                        byte* uRow = uPlane + (y / 2) * cw;
                        byte* vRow = vPlane + (y / 2) * cw;
                        for (int x = 0; x < w; x++)
                        {
                            int c = yRow[x] - 16;
                            int d = uRow[x >> 1] - 128;
                            int e = vRow[x >> 1] - 128;
                            int c298 = 298 * c + 128;
                            dst[0] = Clamp((c298 + 516 * d) >> 8);             // B
                            dst[1] = Clamp((c298 - 100 * d - 208 * e) >> 8);   // G
                            dst[2] = Clamp((c298 + 409 * e) >> 8);             // R
                            dst += 3;
                        }
                    }
                }
                finally
                {
                    frame.UnlockBits(data);
                }

                NewFrame?.Invoke(this, new CameraEventArgs(frame));
            }
        }

        static byte Clamp(int v)
        {
            return (byte)(v < 0 ? 0 : v > 255 ? 255 : v);
        }

        /// <summary>
        /// Finds and loads the SDK DLLs, CLIENT_Init once per process
        /// </summary>
        static class Sdk
        {
            static readonly object sync = new object();
            static bool initialized;
            static Native.fDisConnect disconnect;
            static Native.fHaveReConnect reconnect;

            public static string EnsureInitialized()
            {
                lock (sync)
                {
                    if (initialized)
                        return null;

                    string dir = FindSdkDir();
                    if (dir == null)
                        return Interfaces.L.T("Не знайдено Dahua NetSDK (dhnetsdk.dll, dhplay.dll, x64).\n") +
                               Interfaces.L.T("Покладіть DLL з SDK у папку програми, у підпапку DahuaSDK ") +
                               Interfaces.L.T("або вкажіть папку у змінній середовища DAHUA_NETSDK_DIR.");

                    // dependencies are resolved from the SDK folder
                    foreach (string dll in new[] { "dhplay.dll", "dhnetsdk.dll" })
                        if (Native.LoadLibraryEx(Path.Combine(dir, dll), IntPtr.Zero, 0x00000008 /* LOAD_WITH_ALTERED_SEARCH_PATH */) == IntPtr.Zero)
                            return String.Format(Interfaces.L.T("Не вдалося завантажити {0} (код {1}). Потрібна x64-версія SDK."),
                                                 Path.Combine(dir, dll), Marshal.GetLastWin32Error());

                    disconnect = (id, ip, p, user) => Console.WriteLine("Dahua: disconnected " + Marshal.PtrToStringAnsi(ip));
                    reconnect = (id, ip, p, user) => Console.WriteLine("Dahua: reconnected " + Marshal.PtrToStringAnsi(ip));
                    if (!Native.CLIENT_Init(disconnect, IntPtr.Zero))
                        return Interfaces.L.T("Dahua NetSDK: CLIENT_Init не вдався");
                    Native.CLIENT_SetConnectTime(5000, 1);
                    Native.CLIENT_SetAutoReconnect(reconnect, IntPtr.Zero);

                    initialized = true;
                    return null;
                }
            }

            static string FindSdkDir()
            {
                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                foreach (string dir in new[]
                {
                    Environment.GetEnvironmentVariable("DAHUA_NETSDK_DIR"),
                    Path.Combine(baseDir, "DahuaSDK"),
                    baseDir,
                })
                {
                    if (!String.IsNullOrEmpty(dir) &&
                        File.Exists(Path.Combine(dir, "dhnetsdk.dll")) &&
                        File.Exists(Path.Combine(dir, "dhplay.dll")))
                        return dir;
                }
                return null;
            }
        }

        /// <summary>
        /// dhnetsdk.h / dhplay.h, x64 (LLONG and LDWORD are 64-bit: IntPtr)
        /// </summary>
        static class Native
        {
            const string NetSdk = "dhnetsdk.dll";
            const string PlaySdk = "dhplay.dll";

            [UnmanagedFunctionPointer(CallingConvention.StdCall)]
            public delegate void fDisConnect(IntPtr loginId, IntPtr dvrIp, int dvrPort, IntPtr user);

            [UnmanagedFunctionPointer(CallingConvention.StdCall)]
            public delegate void fHaveReConnect(IntPtr loginId, IntPtr dvrIp, int dvrPort, IntPtr user);

            [UnmanagedFunctionPointer(CallingConvention.StdCall)]
            public delegate void fRealDataCallBackEx2(IntPtr realHandle, uint dataType, IntPtr buffer, uint bufSize, IntPtr param, IntPtr user);

            [UnmanagedFunctionPointer(CallingConvention.StdCall)]
            public delegate void fDecCBFun(int port, IntPtr buffer, int size, ref FRAME_INFO frameInfo, IntPtr user, int reserved2);

            [StructLayout(LayoutKind.Sequential)]
            public struct FRAME_INFO
            {
                public int nWidth;
                public int nHeight;
                public int nStamp;
                public int nType;
                public int nFrameRate;
                public uint dwFrameNum;
            }

            [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
            public static extern IntPtr LoadLibraryEx(string fileName, IntPtr file, uint flags);

            [DllImport(NetSdk)] [return: MarshalAs(UnmanagedType.Bool)]
            public static extern bool CLIENT_Init(fDisConnect cbDisConnect, IntPtr user);

            [DllImport(NetSdk)]
            public static extern void CLIENT_SetConnectTime(int waitTime, int tryTimes);

            [DllImport(NetSdk)]
            public static extern void CLIENT_SetAutoReconnect(fHaveReConnect cbAutoConnect, IntPtr user);

            [DllImport(NetSdk)]
            public static extern uint CLIENT_GetLastError();

            [DllImport(NetSdk, CharSet = CharSet.Ansi)]
            public static extern IntPtr CLIENT_LoginEx2(string dvrIp, ushort dvrPort, string userName, string password,
                                                        int specCap, IntPtr capParam, IntPtr deviceInfo, out int error);

            [DllImport(NetSdk)] [return: MarshalAs(UnmanagedType.Bool)]
            public static extern bool CLIENT_Logout(IntPtr loginId);

            [DllImport(NetSdk)]
            public static extern IntPtr CLIENT_RealPlayEx(IntPtr loginId, int channelId, IntPtr hWnd, int realPlayType);

            [DllImport(NetSdk)] [return: MarshalAs(UnmanagedType.Bool)]
            public static extern bool CLIENT_StopRealPlayEx(IntPtr realHandle);

            [DllImport(NetSdk)] [return: MarshalAs(UnmanagedType.Bool)]
            public static extern bool CLIENT_SetRealDataCallBackEx2(IntPtr realHandle, fRealDataCallBackEx2 cbRealData, IntPtr user, uint flag);

            [DllImport(PlaySdk)] [return: MarshalAs(UnmanagedType.Bool)]
            public static extern bool PLAY_GetFreePort(out int port);

            [DllImport(PlaySdk)] [return: MarshalAs(UnmanagedType.Bool)]
            public static extern bool PLAY_ReleasePort(int port);

            [DllImport(PlaySdk)] [return: MarshalAs(UnmanagedType.Bool)]
            public static extern bool PLAY_SetStreamOpenMode(int port, uint mode);

            [DllImport(PlaySdk)] [return: MarshalAs(UnmanagedType.Bool)]
            public static extern bool PLAY_OpenStream(int port, IntPtr fileHeadBuf, uint size, uint bufPoolSize);

            [DllImport(PlaySdk)] [return: MarshalAs(UnmanagedType.Bool)]
            public static extern bool PLAY_CloseStream(int port);

            [DllImport(PlaySdk)] [return: MarshalAs(UnmanagedType.Bool)]
            public static extern bool PLAY_SetDecCallBackEx(int port, fDecCBFun decCBFun, IntPtr user);

            [DllImport(PlaySdk)] [return: MarshalAs(UnmanagedType.Bool)]
            public static extern bool PLAY_Play(int port, IntPtr hWnd);

            [DllImport(PlaySdk)] [return: MarshalAs(UnmanagedType.Bool)]
            public static extern bool PLAY_Stop(int port);

            [DllImport(PlaySdk)] [return: MarshalAs(UnmanagedType.Bool)]
            public static extern bool PLAY_InputData(int port, IntPtr buffer, uint size);
        }
    }
}
#endif
