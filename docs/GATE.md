# Evaluación del Gate (Fase 2) — Rama `gate/eval`

Este documento resume, en lenguaje sencillo, qué pasó al aplicar **4 cambios reales** sobre el modelo de inventario usando únicamente el generador (`Modeling.Cli`), sin editar a mano ningún archivo generado (`*.g.cs`).

## Resumen de requisitos obligatorios

| Requisito | Resultado |
|---|---|
| **Ediciones manuales en archivos generados (`*.g.cs`)** | **0** (comprobado automáticamente byte a byte por los tests) |
| **Todos los tests en verde** | **Sí — 153/153 tests pasados** (`0` errores, `0` avisos) |
| **La partida antigua `pilot-save-v0.json` sigue cargando** | **Sí — íntegra**, con el saldo antiguo `"gold": 275` cargado en el nuevo campo `Coins`, `Motto` vacío (`null`) y sin modificar el archivo de partida |
| **Rama `main` intacta** | **Sí** (todo está solo en `gate/eval`) |

---

## Detalle de cada cambio

### Cambio 1 — Nueva clase `Quest` (misión) con `RequiredLevel` y dos enlaces opcionales (`Owner` y `Reward`)

- **Qué hubo que escribir:**
  - **En el modelo (`inventory.model.json`):** **55 líneas** para definir la clase `Quest`, que hereda el código y nombre de `NamedEntity`, su dato `RequiredLevel` y sus dos enlaces opcionales (`Owner` hacia un personaje y `Reward` hacia un objeto).
  - **En código manual (`Manual/*.cs`):** **0 líneas**.
  - *(Nota de pruebas: hubo que ajustar 3 tests antiguos que asumían que el modelo tenía exactamente 6 clases y un número fijo de tipos; además se añadió un test nuevo para comprobar que `Quest` funciona.)*
- **Qué falló o resultó confuso:**
  - El código generado funcionó a la primera, pero **3 tests internos fallaron** porque estaban mirando directamente el archivo `inventory.model.json` vivo y esperaban exactamente 6 clases o un número fijo de tipos.
  - Escribir el bloque en JSON a mano resulta algo repetitivo: hay que inventar 5 identificadores internos (`cls_quest`, `grp_quest_data`, `attr_quest_required_level`, `ref_quest_owner`, `ref_quest_reward`) y repetir propiedades como `isUnique`, `isOrdered` o `deletePolicy`.
- **Mensajes de error poco claros:**
  - Los dos tests del límite de Friflo fallaron diciendo `"tag slot limit exceeded: 257 (maximum 256)"` y `"component slot limit exceeded: 259 (maximum 256)"`. Para alguien que acaba de añadir una sola clase, ese mensaje asusta: parece que el modelo rompió el límite real de Friflo, cuando en realidad era un test artificial que sumaba 240/248 elementos de relleno sobre el modelo vivo.
- **Qué hizo el generador por ti:**
  - Creó y actualizó **386 líneas de código C#** automáticamente en las dos versiones del proyecto:
    - **Versión ECS (Friflo):** 4 archivos nuevos (`QuestTag`, `QuestData`, `QuestOwnerLink`, `QuestRewardLink`) + métodos de creación, enlace, consulta, borrado y guardado/carga de partidas (**201 líneas**).
    - **Versión OOP:** 1 archivo nuevo (`Quest`) + métodos equivalentes y limpieza automática al borrar personajes u objetos (**185 líneas**).

---

### Cambio 2 — Renombrar `Character.Gold` a `Coins` manteniendo las partidas antiguas

- **Qué hubo que escribir:**
  - **En el modelo (`inventory.model.json`):** **1 línea** (cambiar `"Gold"` por `"Coins"`, dejando `"serializationKey": "gold"` igual).
  - **En código manual (`Manual/InventoryLogic.cs`):** **3 líneas** en ECS y **3 líneas** en OOP (cambiar `.Gold` por `.Coins` en la transferencia de monedas).
  - *(En los tests/adaptadores hubo que cambiar 4 líneas que también leían `.Gold`.)*
- **Qué falló o resultó confuso:**
  - Nada inesperado: al regenerar, la compilación falló de inmediato en los puntos exactos donde el código manual seguía llamando a `Gold`. Una vez actualizadas esas 3 líneas por proyecto, todo volvió a compilar y la partida antigua `pilot-save-v0.json` (que en disco todavía dice `"gold": 275`) cargó directamente en `Coins = 275`.
