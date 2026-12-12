// meta-name: ECS - Component
// meta-description: Struct de datos puros (IComponent)
// meta-default: false

using Godot;
using Friflo.Engine.ECS;

namespace Game.Components
{
    /* ============================================================================
     * GUÍA DE USO: COMPONENTES (FRIFLO ECS)
     * ----------------------------------------------------------------------------
     * 1. CASOS DE USO:
     *    - Almacena únicamente datos puros de una entidad (ej. Vida, Velocidad,
     *      Daño, Cooldown, Posición). Nunca escribas lógica o métodos complejos aquí.
     *
     * 2. BUENAS PRÁCTICAS (OPTIMIZACIÓN):
     *    - NO uses nombres que ya existen en Friflo: Position, Rotation, Scale3,
     *      Transform, EntityName, Disabled, TreeNode, UniqueEntity. Con
     *      'using Friflo.Engine.ECS;' el compilador da error de ambigüedad (CS0104).
     *      Alternativa: Position2D, Position3D, Velocity...
     *    - Límite de Friflo: 256 tipos de componente y 256 tipos de tag por proyecto.
     *    - USA SIEMPRE 'struct' (nunca 'class'). Esto garantiza memoria contigua
     *      (Cache-Friendly) y cero recolección de basura (Zero GC Allocations).
     *    - THREAD-SAFETY: No guardes referencias a Nodos de Godot (Node2D, Sprite2D)
     *      si este componente va a ser leído o modificado en un sistema paralelo.
     *      Para eso existe NodeRef, que solo se usa en sistemas del hilo principal.
     * ============================================================================ */
    public struct _CLASS_ : IComponent
    {
        // Define aquí tus campos públicos (ej. public float Value;)
    }
}
