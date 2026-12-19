namespace Photon.App.Services;

/// <summary>Counting gate where waiters of high priority always go before low priority ones.</summary>
public sealed class PriorityGate
{
    private readonly object _lock = new();
    private readonly LinkedList<Waiter> _high = new();
    private readonly LinkedList<Waiter> _low = new();
    private int _free;

    public PriorityGate(int count) => _free = count;

    private sealed class Waiter
    {
        public readonly TaskCompletionSource Source = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public LinkedListNode<Waiter>? Node;
        public LinkedList<Waiter>? Queue;
    }

    public Task WaitAsync(bool high, CancellationToken ct)
    {
        lock (_lock)
        {
            if (_free > 0)
            {
                _free--;
                return Task.CompletedTask;
            }

            var waiter = new Waiter { Queue = high ? _high : _low };
            waiter.Node = waiter.Queue.AddLast(waiter);
            if (ct.CanBeCanceled)
            {
                ct.Register(() =>
                {
                    lock (_lock)
                    {
                        if (waiter.Node?.List is null) return;
                        waiter.Queue!.Remove(waiter.Node);
                        waiter.Node = null;
                    }

                    waiter.Source.TrySetCanceled(ct);
                });
            }

            return waiter.Source.Task;
        }
    }

    public void Release()
    {
        Waiter? next = null;
        lock (_lock)
        {
            var queue = _high.Count > 0 ? _high : _low.Count > 0 ? _low : null;
            if (queue is null)
            {
                _free++;
                return;
            }

            next = queue.First!.Value;
            queue.RemoveFirst();
            next.Node = null;
        }

        next.Source.TrySetResult();
    }
}
