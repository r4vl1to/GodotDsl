# Plantilla Godot 4 (C#) + ECS con Friflo

Plantilla genérica para proyectos de Godot en C# que usan [Friflo.Engine.ECS](https://github.com/friflo/Friflo.Engine.ECS).
Es independiente del tipo de juego (2D, 3D, UI): datos en **componentes**, lógica en **sistemas**,
y Godot como capa de escenas, física y render. Flujo de trabajo inspirado en el addon GECS.

## Requisitos
- Godot 4.8 (versión .NET/Mono) y SDK de .NET 10.
- Friflo.Engine.ECS 3.6.0, más `.Generators` (query generator) y `.Boost` (`query.Each`), todos en 3.6.0. NuGet los restaura solos.

## Empezar un proyecto nuevo
1. Copia esta carpeta (o úsala como *template repository* en GitHub).
2. Renombra el proyecto de forma coherente: `project.godot` (`config/name` y `dotnet/project/assembly_name`), el `.csproj` y el `.sln`.
3. Abre en Godot y compila una vez con Alt+B (el autoload `EcsWorld` ya está configurado en `project.godot`).
4. Crea scripts con **Script → Plantilla**: las plantillas `ECS - …` aparecen al crear un script que hereda de `Node`
   (si no salen, reinicia el editor).

## Estructura
```
scripts/
  core/         Motor de la plantilla (EcsWorld, EcsEntity, EcsSystemAttribute, IEcsComponentAuthoring)
  components/   Structs IComponent / ITag            → namespace Game.Components  (incluye NodeRef)
  systems/      QuerySystem, SystemGroup, observers  → namespace Game.Systems
  authoring/    Nodos que configuran componentes     → namespace Game.Authoring
  entities/     Nodos EcsEntity con código propio    → namespace Game.Entities
script_templates/Node/   Plantillas de script de Godot (no se compilan)
scenes/                  Tus escenas
```
**El archivo se llama igual que la clase** (`HealthAuthoring.cs` contiene `class HealthAuthoring`). Si no coincide, Godot no
registra la clase: el nodo no aparece en "Añadir nodo" y los `[Export]` no funcionan.

## Cómo funciona
```
Escena (.tscn)
└─ Enemigo (CharacterBody2D)          ← el nodo "visual"; NodeRef apunta aquí
   ├─ Sprite2D …
   └─ EcsEntity                       ← crea la entidad en _Ready
      ├─ HealthAuthoring  [Export]    ← añade Health a la entidad y se elimina
      └─ VelocityAuthoring [Export]
```
| Pieza | Archivo | Qué hace |
|---|---|---|
| `EcsWorld` | `core/EcsWorld.cs` | Autoload. Contiene el `EntityStore`, ejecuta los sistemas en `_Process` y `_PhysicsProcess` y registra solos los marcados con `[EcsSystem]` |
| `EcsEntity` | `core/EcsEntity.cs` | Convierte un nodo en entidad: añade un `NodeRef`, aplica los Authoring hijos y borra la entidad al salir del árbol |
| Authoring | `authoring/*.cs` | Nodos con `[Export]` que rellenan componentes desde el Inspector. Solo inicializan datos |
| Componentes y tags | `components/*.cs` | Los datos. No aparecen en la escena |
| Sistemas | `systems/*.cs` | La lógica. No aparecen en la escena: `[EcsSystem]` los registra |

### ¿Qué es `Target`?
`EcsEntity` es un nodo "invisible": no tiene posición ni dibujo. `Target` indica **qué nodo de Godot es la entidad**,
es decir, a qué nodo apunta su `NodeRef`.
- **Vacío (lo normal):** el nodo padre. Pon el `EcsEntity` como hijo de tu `CharacterBody2D`, `Node3D`, etc.
- **Con valor:** otro nodo. Úsalo solo si el `EcsEntity` no cuelga directamente del nodo que quieres, por ejemplo
  si lo guardas dentro de una carpeta `Ecs`, o si el nodo visual es un hermano.
- Si el `EcsEntity` no tiene padre (o cuelga de la ventana raíz), el nodo es él mismo.

### NodeRef: entidad ↔ nodo de Godot
```csharp
// Entidad → nodo (en un sistema del hilo principal)
Query.ForEachEntity((ref Velocity v, ref NodeRef n, Entity e) =>
{
    if (n.As<Node2D>() is Node2D node) node.Position += v.Value * Tick.deltaTime;
});

// Entidad → nodo, fuera de una query
if (entity.TryGetNode(out CharacterBody2D body)) { /* ... */ }

// Nodo → entidad (señales, colisiones, UI…)
if (EcsEntity.TryGetEntity(body, out Entity entity)) { /* ... */ }
```
`NodeRef.IsValid` es `false` si el nodo ya se liberó: compruébalo antes de usarlo (`As<T>()` ya lo hace).

