// meta-name: ECS - Tag
// meta-description: Etiqueta de 0 bytes para categorizar o filtrar entidades (ITag)
// meta-default: false

using Friflo.Engine.ECS;

namespace Game.Components
{
    /* ============================================================================
     * GUÍA DE USO: TAGS (FRIFLO ECS)
     * ----------------------------------------------------------------------------
     * 1. CASOS DE USO:
     *    - Estados booleanos o categorías de entidades (ej. PlayerTag, EnemyTag,
     *      IsDead, IsGrounded, IsStunned).
     *
     * 2. BUENAS PRÁCTICAS (OPTIMIZACIÓN):
     *    - Límite de Friflo: 256 tipos de tag (y 256 de componente) por proyecto.
     *    - Los ITag ocupan 0 BYTES en memoria y permiten a Friflo filtrar arquetipos
     *      enteros de forma instantánea mediante Filter.AllTags() o WithoutAnyTags().
     *    - Prefiere un ITag antes que un IComponent con un único campo 'bool'.
     * ============================================================================ */
    public struct _CLASS_ : ITag
    {
    }
}
