using System;
using System.Linq;
using System.Reflection;
using Godot;
using Friflo.Engine.ECS;
using Friflo.Engine.ECS.Systems;

namespace Game.Core
{
    /// <summary>
    /// Autoload que contiene el EntityStore y ejecuta los sistemas.
    /// Los sistemas marcados con [EcsSystem] se descubren y registran solos.
    /// </summary>
    public partial class EcsWorld : Node
    {
        public static EntityStore Store { get; private set; }
        public static EcsWorld Instance { get; private set; }

        private SystemRoot _processSystems;
        private SystemRoot _physicsSystems;
        private float _processTime;
        private float _physicsTime;
        private bool _recordEvents;

        public override void _EnterTree()
        {
            Store = new EntityStore
            {
                JobRunner = new ParallelJobRunner(System.Environment.ProcessorCount)
            };

            _processSystems = new SystemRoot(Store);
            _physicsSystems = new SystemRoot(Store);

            Instance = this;
            RegisterDiscoveredSystems();
        }

        /// <summary>
        /// Activa/desactiva la medición de cada sistema (tiempo, memoria, entidades).
        /// Úsalo solo para depurar: EcsWorld.Instance.SetMonitorPerf(true).
        /// </summary>
        public void SetMonitorPerf(bool enabled)
        {
            _processSystems.SetMonitorPerf(enabled);
            _physicsSystems.SetMonitorPerf(enabled);
        }

        /// <summary>Informe de rendimiento por sistema (requiere SetMonitorPerf(true)). Ej.: GD.Print(EcsWorld.Instance.GetPerfLog()).</summary>
        public string GetPerfLog()
        {
            return "== Process ==" + System.Environment.NewLine + _processSystems.GetPerfLog()
                + System.Environment.NewLine + "== Physics ==" + System.Environment.NewLine + _physicsSystems.GetPerfLog();
        }

        /// <summary>
        /// Busca un sistema ya registrado (también dentro de grupos). Devuelve null si no existe.
        /// Úsalo, p. ej., para pausar un grupo: EcsWorld.Instance.GetSystem&lt;CombatGroup&gt;().Enabled = false;
        /// </summary>
        public T GetSystem<T>() where T : BaseSystem
        {
            return _processSystems.FindSystem<T>(true) ?? _physicsSystems.FindSystem<T>(true);
        }

        /// <summary>
        /// Activa el registro de eventos (altas/bajas de componentes y tags) para los sistemas reactivos
        /// con Query.EventFilter. EcsWorld los limpia solo al final de cada _Process. Desactivado por defecto
        /// porque tiene un coste; los eventos directos (store.OnComponentAdded...) no lo necesitan.
        /// </summary>
        public bool RecordEvents
        {
            get => _recordEvents;
            set
            {
                _recordEvents = value;
                Store.EventRecorder.Enabled = value;
            }
        }

        /// <summary>Registro manual (alternativa a [EcsSystem]), p. ej. para sistemas con parámetros.</summary>
        public void AddSystem(BaseSystem system, EcsPhase phase = EcsPhase.Process)
        {
            (phase == EcsPhase.Physics ? _physicsSystems : _processSystems).Add(system);
        }

        private void RegisterDiscoveredSystems()
        {
            var found = Assembly.GetExecutingAssembly()
                .GetTypes()
                .Where(t => !t.IsAbstract && typeof(BaseSystem).IsAssignableFrom(t))
                .Select(t => (Type: t, Attr: t.GetCustomAttribute<EcsSystemAttribute>(false)))
                .Where(x => x.Attr != null)
                .OrderBy(x => x.Attr.Order)
                .ThenBy(x => x.Type.FullName, StringComparer.Ordinal);

            foreach (var (type, attr) in found)
            {
                try
                {
                    AddSystem((BaseSystem)Activator.CreateInstance(type), attr.Phase);
                }
                catch (Exception e)
                {
                    GD.PushError($"[EcsWorld] No se pudo crear el sistema {type.FullName}: {e.Message}");
                }
            }
        }

        public override void _Process(double delta)
        {
            _processTime += (float)delta;
            _processSystems.Update(new UpdateTick((float)delta, _processTime));

            if (_recordEvents)
            {
                Store.EventRecorder.ClearEvents();
            }
        }

        public override void _PhysicsProcess(double delta)
        {
            _physicsTime += (float)delta;
            _physicsSystems.Update(new UpdateTick((float)delta, _physicsTime));
        }

        public override void _ExitTree()
        {
            Store?.JobRunner?.Dispose();
            Store = null;
            Instance = null;
        }
    }
}
