using Friflo.Engine.ECS;
using Modeling.Core.Model;
using Modeling.Core.Serialization;
using Modeling.Generation;
using Modeling.Generation.Config;
using Runtime.Friflo.Serialization;
using EcsGen = Pilot.Inventory.EcsGenerated.Generated;
using OopGen = Pilot.Inventory.OopGenerated.Generated;
using Xunit;

namespace Modeling.Generation.Tests;

public sealed class GateChangesTests
{
    [Fact]
    public void Change1_QuestClassWithRequiredLevelOwnerAndReward_WorksInEcsAndOop()
    {
        // ECS
        var store = new EntityStore();
        var hero = EcsGen.InventoryFactory.CreateCharacter(store, "c_aria", "Aria", 5, 100, 50);
        var reward = EcsGen.InventoryFactory.CreateItem(store, "i_gem", "Gema", EcsGen.ItemRarity.Epic, 1, 500);
        var quest = EcsGen.InventoryFactory.CreateQuest(store, "q_dragon", "Cazar al dragón", requiredLevel: 10);

        Assert.Equal("q_dragon", quest.GetComponent<EcsGen.IdentityData>().Code);
        Assert.Equal(10, quest.GetComponent<EcsGen.QuestData>().RequiredLevel);
        Assert.False(EcsGen.InventoryFactory.TryGetQuestOwner(quest, out _));

        EcsGen.InventoryFactory.SetQuestOwner(quest, hero);
        EcsGen.InventoryFactory.SetQuestReward(quest, reward);

        Assert.True(EcsGen.InventoryFactory.TryGetQuestOwner(quest, out var ecsOwner));
        Assert.Equal(hero, ecsOwner);
        Assert.True(EcsGen.InventoryFactory.TryGetQuestReward(quest, out var ecsReward));
        Assert.Equal(reward, ecsReward);
        Assert.Throws<ArgumentException>(() => EcsGen.InventoryFactory.SetQuestOwner(quest, reward));

        // Roundtrip serialización ECS de Quest
        var serializer = EcsGen.InventorySerialization.CreateSerializer();
        string json = serializer.WriteToString(store);
        var restored = new EntityStore();
        serializer.ReadIntoStore(restored, json);
        var restoredQuest = restored.GetEntityById(quest.Id);
        Assert.Equal(10, restoredQuest.GetComponent<EcsGen.QuestData>().RequiredLevel);
        Assert.True(EcsGen.InventoryFactory.TryGetQuestOwner(restoredQuest, out var rOwner));
        Assert.Equal(hero.Id, rOwner.Id);

        // OOP
        var ctx = new OopGen.InventoryContext();
        var oopHero = OopGen.InventoryFactory.CreateCharacter(ctx, "c_aria", "Aria", 5, 100, 50);
        var oopReward = OopGen.InventoryFactory.CreateItem(ctx, "i_gem", "Gema", OopGen.ItemRarity.Epic, 1, 500);
        var oopQuest = OopGen.InventoryFactory.CreateQuest(ctx, "q_dragon", "Cazar al dragón", requiredLevel: 10);

        Assert.Equal("q_dragon", oopQuest.Code);
        Assert.Equal(10, oopQuest.RequiredLevel);
        OopGen.InventoryFactory.SetQuestOwner(oopQuest, oopHero);
        OopGen.InventoryFactory.SetQuestReward(oopQuest, oopReward);
        Assert.Equal(oopHero, oopQuest.Owner);
        Assert.Equal(oopReward, oopQuest.Reward);
    }

