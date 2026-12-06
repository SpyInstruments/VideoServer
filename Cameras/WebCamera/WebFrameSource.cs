using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Interfaces;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace WebCamera
{
    /// <summary>
    /// Opens the page in a WebView2 on its own STA thread, in a window placed outside the screen,
    /// and captures it FPS times a second
    /// </summary>
    internal sealed class WebFrameSource : IFrameSource
    {
        public event CameraEventHandler NewFrame;
        public event Action<string> Error;

        readonly WebSettings settings;
        readonly string cameraName;
        volatile bool stopped;
        CaptureForm form;

        public WebFrameSource(WebSettings settings, string cameraName)
        {
            this.settings = settings;
            this.cameraName = cameraName;
        }

        public void Start()
        {
            var thread = new Thread(() =>
            {
                try
                {
                    using (var f = new CaptureForm(this))
                    {
                        form = f;
                        if (!stopped)
                            Application.Run(f);
                    }
                }
                catch (Exception ex)
                {
                    RaiseError(ex.Message);
                }
                finally
                {
                    form = null;
                }
            })
            {
                Name = String.Format("Web[{0}]", cameraName),
                IsBackground = true,
            };
            thread.SetApartmentState(ApartmentState.STA);   // WebView2 needs STA and a message loop
            thread.Start();
        }

        public void Stop()
        {
            stopped = true;
            CaptureForm f = form;
            if (f != null && f.IsHandleCreated)
            {
                try
                {
                    f.BeginInvoke((Action)f.Close);
                }
                catch (InvalidOperationException)
                {
                    // already closing
                }
            }
        }

        void RaiseError(string message)
        {
            if (!stopped)
                Error?.Invoke(message + "\nCamera[" + cameraName + "]");
        }

        sealed class CaptureForm : Form
        {
            const string BrowserArguments =
                // keep rendering although the window is outside the screen
                "--disable-features=CalculateNativeWinOcclusion " +
                "--disable-background-timer-throttling " +
                "--disable-renderer-backgrounding " +
                "--disable-backgrounding-occluded-windows " +
                // players start without a click
                "--autoplay-policy=no-user-gesture-required";

            readonly WebFrameSource owner;
            readonly WebSettings s;
            readonly WebView2 webView = new WebView2 { Dock = DockStyle.Fill };
            readonly System.Windows.Forms.Timer captureTimer = new System.Windows.Forms.Timer();
            readonly System.Windows.Forms.Timer cropTimer = new System.Windows.Forms.Timer { Interval = 2000 };
            readonly System.Windows.Forms.Timer reloadTimer = new System.Windows.Forms.Timer();
            bool capturing;
            // element to cut out, in CSS pixels, and the page width in CSS pixels
            RectangleF cropCss = RectangleF.Empty;
            float pageWidthCss;

            public CaptureForm(WebFrameSource owner)
            {
                this.owner = owner;
                s = owner.settings;

                FormBorderStyle = FormBorderStyle.None;
                ShowInTaskbar = false;
                StartPosition = FormStartPosition.Manual;
                ClientSize = new Size(s.Width, s.Height);
                Rectangle screens = SystemInformation.VirtualScreen;
                Location = new Point(screens.Left - s.Width - 200, screens.Top);
                Controls.Add(webView);

                captureTimer.Interval = Math.Max(40, 1000 / Math.Max(1, s.Fps));
                captureTimer.Tick += async (o, e) => await CaptureAsync();
                cropTimer.Tick += async (o, e) => await UpdateCropAsync();
                reloadTimer.Tick += (o, e) => webView.CoreWebView2?.Reload();
            }

            protected override bool ShowWithoutActivation => true;

            protected override CreateParams CreateParams
            {
                get
                {
                    CreateParams cp = base.CreateParams;
                    cp.ExStyle |= 0x00000080 /* WS_EX_TOOLWINDOW: not in Alt+Tab */ |
                                  0x08000000 /* WS_EX_NOACTIVATE */;
                    return cp;
                }
            }

            protected override async void OnLoad(EventArgs e)
            {
                base.OnLoad(e);
                if (owner.stopped)
                {
                    Close();
                    return;
                }

                try
                {
                    string dataDir = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        "VideoServer", "WebView2Cam");
                    var env = await CoreWebView2Environment.CreateAsync(null, dataDir,
                        new CoreWebView2EnvironmentOptions(BrowserArguments));
                    await webView.EnsureCoreWebView2Async(env);
                }
                catch (WebView2RuntimeNotFoundException)
                {
                    owner.RaiseError(Interfaces.L.T("Не встановлено Microsoft Edge WebView2 Runtime."));
                    Close();
                    return;
                }
                catch (Exception ex)
                {
                    owner.RaiseError("WebView2: " + ex.Message);
                    Close();
                    return;
                }
                if (owner.stopped || IsDisposed)
                {
                    Close();
                    return;
                }

                CoreWebView2 core = webView.CoreWebView2;
                core.IsMuted = true;
                core.Settings.AreDefaultContextMenusEnabled = false;
                core.Settings.IsStatusBarEnabled = false;
                core.Settings.AreDevToolsEnabled = false;

                core.BasicAuthenticationRequested += (o, args) =>
                {
                    if (!String.IsNullOrEmpty(s.Login))
                    {
                        args.Response.UserName = s.Login;
                        args.Response.Password = s.Password ?? "";
                    }
                };
                // pop-ups (ads, "open player") stay out
                core.NewWindowRequested += (o, args) => args.Handled = true;
                core.NavigationCompleted += (o, args) =>
                {
                    if (!args.IsSuccess && !owner.stopped)
                    {
                        owner.RaiseError(String.Format(Interfaces.L.T("Не вдалося відкрити сторінку ({0})."), args.WebErrorStatus));
                        RetryLater();
                    }
                };
                core.ProcessFailed += (o, args) =>
                {
                    owner.RaiseError(Interfaces.L.T("Процес браузера завершився: ") + args.ProcessFailedKind);
                    RetryLater();
                };

                try
                {
                    core.Navigate(NormalizeUrl(s.Url));
                }
                catch (ArgumentException)
                {
                    owner.RaiseError(Interfaces.L.T("Невірне посилання: ") + s.Url);
                    Close();
                    return;
                }

                captureTimer.Start();
                if (!String.IsNullOrEmpty(s.Selector))
                    cropTimer.Start();
                if (s.ReloadMinutes > 0)
                {
                    reloadTimer.Interval = (int)Math.Min(s.ReloadMinutes * 60000L, int.MaxValue);
                    reloadTimer.Start();
                }
            }

            static string NormalizeUrl(string url)
            {
                url = url.Trim();
                return url.Contains("://") ? url : "http://" + url;
            }

            void RetryLater()
            {
                var retry = new System.Windows.Forms.Timer { Interval = 30000 };
                retry.Tick += (o, e) =>
                {
                    retry.Dispose();
                    if (!owner.stopped && !IsDisposed)
                        webView.CoreWebView2?.Reload();
                };
                retry.Start();
            }

            async Task CaptureAsync()
            {
                CoreWebView2 core = webView.CoreWebView2;
                if (capturing || owner.stopped || core == null)
                    return;

                capturing = true;
                try
                {
                    using (var ms = new MemoryStream())
                    {
                        await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Jpeg, ms);
                        if (owner.stopped || ms.Length == 0)
                            return;

                        ms.Position = 0;
                        using (var page = new Bitmap(ms))
                        {
                            Rectangle crop = CropRectangle(page.Size);
                            if (crop.IsEmpty)
                            {
                                owner.NewFrame?.Invoke(owner, new CameraEventArgs(page));
                            }
                            else
                            {
                                using (Bitmap part = page.Clone(crop, PixelFormat.Format24bppRgb))
                                    owner.NewFrame?.Invoke(owner, new CameraEventArgs(part));
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine("Web capture: " + ex.Message);
                }
                finally
                {
                    capturing = false;
                }
            }

            Rectangle CropRectangle(Size image)
            {
                if (cropCss.IsEmpty || pageWidthCss <= 0)
                    return Rectangle.Empty;

                // the capture is in device pixels, the element position in CSS pixels
                float scale = image.Width / pageWidthCss;
                var r = Rectangle.Round(new RectangleF(cropCss.X * scale, cropCss.Y * scale,
                                                       cropCss.Width * scale, cropCss.Height * scale));
                r.Intersect(new Rectangle(Point.Empty, image));
                return r.Width >= 16 && r.Height >= 16 ? r : Rectangle.Empty;
            }

            async Task UpdateCropAsync()
            {
                CoreWebView2 core = webView.CoreWebView2;
                if (core == null || owner.stopped)
                    return;
                try
                {
                    string script =
                        "(() => { const e = document.querySelector(" + JsString(s.Selector) + ");" +
                        " if (!e) return null; const r = e.getBoundingClientRect();" +
                        " return [r.left, r.top, r.width, r.height, window.innerWidth]; })()";
                    string json = await core.ExecuteScriptAsync(script);
                    ParseCrop(json);
                }
                catch (Exception ex)
                {
                    // invalid selector: whole page
                    Console.WriteLine("Web crop: " + ex.Message);
                    cropCss = RectangleF.Empty;
                }
            }

            void ParseCrop(string json)
            {
                cropCss = RectangleF.Empty;
                if (String.IsNullOrEmpty(json) || !json.StartsWith("["))
                    return;

                string[] parts = json.Trim('[', ']').Split(',');
                if (parts.Length != 5)
                    return;
                var v = new float[5];
                for (int i = 0; i < 5; i++)
                    if (!float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out v[i]))
                        return;

                pageWidthCss = v[4];
                cropCss = new RectangleF(v[0], v[1], v[2], v[3]);
            }

            static string JsString(string text)
            {
                var sb = new StringBuilder("\"");
                foreach (char c in text)
                {
                    if (c == '"' || c == '\\') sb.Append('\\').Append(c);
                    else if (c < 0x20 || c == (char)0x2028 || c == (char)0x2029) sb.AppendFormat("\\u{0:x4}", (int)c);
                    else sb.Append(c);
                }
                return sb.Append('"').ToString();
            }

            protected override void OnFormClosed(FormClosedEventArgs e)
            {
                captureTimer.Stop();
                cropTimer.Stop();
                reloadTimer.Stop();
                base.OnFormClosed(e);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    captureTimer.Dispose();
                    cropTimer.Dispose();
                    reloadTimer.Dispose();
                }
                base.Dispose(disposing);
            }
        }
    }
}
