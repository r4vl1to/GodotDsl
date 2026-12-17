using System.Runtime.InteropServices;
using System.Text;
using Friflo.Engine.ECS;
using Friflo.Engine.ECS.Serialize;
using Pilot.Inventory.Generated;
using Pilot.Inventory.Manual;

var failures = new List<string>();

void Assert(bool condition, string message)
{
    if (!condition)
    {
        failures.Add(message);
        Console.WriteLine($"[FAIL] {message}");
    }
    else
    {
        Console.WriteLine($"[OK]   {message}");
    }
}

Console.WriteLine($"=== Fase 0: Piloto de Inventario con Friflo.Engine.ECS 3.6.0 ({RuntimeInformation.FrameworkDescription}) ===");
Assert(RuntimeInformation.FrameworkDescription.Contains(".NET 11."), $"Runtime nativo .NET 11 ({RuntimeInformation.FrameworkDescription})");

var store = new EntityStore();

// 1. Creación de entidades, herencia por composición, contención diferenciada y stacks
var guild = InventoryFactory.CreateGuild(store, "g_rangers", "Rangers del Norte", maxMembers: 50);
var hero = InventoryFactory.CreateCharacter(store, "c_aria", "Aria", level: 5, maxWeight: 100, gold: 250);
var ally = InventoryFactory.CreateCharacter(store, "c_bram", "Bram", level: 3, maxWeight: 80, gold: 50);

var torch = InventoryFactory.CreateItem(store, "i_torch", "Antorcha", ItemRarity.Common, weight: 2, value: 5);
var bankIngot = InventoryFactory.CreateItem(store, "i_gold_ingot", "Lingote del Banco", ItemRarity.Rare, weight: 25, value: 300);
var sword = InventoryFactory.CreateEquipment(
    store,
    "eq_steel_sword",
    "Espada de Acero",
    ItemRarity.Rare,
    weight: 6,
    value: 180,
    slot: EquipmentSlot.MainHand,
    attackBonus: 18,
    defenseBonus: 2);
var axe = InventoryFactory.CreateEquipment(
    store,
    "eq_iron_axe",
    "Hacha de Hierro",
    ItemRarity.Common,
    weight: 7,
    value: 110,
    slot: EquipmentSlot.MainHand,
    attackBonus: 14,
    defenseBonus: 0);
var shield = InventoryFactory.CreateEquipment(
    store,
    "eq_oak_shield",
    "Escudo de Roble",
    ItemRarity.Uncommon,
    weight: 8,
    value: 95,
    slot: EquipmentSlot.OffHand,
    attackBonus: 1,
    defenseBonus: 12);

InventoryFactory.AddBackpackItem(hero, torch);
InventoryFactory.AddBackpackItem(hero, sword);
InventoryFactory.AddBackpackItem(hero, shield);
InventoryFactory.AddBankItem(hero, bankIngot);
InventoryFactory.AddBankItem(ally, axe);
InventoryFactory.AddStack(hero, "arrow_iron", 15);
InventoryFactory.AddStack(hero, "arrow_iron", 5);

Assert(hero.ChildEntities.Count == 4, "Contención AddChild: Aria tiene 4 hijos totales (3 mochila + 1 banco)");
Assert(InventoryFactory.GetBackpackItems(hero).Count == 3 && InventoryFactory.GetBankItems(hero).Count == 1,
    "Tags de contención: BackpackItemTag (3) y BankItemTag (1) separados en ChildEntities");
Assert(sword.Tags.Has<ItemTag>() && sword.Tags.Has<EquipmentTag>(), "Herencia por composición: Equipment tiene ItemTag + EquipmentTag");
Assert(
    hero.TryGetRelation<InventoryStackRelation, string>("potion_small", out var starterPotions) && starterPotions.Quantity == 2,
    "Gancho partial OnCharacterCreated: Aria recibió 2 pociones iniciales");
Assert(
    hero.TryGetRelation<InventoryStackRelation, string>("arrow_iron", out var arrows) && arrows.Quantity == 20,
    "IRelation<string>: acumulación de stack arrow_iron = 20");

// 2. Referencia 0..1 (ILinkComponent) + GetIncomingLinks (IndexExtensions)
InventoryFactory.SetGuild(hero, guild);
InventoryFactory.SetGuild(ally, guild);
var guildMembers = IndexExtensions.GetIncomingLinks<GuildMemberLink>(guild);
Assert(guildMembers.Count == 2, "ILinkComponent + IndexExtensions.GetIncomingLinks: el gremio tiene 2 miembros");

// 3. Referencia 0..* (ILinkRelation) + GetIncomingLinks + regla de mochila y unicidad de slot
InventoryFactory.EquipItem(hero, sword);
InventoryFactory.EquipItem(hero, shield);
Assert(!InventoryFactory.TryEquipItem(hero, axe), "Regla de equipamiento: rechaza equipar un objeto fuera de la mochila del personaje");

