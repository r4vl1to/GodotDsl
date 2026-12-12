// meta-name: ECS - SystemGroup (Fase de Ejecución)
// meta-description: Agrupa sistemas para controlar su orden de ejecución y activación
// meta-default: false

using Friflo.Engine.ECS.Systems;
using Game.Core;

namespace Game.Systems
{
    /* ============================================================================
     * GUÍA DE USO: SYSTEM GROUP
     * ----------------------------------------------------------------------------
     * 1. CASOS DE USO:
     *    - Organizar sistemas por dominio o fase (ej. InputGroup, CombatGroup,
     *      AIGroup, PresentationGroup) para garantizar un orden estricto.
     *    - Activar o pausar mecánicas enteras con 'Enabled = false;' (ideal para
     *      pausar el juego, menús o cinemáticas sin detener todo el motor).
     *
     * 2. BUENAS PRÁCTICAS:
     *    - Añade los sistemas en el constructor en el orden exacto de ejecución.
     *    - Para pausarlo desde fuera: EcsWorld.Instance.GetSystem<_CLASS_>().Enabled = false;
     *    - [EcsSystem] registra el grupo automáticamente en EcsWorld. Los sistemas
     *      añadidos al grupo NO deben llevar [EcsSystem] (se registrarían dos veces).
     * ============================================================================ */
    [EcsSystem(EcsPhase.Process, Order = 0)]
    public class _CLASS_ : SystemGroup
    {
        public _CLASS_() : base("_CLASS_")
        {
            // Add(new PrimerSistema());
            // Add(new SegundoSistema());
        }
    }
}
