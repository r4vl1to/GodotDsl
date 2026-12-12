using Godot;
using Friflo.Engine.ECS;
using Game.Components;

namespace Game.Core
{
	/// <summary>
	/// Convierte un nodo en una entidad del EcsWorld.
	///
	/// - La entidad recibe un NodeRef que apunta al nodo 'Target'. Si Target está vacío se usa
	///   el nodo padre (lo habitual: EcsEntity como hijo de tu CharacterBody2D, Node3D, etc.);
	///   si no hay padre, se usa este mismo nodo.
	/// - Los hijos que implementen IEcsComponentAuthoring añaden sus componentes y se eliminan.
	/// - Hereda de esta clase y sobrescribe OnEntityCreated para añadir componentes por código.
	/// </summary>
	[GlobalClass]
	public partial class EcsEntity : Node
	{
		private const string MetaKey = "ecs_entity_id";

		/// <summary>Nodo de Godot que representa a la entidad. Vacío = el padre.</summary>
		[Export] public NodePath Target { get; set; }

		public Entity Entity { get; private set; }
		public Node TargetNode { get; private set; }

		private bool _ownsMeta;

		public override void _Ready()
		{
			if (Target != null && !Target.IsEmpty)
			{
				TargetNode = GetNode(Target);
			}
			else
			{
				// Sin padre propio (o colgando directamente de la ventana raíz), el nodo es él mismo.
				Node parent = GetParent();
				TargetNode = parent == null || parent is Window ? this : parent;
			}

			Entity = EcsWorld.Store.CreateEntity(new NodeRef(TargetNode));

			if (TargetNode.HasMeta(MetaKey))
			{
				GD.PushWarning($"[EcsEntity] '{GetPath()}': el nodo '{TargetNode.Name}' ya tiene otra entidad. " +
					"Solo se admite un EcsEntity por nodo Target; EcsEntity.TryGetEntity devolverá la primera.");
			}
			else
			{
				TargetNode.SetMeta(MetaKey, Entity.Id);
				_ownsMeta = true;
			}

			foreach (Node child in GetChildren())
			{
				if (child is IEcsComponentAuthoring authoring)
				{
					authoring.AddToEntity(Entity);
					child.QueueFree();
				}
			}

			OnEntityCreated(Entity);
		}

		/// <summary>Se llama tras aplicar los nodos Authoring. Añade aquí componentes/tags por código.</summary>
		protected virtual void OnEntityCreated(Entity entity) { }

		public override void _ExitTree()
		{
			if (_ownsMeta && GodotObject.IsInstanceValid(TargetNode) && TargetNode.HasMeta(MetaKey))
			{
				TargetNode.RemoveMeta(MetaKey);
			}

			if (EcsWorld.Store != null && !Entity.IsNull)
			{
				Entity.DeleteEntity();
			}
		}

		/// <summary>
		/// Del nodo a su entidad (p. ej. en una señal de colisión o un botón).
		/// Funciona con el nodo Target de cualquier EcsEntity.
		/// </summary>
		public static bool TryGetEntity(Node node, out Entity entity)
		{
			entity = default;
			if (EcsWorld.Store == null || !GodotObject.IsInstanceValid(node) || !node.HasMeta(MetaKey))
				return false;

			Entity candidate = EcsWorld.Store.GetEntityById(node.GetMeta(MetaKey).AsInt32());
			if (candidate.IsNull || !candidate.TryGetComponent(out NodeRef nodeRef) || nodeRef.Node != node)
				return false;

			entity = candidate;
			return true;
		}
	}
}
