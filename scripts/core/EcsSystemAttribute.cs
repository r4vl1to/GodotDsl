using System;

namespace Game.Core
{
    public enum EcsPhase
    {
        /// <summary>Se ejecuta en _Process (cada frame).</summary>
        Process,
        /// <summary>Se ejecuta en _PhysicsProcess (paso fijo de física).</summary>
        Physics
    }

    /// <summary>
    /// Marca un sistema (QuerySystem / BaseSystem / SystemGroup) para que EcsWorld lo
    /// registre automáticamente al arrancar. No hace falta tocar EcsWorld.
    /// </summary>
    [AttributeUsage(AttributeTargets.Class, Inherited = false)]
    public sealed class EcsSystemAttribute : Attribute
    {
        public EcsPhase Phase { get; }

        /// <summary>Orden de ejecución dentro de su fase (menor = antes).</summary>
        public int Order { get; set; }

        public EcsSystemAttribute(EcsPhase phase = EcsPhase.Process)
        {
            Phase = phase;
        }
    }
}
