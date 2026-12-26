using System.Diagnostics;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using InstagramDesktop.Core.Interfaces;
using InstagramDesktop.Core.Models;

namespace InstagramDesktop.Infrastructure.Integration;

/// <summary>
/// Runs the local Python service and talks to it. The startup handshake is described in
/// integration/instagram_service/app/main.py.
/// </summary>
public sealed class IntegrationService(IntegrationServiceOptions options) : IIntegrationService
{
    private const int MaxRestarts = 3;

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower) },
    };

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly CancellationTokenSource _disposed = new();
    private Process? _process;
    private HttpClient? _http;
    private Task? _monitor;

    public event Action? StateChanged;

    public ServiceState State { get; private set; }

    public string? LastError { get; private set; }

    /// <summary>Lets tests simulate a crash.</summary>
    internal Process? ServiceProcess => _process;

    public async Task StartAsync()
    {
        await _gate.WaitAsync(_disposed.Token).ConfigureAwait(false);
        try
        {
            if (State != ServiceState.Running)
            {
                await LaunchAsync().ConfigureAwait(false);
                _monitor ??= MonitorAsync(_disposed.Token);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<IReadOnlyList<FeatureCapability>> GetCapabilitiesAsync(CancellationToken cancellationToken = default) =>
        (await GetAsync<CapabilitiesResponse>("api/capabilities", cancellationToken).ConfigureAwait(false)).Features;

    public async ValueTask DisposeAsync()
    {
        if (_disposed.IsCancellationRequested)
        {
            return;
        }

        await _disposed.CancelAsync().ConfigureAwait(false);
        if (_monitor is not null)
        {
            await _monitor.ConfigureAwait(false);
        }

        await _gate.WaitAsync().ConfigureAwait(false);
        await StopProcessAsync().ConfigureAwait(false);
        SetState(ServiceState.Stopped);
    }

    private async Task LaunchAsync()
    {
        SetState(ServiceState.Starting);
        try
        {
            if (!File.Exists(options.PythonPath))
            {
                throw new IntegrationServiceException(
                    $"The Python environment is missing at {options.PythonPath}. Run scripts\\setup.ps1 to create it.");
            }

            var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            _process = Process.Start(new ProcessStartInfo(options.PythonPath, ["-m", "app.main"])
            {
                WorkingDirectory = options.ServiceDirectory,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardInputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            })!;
            _process.ErrorDataReceived += (_, e) =>
            {
                if (e.Data is not null)
                {
                    Trace.WriteLine($"[python] {e.Data}");
                }
            };
            _process.BeginErrorReadLine();

            // The token goes over stdin because other programs can read a command line.
            await _process.StandardInput.WriteLineAsync(token).ConfigureAwait(false);
            await _process.StandardInput.FlushAsync().ConfigureAwait(false);

            var handshake = await _process.StandardOutput.ReadLineAsync()
                .WaitAsync(options.StartupTimeout, _disposed.Token).ConfigureAwait(false)
                ?? throw new IntegrationServiceException("The integration service exited while starting. See the log for details.");
            var port = JsonSerializer.Deserialize<Handshake>(handshake, Json)!.Port;

            // No proxy: requests carry the session token and must never leave this PC.
            _http = new HttpClient(new SocketsHttpHandler { UseProxy = false })
            {
                BaseAddress = new Uri($"http://127.0.0.1:{port}/"),
                Timeout = options.RequestTimeout,
            };
            _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            await CheckHealthAsync(_disposed.Token).ConfigureAwait(false);
            SetState(ServiceState.Running);
        }
        catch (OperationCanceledException) when (_disposed.IsCancellationRequested)
        {
            // Shutting down. DisposeAsync cleans up.
        }
        catch (Exception ex)
        {
            Trace.TraceError($"Integration service failed to start: {ex}");
            await StopProcessAsync().ConfigureAwait(false);
            SetState(ServiceState.Faulted, ex is TimeoutException
                ? $"The integration service did not start within {options.StartupTimeout.TotalSeconds:0} seconds."
                : ex.Message);
        }
    }

    private async Task MonitorAsync(CancellationToken cancellationToken)
    {
        var restarts = 0;
        using var timer = new PeriodicTimer(options.HealthInterval);
        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
            {
                await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
                try
                {
                    if (State != ServiceState.Running)
                    {
                        restarts = 0;
                        continue;
                    }

                    try
                    {
                        await CheckHealthAsync(cancellationToken).ConfigureAwait(false);
                        restarts = 0;
                    }
                    catch (IntegrationServiceException ex)
                    {
                        Trace.TraceWarning($"Integration service health check failed: {ex.Message}");

                        // Nobody may ask it while its process is gone.
                        SetState(ServiceState.Starting);
                        await StopProcessAsync().ConfigureAwait(false);
                        if (++restarts > MaxRestarts)
                        {
                            SetState(ServiceState.Faulted, "The integration service keeps stopping. See the log for details.");
                        }
                        else
                        {
                            await LaunchAsync().ConfigureAwait(false);
                        }
                    }
                }
                finally
                {
                    _gate.Release();
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
    }

    private Task CheckHealthAsync(CancellationToken cancellationToken) =>
        GetAsync<HealthResponse>("api/health", cancellationToken);

    private async Task<T> GetAsync<T>(string path, CancellationToken cancellationToken)
    {
        var http = _http ?? throw new IntegrationServiceException("The integration service is not running.");
        try
        {
            using var response = await http.GetAsync(path, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadFromJsonAsync<ErrorResponse>(Json, cancellationToken).ConfigureAwait(false);
                throw new IntegrationServiceException(body?.Error.Message ?? $"The integration service returned {(int)response.StatusCode}.");
            }

            return await response.Content.ReadFromJsonAsync<T>(Json, cancellationToken).ConfigureAwait(false)
                ?? throw new IntegrationServiceException("The integration service returned an empty response.");
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new IntegrationServiceException("The integration service did not respond in time.", ex);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or IOException or ObjectDisposedException)
        {
            throw new IntegrationServiceException("The integration service could not be reached.", ex);
        }
    }

    private async Task StopProcessAsync()
    {
        _http?.Dispose();
        _http = null;
        if (_process is null)
        {
            return;
        }

        try
        {
            // Closing stdin asks the service to shut down cleanly.
            _process.StandardInput.Close();
            await _process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is TimeoutException or IOException)
        {
            _process.Kill(entireProcessTree: true);
        }

        _process.Dispose();
        _process = null;
    }

    private void SetState(ServiceState state, string? error = null)
    {
        State = state;
        LastError = error;
        StateChanged?.Invoke();
    }

    private sealed record Handshake(int Port);

    private sealed record HealthResponse(string Status);

    private sealed record CapabilitiesResponse(IReadOnlyList<FeatureCapability> Features);

    private sealed record ErrorResponse(ErrorDetail Error);

    private sealed record ErrorDetail(string Code, string Message);
}
