// meta-name: ECS - Component Authoring (Inspector)
// meta-description: Nodo puente para configurar datos desde el Inspector de Godot
// meta-default: false

using Godot;
using Friflo.Engine.ECS;
using Game.Core;

namespace Game.Authoring
{
    /* ============================================================================
     * GUÍA DE USO: COMPONENT AUTHORING (FLUJO VISUAL TIPO GECS)
     * ----------------------------------------------------------------------------
     * 1. CASOS DE USO:
     *    - Permite configurar los valores iniciales de un componente o tag desde
     *      el Inspector de Godot usando [Export].
     *
     * 2. CÓMO USARLO EN ESCENAS (.tscn):
     *    - Añade este nodo como hijo directo de un nodo 'EcsEntity'.
     *    - Al iniciar la escena, 'EcsEntity' ejecutará AddToEntity() y destruirá
     *      este nodo auxiliar automáticamente para no dejar basura en el árbol.
     *
     * 3. BUENAS PRÁCTICAS:
     *    - Este script es SOLO para inicialización de datos. Prohibido escribir
     *      lógica de actualización (_Process, _PhysicsProcess) aquí dentro.
     * ============================================================================ */
    [GlobalClass]
    public partial class _CLASS_ : _BASE_, IEcsComponentAuthoring
    {
        // [Export] public float InitialValue = 0f;

        public void AddToEntity(Entity entity)
        {
            // entity.AddComponent(new TuComponente { Value = InitialValue });
            // entity.AddTag<TuTag>();
        }
    }
}