- **Mensajes de error poco claros:**
  - El compilador de C# dice: `"CharacterStats" no contiene una definición para "Gold" ni un método de extensión accesible... (¿falta alguna directiva using o una referencia de ensamblado?)`. La parte del paréntesis sobra y puede despistar a quien no programa; el problema real era simplemente el cambio de nombre.
- **Qué hizo el generador por ti:**
  - Actualizó automáticamente el nombre en el dato, en la fábrica de creación y en el lector/escritor de partidas en **ECS (5 líneas)** y **OOP (5 líneas)**, manteniendo la clave interna `"gold"` intacta para no romper partidas guardadas.

---

### Cambio 3 — `QuickSlots` (accesos rápidos) en `Character` hacia `Item`, con `SlotIndex` único

- **Qué hubo que escribir:**
  - **En el modelo (`inventory.model.json`):** **22 líneas** para declarar la lista de accesos rápidos, su número de casilla (`SlotIndex`) y la regla de que no puede haber dos objetos en la misma casilla ni moverse uno en silencio a otra.
  - **En código manual (`Manual/*.cs`):** **0 líneas**.
  - *(Nota de pruebas: se añadió un test para probar los accesos rápidos y se renombró una prueba anterior que usaba casualmente el mismo nombre `QuickSlots` sobre el modelo vivo.)*
- **Qué falló o resultó confuso:**
  - El código generado funcionó a la primera, pero volvió a aparecer el mismo problema de tests acoplados al modelo vivo: un test anterior ya intentaba inyectar una relación de prueba llamada `QuickSlots` sobre `inventory.model.json` y chocó por nombre duplicado.
- **Mensajes de error poco claros:**
  - El mensaje `Duplicate member name 'QuickSlots' on class 'Character'` era claro en sí mismo, pero solo indicaba el error dentro del test de prueba, no que ese test estaba usando el archivo real del proyecto en lugar de una copia aislada.
- **Qué hizo el generador por ti:**
  - Generó **216 líneas de código C#** con lógica no trivial:
    - **Versión ECS:** archivo `CharacterQuickSlotsLink.g.cs` + métodos `TryAdd`, `Add`, `Remove`, `Get` y `GetHolders` con comprobación de unicidad por `SlotIndex`, rechazo de movimiento silencioso, idempotencia, hooks `partial` y soporte en el guardado de partidas (**116 líneas**).
    - **Versión OOP:** archivo `CharacterQuickSlotsLink.g.cs` + la misma validación de unicidad y limpieza automática al borrar (**100 líneas**).

---

### Cambio 4 — Nuevo dato `Motto` (lema) en `Guild` y enlace `0..1` `Founder` (fundador) de `Guild` hacia `Character`

- **Qué hubo que escribir:**
  - **En el modelo (`inventory.model.json`):** **21 líneas** (8 para el lema `Motto` y 13 para el enlace opcional `Founder`).
  - **En código manual (`Manual/*.cs`):** **0 líneas**.
  - *(En los dos adaptadores de test hubo que pasar `null` en `CreateGuild`, 2 líneas en total, más un test nuevo para comprobar `Motto`, `Founder` y la carga de `pilot-save-v0.json`.)*
- **Qué falló o resultó confuso (el hallazgo más importante de toda la prueba):**
  - En el primer intento definimos `Motto` como obligatorio con un valor por defecto vacío (`"defaultValue": ""`), que es lo más natural cuando amplías un modelo ya en uso. Ocurrieron **dos fallos inesperados**:
    1. **La compilación falló** en los sitios que llamaban a `CreateGuild(...)` porque el generador pidió `motto` como parámetro obligatorio en lugar de hacerlo opcional con `= ""`.
    2. **Al cargar la partida antigua `pilot-save-v0.json`, la carga falló** porque la partida vieja no tiene el campo `"motto"` y el generador emitió una lectura obligatoria (`ReadString("motto")`) ignorando el `defaultValue` que estaba escrito en el JSON.
  - Para que la partida antigua siguiera cargando sin tocar el generador ni ningún `*.g.cs`, hubo que cambiar `Motto` a opcional (`"isNullable": true`), con lo que las partidas antiguas cargan con `Motto = null`.
