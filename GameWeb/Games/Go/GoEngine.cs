using System.Collections.Concurrent;

namespace GameWeb.Games.Go;

/// <summary>
/// Runs every Go computer move on the server through a few dedicated low-priority threads (one by
/// default), so all Go games together never use more than that many CPU cores, and web requests
/// always come first. Moves queue when it's busy; the queue length is passed to each job as the
/// load, so a busy server searches a little less per move rather than keeping people waiting.
/// </summary>
public static class GoEngine
{
    static readonly BlockingCollection<Action> Jobs = new(new ConcurrentQueue<Action>());
    static readonly object StartLock = new();
    static int _threads = 1;
    static bool _started;
    static int _waiting;

    /// <summary>How many threads to use (1–4). Call once at start-up, before the first move.</summary>
    public static void Configure(int threads)
    {
        lock (StartLock) if (!_started) _threads = Math.Clamp(threads, 1, 4);
    }

    /// <summary>Moves waiting or being worked on.</summary>
    public static int Waiting => Volatile.Read(ref _waiting);

    /// <summary>Queues a job. It is given the load (1 = nothing else waiting).</summary>
    public static Task<T> Run<T>(Func<double, T> work)
    {
        EnsureStarted();
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Increment(ref _waiting);
        Jobs.Add(() =>
        {
            try
            {
                double load = Math.Max(1, (double)Waiting / _threads);
                done.SetResult(work(load));
            }
            catch (Exception ex) { done.SetException(ex); }
            finally { Interlocked.Decrement(ref _waiting); }
        });
        return done.Task;
    }

    static void EnsureStarted()
    {
        lock (StartLock)
        {
            if (_started) return;
            _started = true;
            for (int i = 0; i < _threads; i++)
            {
                var t = new Thread(() => { foreach (var job in Jobs.GetConsumingEnumerable()) job(); })
                {
                    IsBackground = true,
                    Name = $"Go engine {i + 1}",
                };
                try { t.Priority = ThreadPriority.Lowest; } catch (Exception) { /* not allowed here: normal priority */ }
                t.Start();
            }
        }
    }
}