## Orden de ejecución
Cada frame, Godot llama a `EcsWorld`, que actualiza dos `SystemRoot` (uno por fase). Cada uno ejecuta sus sistemas **en secuencia**,
y al final aplica los cambios aplazados del `CommandBuffer`.
```
_PhysicsProcess → sistemas de fase Physics  (por Order) → CommandBuffer
_Process        → sistemas de fase Process  (por Order) → CommandBuffer → limpia eventos (si RecordEvents)
```
- **Fase:** `[EcsSystem(EcsPhase.Process)]` o `EcsPhase.Physics`. Godot puede ejecutar la física cero o varias veces por frame,
  y lo hace antes de `_Process`. Un grupo pertenece a una sola fase.
- **`Order`:** menor = antes (dentro de la fase). Con el mismo `Order` se ordenan por nombre completo de la clase.
  Convención recomendada: **0-99 input, 100-499 lógica, 500 o más presentación**, y valores negativos para observadores.
- **Grupos (`SystemGroup`):** cuentan como un solo sistema en la lista, y dentro corren en el orden en que los añades en el
  constructor. Con `Enabled = false` pausas todo el grupo. Los sistemas dentro de un grupo **no** llevan `[EcsSystem]`.
- **Dependencias:** no hay "ejecutar después de X". El orden lo fijan `Order` y los grupos. Lo que un sistema cambia por `ref`
  lo ve el siguiente al instante; lo que cambia con un `CommandBuffer` (añadir tags, borrar entidades) se aplica al final del update
  y lo ven los sistemas en el frame siguiente.
- **Controlarlo en ejecución:** `EcsWorld.Instance.GetSystem<T>()` devuelve un sistema o grupo ya registrado (también dentro de grupos).
  ```csharp
  EcsWorld.Instance.GetSystem<CombatGroup>().Enabled = false;   // pausar solo el combate
  ```
  `GetSystem` devuelve `null` si no existe. `GetTree().Paused = true` pausa todo el mundo ECS.
- **Paralelismo:** solo el interior de un job `RunParallel()` usa varios hilos. Los sistemas entre sí son secuenciales.

## Observadores (reaccionar a cambios)
Dos formas, ambas con la plantilla **ECS - Observer**:
1. **Eventos del store.** En `OnAddStore` de un `BaseSystem` te suscribes a `store.OnComponentAdded`, `store.OnComponentRemoved` o
   `store.OnTagsChanged`. El manejador se ejecuta en el momento del cambio (los cambios por `CommandBuffer`, al final del update),
   así que mantenlo corto.
2. **Sistema reactivo.** Con `EcsWorld.Instance.RecordEvents = true` y `Query.EventFilter.ComponentAdded<T>()`, un `QuerySystem`
   de fase Process solo ve las entidades que cambiaron ese frame (`Query.HasEvent(entity.Id)`). `EcsWorld` limpia los eventos solo
   al final de cada `_Process`. `RecordEvents` tiene un pequeño coste; los eventos directos del store no lo necesitan.

No emitas señales (`EmitSignal`) dentro de un bucle de query: recógelas en una lista y emítelas después.

## Reglas importantes
1. **Componentes = `struct` de datos puros.** Sin lógica. "Datos puros" son números, `bool`, enums y vectores (`Vector2` vale).
   No lo son los objetos de Godot (`Node`, `Sprite2D`, recursos): solo se tocan desde el hilo principal.
   Usa `ITag` (0 bytes) para estados de sí o no.
2. **Nombres reservados por Friflo:** `Position`, `Rotation`, `Scale3`, `Transform`, `EntityName`, `Disabled`, `TreeNode`, `UniqueEntity`
   (error de ambigüedad CS0104). Máximo 256 tipos de componente y 256 de tag.
3. **Los sistemas paralelos solo compensan con mucho cálculo** (en cambios masivos de datos simples suele ganar un `QuerySystem`
   normal). Dentro de ellos, cambios estructurales con `CommandBuffer.Synced`.
   **Nada de la API de Godot en sistemas paralelos** (`RunParallel`): el árbol de escenas no es thread-safe. `NodeRef` y cualquier
   `Node` solo se usan en sistemas del hilo principal. El patrón es dividir: el paralelo calcula con datos puros y un sistema normal lo aplica al nodo.
