using System.Diagnostics;
using System.IO.Pipes;
using System.Text;
using Microsoft.UI.Dispatching;

namespace Unplug.App;

/// <summary>Connection to the background process. Starts it when it is not running.</summary>
public sealed class Client(DispatcherQueue ui)
{
    StreamWriter? _writer;
    string _language = Loc.Setting;

    public AppState State { get; private set; } = new();
    public bool Connected { get; private set; }
    /// <summary>Raised on the UI thread.</summary>
    public event Action? Changed;
    /// <summary>Raised on the UI thread, before <see cref="Changed"/>.</summary>
    public event Action? LanguageChanged;

    public async void Start()
    {
#if UITEST
        UiTest.Start(Publish);
        return;
#pragma warning disable CS0162
#endif
        while (true)
        {
            try
            {
                using var pipe = new NamedPipeClientStream(".", Protocol.PipeName, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                try { await pipe.ConnectAsync(500); }
                catch (TimeoutException)
                {
                    StartBackground();
                    await pipe.ConnectAsync(10_000);
                }
                using var reader = new StreamReader(pipe, Encoding.UTF8);
                _writer = new StreamWriter(pipe, new UTF8Encoding(false)) { AutoFlush = true };
                while (await reader.ReadLineAsync() is { } line)
                    if (Protocol.DecodeState(line) is { } state) Publish(state, true);
            }
            catch (Exception e) when (e is IOException or TimeoutException or UnauthorizedAccessException or System.Text.Json.JsonException) { Debug.WriteLine(e); }
            _writer = null;
            Publish(State, false);
            await Task.Delay(1000);
        }
    }

    void Publish(AppState state, bool connected) => ui.TryEnqueue(() =>
    {
        State = state;
        Connected = connected;
        if (connected && _language != state.Settings.Language)
        {
            Loc.Use(_language = state.Settings.Language);
            App.UseLanguageForControls();
            LanguageChanged?.Invoke();
        }
        Changed?.Invoke();
    });

    static void StartBackground()
    {
        try { Process.Start(new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "Unplug.Tray.exe")) { UseShellExecute = false })?.Dispose(); }
        catch (System.ComponentModel.Win32Exception e) { Debug.WriteLine(e); }
    }

    public void Send(Command command)
    {
#if UITEST
        UiTest.Run(command);
#endif
        try { _writer?.WriteLine(Protocol.Encode(command)); }
        catch (Exception e) when (e is IOException or ObjectDisposedException) { Debug.WriteLine(e); }
    }
}
