using System;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace Interfaces
{
    /// <summary>
    /// SourceTypes.EXTERNAL: frames come from an IFrameSource made by the camera plugin.
    /// Runs them through the same recording / motion / YOLO pipeline as the other formaters.
    /// </summary>
    internal class ExternalSource : SourceFormater
    {
        public override event CameraEventHandler NewFrame;

        IFrameSource source;
        volatile bool stopped;
        int errorShown;     // 0/1, show at most one error message per Start()

        public override void Start()
        {
            stopped = false;
            errorShown = 0;

            var factory = cameraAdapter.ISourceAdaptee as IFrameSourceFactory;
            IFrameSource created = null;
            try
            {
                created = factory?.CreateFrameSource(cameraAdapter);
            }
            catch (Exception ex)
            {
                ShowError(ex.Message);
                return;
            }

            if (created == null)
            {
                ShowError(String.Format(Interfaces.L.T("Цей спосіб підключення недоступний у цій збірці.\nCamera[{0}]"),
                                        cameraAdapter.CameraName));
                return;
            }

            source = created;
            source.NewFrame += Source_NewFrame;
            source.Error += ShowError;
            source.Start();
        }

        public override void Stop()
        {
            stopped = true;
            IFrameSource s = source;
            source = null;
            if (s == null)
                return;

            s.NewFrame -= Source_NewFrame;
            s.Error -= ShowError;
            s.Stop();
        }

        public override void WorkerThread()
        {
            // the IFrameSource has its own worker
        }

        void Source_NewFrame(object sender, CameraEventArgs e)
        {
            if (stopped || e.Bitmap == null)
                return;

            try
            {
                Bitmap frame = e.Bitmap;

                if (cameraAdapter.SaveToFile)
                {
                    if (cameraAdapter.UseYOLO)
                    {
                        DetectObjects(frame);      // works on its own copy
                    }
                    else if (cameraAdapter.MoviDetect)
                    {
                        if (DetectMotion(ref frame))
                            SaveToFileJpeg(frame);
                    }
                    else
                    {
                        SaveToFileJpeg(frame);
                    }
                }

                NewFrame?.Invoke(this, new CameraEventArgs(frame));
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex.ToString());
            }
        }

        /// <summary>
        /// Show error without blocking the caller (UI thread or source thread), once per Start()
        /// </summary>
        void ShowError(string message)
        {
            Console.WriteLine(message);
            if (stopped || Interlocked.Exchange(ref errorShown, 1) != 0)
                return;

            string title = cameraAdapter?.CameraName ?? "Camera";
            ThreadPool.QueueUserWorkItem(_ => MessageBox.Show(message, title,
                MessageBoxButtons.OK, MessageBoxIcon.Warning));
        }
    }
}