    [Fact]
    public void Change3_QuickSlotsWithSlotIndexAndUniqueBy_WorksInEcsAndOop()
    {
        // ECS
        var store = new EntityStore();
        var hero = EcsGen.InventoryFactory.CreateCharacter(store, "c_aria", "Aria", 5, 100, 50);
        var torch = EcsGen.InventoryFactory.CreateItem(store, "i_torch", "Antorcha", EcsGen.ItemRarity.Common, 2, 5);
        var rope = EcsGen.InventoryFactory.CreateItem(store, "i_rope", "Cuerda", EcsGen.ItemRarity.Common, 3, 10);

        Assert.True(EcsGen.InventoryFactory.TryAddCharacterQuickSlots(hero, torch, slotIndex: 1));
        // Idempotente en el mismo slot
        Assert.True(EcsGen.InventoryFactory.TryAddCharacterQuickSlots(hero, torch, slotIndex: 1));
        // Rechaza otro objeto en el mismo SlotIndex (UniqueBy)
        Assert.False(EcsGen.InventoryFactory.TryAddCharacterQuickSlots(hero, rope, slotIndex: 1));
        Assert.Throws<InvalidOperationException>(() => EcsGen.InventoryFactory.AddCharacterQuickSlots(hero, rope, slotIndex: 1));
        // Rechaza mover silenciosamente el mismo objeto a otro SlotIndex (RejectIfLinkAttributesDiffer)
        Assert.False(EcsGen.InventoryFactory.TryAddCharacterQuickSlots(hero, torch, slotIndex: 2));
        // Permite otro objeto en slot libre
        Assert.True(EcsGen.InventoryFactory.TryAddCharacterQuickSlots(hero, rope, slotIndex: 2));
        Assert.Equal(2, EcsGen.InventoryFactory.GetCharacterQuickSlots(hero).Count);

        // Roundtrip serialización ECS con 3 relaciones simultáneas en hero (InventoryStacks + QuickSlots + EquippedItems si hay)
        var serializer = EcsGen.InventorySerialization.CreateSerializer();
        string json = serializer.WriteToString(store);
        var restored = new EntityStore();
        serializer.ReadIntoStore(restored, json);
        var restoredHero = restored.GetEntityById(hero.Id);
        Assert.Equal(2, EcsGen.InventoryFactory.GetCharacterQuickSlots(restoredHero).Count);
        Assert.True(EcsGen.InventoryFactory.TryGetCharacterInventoryStacks(restoredHero, "potion_small", out var pot));
        Assert.Equal(2, pot.Quantity);

        // OOP
        var ctx = new OopGen.InventoryContext();
        var oopHero = OopGen.InventoryFactory.CreateCharacter(ctx, "c_aria", "Aria", 5, 100, 50);
        var oopTorch = OopGen.InventoryFactory.CreateItem(ctx, "i_torch", "Antorcha", OopGen.ItemRarity.Common, 2, 5);
        var oopRope = OopGen.InventoryFactory.CreateItem(ctx, "i_rope", "Cuerda", OopGen.ItemRarity.Common, 3, 10);

        Assert.True(OopGen.InventoryFactory.TryAddCharacterQuickSlots(oopHero, oopTorch, slotIndex: 1));
        Assert.False(OopGen.InventoryFactory.TryAddCharacterQuickSlots(oopHero, oopRope, slotIndex: 1));
        Assert.False(OopGen.InventoryFactory.TryAddCharacterQuickSlots(oopHero, oopTorch, slotIndex: 2));
        Assert.True(OopGen.InventoryFactory.TryAddCharacterQuickSlots(oopHero, oopRope, slotIndex: 2));
        Assert.Equal(2, OopGen.InventoryFactory.GetCharacterQuickSlots(oopHero).Count);
    }

