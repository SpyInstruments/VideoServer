using System;

namespace Interfaces
{
    /// <summary>
    /// Frame source implemented by a camera plugin (SourceTypes.EXTERNAL), for cameras that are not
    /// read through HTTP / LibVLC: a vendor SDK, a rendered web page, ...
    /// The pipeline around it (recording, motion detection, YOLO, viewer) stays in Interfaces.
    /// </summary>
    public interface IFrameSource
    {
        /// <summary>
        /// New frame. Raised on the source's own thread. The bitmap belongs to the source and is only
        /// valid while the handler runs: handlers copy what they need.
        /// </summary>
        event CameraEventHandler NewFrame;

        /// <summary>
        /// Error the user should see (wrong login, missing SDK, ...). The source keeps retrying by itself
        /// if it can; the receiver decides how often to show the message.
        /// </summary>
        event Action<string> Error;

        /// <summary>
        /// Start receiving frames. Must not block for long: connect on a worker thread.
        /// </summary>
        void Start();

        /// <summary>
        /// Stop receiving frames and release resources. Must return quickly (called from the UI thread);
        /// no NewFrame is raised after the worker has finished.
        /// </summary>
        void Stop();
    }

    /// <summary>
    /// Implemented by an ISourceAdaptee whose SourceType can be EXTERNAL.
    /// One ISourceAdaptee instance is shared by all cameras of its type, so the source must be built
    /// from the camera passed in (camera.Configuration, Login, Password, ...), not from the adaptee's fields.
    /// </summary>
    public interface IFrameSourceFactory
    {
        /// <summary>
        /// Create a frame source for this camera, or null if it is not available in this build
        /// </summary>
        IFrameSource CreateFrameSource(CameraAdapter camera);
    }
}
