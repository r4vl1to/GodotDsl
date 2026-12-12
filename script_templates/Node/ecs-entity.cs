// meta-name: ECS - Entity Blueprint (Node)
// meta-description: Convierte un Nodo de Godot en una Entidad de Friflo al entrar en escena
// meta-default: false

using Godot;
using Friflo.Engine.ECS;
using Game.Core;

namespace Game.Entities
{
    /* ============================================================================
     * GUÍA DE USO: ENTIDADES DESDE EL EDITOR (NODE BLUEPRINT)
     * ----------------------------------------------------------------------------
     * 1. CASOS DE USO:
     *    - Para entidades complejas colocadas a mano en niveles (Jugador, Jefes,
     *      NPCs, Cofres) que necesitan física, colisiones o animaciones de Godot.
     *    - NO uses esto para miles de balas o partículas; para multitudes usa
     *      EcsWorld.Store.CreateEntity() directamente por código.
     *
     * 2. BUENAS PRÁCTICAS:
     *    - La entidad recibe un NodeRef al nodo 'Target' (por defecto, el nodo PADRE de
     *      este nodo): coloca el EcsEntity como hijo de tu CharacterBody2D, Node3D, etc.
     *    - Hereda de EcsEntity: crea la entidad, aplica los nodos Authoring hijos y
     *      llama a OnEntityCreated. Si no necesitas código, usa EcsEntity directamente.
     *    - Mantén este script limpio. Toda la lógica debe vivir en los Systems.
     *    - Si destruyes el nodo con QueueFree(), EcsEntity limpia la entidad del mundo ECS.
     * ============================================================================ */

    [GlobalClass]
    public partial class _CLASS_ : EcsEntity
    {
        protected override void OnEntityCreated(Entity entity)
        {
            // Los nodos Authoring hijos ya se han aplicado. Añade aquí lo que necesites por código:
            // entity.AddComponent(new TuComponente { Value = 1f });
            // entity.AddTag<TuTag>();
        }
    }
}
