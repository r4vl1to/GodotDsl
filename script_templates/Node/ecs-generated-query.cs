// meta-name: ECS - Generated Query ([Query])
// meta-description: Query sin lambdas generada en compilación (Friflo Query Generator)
// meta-default: false

using Friflo.Engine.ECS;
using Game.Components;

namespace Game.Systems
{
    /* ============================================================================
     * GUÍA DE USO: QUERY GENERATOR (Friflo.Engine.ECS.Generators)
     * ----------------------------------------------------------------------------
     * 1. CASOS DE USO:
     *    - Alternativa a Query.ForEachEntity((ref A a, ...) => ...) sin lambdas:
     *      menos código y sin asignaciones tras las primeras llamadas.
     *
     * 2. CÓMO USARLO:
     *    - La clase debe ser 'static partial'. Cada método 'static' con [Query]
     *      genera otro método con el sufijo 'Query' que recibe el EntityStore
     *      primero y luego los parámetros que NO son componentes.
     *    - Parámetros: 'ref Componente' = dato de la entidad, 'Entity' = la entidad
     *      actual, cualquier otro = argumento del método generado.
     *    - Filtros opcionales: [AllTags<T>], [AnyTags<T>], [WithoutAnyTags<T>].
     *    - Llámalo desde un QuerySystem (hilo principal):
     *          MoverQueries.MoverQuery(EcsWorld.Store, Tick.deltaTime);
     *
     * 3. REGLAS:
     *    - Mismas reglas que cualquier query: sin cambios estructurales dentro
     *      (usa un CommandBuffer) y sin API de Godot en sistemas paralelos.
     *    - Si el nombre de la clase es _CLASS_, el método del ejemplo se llama
     *      _CLASS_.MoverQuery(...).
     * ============================================================================ */
    public static partial class _CLASS_
    {
        // [Query]
        // [WithoutAnyTags<TuTag>]
        // public static void Mover(ref TuComponente c, float dt)
        // {
        //     c.Value += dt;
        // }
    }
}
