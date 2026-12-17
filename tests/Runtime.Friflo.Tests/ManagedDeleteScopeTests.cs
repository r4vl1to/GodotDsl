using Friflo.Engine.ECS;
using Runtime.Friflo.Diagnostics;
using Xunit;

namespace Runtime.Friflo.Tests;

public class ManagedDeleteScopeTests
{
    [Fact]
    public void ManagedDeleteGuard_ReportsDirectDeletes_AndIgnoresScopedNestedDeletes()
    {
        var store = new EntityStore();
        var e1 = store.CreateEntity();
        var e2 = store.CreateEntity();
        var e3 = store.CreateEntity();

        var reportedIds = new List<int>();
        using (var guard = ManagedDeleteGuard.Attach(store, args => reportedIds.Add(args.Entity.Id)))
        {
            // Borrado anidado dentro de ámbito gestionado: 0 avisos
            using (ManagedDeleteScope.Enter(store))
            {
                using (ManagedDeleteScope.Enter(store))
                {
                    e1.DeleteEntity();
                }

                e2.DeleteEntity();
            }

            Assert.Equal(0, guard.UnmanagedDeleteCount);
            Assert.Empty(reportedIds);

            // Borrado directo fuera de ámbito: 1 aviso
            e3.DeleteEntity();
            Assert.Equal(1, guard.UnmanagedDeleteCount);
            Assert.Equal([e3.Id], reportedIds);
        }

        // Tras Dispose del guard, ya no notifica
        var e4 = store.CreateEntity();
        e4.DeleteEntity();
        Assert.Single(reportedIds);
    }

    [Fact]
    public void ManagedDeleteScope_IsIsolatedPerStore()
    {
        var storeA = new EntityStore();
        var storeB = new EntityStore();
        var bEntity = storeB.CreateEntity();

        int unmanagedB = 0;
        using var guardB = ManagedDeleteGuard.Attach(storeB, _ => unmanagedB++);

        using (ManagedDeleteScope.Enter(storeA))
        {
            Assert.True(ManagedDeleteScope.IsInScope(storeA));
            Assert.False(ManagedDeleteScope.IsInScope(storeB));
            bEntity.DeleteEntity();
        }

        Assert.Equal(1, unmanagedB);
    }
}
