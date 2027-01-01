using System.Collections.Concurrent;
namespace AntilopCleaner.Core;

/// <summary>Gezdikçe büyüyen bir iş listesini çok sayıda iş parçacığıyla bitirir.</summary>
public static class Crowd
{
    /// <param name="work">Bir öğeyi işler ve yeni öğeleri ikinci parametreyle sıraya ekler.</param>
    public static void Run<T>(IReadOnlyCollection<T> start, int threads, Action<T, Action<T>> work, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested(); if (start.Count == 0) return;
        var waiting = start.Count;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        using var queue = new BlockingCollection<T>(new ConcurrentStack<T>(start));
        void Add(T item) { Interlocked.Increment(ref waiting); queue.Add(item); }
        void Loop()
        {
            try { foreach (var item in queue.GetConsumingEnumerable(stop.Token)) { work(item, Add); if (Interlocked.Decrement(ref waiting) == 0) queue.CompleteAdding(); } }
            catch { stop.Cancel(); throw; }
        }
        try { Task.WaitAll(Enumerable.Range(0, threads).Select(_ => Task.Factory.StartNew(Loop, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default)).ToArray()); }
        catch (AggregateException e)
        {
            ct.ThrowIfCancellationRequested();
            // Asıl hata; diğer iş parçacıkları yalnızca durduruldu.
            var cause = e.Flatten().InnerExceptions.FirstOrDefault(x => x is not OperationCanceledException) ?? e;
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(cause).Throw();
        }
    }
}
