using Dqix.Rendering;
using Dqix.Rendering.OpenGL;

namespace DqixAvalonia.Controls;

/// <summary>Single Avalonia GPU path backed by the shared WGL/EGL OpenGL renderer.</summary>
public sealed class DqixOpenGlViewportRenderer : IDisposable
{
    private readonly Func<IRenderBackend> _createBackend;
    private IRenderBackend? _backend;
    private RenderScene? _scene;
    private bool _disposed;

    public string Status { get; private set; } = "OpenGL renderer not initialized.";
    public bool IsAvailable => _backend?.IsInitialized == true;

    public DqixOpenGlViewportRenderer() : this(() => new OpenGLRenderBackend()) { }

    public DqixOpenGlViewportRenderer(Func<IRenderBackend> createBackend)
    {
        _createBackend = createBackend ?? throw new ArgumentNullException(nameof(createBackend));
    }

    public bool TryRender(RenderScene scene, RenderCamera camera, RenderFrameOptions options, out RenderFrameResult? frame)
    {
        frame = null;
        if (_disposed) { Status = "GPU unavailable: renderer is disposed."; return false; }
        if (scene is null || camera is null || options is null)
        {
            Status = "GPU unavailable: a render scene, camera, and frame options are required.";
            return false;
        }

        try
        {
            if (_backend is null)
            {
                _backend = _createBackend();
                _backend.Initialize();
                Status = _backend.DescribeDevice();
            }

            if (!ReferenceEquals(_scene, scene) || !_backend.HasScene)
            {
                _backend.ReleaseScene();
                _backend.UploadScene(scene);
                _scene = scene;
            }
            else if (_backend is IRenderSceneUpdateBackend updateBackend)
            {
                updateBackend.UpdateScene(scene);
            }

            frame = _backend.RenderFrame(camera, options);
            Status = _backend.DescribeDevice();
            return frame.PixelsRgba is { Length: > 0 };
        }
        catch (Exception error)
        {
            Status = "GPU unavailable: " + error.GetBaseException().Message;
            DisposeBackend();
            return false;
        }
        finally
        {
            if (_backend is OpenGLRenderBackend openGl)
            {
                try { openGl.ReleaseCurrent(); }
                catch (Exception error) { Status = "GPU unavailable: " + error.GetBaseException().Message; }
            }
        }
    }

    private void DisposeBackend()
    {
        try { _backend?.Dispose(); } catch { }
        _backend = null;
        _scene = null;
    }

    /// <summary>Releases uploaded GPU scene, target, and context while keeping the wrapper reusable.</summary>
    public void Reset()
    {
        if (_disposed) return;
        DisposeBackend();
        Status = "OpenGL renderer reset; it will initialize on the next frame.";
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        DisposeBackend();
    }
}
