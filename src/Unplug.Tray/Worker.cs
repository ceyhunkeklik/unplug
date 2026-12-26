using System.Collections.Concurrent;
using System.IO.Pipes;
using System.Text;

namespace Unplug.Tray;

/// <summary>Runs every display change on one thread, in order, and keeps open windows up to date. Sleeps when idle.</summary>
sealed class Worker : IDisposable
{
    readonly Controller _controller;
    readonly BlockingCollection<Action> _queue = [];
    readonly List<StreamWriter> _clients = [];
    readonly CancellationTokenSource _stop = new();
    readonly Thread _thread;

    public Worker(Controller controller)
    {
        _controller = controller;
        State = controller.State;
        _controller.Changed += () =>
        {
            State = _controller.State;
            Send();
            Changed?.Invoke();
        };
        _thread = new Thread(() => { foreach (var work in _queue.GetConsumingEnumerable()) Guarded(work); }) { IsBackground = true, Name = "display" };
        _thread.Start();
        _ = Listen();
    }

    public AppState State { get; private set; }
    /// <summary>Raised on the worker thread.</summary>
    public event Action? Changed;
    /// <summary>The window is recording a shortcut, so the global ones must not fire.</summary>
    public event Action<bool>? PauseHotkeys;

    public void Post(Action<Controller> work)
    {
        try { _queue.Add(() => work(_controller)); }
        catch (InvalidOperationException) { }
    }

    /// <summary>Runs after everything already waiting, and gives up after the time limit.</summary>
    public void Finish(Action<Controller> work, TimeSpan limit)
    {
        var done = new ManualResetEventSlim();
        Post(c => { try { work(c); } finally { done.Set(); } });
        done.Wait(limit);
    }

    static void Guarded(Action work)
    {
        // A failed query must not end the background process; the next event tries again.
        try { work(); } catch (Exception e) { Files.LogError(e); }
    }

    void Send()
    {
        var line = Protocol.Encode(State);
        lock (_clients)
            _clients.RemoveAll(c =>
            {
                try { c.WriteLine(line); return false; }
                catch (Exception e) when (e is IOException or ObjectDisposedException) { return true; }
            });
    }

    async Task Listen()
    {
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                var pipe = new NamedPipeServerStream(Protocol.PipeName, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances,
                    PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly,
                    // Room for several states, so a window that is slow to read does not hold up a display change.
                    inBufferSize: 0, outBufferSize: 1 << 18);
                await pipe.WaitForConnectionAsync(_stop.Token);
                _ = Serve(pipe);
            }
            catch (OperationCanceledException) { return; }
            catch (IOException) { await Task.Delay(1000); }
        }
    }

    async Task Serve(NamedPipeServerStream pipe)
    {
        var writer = new StreamWriter(pipe, new UTF8Encoding(false)) { AutoFlush = true };
        try
        {
            lock (_clients) _clients.Add(writer);
            Post(c => c.Refresh());
            using var reader = new StreamReader(pipe, Encoding.UTF8);
            while (await reader.ReadLineAsync(_stop.Token) is { } line)
            {
                if (Protocol.DecodeCommand(line) is not { } command) continue;
                if (command.Cmd == Cmd.PauseHotkeys) PauseHotkeys?.Invoke(command.On);
                else Post(c => c.Run(command));
            }
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or System.Text.Json.JsonException) { }
        finally
        {
            lock (_clients) _clients.Remove(writer);
            PauseHotkeys?.Invoke(false);
            await pipe.DisposeAsync();
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _queue.CompleteAdding();
        _thread.Join(2000);
    }
}
