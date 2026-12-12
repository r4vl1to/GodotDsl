using Godot;
using Friflo.Engine.ECS;

namespace Game.Components
{
    /// <summary>
    /// Referencia de una entidad a su nodo de Godot (Node2D, Node3D, Control, CharacterBody...).
    /// La añade EcsEntity automáticamente. Úsala SOLO en sistemas del hilo principal
    /// (QuerySystem normal); nunca en sistemas paralelos.
    /// </summary>
    public struct NodeRef : IComponent
    {
        public Node Node;

        public NodeRef(Node node)
        {
            Node = node;
        }

        /// <summary>False si el nodo fue liberado o está en cola de liberación.</summary>
        public readonly bool IsValid =>
            GodotObject.IsInstanceValid(Node) && !Node.IsQueuedForDeletion();

        /// <summary>Devuelve el nodo como T, o null si no es de ese tipo o ya no es válido.</summary>
        public readonly T As<T>() where T : Node => IsValid ? Node as T : null;
    }

    public static class NodeRefExtensions
    {
        /// <summary>Obtiene el nodo de Godot de la entidad con el tipo pedido.</summary>
        public static bool TryGetNode<T>(this Entity entity, out T node) where T : Node
        {
            node = null;
            if (entity.IsNull || !entity.TryGetComponent(out NodeRef nodeRef))
                return false;

            node = nodeRef.As<T>();
            return node != null;
        }
    }
}
