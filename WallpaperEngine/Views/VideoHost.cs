using System;
using Avalonia.Controls;
using Avalonia.Platform;

namespace WallpaperEngine.Views
{
    public class VideoHost : NativeControlHost
    {
        public event Action<IntPtr>? HandleCreated;

        protected override IPlatformHandle CreateNativeControlCore(IPlatformHandle parent)
        {
            var handle = base.CreateNativeControlCore(parent);
            HandleCreated?.Invoke(handle.Handle);
            return handle;
        }
    }
}
