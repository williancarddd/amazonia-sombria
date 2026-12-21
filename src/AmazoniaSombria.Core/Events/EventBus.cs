using System.Diagnostics;

namespace AmazoniaSombria.Core.Events;

public interface IEventBus
{
    IDisposable Subscribe<T>(Action<T> handler) where T : struct;
    void Publish<T>(in T evt) where T : struct;
}

/// <summary>
/// Synchronous typed publish/subscribe bus.
/// Supports safe subscription/unsubscription during dispatch without skipping handlers,
/// and guards against same-type reentrancy and runaway cascading depth.
/// </summary>
public sealed class EventBus : IEventBus
{
    private const int MaxDispatchDepth = 8;

    private readonly Dictionary<Type, object> _channels = new();
    private int _dispatchDepth;

    public IDisposable Subscribe<T>(Action<T> handler) where T : struct
    {
        var channel = GetOrCreateChannel<T>();
        channel.Add(handler);
        return new Subscription(() => channel.Remove(handler));
    }

    public void Publish<T>(in T evt) where T : struct
    {
        if (!_channels.TryGetValue(typeof(T), out var obj))
            return;

        var channel = (Channel<T>)obj;
        if (channel.IsDispatching)
        {
            Debug.Fail($"Reentrant Publish<{typeof(T).Name}> inside its own handler is forbidden.");
            return;
        }

        if (_dispatchDepth >= MaxDispatchDepth)
        {
            Debug.Fail($"EventBus max dispatch depth ({MaxDispatchDepth}) exceeded on {typeof(T).Name}.");
            return;
        }

        _dispatchDepth++;
        try
        {
            channel.Dispatch(in evt);
        }
        finally
        {
            _dispatchDepth--;
        }
    }

    private Channel<T> GetOrCreateChannel<T>() where T : struct
    {
        if (!_channels.TryGetValue(typeof(T), out var obj))
        {
            obj = new Channel<T>();
            _channels[typeof(T)] = obj;
        }
        return (Channel<T>)obj;
    }

    private sealed class Channel<T> where T : struct
    {
        private readonly List<Action<T>?> _handlers = new();
        private readonly List<Action<T>> _pendingAdds = new();
        private bool _hasRemovals;

        public bool IsDispatching { get; private set; }

        public void Add(Action<T> handler)
        {
            if (IsDispatching)
                _pendingAdds.Add(handler);
            else
                _handlers.Add(handler);
        }

        public void Remove(Action<T> handler)
        {
            if (IsDispatching)
            {
                for (int i = 0; i < _handlers.Count; i++)
                {
                    if (_handlers[i] == handler)
                    {
                        _handlers[i] = null;
                        _hasRemovals = true;
                        return;
                    }
                }
                _pendingAdds.Remove(handler);
            }
            else
            {
                _handlers.Remove(handler);
            }
        }

        public void Dispatch(in T evt)
        {
            IsDispatching = true;
            try
            {
                int count = _handlers.Count;
                for (int i = 0; i < count; i++)
                    _handlers[i]?.Invoke(evt);
            }
            finally
            {
                IsDispatching = false;

                if (_hasRemovals)
                {
                    _handlers.RemoveAll(static h => h is null);
                    _hasRemovals = false;
                }

                if (_pendingAdds.Count > 0)
                {
                    _handlers.AddRange(_pendingAdds);
                    _pendingAdds.Clear();
                }
            }
        }
    }

    private sealed class Subscription(Action unsubscribe) : IDisposable
    {
        private Action? _unsubscribe = unsubscribe;

        public void Dispose()
        {
            _unsubscribe?.Invoke();
            _unsubscribe = null;
        }
    }
}