InventoryFactory.AddBackpackItem(hero, axe);
bool duplicateSlotRejected = !InventoryFactory.TryEquipItem(hero, axe);
bool equipThrowsOnConflict = false;
try
{
    InventoryFactory.EquipItem(hero, axe);
}
catch (InvalidOperationException)
{
    equipThrowsOnConflict = true;
}
Assert(duplicateSlotRejected && equipThrowsOnConflict, "Validación de slot único: rechaza equipar 2 objetos en MainHand");

InventoryFactory.UnequipItem(hero, sword);
bool equipAfterUnequip = InventoryFactory.TryEquipItem(hero, axe);
Assert(equipAfterUnequip, "Tras UnequipItem(MainHand), permite equipar un arma nueva en el slot libre");

InventoryFactory.AddBackpackItem(hero, axe);
bool sameOwnerKeepsEquip = hero.GetRelations<EquippedItemLink>().Length == 2;
InventoryFactory.AddBankItem(ally, axe);
bool moveToBankUnequips = RelationExtensions.GetIncomingLinks<EquippedItemLink>(axe).Count == 0;
Assert(sameOwnerKeepsEquip && moveToBankUnequips,
    "Contención + equipamiento: repetir AddBackpackItem conserva equipo; mover al banco/otro dueño lo desequipa");

InventoryFactory.EquipItem(hero, sword);

var equippedLinks = hero.GetRelations<EquippedItemLink>();
var swordHolders = RelationExtensions.GetIncomingLinks<EquippedItemLink>(sword);
Assert(equippedLinks.Length == 2, "ILinkRelation: Aria tiene 2 objetos equipados");
Assert(swordHolders.Count == 1 && swordHolders[0].Entity == hero, "RelationExtensions.GetIncomingLinks: la espada apunta a Aria");

// 4. Cambios estructurales dentro de una query con CommandBuffer
var cb = store.GetCommandBuffer();
store.Query<CharacterStats>().ForEachEntity((ref CharacterStats stats, Entity e) =>
{
    if (stats.Level >= 5)
    {
        cb.AddTag<QuestBoundTag>(e.Id);
    }
});
cb.Playback();
Assert(hero.Tags.Has<QuestBoundTag>() && !ally.Tags.Has<QuestBoundTag>(), "CommandBuffer dentro de Query: solo Aria recibió QuestBoundTag");

// 5. Prueba empírica: mutación por ref vs AddComponent en eventos de cambio
int storeAddedEvents = 0;
int entityChangedEvents = 0;
store.OnComponentAdded += args =>
{
    if (args.Type == typeof(CharacterStats)) storeAddedEvents++;
};
hero.OnComponentChanged += args =>
{
    if (args.Type == typeof(CharacterStats)) entityChangedEvents++;
};

ref var heroStatsRef = ref hero.GetComponent<CharacterStats>();
heroStatsRef.Gold += 10;
int addedAfterRef = storeAddedEvents;
int changedAfterRef = entityChangedEvents;
Assert(addedAfterRef == 0 && changedAfterRef == 0, "Confirmado: mutar por ref NO dispara OnComponentAdded ni OnComponentChanged");

var updatedStats = hero.GetComponent<CharacterStats>();
updatedStats.Gold += 15;
InventoryFactory.SetCharacterStats(hero, in updatedStats);
int changedAfterHelper = entityChangedEvents;
Assert(changedAfterHelper == 1, "Confirmado: mutar mediante AddComponent sí dispara Entity.OnComponentChanged (Update)");

// 6. Prueba empírica de EntitySerializer, [ComponentKey], [TagName] e IRelation
var serializer = new EntitySerializer();
using var ms = new MemoryStream();
serializer.WriteStore(store, ms);
var serializedJson = Encoding.UTF8.GetString(ms.ToArray());
Console.WriteLine($"[INFO] EntitySerializer.WriteStore generó {serializedJson.Length} bytes JSON.");

bool usesCustomKeys = serializedJson.Contains("\"inv.character_stats\"")
    && serializedJson.Contains("\"inv.tag.character\"")
    && serializedJson.Contains("\"inv.equipped_item_link\"")
    && serializedJson.Contains("\"inv.inventory_stack\"")
    && serializedJson.Contains("\"level\"")
    && serializedJson.Contains("\"gold\"")
    && serializedJson.Contains("\"item_code\"")
    && !serializedJson.Contains("\"CharacterStats\"")
    && !serializedJson.Contains("\"CharacterTag\"")
    && !serializedJson.Contains("\"Level\"")
    && !serializedJson.Contains("\"Gold\"");