- **Mensajes de error poco claros:**
  - `Missing required field 'motto' at entity[1].components['inv.guild_info']` dice exactamente qué falta, pero **resulta confuso** si acababas de escribir `"defaultValue": ""` en el modelo: nada te avisa de que el generador actual todavía ignora `defaultValue` al leer partidas antiguas y al generar `Create<Clase>`.
  - El error de compilación `CS7036` (`No se ha dado ningún argumento que corresponda al parámetro requerido "motto"`) sorprende por la misma razón.
- **Qué hizo el generador por ti:**
  - Generó **153 líneas de código C#** entre **ECS (78 líneas)** y **OOP (75 líneas)**: el enlace `GuildFounderLink`, la actualización de `GuildInfo`/`Guild`, los métodos `Set`/`TrySet`/`Clear`/`TryGet` de `Founder`, la limpieza al borrar y el guardado/carga de `Motto` y `Founder`.

---

## Resumen numérico de los 4 cambios

| Cambio | JSON escrito a mano | Código manual (`Manual/*.cs`) | Código generado automáticamente (ECS + OOP) | Ediciones en `*.g.cs` |
|---|---:|---:|---:|---:|
| 1. Clase `Quest` + 2 referencias `0..1` | 55 líneas | 0 líneas | 386 líneas (201 ECS + 185 OOP) | 0 |
| 2. Renombrar `Gold` → `Coins` | 1 línea | 6 líneas (3 ECS + 3 OOP) | 10 líneas (5 ECS + 5 OOP) | 0 |
| 3. `QuickSlots` con `SlotIndex` único | 22 líneas | 0 líneas | 216 líneas (116 ECS + 100 OOP) | 0 |
| 4. `Guild.Motto` + `Guild.Founder` (`0..1`) | 21 líneas | 0 líneas | 153 líneas (78 ECS + 75 OOP) | 0 |
| **Total** | **99 líneas** | **6 líneas** | **765 líneas (400 ECS + 365 OOP)** | **0** |

---

## Conclusión honesta: ¿habría sido más corto hacerlo a mano en el piloto manual?

**Depende del tipo de cambio y de si mantienes una sola arquitectura o dos:**

1. **Si solo existiera el piloto manual en ECS (una sola arquitectura):**
   - **Cambios pequeños sobre lo ya existente (Cambio 2 y Cambio 4):** habrían sido **igual de rápidos o incluso un poco más cortos a mano**. Renombrar `Gold` → `Coins` en el editor de código tarda segundos, y añadir un campo + un enlace simple a mano no son tantas líneas — aunque a mano es muy fácil olvidarse de actualizar el guardado de partidas.
   - **Cambios estructurales o con reglas de unicidad (Cambio 1 y Cambio 3):** **el generador ya ahorra trabajo real y evita errores**. Escribir `Quest` con su creación, validación de tipos, enlaces y serialización —y sobre todo `QuickSlots` con comprobación de `SlotIndex` único y rechazo de movimiento silencioso— lleva mucho más código repetitivo y propenso a fallos a mano que 22–55 líneas de descripción.
2. **Al mantener dos arquitecturas sincronizadas (ECS + OOP) y compatibilidad de partidas:**
   - **El generador gana claramente**: con 99 líneas de modelo y 6 líneas manuales generó **765 líneas de C#** coherentes entre sí y con el serializador de partidas actualizado al instante.
3. **Lo que hoy duele de verdad (y conviene corregir antes o al pasar a Fase 3):**
   - **El generador ignora `defaultValue`:** es la mayor fricción real encontrada. Si añades un dato nuevo no nulo con valor por defecto a una clase existente, rompe las partidas antiguas y obliga a cambiar las llamadas a `Create<Clase>`. Arreglar eso en el generador es pequeño y elimina un problema muy molesto.
   - **Editar el JSON a mano es verboso:** escribir a mano los `id` internos y propiedades repetidas (`isUnique`, `isOrdered`, `deletePolicy`) funciona, pero cansa rápido en cuanto el modelo crece. Si decides seguir, el valor del editor visual (o de una forma más cómoda de editar el modelo) estará precisamente en quitar esa fricción.
   - **Tests acoplados al modelo vivo:** varios tests internos usaban directamente `inventory.model.json` en vez de una copia congelada, lo que provocó falsas alarmas al añadir `Quest` y `QuickSlots`.
