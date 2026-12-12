// meta-name: ECS - QuerySystem (Main Thread)
// meta-description: Sistema secuencial seguro para interactuar con Nodos de Godot
// meta-default: false

using Friflo.Engine.ECS;
using Friflo.Engine.ECS.Systems;
using Game.Core;
using Game.Components;

namespace Game.Systems
{
    /* ============================================================================
     * GUÍA DE USO: QUERYSYSTEM (HILO PRINCIPAL)
     * ----------------------------------------------------------------------------
     * 1. CASOS DE USO:
     *    - Sistemas que leen Inputs de Godot, reproducen audio, cambian animaciones,
     *      sincronizan posiciones de Node2D/Node3D o instancian escenas (.tscn).
     *    - Para llegar al nodo de la entidad usa el componente NodeRef:
     *      QuerySystem<NodeRef> + (ref NodeRef n, Entity e) => n.As<Node2D>()?.… (comprueba
     *      n.IsValid; el nodo puede haberse liberado). También: entity.TryGetNode<T>(out var node).
     *
     * 2. BUENAS PRÁCTICAS:
     *    - [EcsSystem] lo registra automáticamente en EcsWorld (fase y orden).
     *      Order: menor = antes. Convención: 0-99 input, 100-499 lógica, 500+ presentación.
     *    - Para iterar componentes cambia 'QuerySystem' por 'QuerySystem<A, B>' (hasta 5)
     *      y usa Query.ForEachEntity((ref A a, ref B b, Entity e) => { ... });
     *    - Evita entity.GetComponent<T>() dentro de 'foreach (var e in Query.Entities)':
     *      es mucho más lento que ForEachEntity. Úsalo solo con muy pocas entidades.
     *    - CAMBIOS ESTRUCTURALES: Nunca añadas/quites componentes ni borres entidades
     *      directamente sobre 'entity' dentro del bucle. Usa siempre 'CommandBuffer'
     *      (ej. cb.DeleteEntity(entity.Id)) para aplicarlo de forma segura al final.
     * ============================================================================ */
    [EcsSystem(EcsPhase.Process, Order = 0)]
    public class _CLASS_ : QuerySystem
    {
        public _CLASS_()
        {
            // Filtros opcionales de alto rendimiento:
            // Filter.AllTags(Tags.Get<TuTag>());
            // Filter.WithoutAnyTags(Tags.Get<OtroTag>());
        }

        protected override void OnUpdate()
        {
            float dt = Tick.deltaTime;
            var cb = CommandBuffer;

            // Con QuerySystem<A, B>:
            // Query.ForEachEntity((ref A a, ref B b, Entity entity) => { ... });
            foreach (Entity entity in Query.Entities)
            {
                // Lógica secuencial en el hilo principal
            }
        }
    }
}
