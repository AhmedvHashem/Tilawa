using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Dispatching;
using Tilawa.Core.Api;
using TilawaWindows.Platform;

namespace TilawaWindows.Library;

/// <summary>
/// Serializes all durable writes to <see cref="QuranLibrary"/> across history and user collections
/// on a single background queue so neither store ever blocks rendering or races the shared store.
/// </summary>
internal sealed class LibraryWriteQueue(Func<CancellationToken, Task<QuranLibrary>> getLibrary, CancellationToken shutdown)
{
    private readonly object _gate = new();
    private QuranLibrary? _library;
    private Task _pending = Task.CompletedTask;

    public T AttachAndRead<T>(QuranLibrary library, Func<QuranLibrary, T> read)
    {
        lock (_gate)
        {
            _library = library;
            return read(library);
        }
    }

    public void Enqueue(Action<QuranLibrary> write, string source)
    {
        lock (_gate)
        {
            _pending = _pending.ContinueWith(_ =>
            {
                var library = _library ?? WaitForLibrary();
                if (library == null) return;
                lock (_gate)
                {
                    _library ??= library;
                    try { write(_library); }
                    catch (Exception error) { Diagnostics.Log($"{source} write failed: {error.GetType().Name}"); }
                }
            }, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
        }
    }

    public T RunSync<T>(QuranLibrary library, Func<QuranLibrary, T> action)
    {
        Task<T> task;
        lock (_gate)
        {
            _library ??= library;
            task = _pending.ContinueWith(_ =>
            {
                lock (_gate) return action(_library!);
            }, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
            _pending = task;
        }
        return task.GetAwaiter().GetResult();
    }

    public void Flush(int timeoutMs = 2000)
    {
        Task pending;
        lock (_gate) pending = _pending;
        try { pending.Wait(timeoutMs); } catch (Exception) { }
    }

    /// <summary>The library that startup creates in the background; null if it failed or Tilawa is closing.</summary>
    public QuranLibrary? WaitForLibrary()
    {
        try { return getLibrary(shutdown).GetAwaiter().GetResult(); }
        catch (Exception) { return null; }
    }
}
