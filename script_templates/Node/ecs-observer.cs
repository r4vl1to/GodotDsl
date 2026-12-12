// meta-name: ECS - Observer (eventos)
// meta-description: Sistema que reacciona a altas/bajas de componentes y tags
// meta-default: false

using Friflo.Engine.ECS;
using Friflo.Engine.ECS.Systems;
using Game.Core;
using Game.Components;

namespace Game.Systems
{
    /* ============================================================================
     * GUÍA DE USO: OBSERVADORES (EVENTOS DE FRIFLO)
     * ----------------------------------------------------------------------------
     * 1. CASOS DE USO:
     *    - Reaccionar a "cuando una entidad recibe X" (daño, estado, pickup) en
     *      lugar de comprobarlo cada frame en todas las entidades.
     *
     * 2. FORMA A, EVENTOS DEL STORE (este archivo):
     *    - Te suscribes en OnAddStore. El manejador se ejecuta en el momento del
     *      cambio, así que mantenlo corto. Disponibles: store.OnComponentAdded,
     *      store.OnComponentRemoved y store.OnTagsChanged.
     *    - Los cambios hechos con CommandBuffer se aplican (y disparan el evento)
     *      al final del update, en el hilo principal.
     *    - No emitas señales (EmitSignal) dentro de un bucle de query.
     *
     * 3. FORMA B, SISTEMA REACTIVO (solo entidades que cambiaron este frame):
     *    - Activa EcsWorld.Instance.RecordEvents = true (EcsWorld limpia los
     *      eventos solo al final de cada _Process). Cuesta algo de rendimiento.
     *    - Crea un QuerySystem<A> en fase Process y filtra por evento:
     *
     *          private bool _init;
     *          protected override void OnUpdate()
     *          {
     *              if (!_init) { Query.EventFilter.ComponentAdded<A>(); _init = true; }
     *              foreach (Entity e in Query.Entities)
     *                  if (Query.HasEvent(e.Id)) { ... }
     *          }
     *
     * 4. ORDEN:
     *    - Un Order bajo (p. ej. -100) hace que el observador esté listo antes
     *      que el resto de sistemas.
     * ============================================================================ */
    [EcsSystem(EcsPhase.Process, Order = -100)]
    public class _CLASS_ : BaseSystem
    {
        protected override void OnAddStore(EntityStore store)
        {
            // store.OnComponentAdded += ev =>
            // {
            //     if (ev.ComponentType.Type == typeof(TuComponente)) { /* reacciona; ev.Entity */ }
            // };
            //
            // store.OnTagsChanged += ev =>
            // {
            //     if (ev.AddedTags.Has<TuTag>()) { /* reacciona; ev.Entity */ }
            // };
        }

        protected override void OnUpdateGroup() { }
    }
}