    [Fact]
    public void Change4_GuildMottoNonNullableWithDefault_WorksInEcsAndOop_AndLoadsPilotSaveV0WithDefaultValue()
    {
        // ECS: parámetro opcional usa defaultValue "Sin lema" si se omite
        var store = new EntityStore();
        var founder = EcsGen.InventoryFactory.CreateCharacter(store, "c_founder", "Alden", 10, 120, 500);
        var defaultGuild = EcsGen.InventoryFactory.CreateGuild(store, "g_default", "Defecto", 20);
        var customGuild = EcsGen.InventoryFactory.CreateGuild(store, "g_watch", "Guardia", 30, "Siempre alerta");

        Assert.Equal("Sin lema", defaultGuild.GetComponent<EcsGen.GuildInfo>().Motto);
        Assert.Equal("Siempre alerta", customGuild.GetComponent<EcsGen.GuildInfo>().Motto);
        Assert.False(EcsGen.InventoryFactory.TryGetGuildFounder(customGuild, out _));

        EcsGen.InventoryFactory.SetGuildFounder(customGuild, founder);
        Assert.True(EcsGen.InventoryFactory.TryGetGuildFounder(customGuild, out var ecsFounder));
        Assert.Equal(founder, ecsFounder);

        // Roundtrip serialización ECS de Guild.Motto + Guild.Founder
        var serializer = EcsGen.InventorySerialization.CreateSerializer();
        string json = serializer.WriteToString(store);
        var restored = new EntityStore();
        serializer.ReadIntoStore(restored, json);
        var restoredGuild = restored.GetEntityById(customGuild.Id);
        Assert.Equal("Siempre alerta", restoredGuild.GetComponent<EcsGen.GuildInfo>().Motto);
        Assert.True(EcsGen.InventoryFactory.TryGetGuildFounder(restoredGuild, out var rFounder));
        Assert.Equal(founder.Id, rFounder.Id);

        // Verificar que pilot-save-v0.json (sin campo "motto") carga con el defaultValue no nulo "Sin lema"
        string fixturePath = Path.Combine(AppContext.BaseDirectory, "Fixtures", "pilot-save-v0.json");
        var legacyStore = new EntityStore();
        using (var fs = File.OpenRead(fixturePath))
        {
            serializer.ReadIntoStore(legacyStore, fs);
        }
        var legacyGuild = legacyStore.GetEntityById(1);
        Assert.Equal("Sin lema", legacyGuild.GetComponent<EcsGen.GuildInfo>().Motto);
        Assert.Equal(50, legacyGuild.GetComponent<EcsGen.GuildInfo>().MaxMembers);
        Assert.False(EcsGen.InventoryFactory.TryGetGuildFounder(legacyGuild, out _));

        // Un valor corrupto explícito en "motto" sigue fallando atómicamente (no cae al default)
        const string corruptedMottoJson = """
        [
          {
            "id": 1,
            "components": {
              "inv.guild_info": { "max_members": 10, "motto": 123 }
            },
            "tags": [ "inv.tag.guild" ]
          }
        ]
        """;
        var corruptedStore = new EntityStore();
        var ex = Assert.Throws<FrifloSerializationException>(() => serializer.ReadIntoStore(corruptedStore, corruptedMottoJson));
        Assert.Equal(FrifloSerializationErrorKind.InvalidFieldType, ex.Kind);
        Assert.Equal(0, corruptedStore.Count);

        // OOP: parámetro opcional también aplica defaultValue "Sin lema"
        var ctx = new OopGen.InventoryContext();
        var oopFounder = OopGen.InventoryFactory.CreateCharacter(ctx, "c_founder", "Alden", 10, 120, 500);
        var oopDefaultGuild = OopGen.InventoryFactory.CreateGuild(ctx, "g_default", "Defecto", 20);
        var oopCustomGuild = OopGen.InventoryFactory.CreateGuild(ctx, "g_watch", "Guardia", 30, "Siempre alerta");
        Assert.Equal("Sin lema", oopDefaultGuild.Motto);
        Assert.Equal("Siempre alerta", oopCustomGuild.Motto);
        OopGen.InventoryFactory.SetGuildFounder(oopCustomGuild, oopFounder);
        Assert.Equal(oopFounder, oopCustomGuild.Founder);
    }

