# CLAUDE.md

Plantilla Godot 4.8 (.NET 10, C#) con ECS Friflo.Engine.ECS 3.6.0. Genérica: no asumas 2D ni 3D.
Lee [README.md](README.md) para el diseño, el orden de ejecución y los fragmentos de uso.

## Comandos
- Compilar: `dotnet build` (debe terminar sin errores ni avisos antes de dar nada por terminado).
- Godot no se ejecuta desde un `dotnet build`. Para probar en Godot headless:
  `Godot.exe --headless --path <carpeta> res://escena.tscn --quit-after N` (ejecutable en la ruta de `.vscode/launch.json`).
  Pon el código de prueba en una **copia** del proyecto, no en la plantilla (sus sistemas con `[EcsSystem]` se registrarían en todos los juegos).
- Di claramente qué no has podido probar en el editor.

## Convenciones
- Carpetas y namespaces: `scripts/components` → `Game.Components`, `systems` → `Game.Systems`,
  `authoring` → `Game.Authoring`, `entities` → `Game.Entities`, `core` → `Game.Core`.
- **El nombre del archivo debe coincidir exactamente con el de la clase** (`HealthAuthoring.cs` → `class HealthAuthoring`).
  Si no, Godot no genera el `ScriptPath` y el nodo no se registra (no aparece en "Añadir nodo", los `[Export]` no funcionan).
  Una clase por archivo para nodos; los structs y sistemas siguen la misma regla por coherencia.
- Nodos con script: `public partial class` + `[GlobalClass]` si deben verse en el editor.
- Crea archivos nuevos a partir de `script_templates/Node/ecs-*.cs` (sustituye `_CLASS_` y `_BASE_`).
- `script_templates/**` está excluido de la compilación en el `.csproj`; no lo quites.

## Reglas del ECS (no romper)
- Componentes: `struct` de datos puros (números, bool, enums, vectores); nunca objetos de Godot salvo `NodeRef`. Estados sí/no → `ITag`.
- Los sistemas llevan `[EcsSystem(EcsPhase.X, Order = n)]` y se registran solos. No edites `EcsWorld` para añadir sistemas.
  Los sistemas dentro de un `SystemGroup` no llevan el atributo.
- Orden: menor `Order` = antes. Convención: 0-99 input, 100-499 lógica, 500+ presentación, negativos para observadores.
  No hay dependencias declarativas; los cambios por `CommandBuffer` se ven en el frame siguiente.
- En sistemas paralelos (`RunParallel`) prohibido usar Godot (`Node`, `GD.Print`, `QueueFree`…) y `NodeRef`.
- Dentro de una query, los cambios estructurales (añadir/quitar componentes, borrar entidades) van por `CommandBuffer`.
- `NodeRef.Node` puede estar liberado: comprueba `IsValid` / usa `As<T>()`.
- Los Authoring solo inicializan datos: nada de `_Process`.
- La jerarquía es la de Godot, no la de Friflo (`entity.AddChild` no se sincroniza).
- Un `EcsEntity` por nodo Target.

## API de la plantilla
- `EcsWorld.Store` (estático), `EcsWorld.Instance` (autoload).
- `EcsWorld.Instance.GetSystem<T>()`: sistema o grupo registrado (null si no existe); sirve para `Enabled = false`.
- `EcsWorld.Instance.AddSystem(system, phase)`: registro manual.
- `EcsWorld.Instance.RecordEvents`: activa el EventRecorder para sistemas reactivos; EcsWorld limpia los eventos al final de cada `_Process`.
- `EcsWorld.Instance.SetMonitorPerf(bool)` y `GetPerfLog()`: medición por sistema.
- `EcsEntity.TryGetEntity(node, out entity)` y `entity.TryGetNode<T>(out node)`.

## API de Friflo verificada (3.6.0)
- `QuerySystem<A,B>` (hasta 5): `Query.ForEachEntity((ref A a, ref B b, Entity e) => …)`; filtros en el constructor con
  `Filter.AllTags/WithoutAnyTags(Tags.Get<T>())`. `QuerySystem` sin genéricos: `foreach (Entity e in Query.Entities)`; **no** tiene `ForEachEntity`.
- `Query` es null en `OnAddStore`: créalo/úsalo de forma perezosa en `OnUpdate`.
- Paralelo: `Query.ForEach((a, b, entities) => { for … })` devuelve un `QueryJob`; créalo una vez (`_job ??= …`) y llama a `_job.RunParallel()`.
  Cambios estructurales dentro del job: `CommandBuffer.Synced`.
- Query Generator: `static partial class` + método `static` con `[Query]`; se llama `MiMetodoQuery(store, args…)`.
  Boost: struct `IEach<A,B>` con `Execute(ref A, ref B)` + `Query.Each(new MiStruct{…})`.
- Observadores: `store.OnComponentAdded/OnComponentRemoved/OnTagsChanged` (en `OnAddStore` de un `BaseSystem`); reactivo con
  `Query.EventFilter.ComponentAdded<T>()` + `Query.HasEvent(entity.Id)`. `BaseSystem` exige `OnUpdateGroup()`.
- `SystemGroup.FindSystem<T>(true)` busca de forma recursiva. `new UpdateTick(deltaTime, time)`; `Tick.deltaTime` dentro de un sistema.
- Cambiar estructura dentro de un bucle de query lanza `StructuralChangeException`: usa `CommandBuffer`.
- Nombres reservados por Friflo (no usar para componentes): Position, Rotation, Scale3, Transform, EntityName, Disabled, TreeNode, UniqueEntity.
- Máximo 256 tipos de componente y 256 de tag.
- `entity.IsNull` es true tras borrarla; usar una entidad borrada lanza NullReferenceException.
- `entity.Enabled = false` excluye la entidad de las queries por defecto.
- Fuera del alcance de la plantilla (ver README): jerarquía de Friflo, señales de entidad, índices, relaciones, scripts.
- Versión estable actual: 3.6.0 (existe 4.0 en preview; no subir sin probar).
- Documentación oficial: https://friflo.gitbook.io/friflo.engine.ecs (añade `.md` a cualquier página; índice en `/llms.txt`).
- Ante la duda, comprueba compilando; el XML de la API está en `~/.nuget/packages/friflo.engine.ecs/3.6.0/lib/net8.0/`.

## Al modificar la plantilla
- Si cambias `scripts/core/`, actualiza README, este archivo y las plantillas, y verifica que todas las plantillas instanciadas compilan
  (sustituye `_CLASS_`/`_BASE_` en copias y compila).
