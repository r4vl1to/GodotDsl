using Friflo.Engine.ECS;

namespace Runtime.Friflo.Diagnostics;

/// <summary>
/// Tracks managed delete scopes per <see cref="EntityStore"/> on the current execution thread so
/// optional diagnostic listeners can detect direct <see cref="Entity.DeleteEntity"/> calls
/// performed outside generated delete helpers.
/// </summary>
public static class ManagedDeleteScope
{
    [ThreadStatic]
    private static Dictionary<EntityStore, int>? _depths;

    public static ScopeToken Enter(EntityStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        _depths ??= new Dictionary<EntityStore, int>(ReferenceEqualityComparer.Instance);
        _depths.TryGetValue(store, out int depth);
        _depths[store] = depth + 1;
        return new ScopeToken(store);
    }

    public static bool IsInScope(EntityStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        return _depths is not null && _depths.TryGetValue(store, out int depth) && depth > 0;
    }

    private static void Exit(EntityStore store)
    {
        if (_depths is null || !_depths.TryGetValue(store, out int depth))
        {
            return;
        }

        if (depth <= 1)
        {
            _depths.Remove(store);
        }
        else
        {
            _depths[store] = depth - 1;
        }
    }

    public struct ScopeToken : IDisposable
    {
        private EntityStore? _store;

        internal ScopeToken(EntityStore store) => _store = store;

        public void Dispose()
        {
            var store = _store;
            if (store is not null)
            {
                _store = null;
                Exit(store);
            }
        }
    }
}

/// <summary>
/// Optional diagnostic listener over <see cref="EntityStore.OnEntityDelete"/> that reports
/// direct entity deletions executed outside a <see cref="ManagedDeleteScope"/>.
/// Intended for Debug diagnostics, never as a hard runtime invariant.
/// </summary>
public sealed class ManagedDeleteGuard : IDisposable
{
    private readonly EntityStore _store;
    private readonly Action<EntityDelete> _onUnmanagedDelete;
    private bool _disposed;

    private ManagedDeleteGuard(EntityStore store, Action<EntityDelete> onUnmanagedDelete)
    {
        _store = store;
        _onUnmanagedDelete = onUnmanagedDelete;
        _store.OnEntityDelete += HandleEntityDelete;
    }

    public int UnmanagedDeleteCount { get; private set; }

    public static ManagedDeleteGuard Attach(EntityStore store, Action<EntityDelete> onUnmanagedDelete)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(onUnmanagedDelete);
        return new ManagedDeleteGuard(store, onUnmanagedDelete);
    }

    private void HandleEntityDelete(EntityDelete args)
    {
        if (!ManagedDeleteScope.IsInScope(_store))
        {
            UnmanagedDeleteCount++;
            _onUnmanagedDelete(args);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _store.OnEntityDelete -= HandleEntityDelete;
    }
}