    [Fact]
    public void Generator_DefaultValueRules_RespectTrailingOptionalSuffixAndNonConstGuid_InEcsAndOop()
    {
        var model = ModelSerializer.LoadFromFile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "inventory-model-v0.json"));
        model.Package.DataTypes.Add(new DataTypeDefinition { Id = "dt_bool", Name = "Boolean", PrimitiveKind = PrimitiveKind.Boolean });
        model.Package.DataTypes.Add(new DataTypeDefinition { Id = "dt_guid", Name = "Guid", PrimitiveKind = PrimitiveKind.Guid });

        // Clase con: atributo requerido sin default, luego Guid con default (no constante en C#), luego Bool con default (sí constante)
        model.Package.Classes.Add(new ClassDefinition
        {
            Id = "cls_banner",
            Name = "Banner",
            IsAbstract = false,
            IsMarker = false,
            TagSerializationKey = "inv.tag.banner",
            ComponentGroups =
            [
                new ComponentGroupDefinition { Id = "grp_banner", Name = "BannerData", SerializationKey = "inv.banner_data" }
            ],
            Attributes =
            [
                new AttributeDefinition
                {
                    Id = "attr_banner_title",
                    Name = "Title",
                    TypeId = "dt_string",
                    IsNullable = false,
                    DefaultValue = null,
                    ComponentGroupId = "grp_banner",
                    SerializationKey = "title"
                },
                new AttributeDefinition
                {
                    Id = "attr_banner_token",
                    Name = "Token",
                    TypeId = "dt_guid",
                    IsNullable = false,
                    DefaultValue = ModelValue.FromString("11223344-5566-7788-99aa-bbccddeeff00"),
                    ComponentGroupId = "grp_banner",
                    SerializationKey = "token"
                },
                new AttributeDefinition
                {
                    Id = "attr_banner_active",
                    Name = "IsActive",
                    TypeId = "dt_bool",
                    IsNullable = false,
                    DefaultValue = ModelValue.FromBoolean(true),
                    ComponentGroupId = "grp_banner",
                    SerializationKey = "is_active"
                }
            ]
        });

        var pipeline = new ModelGenerationPipeline();

        var ecs = pipeline.GenerateInMemory(model, new GenModelDocument
        {
            Target = GenerationTarget.FrifloEcs,
            RootNamespace = "Test.Ecs",
            OutputDirectory = "Generated"
        });
        Assert.True(ecs.Succeeded, string.Join("\n", ecs.Diagnostics));

        var ecsFactory = Assert.Single(ecs.Files, f => f.RelativePath == "InventoryFactory.g.cs");
        // Solo el sufijo final constante (IsActive = true) es opcional; Token (Guid) y Title (sin default) quedan obligatorios
        Assert.Contains(
            "CreateBanner(global::Friflo.Engine.ECS.EntityStore store, string title, global::System.Guid token, bool isActive = true)",
            ecsFactory.Content);

        var ecsSer = Assert.Single(ecs.Files, f => f.RelativePath == "InventorySerialization.g.cs");
        // En serialización sí se usan ambos defaults (incluyendo Guid.Parse)
        Assert.Contains("Token = r.ReadGuid(\"token\", global::System.Guid.Parse(\"11223344-5566-7788-99aa-bbccddeeff00\"))", ecsSer.Content);
        Assert.Contains("IsActive = r.ReadBoolean(\"is_active\", true)", ecsSer.Content);

        var oop = pipeline.GenerateInMemory(model, new GenModelDocument
        {
            Target = GenerationTarget.MinimalOop,
            RootNamespace = "Test.Oop",
            OutputDirectory = "Generated"
        });
        Assert.True(oop.Succeeded, string.Join("\n", oop.Diagnostics));

        var oopFactory = Assert.Single(oop.Files, f => f.RelativePath == "InventoryFactory.g.cs");
        Assert.Contains(
            "CreateBanner(global::Test.Oop.InventoryContext context, string title, global::System.Guid token, bool isActive = true)",
            oopFactory.Content);
    }
}
