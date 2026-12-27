using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.UI.Composition;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics.Effects;
using Windows.UI.ViewManagement;
using WinRT;
using SystemComposition = Windows.UI.Composition;

namespace InstagramDesktop.App.Controls;

/// <summary>
/// Blurs a video. An acrylic brush can't: it only sees what the app draws itself, and Windows adds the video later.
/// So this lets Windows do the blur too. It sees nothing but videos, which makes it the wrong one for everything else.
/// </summary>
public sealed partial class VideoBlur : SystemBackdrop
{
    private const float Radius = 10;

    private static readonly UISettings WindowsSettings = new();
    private static SystemComposition.CompositionBrush? s_brush;

    protected override void OnTargetConnected(ICompositionSupportsSystemBackdrop connectedTarget, XamlRoot xamlRoot)
    {
        base.OnTargetConnected(connectedTarget, xamlRoot);

        // Without transparency effects in Windows, the tint of the button has to do.
        if (!WindowsSettings.AdvancedEffectsEnabled)
        {
            return;
        }

        try
        {
            connectedTarget.SystemBackdrop = s_brush ??= CreateBrush();
        }
        catch (Exception ex) when (ex is COMException or ArgumentException)
        {
            Trace.TraceWarning($"Videos can't be blurred: {ex.GetType().Name} {ex.HResult:X8}");
        }
    }

    protected override void OnTargetDisconnected(ICompositionSupportsSystemBackdrop disconnectedTarget)
    {
        base.OnTargetDisconnected(disconnectedTarget);

        // It may only be let go on this thread, but .NET would do that on another one and crash the app. Once closed, that is harmless.
        (disconnectedTarget as IDisposable)?.Dispose();
    }

    private static SystemComposition.CompositionEffectBrush CreateBrush()
    {
        DispatcherQueue.GetForCurrentThread().EnsureSystemDispatcherQueue();
        var compositor = new SystemComposition.Compositor();
        var brush = compositor.CreateEffectFactory(new Blur()).CreateBrush();
        brush.SetSourceParameter(Blur.Behind, compositor.CreateBackdropBrush());
        return brush;
    }

    /// <summary>How Direct2D describes an effect to the compositor. The Win2D package has this ready, but the app needs only one effect.</summary>
    [ComImport, Guid("2FC57384-A068-44D7-A331-30982FCF7177"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IGraphicsEffectD2D1Interop
    {
        void GetEffectId(out Guid id);

        void GetNamedPropertyMapping([MarshalAs(UnmanagedType.LPWStr)] string name, out uint index, out uint mapping);

        void GetPropertyCount(out uint count);

        void GetProperty(uint index, out nint value);

        void GetSource(uint index, out nint source);

        void GetSourceCount(out uint count);
    }

    private sealed partial class Blur : IGraphicsEffect, ICustomQueryInterface
    {
        public const string Behind = "Behind";

        private readonly Description _description = new();

        public string Name { get; set; } = "Blur";

        public CustomQueryInterfaceResult GetInterface(ref Guid iid, out nint ppv)
        {
            var isDescription = iid == typeof(IGraphicsEffectD2D1Interop).GUID;
            ppv = isDescription ? Marshal.GetComInterfaceForObject<Description, IGraphicsEffectD2D1Interop>(_description) : 0;
            return isDescription ? CustomQueryInterfaceResult.Handled : CustomQueryInterfaceResult.NotHandled;
        }
    }

    [ComVisible(true)]
    private sealed class Description : IGraphicsEffectD2D1Interop
    {
        private static readonly Guid GaussianBlur = new("1FEB6D69-2FE6-4AC9-8C58-1D7F93E7A6A5");
        private static readonly Guid PropertyValue = new("4BD682DD-7554-40E9-9A9B-82654EDE7E62");

        // The radius, balanced quality, and hard edges, so nothing dark comes in from outside.
        private static readonly object[] Properties = [Radius, 1u, 1u];

        // Windows asks for it twice. With a new one each time, the app crashes.
        private readonly SystemComposition.CompositionEffectSourceParameter _source = new(Blur.Behind);

        public void GetEffectId(out Guid id) => id = GaussianBlur;

        // Only an effect that is animated needs names.
        public void GetNamedPropertyMapping(string name, out uint index, out uint mapping) => throw new ArgumentException(name);

        public void GetPropertyCount(out uint count) => count = (uint)Properties.Length;

        public void GetProperty(uint index, out nint value)
        {
            var boxed = MarshalInspectable<object>.FromManaged(Properties[index]);
            var result = Marshal.QueryInterface(boxed, in PropertyValue, out value);
            Marshal.Release(boxed);
            Marshal.ThrowExceptionForHR(result);
        }

        public void GetSource(uint index, out nint source) => source = MarshalInterface<IGraphicsEffectSource>.FromManaged(_source);

        public void GetSourceCount(out uint count) => count = 1;
    }
}
