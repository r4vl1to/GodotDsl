// meta-name: ECS - Boosted Each (IEach)
// meta-description: Query de alto rendimiento con struct IEach (Friflo.Engine.ECS.Boost)
// meta-default: false

using Friflo.Engine.ECS;
using Game.Components;

namespace Game.Systems
{
    /* ============================================================================
     * GUÍA DE USO: BOOSTED QUERY (Friflo.Engine.ECS.Boost)
     * ----------------------------------------------------------------------------
     * 1. CASOS DE USO:
     *    - Bucles de muchas entidades donde ForEachEntity es un cuello de botella.
     *      Según la documentación de Friflo es unas 3 veces más rápido y no usa
     *      código 'unsafe'.
     *
     * 2. CÓMO USARLO:
     *    - Haz que este struct implemente IEach<A, B> (hasta 5 componentes) con un
     *      método 'public void Execute(ref A a, ref B b)'. Los datos externos
     *      (como el delta) van en campos del struct.
     *    - Úsalo en un QuerySystem<A, B> (hilo principal):
     *          Query.Each(new _CLASS_ { Dt = Tick.deltaTime });
     *
     * 3. REGLAS:
     *    - Sin cambios estructurales dentro (usa un CommandBuffer) y sin API de
     *      Godot si lo ejecutas en un sistema paralelo.
     * ============================================================================ */
    public struct _CLASS_ // : IEach<TuComponente, OtroComponente>
    {
        public float Dt;

        // public void Execute(ref TuComponente a, ref OtroComponente b)
        // {
        //     a.Value += b.Value * Dt;
        // }
    }
}
