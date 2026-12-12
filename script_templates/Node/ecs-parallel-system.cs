// meta-name: ECS - QuerySystem (Multithread / High Performance)
// meta-description: Sistema paralelo en CPU para cálculos matemáticos puros
// meta-default: false

using Friflo.Engine.ECS;
using Friflo.Engine.ECS.Systems;
using Game.Core;
using Game.Components;

namespace Game.Systems
{
    /* ============================================================================
     * GUÍA DE USO: QUERYSYSTEM PARALELO (MULTIHILO)
     * ----------------------------------------------------------------------------
     * 1. CASOS DE USO:
     *    - Simulaciones masivas (miles de proyectiles, enemigos, movimiento,
     *      temporizadores, regeneración de vida o cálculos matemáticos de IA).
     *
     * 2. USO:
     *    - Cambia 'QuerySystem' por 'QuerySystem<A, B>' (hasta 5 componentes) y
     *      descomenta el bloque de OnUpdate. [EcsSystem] lo registra automáticamente.
     *
     * 3. CUÁNDO USARLO (según la documentación de Friflo):
     *    - Gana con bucles de mucho cálculo aritmético. Para cambios masivos de datos
     *      simples suele ser más rápido un QuerySystem normal (los núcleos compiten
     *      por la memoria y la caché).
     *    - Cambios estructurales dentro del job: usa CommandBuffer.Synced (thread-safe).
     *      El CommandBuffer normal NO lo es.
     *
     * 4. REGLA DE ORO (THREAD-SAFETY):
     *    - PROHIBIDO llamar a APIs o Nodos de Godot (GlobalPosition, QueueFree,
     *      AddChild, GD.Print) dentro de ForEachEntityParallel. El árbol de escenas
     *      de Godot no es seguro entre hilos y provocará cierres inesperados.
     *    - Modifica ÚNICAMENTE datos puros dentro de structs (IComponent).
     * ============================================================================ */
    [EcsSystem(EcsPhase.Process, Order = 0)]
    public class _CLASS_ : QuerySystem
    {
        public _CLASS_()
        {
            // Filter.WithoutAnyTags(Tags.Get<OtroTag>());
        }

        // Requiere: public class _CLASS_ : QuerySystem<A, B>
        // El QueryJob se crea una vez y se reutiliza: así RunParallel() no asigna memoria cada frame.
        // private QueryJob _job;
        // private float _dt;

        protected override void OnUpdate()
        {
            // _dt = Tick.deltaTime;
            // _job ??= Query.ForEach((a, b, entities) =>
            // {
            //     for (int n = 0; n < entities.Length; n++)
            //     {
            //         // Lógica matemática pura ejecutada en todos los núcleos del procesador
            //         a[n].Value += b[n].Value * _dt;
            //     }
            // });
            // _job.RunParallel();
        }
    }
}