Assert(usesCustomKeys, "[ComponentKey], [TagName] y [Serialize] reemplazan los nombres de struct, tag y campo C# en el JSON");

ms.Position = 0;
var restoredStore = new EntityStore();
var readResult = serializer.ReadIntoStore(restoredStore, ms);
Assert(readResult.error is null, "EntitySerializer.ReadIntoStore completado sin error");

var restoredHero = restoredStore.GetEntityById(hero.Id);
var restoredAlly = restoredStore.GetEntityById(ally.Id);
bool heroRestored = !restoredHero.IsNull && restoredHero.TryGetComponent(out IdentityData restoredId) && restoredId.Code == "c_aria";
bool statsRestored = restoredHero.TryGetComponent(out CharacterStats restoredStats) && restoredStats.Gold == 275;
bool childrenRestored = restoredHero.ChildEntities.Count == 4
    && InventoryFactory.GetBackpackItems(restoredHero).Count == 3
    && InventoryFactory.GetBankItems(restoredHero).Count == 1;
bool guildLinkRestored = restoredHero.TryGetComponent(out GuildMemberLink restoredGuildLink) && restoredGuildLink.Guild == restoredStore.GetEntityById(guild.Id);
bool equippedRelationRestored = restoredHero.GetRelations<EquippedItemLink>().Length == 2;
bool allyStackRelationRestored = restoredAlly.TryGetRelation<InventoryStackRelation, string>("potion_small", out var restoredAllyPotions)
    && restoredAllyPotions.Quantity == 2;

Console.WriteLine(
    $"[INFO] Roundtrip EntitySerializer -> Entidad/Identity: {heroRestored}, Stats: {statsRestored}, " +
    $"Children+Tags: {childrenRestored}, ILinkComponent: {guildLinkRestored}, " +
    $"ILinkRelation (hero): {equippedRelationRestored}, IRelation<string> (ally, 1 tipo): {allyStackRelationRestored}, " +
    $"IRelation<string> (hero, 2o tipo en misma entidad): {restoredHero.GetRelations<InventoryStackRelation>().Length}");

Assert(heroRestored && statsRestored && childrenRestored && guildLinkRestored && equippedRelationRestored && allyStackRelationRestored,
    "EntitySerializer restaura componentes, tags de contención, ILinkComponent, ILinkRelation e IRelation<string> (1 tipo por entidad)");

// 7. Inspección reflexiva del esquema
var schema = EntityStore.GetEntitySchema();
var activeComponents = new List<ComponentType>();
foreach (var comp in schema.Components)
{
    if (comp is not null) activeComponents.Add(comp);
}
var activeTags = new List<TagType>();
foreach (var tag in schema.Tags)
{
    if (tag is not null) activeTags.Add(tag);
}
Console.WriteLine($"[INFO] EntitySchema -> Components: {activeComponents.Count}, Tags: {activeTags.Count}");
Assert(activeComponents.Count >= 8 && activeTags.Count >= 7, "GetEntitySchema expone componentes, relaciones y tags en runtime");

// 8. Lógica manual (mochila vs banco) y borrado en cascada
int totalAttack = InventoryLogic.CalculateTotalAttack(hero);
int totalWeight = InventoryLogic.CalculateCarriedWeight(hero);
int bankWeight = InventoryLogic.CalculateBankWeight(hero);
bool transferOk = InventoryLogic.TryTransferGold(hero, ally, 100);
Assert(totalAttack == 19, $"CalculateTotalAttack = {totalAttack} (esperado 19)");
Assert(totalWeight == 16 && bankWeight == 25, $"CalculateCarriedWeight={totalWeight} (solo mochila) y CalculateBankWeight={bankWeight} (banco)");
Assert(transferOk && hero.GetComponent<CharacterStats>().Gold == 175 && ally.GetComponent<CharacterStats>().Gold == 150,
    "TryTransferGold actualiza oro de origen y destino");

InventoryFactory.DeleteCharacterCascade(hero);
Assert(hero.IsNull && torch.IsNull && sword.IsNull && shield.IsNull && bankIngot.IsNull,
    "DeleteCharacterCascade elimina al personaje y sus ítems contenidos (mochila + banco)");
Assert(!guild.IsNull && IndexExtensions.GetIncomingLinks<GuildMemberLink>(guild).Count == 1,
    "DeleteCharacterCascade conserva el Guild y actualiza GetIncomingLinks (1 miembro restante)");

Console.WriteLine();
if (failures.Count > 0)
{
    Console.WriteLine($"Piloto finalizado con {failures.Count} fallo(s).");
    return 1;
}

Console.WriteLine("Piloto de Fase 0 verificado correctamente (todos los checks OK).");
return 0;
