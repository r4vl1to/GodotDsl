# Plan Técnico: Herramienta de Modelado tipo EMF con Godot, C# y Friflo ECS

> **Estado del proyecto:** Plantilla renombrada a `GodotDsl` (`GodotDsl.sln` / `GodotDsl.csproj` con exclusión de `src/**`, `samples/**`, `tests/**`).  
> **Entorno base del repositorio:** Godot `4.8` (.NET / C#), `net11.0` (SDK `11.0.101`, runtime `11.0.1`), `Friflo.Engine.ECS` `3.6.0` (incluyendo `.Generators` y `.Boost`).  
> **Estado actual:** **Fase 2 y Gate cerrados** (`docs/GATE.md`). **Fase 3 completada en `phase3/editor`** (editor visual autoexplicativo en Godot 4.8 con Etapas A, B y C + `Remove` en contención con hooks y guarda `1..*` + Deshacer/Rehacer atómico con `IEditCommand`/`CompoundEditCommand`/`CommandHistory`). Siguiente paso: merge a `main` y preparar Fase 4a.

---

## 1. Objetivo, Niveles de Modelado y Alcance

- **Qué es:** Un editor visual de modelado donde se define un modelo de dominio, se valida, se genera código C# determinista y se comparan arquitecturas distintas a partir del mismo diseño.
- **Qué no es:** Un generador de aplicaciones completas. La herramienta genera la estructura, contratos, ganchos de extensión y código repetitivo; la lógica de negocio/juego se escribe manualmente en clases parciales (`partial`).
- **Separación explícita de niveles (M2 / M1 / M0):**
  - **M2 (Metamodelo):** Definición fija en `Modeling.Core` (`Package`, `Class`, `ComponentGroup`, `Attribute`, `ValueRelation`, `Reference`, `Enum`, `DataType`).
  - **M1 (Modelo de usuario):** El diagrama/esquema de dominio que crea el usuario y valida primero a mano (`inventory.model.json`) antes de editarlo visualmente en Fase 3 (`*.model.json` + `*.layout.json`).
  - **M0 (Instancias en runtime):** Entidades vivas en `EntityStore` (Friflo) u objetos OOP en ejecución, inspeccionados en Fase 4.
- **Alcance de la v1:**
  - Un único lenguaje destino: **C#**.
  - Un único usuario (flujo local, sin colaboración en tiempo real).
  - Dos perfiles/plantillas de generación desde **Fase 2**: **ECS (Friflo)** y una variante **Orientada a Objetos (OOP) mínima** para que el IR no quede hecho a medida de Friflo; la comparativa completa llega en Fase 5.
- **Principio rector:** Empezar pequeño. Cerrar primero el ciclo `modelo → código → ejecución por consola` y superar el punto de decisión de Fase 2 antes de construir `Modeling.Edit` y el editor visual en Godot.

---

## 2. Correcciones Técnicas sobre Friflo ECS

| Afirmación inicial | Realidad técnica en Friflo ECS 3.6.0 | Implicación para el generador |
|---|---|---|
| *"Las asociaciones van a `IRelation`"* | Para enlazar entidades existen `ILinkComponent` (1 enlace por tipo) e `ILinkRelation` (varios enlaces por entidad, uno por destino único). `IRelation<TKey>` sirve para listas de valores repetidos con clave (p. ej. stacks de inventario). | Distinguir en M2 entre **`Reference`** entre clases (`ILinkComponent` / `ILinkRelation`) y **`ValueRelation`** (`IRelation<TKey>`). |
| *"Las relaciones son bidireccionales"* | Cada enlace tiene sentido origen → destino. Los entrantes se consultan con `IndexExtensions.GetIncomingLinks<T>` o `RelationExtensions.GetIncomingLinks<T>` (O(1)), pero el equivalente a `EOpposite` de EMF debe generarse explícitamente. | El `.genmodel` y los helpers generados gestionan la simetría cuando una `Reference` defina `opposite`. |
| *"Todo es O(1)"* | Añadir/consultar por clave o borrar en `IRelation` / `ILinkRelation` escala como $O(N)$ sobre el número de relaciones de la entidad (~100 máx. recomendado). | Advertir en validación y evitar modelar grafos masivos por entidad como `ILinkRelation`. |
| *"Una `EClass` equivale a un componente"* | Una clase de dominio suele corresponder a una **entidad** (arquetipo) compuesta por varios `IComponent` / `ITag`. | Regla v1: 1 `Class` con atributos propios → 1 `struct : IComponent` principal (más `ComponentGroup` opcional e inheritance por composición). |
| *"`ILinkRelation` equivale a `List<Target>`"* | No son equivalentes: `ILinkRelation` no admite destinos duplicados y no garantiza orden de lista (`IsUnique = true, IsOrdered = false`). | Añadir `IsUnique` e `IsOrdered` en `Reference` para que la comparación ECS vs OOP (`HashSet<Target>` vs `List<Target>`) sea justa. |
| *"Se genera el 80–90 % del código"* | No existe respaldo empírico previo para este dominio concreto. | Medirlo de forma objetiva sobre el caso piloto en Fase 2. |
| *"Núcleo sin código `unsafe`"* | Confirmado: el núcleo de `Friflo.Engine.ECS` no usa `unsafe`; solo lo emplea la extensión opcional `Boost`. | Tenerlo en cuenta para portabilidad y trimming/AOT. |
| *"EntitySerializer restaura todas las relaciones"* | En Friflo 3.6.0, `IRelation<string>`, `IRelation<int>`, `IRelation<Enum>` e `ILinkRelation` hacen roundtrip por separado, **pero** si una misma entidad tiene ≥ 2 tipos de relación distintos, `ReadIntoStore` / `DataEntityToEntity` solo restaura el primero y descarta los siguientes sin error (`DataEntity.components` sí conserva el JSON completo). | En Fase 2, `Runtime.Friflo` aporta un **adaptador de serialización obligatorio (siempre activo, sin opción de desactivarlo)** que procesa todas las relaciones en **dos pasadas** (soportando enlaces a entidades cargadas después en el JSON). Además, abrir issue en `friflo/Friflo.Engine.ECS` con el caso mínimo reproducible. |
| *"`[EnumValue]` protege renombres de enum en `EntitySerializer`"* | Verificado en Fase 0: `EntitySerializer` `3.6.0` **ignora** `[EnumValue("...")]` y `[EnumMember(Value = "...")]`, serializando siempre por el nombre C# del miembro; al leer un nombre antiguo tras renombrar el miembro, falla con `"Cannot assign string to enum ..."` dejando el valor por defecto `0`. | El adaptador obligatorio de `Runtime.Friflo` (Fase 2) **escribe** siempre la `serializationKey` estable (p. ej. `"main_hand"`) y **lee** aceptando tanto la `serializationKey` como los `aliases` declarados en M1 (p. ej. `["MainHand"]` para cargar `pilot-save-v0.json` incluso tras futuros renombres). |

---

## 3. Arquitectura, Topología del Repositorio y Flujo de Generación

### 3.1 Topología del repositorio y módulos de la solución

`GodotDsl.csproj` permanece en la raíz (conservando `project.godot` y `.vscode/launch.json`) excluyendo `src/**`, `samples/**` y `tests/**`:

```text
GodotDsl.sln
├─ GodotDsl.csproj          → App Godot 4.8 (Editor.Godot: GraphEdit, inspector, Fase 3/4)
├─ src/
│  ├─ Modeling.Core/        → Fase 1 (mínimo): Metamodelo M2, serialización JSON y validación
│  ├─ Modeling.Generation/  → Fase 2: Perfil (.genmodel), IR, generador C# puro (Friflo + OOP mínima) y manifiesto
│  ├─ Modeling.Cli/         → Fase 2: Validación y generación headless sin Godot
│  ├─ Runtime.Friflo/       → Utilidades para código ECS generado (CommandBuffer, opposite, cascada, serialización)
│  └─ Modeling.Edit/        → Fase 3: ModelEditingService (IEditCommand, CompoundEditCommand, CommandHistory Undo/Redo atómico), DiagramLayout, DiagramProjection, validación y generación en proceso
├─ samples/
│  └─ Pilot.Inventory/      → Piloto de Fase 0 en consola (.NET 11 puro + Friflo 3.6.0) + inventory.model.json
└─ tests/                   → Suite funcional compartida (tests/Pilot.Inventory.Tests, 20 tests xUnit + Fixtures/pilot-save-v0.json; fachada agnóstica de Friflo en Fase 2), unitarios y BenchmarkDotNet
```

**Reglas de dependencia y decisiones de implementación:**
- `Modeling.Core` **no conoce ni Godot ni Friflo** y en **Fase 1 se mantiene mínimo** (sin comandos ni Undo/Redo, que pasan al inicio de la Fase 3 en `Modeling.Edit`).
- **Generador en C# puro (sin Scriban en v1):** `Modeling.Generation` usa escritores C# puros (`StringBuilder` / escritor indentado). Menos dependencias, depuración directa y cero exposición a vulnerabilidades de plantillas externas.
- **Manifiesto anti-huérfanos estricto:** cada ejecución del generador escribe un manifiesto (`.generated-manifest.json`) con las rutas emitidas y elimina **únicamente** los archivos que (1) figuraban en el manifiesto anterior, (2) ya no aparecen en el nuevo manifiesto y (3) resuelven estrictamente dentro del directorio de salida configurado. Nunca borra un `*.g.cs` arbitrario que no estuviera registrado en el manifiesto previo.
- **Convivencia con Godot:** aunque `project.godot` conserva el autoload `EcsWorld`, el editor no guarda ni edita el modelo M1 dentro de `EcsWorld.Store`.

### 3.2 Pipeline de compilación del modelo (5 pasos)

1. **Modelo abstracto (M1):** Qué existe en el dominio (`Package`, `Class`, `Attribute`, `ValueRelation`, `Reference`, `Enum`, `DataType`).
2. **Validación:** Reglas estructurales, semánticas y advertencias del perfil Friflo. Si hay errores bloqueantes, no se emite código.
3. **Perfil de generación (`.genmodel`):** Configura estrategia (Friflo ECS vs OOP mínima), namespaces, `ComponentGroup` y `opposite`.
4. **Modelo intermedio (IR):** Resuelve nombres completos C# (`global::`), tipos nullable/valores por defecto, imports, ganchos `partial`, claves `[ComponentKey]` y manifiesto de salida.
5. **Escritores C# puros:** Emiten texto determinista a partir del IR sin tomar decisiones arquitectónicas.

Generar **Friflo ECS** y una **variante OOP mínima** ya desde la **Fase 2** garantiza que el IR sea realmente agnóstico de arquitectura desde el primer día.

---

## 4. Metamodelo Mínimo Ampliado (M2), Persistencia y Reflexión

- **Elementos soportados en v1 (M2):**
  - `Package`
  - `Class`: `IsAbstract`, `BaseClassId`, `IsMarker`, `ApplicableToClassIds` (solo en marcadoras; **incluye automáticamente todas las subclases** de cada clase listada), `TagSerializationKey`, `ComponentGroups` (lista de elementos con identidad propia `id`, `name`, `serializationKey`, cada uno mapeado a un `struct : IComponent`; los datos base compartidos como `IdentityData` llegan por herencia/composición)
  - `Attribute` (`Name`, `TypeId`, `IsNullable`, `DefaultValue`, `IsCollection`, `SerializationKey`, y `ComponentGroupId` apuntando al `ComponentGroup` propietario; cuando el tipo es `Enum`, `DefaultValue` referencia el **ID** del miembro, p. ej. `"en_slot_main_hand"`). **Listas simples en atributos (`IsCollection = true`) quedan fuera de la v1:** la validación en `Modeling.Core` las rechaza con error explícito (remitiendo a `ValueRelation` o `Reference`).
  - `ValueRelation` (o `KeyedValue`): elemento específico de M2 con `SerializationKey`, `KeyAttributeId` (apuntando a uno de sus propios `Attributes`, cuyo `TypeId` define el tipo de clave) y `Attributes` de valor (sin `ComponentGroupId`) para representar listas repetidas con clave como `InventoryStackRelation : IRelation<string>`, de modo que el piloto sea 100 % dibujable y generable
  - `Reference`: `Cardinality` (`One` [`1`], `ZeroOrOne` [`0..1`], `ZeroOrMany` [`0..*`], `OneOrMany` [`1..*`]), `IsContainment`, `ContainmentTagName`/`ContainmentTagSerializationKey` (obligatorios si `IsContainment = true`), `DeletePolicy` (`Cascade` / `Orphan` / `Restrict`), `OppositeReferenceId` (los opuestos deben apuntarse mutuamente), `IsDerivedOpposite`, `SerializationKey` (obligatoria cuando `!IsContainment && !IsDerivedOpposite`), `ReassignPolicy` (`Replace`), `OppositeConflictPolicy`, `IsUnique`, `IsOrdered`, `LinkAttributes`, `UniqueBy` (por **ID** de `LinkAttribute`, p. ej. `["lattr_equipped_slot"]`) y `DuplicateTargetPolicy` (`RejectIfLinkAttributesDiffer`: impide mover silenciosamente de slot un ítem ya equipado). **Nota de alcance M2:** invariantes cruzadas entre referencias distintas (como exigir mochila propia para equipar y desequipar al mover al banco o cambiar de portador) quedan **fuera de M2 v1** y se expresan como **lógica manual** mediante hooks `partial` (`OnBeforeEquip(character, equipment, ref bool allow)`, `OnAfterAddBackpackItem`, `OnAfterAddBankItem`).
  - `Enum` (miembros con `Id`, `Name`, `Value`, `SerializationKey` y `Aliases` para traducción estable + carga de partidas legadas en el adaptador de persistencia)
  - `DataType`
- **Identidad estable en M1 y M0:**
  - En **M1**, cada elemento tiene un ID único inmutable para renombrar sin romper referencias.
  - En **M0 (partidas guardadas)**, el generador emite **siempre** claves fijas (`[ComponentKey("<clave>")]`, `[TagName("<clave>")]` y `[Serialize("<clave>")]` en cada campo de `struct`, verificados en Fase 0); la traducción estable de miembros `Enum` se resuelve en el adaptador obligatorio de `Runtime.Friflo` (ya que Friflo 3.6.0 ignora `[EnumValue]`).
- **Alcance de persistencia v1:**
  - **M1:** 1 archivo `*.model.json` + 1 archivo `*.layout.json` (con `schemaVersion` desde el día 1 y salida JSON determinista con finales de línea `LF` en cualquier plataforma).
  - **M0 (Friflo):** `struct : IComponent` y relaciones con **campos públicos** (no propiedades) para compatibilidad con `EntitySerializer`.
- **Observer y Reflexión (Fase 3 y 4):**
  - `Modeling.Edit` (Fase 3) centraliza toda edición en `ModelEditingService` respaldado por `IEditCommand` / `CompoundEditCommand` / `CommandHistory` (Undo/Redo atómico con coherencia de punto de guardado) y `DiagramLayout`.
  - En Fase 4, `EntityStore.GetEntitySchema()` + DTOs/metadatos inspeccionan instancias vivas.

---

## 5. Mapeo EMF → Friflo ECS 3.6.0 (y contraste OOP)

| Concepto del Metamodelo | Traducción en Friflo ECS 3.6.0 | Traducción en OOP (referencia) |
|---|---|---|
| `Class` | Arquetipo + fábrica (`CreateX(...)`) + hook `partial` | `public partial class X` |
| `Attribute` (grupo) | `public partial struct : IComponent` con `[ComponentKey]`, **campos públicos**, nulabilidad y `DefaultValue` | Propiedades con tipo nullable/default |
| `Class` marcadora (sin datos) | `public partial struct : ITag` | Interfaz marcadora o clase sin estado |
| `Reference` con contención | `AddChild` + **`ITag` dedicado por referencia contenedora** (evita mezclar mochila/banco en `ChildEntities`) + helper de `DeletePolicy` (`Cascade`) | Propiedad/colección poseída |
| `Reference` `1` (obligatoria) | `ILinkComponent` exigido como parámetro no nulo en fábrica + validación en runtime vía helpers | Parámetro obligatorio en constructor / `required` |
| `Reference` `0..1` | `ILinkComponent` (opcional) + reglas explícitas de `Opposite`: `Replace` reemplaza origen previo, conflicto si opuesto `0..1` está ocupado, limpieza al borrar | Propiedad nullable `Target?` |
| `Reference` `0..*` / `1..*` (`IsUnique=true, IsOrdered=false`) | `ILinkRelation` (destinos únicos sin orden; con `LinkAttributes`, `UniqueBy` y `RejectIfLinkAttributesDiffer` en helpers generados; `1..*` valida al menos 1 enlace) | `HashSet<Target>` (o `List<Target>` si `IsUnique=false` / `IsOrdered=true`) |
| `ValueRelation` (`KeyType`) | `IRelation<TKey>` | `Dictionary<TKey, TValue>` |
| Herencia | Composición: se añaden también los componentes/tags del padre | Herencia C# (`class Sub : Base`) o interfaces |

### Garantías en borrados, `Opposite` y puntos de extensión (`partial`)
- **Reglas de integridad y borrados:** las políticas `Cascade` / `Restrict` / `Orphan`, la cardinalidad `1` / `1..*` y la simetría `Opposite` (con `ILinkComponent`: reasignación al cambiar destino, rechazo/conflicto si el opuesto `0..1` ya está ocupado, y limpieza en ambos extremos) se garantizan al operar mediante los **helpers generados** (no ante llamadas directas a `entity.DeleteEntity()`).
- **Diagnóstico en `Debug` (`Runtime.Friflo`):** los helpers marcan su propio ámbito de borrado gestionado; un listener opcional en `store.OnEntityDelete` puede avisar si se detecta un borrado directo fuera de ámbito. Queda como **diagnóstico**, nunca como garantía dura.
- **Puntos de extensión:** `*.g.cs` siempre regenerables (limpiando solo huérfanos registrados en `.generated-manifest.json`); `public partial struct` y `public static partial class`; hooks `static partial void On<Class>Created(...)`.

---

## 6. Reglas de Validación y Decisiones Clave

### Reglas de validación y contratos de generación
- **Listas simples en `Attribute` (`IsCollection = true`):** rechazadas con error bloqueante en `Modeling.Core` (usar `ValueRelation` o `Reference` en v1).
- **Unicidad de claves de serialización (`Modeling.Core`):**
  - `serializationKey` es obligatoria y debe ser **única en todo el modelo** entre todos los `ComponentGroup`, las `Reference` no contenedoras ni derivadas (`!IsContainment && !IsDerivedOpposite`, es decir `ILinkComponent`/`ILinkRelation`) y las `ValueRelation` (`IRelation<TKey>`), porque todas comparten el mismo espacio de claves de componente en `EntitySerializer`. Las `Reference` contenedoras exigen `containmentTagName` y `containmentTagSerializationKey` (y no llevan `serializationKey`); las derivadas (`IsDerivedOpposite = true`) tampoco llevan `serializationKey`.
  - `tagSerializationKey` y `containmentTagSerializationKey` deben ser únicos entre todos los `ITag`.
  - Dentro de cada `Enum`, no puede haber colisiones entre los `serializationKey` y los `aliases` de sus miembros.
  - Los `oppositeReferenceId` deben ser simétricos (apuntarse mutuamente entre las clases origen/destino correspondientes).
  - `uniqueBy` referencia `linkAttributes` por **ID**, y `defaultValue` en atributos de tipo `Enum` referencia el **ID** del miembro.
  - **Políticas de `Reference` (`Modeling.Core`):**
    - `reassignPolicy`: solo en referencias no derivadas con cardinalidad `One` o `ZeroOrOne` (tengan o no opuesto); error en referencias múltiples (`ZeroOrMany`/`OneOrMany`) o derivadas (`IsDerivedOpposite = true`).
    - `linkAttributes`, `uniqueBy` y `duplicateTargetPolicy`: en v1 solo en referencias `ZeroOrMany` o `OneOrMany` que no sean de contención ni derivadas; además `uniqueBy` y `duplicateTargetPolicy` requieren `linkAttributes` no vacíos.
    - `oppositeConflictPolicy`: no permitida sin opuesto ni en opuestos derivados; en referencias no derivadas, exige `Reject`/`Replace` si el opuesto es `One`/`ZeroOrOne` y exige `"NotApplicable"` explícito si el opuesto es `ZeroOrMany`/`OneOrMany`.
- **Validación de clase destino en helpers ECS:** los helpers generados (`AddBackpackItem`, `TryEquipItem`, `SetGuild`, etc.) validan en entrada que las entidades tengan el `ITag` esperado de la clase del parámetro (lanzando `ArgumentException` en caso contrario).
- **Nombres reservados de Friflo** (`Position`, `Rotation`, `Scale3`, `Transform`, `EntityName`, `Disabled`, `TreeNode`, `UniqueEntity`): emitir **advertencia (no error bloqueante)** y generar referencias totalmente cualificadas con `global::` para evitar ambigüedad `CS0104`.
- **Límite de 256 tipos (perfil Friflo, Fase 2 — fuera de `Modeling.Core`):** en la validación del perfil Friflo de Fase 2 (`Modeling.Generation`), contar **todos** los tipos que consumen ranura de componente en `EntitySchema` (componentes de usuario + `ILinkComponent` + `ILinkRelation` + `IRelation<TKey>` + ranuras internas de Friflo) y por separado los `ITag` (hasta 256). Las ranuras internas de Friflo (8 componentes, 1 tag en 3.6.0) deben verificarse mediante un test contra `EntitySchema`, no quedar solo como constante.
- **Relaciones $O(N)$ y restricciones de `ILinkRelation` (perfil Friflo, Fase 2 — fuera de `Modeling.Core`):** advertir cuando los hints opcionales del `.genmodel` indiquen > ~100 relaciones/duplicados por entidad, y rechazar con error bloqueante `IsUnique = false` o `IsOrdered = true` en referencias múltiples no contenedoras del perfil Friflo (válidas en OOP).
- **Adaptador obligatorio de serialización (`Runtime.Friflo`):** implementado directamente sobre `System.Text.Json` con descriptores explícitos, **siempre activo** en el código ECS generado. Lee el formato v0 (`pilot-save-v0.json`, incluyendo todas las relaciones de una entidad y *forward references* en dos pasadas) y escribe la `serializationKey` estable de cada `Enum` (por lo que su salida con claves como `"main_hand"` no pretende ser releída por el `EntitySerializer` nativo de Friflo 3.6.0; basta con que el adaptador lea el formato v0 y su propia salida). Debe fallar explícitamente y de forma **atómica** (sin dejar datos parciales en el `EntityStore`) ante enum desconocido, entidad destino inexistente, clave de componente/tag/campo desconocida o `EntityStore` destino no vacío.
- **Fachada de tests agnóstica (`IInventoryDriver`):** en Fase 2, la suite funcional compartida se desacopla de `Entity` y de cualquier tipo de Friflo mediante `IInventoryDriver` (handle opaco `DomainId`, enums/DTOs propios, hook manual `OnCharacterCreated` conectado de forma coherente en las 3 variantes, persistencia fuera de `IInventoryDriver`) para que **manual, ECS generado y OOP generado** pasen exactamente la misma batería funcional. Los 20 tests actuales de `Pilot.Inventory.Tests` se clasifican en una tabla explícita (funcional vs contrato Friflo) sin perder ninguno, incluidos mochila/banco y `RequireTag`.
- **Decisiones cerradas de Fase 2 (generadores y CLI):**
  - **Orden de ejecución Fase 2:** (1) `Runtime.Friflo` → (2) `IInventoryDriver` sobre manual → (3) `Modeling.Generation` (IR agnóstico + generador ECS + manifiesto estricto + punto de extensión `IProfileValidator`) → (4) variante OOP mínima → (5) `Modeling.Cli` (sin dependencias externas) + reglas del perfil Friflo → (6) Evaluación del Gate.
  - **Alcance del generador (Paso 3):** 1 archivo `*.g.cs` por artefacto, nombres C# regulares derivados del modelo (sin singularización heurística), proyecto generado separado del piloto manual, e implementación **solo** de las características M2 usadas por el piloto y los 3 cambios del Gate; cualquier característica M2 fuera de ese subconjunto falla explícitamente con error claro de "no soportado" sin emitir código parcial.
  - **Variante OOP mínima (Paso 4):** `ComponentGroup` aplanados como propiedades, clases marcadoras (`IsMarker`) mutables en runtime en las clases aplicables, y sin serialización M0 en Fase 2.
  - **Evaluación cualitativa de cierre de Fase 2 (Gate):** sin línea base numérica ni ramas de medición; al terminar la Fase 2 el usuario aplicará los 3 cambios con el generador y decidirá cualitativamente si pasar a Fase 3, manteniendo como requisitos duros: `0` ediciones en `*.g.cs`, todos los tests en verde y compatibilidad de carga con `pilot-save-v0.json`.

### Decisiones arquitectónicas clave
1. **El editor no usa ECS internamente.**
2. **Validar M2 con JSON a mano antes de programar `Core`:** antes de escribir `Modeling.Core`, redactar a mano `inventory.model.json` contra el metamodelo ampliado para comprobar que todo el piloto se expresa sin huecos.
3. **`Modeling.Edit` en Fase 3:** coordina modelo M1 + `DiagramLayout` (`ElementId → (X, Y)`, con `schemaVersion`) a través de `ModelEditingService` y `CompoundEditCommand` atómico (`CommandHistory` con `Undo`/`Redo` y coherencia del punto de guardado). Al borrar una `Class`, elimina herencia en subclases, referencias entrantes/opuestas, aplicabilidad de marcadoras y su entrada de layout sin dejar huérfanos, y `Undo` restaura todo con exactitud (IDs, orden y posición).
4. **Generación determinista + manifiesto de limpieza** en C# puro.

---

## 7. Orden de Ejecución y Hoja de Ruta por Fases

**Orden estricto a seguir:**
1. **Fase 0 cerrada + `inventory.model.json` redactado:** piloto en consola, suite de 20 tests xUnit + fixture congelado `pilot-save-v0.json`, diagnóstico `IRelation` y `Enum` en `EntitySerializer`, `[ComponentKey]`/`[TagName]`/`[Serialize]` en componentes/tags/relaciones, contención con tags, regla de equipamiento y unicidad de slot sin movimiento silencioso, validación de tipos en helpers, `.NET 11` nativo, ejecución en `Godot 4.8 --headless` y `samples/Pilot.Inventory/inventory.model.json` validado.
2. **Fase 1 (`Modeling.Core` mínimo):** metamodelo M2, serialización JSON y validación sobre `inventory.model.json` (sin `Modeling.Edit`).
3. **Fase 2 (`Modeling.Generation` + `Modeling.Cli` + `Runtime.Friflo`):** generador en C# puro (Friflo ECS + **variante OOP mínima** + manifiesto estricto + adaptador obligatorio en dos pasadas), fachada `IInventoryDriver` sin tipos de Friflo y tests de forward references.
4. **Punto de decisión (Gate):** evaluación cualitativa tras aplicar los 3 cambios con el generador y verificar los requisitos obligatorios antes de construir `Modeling.Edit` y el editor visual.

### Criterios del Gate (final de Fase 2)
Al finalizar la Fase 2 se aplican **tres cambios con el generador** y se realiza una **evaluación cualitativa** (sin línea base manual ni mediciones cronometradas) para decidir si continuar a Fase 3:
1. Añadir una clase con **2 referencias**.
2. Renombrar un atributo manteniendo compatibilidad con partidas antiguas (`pilot-save-v0.json`).
3. Añadir una relación con restricción de unicidad (`UniqueBy`).

**Requisitos obligatorios para pasar a Fase 3:**

| Requisito | Criterio |
|---|---|
| **Ediciones manuales en `*.g.cs`** | Ninguna (`0`) |
| **Suite de tests (`IInventoryDriver` ECS y OOP + unitarios + contrato)** | Todos los tests en verde (`0` fallos) |
| **Partidas antiguas (`Fixtures/pilot-save-v0.json`)** | Sigue cargando íntegro sin modificar el fixture |
| **Decisión cualitativa del usuario** | Valoración directa tras ejecutar los 3 cambios con el generador |

- **Evaluación separada para el editor visual (`GraphEdit`):** responder explícitamente *"¿qué ha costado realmente al editar el JSON con esquema?"*. Si el único problema es visualizar el modelo, añadir antes exportación a **Mermaid** desde `Modeling.Cli` (mucho más barato que construir un editor visual completo en Godot).

| Fase | Nombre | Resultado esperado | Criterio de cierre medible | Est. |
|---|---|---|---|---|
| **0** | **Piloto** *(cerrada)* | Inventario a mano en Friflo + suite xUnit + Godot 4.8 + `.NET 11` + `inventory.model.json` + `pilot-save-v0.json` | `IRelation`, `Enum`, `[ComponentKey]`/`[TagName]`/`[Serialize]`, contención con tags, cascada, regla de equipamiento, unicidad de slot, `.NET 11`, 20 tests, Godot headless e `inventory.model.json` verificados | 1 sem |
| **1** | **Núcleo mínimo** *(cerrada)* | `Modeling.Core` (M2 completo, carga/guardado de `inventory.model.json`, validación estricta) | Roundtrip JSON sin pérdida + rechazo de listas simples + todas las reglas de validación probadas en consola (55 tests) | 1–2 sem |
| **2** | **Generador + CLI** *(cerrada)* | C# puro (`Modeling.Generation` + `Modeling.Cli` + `Runtime.Friflo`): Friflo ECS + OOP mínima + manifiesto estricto | **Gate superado (`docs/GATE.md`):** `0` ediciones en `*.g.cs`, 156/156 tests en verde, `pilot-save-v0.json` carga íntegro tras los 4 cambios y aprobación cualitativa | 2–3 sem |
| **3** | **Editor mínimo + Undo/Redo** *(cerrada en `phase3/editor`)* | `Modeling.Edit` (`ModelEditingService` con `IEditCommand`/`CompoundEditCommand`/`CommandHistory`, `DiagramLayout` con `schemaVersion`, generación en proceso) + `GodotDsl` (`GraphEdit`, bienvenida, guía `?`, inspector, errores clicables, Undo/Redo) + `Remove` en contención (`Modeling.Generation`) | **A:** abrir `*.model.json` en `GraphEdit` con layout jerárquico sin solapamientos. **B:** edición básica con IDs/defaults automáticos, confirmación al borrar, `.bak`, `*.layout.json` y Undo/Redo atómico (incluyendo borrados compuestos y movimientos agrupados). **C:** errores clicables, botón `Generar` en proceso con destino configurable y `Abrir carpeta` | 1,5–2 semanas, optimista |
| **3b** | **Edición avanzada** *(opcional)* | Edición visual en UI de `Enum`, `ValueRelation`, `LinkAttributes` y `Opposite` | Creación y edición visual completa de elementos M2 avanzados sin abrir JSON | 2–3 sem |
| **4a** | **Puente Godot (lectura)** | **Proceso hijo aislado (IPC/JSON)** + inspector runtime **solo lectura** de M0 | Ves entidades, componentes, relaciones y tags vivos en ejecución sin tumbar el editor si el código generado falla | 2–3 sem |
| **4b** | **Puente Godot (edición)** | Edición en vivo sobre el proceso hijo aislado (después de validar 4a) | Editas componentes en runtime con seguridad sobre el proceso hijo aislado | 1–2 sem |
| **5** | **Comparación** | Reglas de arquitectura (ciclos, acoplamiento), BenchmarkDotNet y coste de cambio | Comparas Friflo ECS vs OOP sobre el mismo diseño con métricas reproducibles | 3–4 sem |

### Alcance de Fase 3 (`phase3/editor` — `1,5–2 semanas, optimista`)
- **Etapa A (Solo lectura):** abrir `*.model.json` y dibujarlo en `GraphEdit` (clase = nodo, referencia = conexión, herencia distinguible, marcadoras conectadas a sus clases aplicables) con auto-layout jerárquico sin solapamientos y soporte de `*.layout.json` (`schemaVersion: 1`).
- **Etapa B (Edición básica + Undo/Redo):** añadir, renombrar y borrar clases, atributos y referencias pasando siempre por `ModelEditingService` sobre `IEditCommand` / `CompoundEditCommand` / `CommandHistory` (Deshacer/Rehacer atómico con `Ctrl+Z` / `Ctrl+Y` / `Ctrl+Shift+Z`, botones con tooltip descriptivo y coherencia de punto de guardado en `*`), IDs y defaults razonables, confirmación antes de borrar, avisos en lenguaje llano, pantalla de bienvenida y guía `?`, guardado de `*.model.json` y `*.layout.json` con copia `.bak`, preservando intactos `Enum`, `ValueRelations`, `LinkAttributes`, `UniqueBy` y `Opposite`.
- **Etapa C (Validación y generación en proceso):** panel de errores de validación clicables (centrando el grafo y resaltando el elemento en el inspector), configuración única de destino/tipo para modelos nuevos, botón `Generar` en proceso (`Modeling.Generation`, sin CLI) con conteo de creados/cambiados/sin cambios/borrados y botón `Abrir carpeta`, más helper `Remove<Dueño><Ref>` en contención (ECS y OOP) con hooks y guarda `1..*`.
- **Verificación:** los tests de `Modeling.Edit.Tests` usan el fixture congelado (`inventory-model-v0.json`) e incluyen compilación real de modelos nuevos (ECS y OOP) y roundtrip semántico de Undo/Redo para cada operación.

---

## 8. Evaluación y Comparación de Arquitecturas

1. **Análisis estático del modelo:** ciclos, acoplamiento, clases sobredimensionadas y dependencias prohibidas entre paquetes/capas.
2. **Rendimiento medible:** mismo escenario y mismos datos con **BenchmarkDotNet** fuera de Godot, respetando semántica equivalente (`IsUnique` / `IsOrdered`).
3. **Coste de cambio:** archivos manuales modificados ante el mismo cambio de requisitos en ECS vs OOP.

*Nota:* CQRS, buses de eventos complejos y máquinas de estados quedan fuera de la v1.

---

## 9. Riesgos y Mitigaciones

| Riesgo | Mitigación |
|---|---|
| **Crecer sin límite (*scope creep*)** | Una función entra solo si el piloto la necesita (validado antes con `inventory.model.json` a mano). |
| **Fallo al recargar o ejecutar ensamblados en el editor** | **Vía principal en Fase 4:** ejecutar el código generado en un **proceso hijo aislado** (IPC/JSON): más simple, sin bloqueos de `.dll` y un fallo no tumba el editor. (La carga en memoria con Roslyn + `AssemblyLoadContext(isCollectible: true)` queda solo como optimización opcional futura, requiriendo aislar también `Friflo.Engine.ECS` dentro del ALC por su `EntitySchema` estático). |
| **Archivos `*.g.cs` huérfanos al renombrar/borrar** | Guardar `.generated-manifest.json` por generación y borrar **únicamente** rutas del manifiesto anterior ausentes en el nuevo y dentro del directorio de salida. |
| **Rotura de partidas guardadas (M0) al renombrar** | Emitir siempre `[ComponentKey]`, `[TagName]` y `[Serialize]` en campos (verificados en Fase 0); traducción de `Enum` en el adaptador obligatorio de `Runtime.Friflo` (ya que Friflo 3.6.0 ignora `[EnumValue]`). |
| **Cambios estructurales durante una query en Friflo** | Acumular altas/bajas de componentes, tags o entidades en un `CommandBuffer`. |
| **Modificar componentes por `ref` sin disparar eventos/índices** | Verificado en Fase 0: usar helpers `AddComponent` cuando haga falta notificar. |
| **Borrados directos (`DeleteEntity`) saltándose `Cascade`/`Restrict`** | Reglas garantizadas por helpers generados + ámbito de borrado gestionado con aviso diagnóstico en `Debug` (`OnEntityDelete`). |
| **Motor de plantillas externo** | Eliminado en v1: usar un generador en **C# puro** (cero dependencia de Scriban). |
| **Exportación Web (WASM)** | No contar con ella como requisito en v1; soporte C# en web de Godot 4 no garantizado. |
| **Compatibilidad Godot 4.8 / .NET 11 / Friflo 3.6.0** | Verificado en Fase 0: `GodotDsl.csproj`, `Pilot.Inventory` y `Pilot.Inventory.Tests` compilan en `net11.0` y ejecutan en `.NET 11.0.1` (incluido `Godot.exe --headless`). |
| **Bug `EntitySerializer` con ≥ 2 tipos de relación por entidad** | Adaptador obligatorio en `Runtime.Friflo` (siempre activo, en dos pasadas para forward references) leyendo `DataEntity.components` + apertura de issue en `friflo/Friflo.Engine.ECS`. |

---

## 10. Estado y Cierre de Fase 0 (`samples/Pilot.Inventory` y `tests/Pilot.Inventory.Tests`)

### Verificado en Fase 0 (sobre runtime nativo `.NET 11.0.1` / `net11.0`)
1. **Desambiguación de `GetIncomingLinks<T>`:** `IndexExtensions.GetIncomingLinks<T>` vs `RelationExtensions.GetIncomingLinks<T>` (que devuelve `EntityLink<T>` con origen en `.Entity`).
2. **Mutación por `ref` vs eventos:** mutar por `ref` produjo **0** eventos en `OnComponentAdded` y `OnComponentChanged`; el helper con `AddComponent` (`SetCharacterStats`) disparó ambos (`1` / `1`).
3. **`EntityStore.GetEntitySchema()`:** método estático con ranuras `null` que deben filtrarse; expuso 16 `ComponentType` (incluyendo tipos internos de Friflo, enlaces y relaciones) y 8 `TagType` con sus `ComponentKey` / `TagName`.
4. **Topología MSBuild y `.NET 11` nativo:** `GodotDsl.sln` compila `GodotDsl.csproj`, `Pilot.Inventory.csproj` y `Pilot.Inventory.Tests.csproj` en `net11.0` (sin `RollForward`) con 0 errores y 0 advertencias.
5. **Diagnóstico de `IRelation<TKey>` en `EntitySerializer` 3.6.0:**
   - Probadas relaciones con clave `string` (`InventoryStackRelation`), `int` (`DiagnosticIntRelation`), `enum` (`DiagnosticEnumRelation`) e `ILinkRelation` (`EquippedItemLink`): **todas** hacen roundtrip completo (incluyendo múltiples entradas de la misma relación y claves `[ComponentKey]`) cuando la entidad tiene **1 solo tipo de relación**.
   - Confirmado bug de Friflo 3.6.0 cuando **una misma entidad** contiene **≥ 2 tipos de relación distintos** (p. ej. `EquippedItemLink` + `InventoryStackRelation` en `hero`): `WriteStore` emite ambos arrays en JSON y `DataEntity.components` los conserva, pero `ReadIntoStore` y `DataEntityToEntity` solo restauran el primer tipo de relación y descartan los siguientes con `error == null`.
6. **`[ComponentKey]`, `[TagName]`, `[Serialize]` y límites con `Enum`:**
   - Verificados `[ComponentKey]`, `[TagName]` y `[Serialize]` en `IComponent`, `ITag`, `ILinkComponent`, `ILinkRelation` e `IRelation<TKey>`: el JSON emitido sustituye los nombres de struct, tag, relación y campo C# por las claves estables, y un JSON guardado carga correctamente tras renombrar struct/tag/campos (`RenamedStatsV2` / `RenamedTagV2`) y relaciones (`RenamedLinkCompV2`, `RenamedLinkRelV2`, `RenamedValRelV2`).
   - Verificado que `EntitySerializer` `3.6.0` **ignora** `[EnumValue("...")]` y `[EnumMember(Value = "...")]`, emitiendo siempre el nombre C# del miembro; al leer `"slot": "MainHand"` tras renombrar el miembro a `PrimaryHand`, `ReadIntoStore` falla con `"Cannot assign string to enum ..."` y deja el campo en valor `0` (por ello en Fase 2 la traducción estable `serializationKey` + `aliases` va en el adaptador obligatorio de `Runtime.Friflo`).
7. **Contención diferenciada con tags y borrado en cascada:** `BackpackItemTag` y `BankItemTag` separan los ítems en `ChildEntities`, `CalculateCarriedWeight` suma solo mochila (`16`), `CalculateBankWeight` suma solo banco (`25`), y `DeleteCharacterCascade` elimina personaje + hijos contenidos conservando el `Guild` y actualizando `GetIncomingLinks`.
8. **Regla de equipamiento, unicidad de slot, rechazo de movimiento silencioso y validación de tipos:**
   - Hooks `partial` (`OnBeforeEquip(..., ref bool allow)`, `OnAfterAddBackpackItem`, `OnAfterAddBankItem`) verificados: solo se equipa lo que está en la mochila propia; repetir `AddBackpackItem` en el mismo dueño conserva el equipamiento; mover al banco o a otro personaje lo desequipa automáticamente.
   - Rechaza equipar un segundo objeto en un `EquipmentSlot` ya ocupado (`TryEquipItem` devuelve `false`; `EquipItem` lanza `InvalidOperationException`), rechaza mover silenciosamente de slot un objeto ya equipado hasta desequiparlo (`UnequipItem`), y valida el `ITag` esperado en los helpers (`ArgumentException`).
9. **Fixture congelado `tests/Pilot.Inventory.Tests/Fixtures/pilot-save-v0.json`:** generado una sola vez a partir de `EntitySerializer.WriteStore` del piloto completo; el test verifica que en disco contiene ambas relaciones en `hero` (`inv.equipped_item_link` e `inv.inventory_stack`), que la carga nativa pierde `InventoryStackRelation` en `hero` (`0`) manteniendo las de `ally`, y queda listo como partida antigua para el Gate de Fase 2.
10. **Suite xUnit reutilizable (`tests/Pilot.Inventory.Tests`):** 20/20 tests pasando en `net11.0` (0 fallos, 0 omitidos).
11. **Ejecución real en Godot `4.8` (`--headless`):** ejecutada sobre una copia aislada fuera del repositorio (`--import` previo para cachear `uid://` + `Godot.exe --headless --path ... res://scenes/Phase0Verify.tscn --quit-after 60`). Confirmado `Framework=.NET 11.0.1`, autoload `EcsWorld` activo, `IComponent`, `ITag`, `ILinkComponent`, `ILinkRelation`, `IRelation<int>`, `AddChild`, `Query` y roundtrip de `EntitySerializer` con salida limpia (`ExitCode=0`, `[GODOT_PHASE0_VERIFY] OK`, `stderr` vacío).
12. **Modelo M1 inicial (`samples/Pilot.Inventory/inventory.model.json`):** redactado y validado sintácticamente cubriendo `NamedEntity`, `Guild`, `Character`, `Item`, `Equipment`, `QuestBound` (`applicableToClassIds` incluyendo subclases), `componentGroups` con identidad propia, `ItemRarity`/`EquipmentSlot` (con `serializationKey` y `aliases`), contención diferenciada, `Opposite`, `LinkAttributes` + `UniqueBy`, y `ValueRelation`.

### Pendientes de Fase 0
- Ninguno: Fase 0 cerrada y `inventory.model.json` validado. Siguiente paso: comenzar **Fase 1 (`Modeling.Core`)**.