4. **Cambios estructurales con `CommandBuffer`** dentro de queries (añadir/quitar componentes, borrar entidades). Hacerlo directo
   lanza `StructuralChangeException`.
5. **Un sistema, un registro.** Los sistemas dentro de un `SystemGroup` no llevan `[EcsSystem]` (solo el grupo).
6. **Un `EcsEntity` por nodo Target.** Si hay dos, Godot muestra un aviso y `TryGetEntity` devuelve la primera.
7. **Una excepción dentro de un sistema** se muestra en la salida de Godot con su traza y ese frame se pierde; el siguiente funciona.

## Rendimiento
Empieza por lo simple y sube de nivel solo si mides un problema:
1. `Query.ForEachEntity` (por defecto).
2. Método `[Query]` (plantilla **Generated Query**): sin lambdas y casi sin asignaciones.
3. `Query.Each` con una struct `IEach` (plantilla **Boosted Each**): según Friflo, ~3x más rápido que `ForEachEntity`.
   La ganancia es pequeña si el coste real es la llamada a Godot (`node.Position`).
4. `RunParallel()` (plantilla **Multithread**): crea el `QueryJob` una vez (`_job ??= …`) y reutilízalo.

Para medir:
```csharp
EcsWorld.Instance.SetMonitorPerf(true);          // activar la medición
GD.Print(EcsWorld.Instance.GetPerfLog());         // tiempo, memoria y entidades por sistema
```
Solo para depurar; ponla en `false` en el juego final.

## Plantillas incluidas
| Plantilla | Para qué |
|---|---|
| ECS - Component | Un componente (struct `IComponent`) |
| ECS - Tag | Un tag (struct `ITag`, 0 bytes) |
| ECS - Component Authoring | Nodo con `[Export]` que añade componentes |
| ECS - Entity Blueprint | `EcsEntity` con código propio (`OnEntityCreated`) |
| ECS - QuerySystem (Main Thread) | Lógica que toca nodos de Godot |
| ECS - QuerySystem (Multithread) | Cálculo masivo con `RunParallel()` |
| ECS - SystemGroup | Agrupar sistemas y activar/desactivar en bloque |
| ECS - Observer | Reaccionar a altas/bajas de componentes y tags |
| ECS - Generated Query (`[Query]`) | Query sin lambdas generada al compilar (paquete Generators) |
| ECS - Boosted Each (`IEach`) | Query ~3x más rápida con `query.Each` (paquete Boost) |

## Funciones de Friflo que la plantilla no usa
- **Jerarquía de entidades** (`entity.AddChild`): la plantilla usa el árbol de escenas de Godot, no la de Friflo; no se sincronizan.
  Motivo: una sola fuente de verdad, y Godot ya resuelve transformaciones heredadas, `QueueFree()` e instanciado de escenas.
  Las entidades sin nodo (balas, partículas) sí pueden usar `AddChild` de Friflo si lo necesitas.
- **Señales de entidad** (`entity.EmitSignal`) y eventos por entidad (`entity.OnComponentChanged`).
- **Índices por valor** (`IIndexedComponent<T>`) y **relaciones** (`IRelation<T>`, `ILinkComponent`): buscar entidades por valor,
  inventarios, "A ataca a B". El índice solo se actualiza con `AddComponent()`; modificar el campo por `ref` no lo actualiza.
  Mantén por debajo de unos 100 los duplicados de un valor y las relaciones por entidad.
- **Scripts** (clases): válidos para pocos miles de entidades; con decenas de miles usa componentes.
- **`entity.Enabled = false`**: la entidad deja de aparecer en las queries (usa `WithDisabled()` para incluirla).
- **Serialización JSON** (`EntitySerializer`): solo structs con campos (no propiedades).

## Exportar con Native AOT / trimming
Solo si activas AOT o recorte (p. ej. iOS): Friflo exige registrar los tipos con `NativeAOT.RegisterComponent<T>()`,
`RegisterTag<T>()` y `CreateSchema()`, y añadir `<TrimmerRootAssembly Include="Friflo.Engine.ECS" />` al `.csproj`.
El registro automático de sistemas usa reflexión: con recorte agresivo habría que registrarlos con `AddSystem()`.
En exportaciones normales (Windows, Linux, macOS, Android) no hace falta nada. No se ha probado una exportación real.

## Más información
- Documentación de Friflo: <https://friflo.gitbook.io/friflo.engine.ecs> (añade `.md` a cualquier página; índice en `/llms.txt`).
- Repositorio de Friflo: <https://github.com/friflo/Friflo.Engine.ECS>.
