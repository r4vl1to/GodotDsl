# Modeling.Cli — Guía rápida

`src/Modeling.Cli` valida modelos M1 (`*.model.json`) y regenera código C# determinista (`*.g.cs` + `.generated-manifest.json`) sin abrir Godot.

> En Linux con el SDK .NET 11 en `~/.dotnet`, sustituye `dotnet` por `~/.dotnet/dotnet` si no está en tu `PATH`.

## 1. Validar un modelo

```bash
# Validación estructural/semántica M2 (Modeling.Core)
dotnet run --project src/Modeling.Cli -- validate \
  --model samples/Pilot.Inventory/inventory.model.json

# Validación M2 + reglas de perfil (friflo u oop)
dotnet run --project src/Modeling.Cli -- validate \
  --model samples/Pilot.Inventory/inventory.model.json \
  --profile friflo

# Validación completa usando un archivo .genmodel.json
dotnet run --project src/Modeling.Cli -- validate \
  --genmodel samples/Pilot.Inventory.EcsGenerated/inventory.genmodel.json
```

Opciones útiles:
- `--format text|json`: salida legible (por defecto) o JSON estructurado.
- `--warnings-as-errors`: convierte avisos (p. ej. nombres reservados de Friflo o hints $O(N) > 100$) en error bloqueante.

## 2. Regenerar código

```bash
# Regenerar piloto Friflo ECS
dotnet run --project src/Modeling.Cli -- generate \
  --genmodel samples/Pilot.Inventory.EcsGenerated/inventory.genmodel.json

# Regenerar piloto OOP mínima
dotnet run --project src/Modeling.Cli -- generate \
  --genmodel samples/Pilot.Inventory.OopGenerated/inventory.genmodel.json

# Alternativa con flags explícitos (sin .genmodel.json)
dotnet run --project src/Modeling.Cli -- generate \
  --model samples/Pilot.Inventory/inventory.model.json \
  --target friflo \
  --out samples/Pilot.Inventory.EcsGenerated/Generated \
  --namespace Pilot.Inventory.EcsGenerated.Generated \
  --factory InventoryFactory
```

**Códigos de salida:**
- `0`: OK.
- `1`: error de validación (modelo, perfil Friflo o característica M2 no soportada). **No se escribe ni borra ningún archivo.**
- `2`: error de argumentos, archivo inexistente, JSON malformado o error de E/S / manifiesto.

**Manifiesto estricto (`.generated-manifest.json`):** al regenerar, la CLI elimina únicamente archivos que figuraban en el manifiesto anterior, desaparecen del nuevo y resuelven dentro de `outputDirectory`. Nunca borra archivos de `Manual/` ni archivos no registrados en el manifiesto.

## 3. Flujo de principio a fin para cambiar el modelo

1. **Edita `*.model.json`** (por ejemplo [samples/Pilot.Inventory/inventory.model.json](../samples/Pilot.Inventory/inventory.model.json)):
   - Mantén inmutable el `id` de cada elemento existente.
   - Si renombras una clase, grupo, atributo o relación y quieres seguir cargando partidas antiguas (como `Fixtures/pilot-save-v0.json`), **conserva su `serializationKey`**.
   - Si renombras un miembro de un `Enum`, conserva su `serializationKey` y mantén el nombre anterior en `aliases`.
2. **Valida antes de generar:**
   ```bash
   dotnet run --project src/Modeling.Cli -- validate \
     --genmodel samples/Pilot.Inventory.EcsGenerated/inventory.genmodel.json
   ```
3. **Regenera el código** (ECS y/o OOP) con `Modeling.Cli generate --genmodel ...`.
   - **No edites nunca** ningún archivo bajo `Generated/*.g.cs`.
4. **Compila y actualiza el código manual si hace falta:** `dotnet build`.
5. **Ejecuta la suite completa:** `dotnet test` (verifica `IInventoryDriver`, carga de `pilot-save-v0.json` y sincronización de `Generated/`).

## 4. Qué pasa si el código manual queda desfasado y cómo arreglarlo

Cuando renombras o eliminas una clase, atributo o referencia en el modelo, el generador actualiza `Generated/*.g.cs` (y borra huérfanos vía manifiesto), pero deja intacto `Manual/`. Al ejecutar `dotnet build`, el compilador detecta el desfase de inmediato:

- **Hook `partial` desfasado (`CS0759`):** por ejemplo, si renombras la referencia `EquippedItems` → `WornItems`, C# falla con:
  `error CS0759: No se encontró ninguna declaración de definición para la declaración de implementación del método parcial 'InventoryFactory.OnBeforeAddCharacterEquippedItems(...)'`.
  - **Cómo se arregla:** abre `Manual/InventoryHooks.cs`, consulta la nueva firma `static partial void ...` en `Generated/InventoryFactory.g.cs` y renombra la implementación en `Manual/` (o elimínala si el elemento se borró).
- **Atributo/propiedad/campo o helper renombrado (`CS1061`, `CS0117`, `CS0103`):** por ejemplo, al renombrar `Gold` → `Coins` o `EquippedItems` → `WornItems`, `Manual/InventoryLogic.cs` o `Manual/InventoryHooks.cs` fallan en compilación indicando el miembro antiguo inexistente.
  - **Cómo se arregla:** actualiza las referencias al nuevo nombre C# **únicamente dentro de `Manual/*.cs`** (y en el adaptador de tests si cambia la API usada por los tests) y vuelve a ejecutar `dotnet build` y `dotnet test`.
- **Nunca modifiques `Generated/*.g.cs`** para silenciar estos errores: el siguiente `generate` sobrescribiría cualquier cambio manual y el test de sincronización fallaría.
