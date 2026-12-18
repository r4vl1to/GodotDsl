using Friflo.Engine.ECS;
using Modeling.Core.Model;
using Modeling.Core.Serialization;
using Modeling.Generation;
using Modeling.Generation.Config;
using Modeling.Generation.Profiles;
using Xunit;

namespace Modeling.Generation.Tests;

public sealed class FrifloProfileValidatorTests
{
    private static string GetRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "GodotDsl.sln")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate repository root containing GodotDsl.sln.");
    }

    private static ModelDocument LoadPilotModel() =>
        ModelSerializer.LoadFromFile(Path.Combine(GetRepoRoot(), "samples", "Pilot.Inventory", "inventory.model.json"));

    private static GenModelDocument CreateFrifloGenModel() => new()
    {
        SchemaVersion = 1,
        Target = GenerationTarget.FrifloEcs,
        RootNamespace = "Test.Generated",
        OutputDirectory = "Generated"
    };

    [Fact]
    public void EntitySchema_InternalSlotsMatchFrifloProfileConstants()
    {
        var frifloAssembly = typeof(EntityStore).Assembly;
        var schema = EntityStore.GetEntitySchema();

        int internalComponents = 0;
        foreach (var comp in schema.Components)
        {
            if (comp is not null && comp.Type.Assembly == frifloAssembly)
            {
                internalComponents++;
            }
        }

        int internalTags = 0;
        foreach (var tag in schema.Tags)
        {
            if (tag is not null && tag.Type.Assembly == frifloAssembly)
            {
                internalTags++;
            }
        }

        Assert.Equal(FrifloProfileValidator.FrifloInternalComponentSlots, internalComponents);
        Assert.Equal(FrifloProfileValidator.FrifloInternalTagSlots, internalTags);
    }

    [Fact]
    public void ComponentSlotLimit_CountsGroupsLinksAndValueRelationsPlusInternals()
    {
        var baseModel = LoadPilotModel();
        int baseUserSlots = CountUserComponentSlots(baseModel);
        int slotsToReach256 = FrifloProfileValidator.MaxComponentSlots - FrifloProfileValidator.FrifloInternalComponentSlots - baseUserSlots;

        var atLimitModel = LoadPilotModel();
        AddSyntheticGroups(atLimitModel, slotsToReach256);

        var pipeline = new ModelGenerationPipeline();
        var atLimit = pipeline.GenerateInMemory(atLimitModel, CreateFrifloGenModel());
        Assert.True(atLimit.Succeeded, string.Join("\n", atLimit.Diagnostics));
        Assert.Contains(atLimit.Warnings, w => w.Code == FrifloProfileValidationCodes.ComponentSlotLimitNear);

        var overLimitModel = LoadPilotModel();
        AddSyntheticGroups(overLimitModel, slotsToReach256 + 1);

        var overLimit = pipeline.GenerateInMemory(overLimitModel, CreateFrifloGenModel());
        Assert.False(overLimit.Succeeded);
        Assert.Empty(overLimit.Files);
        Assert.Contains(overLimit.Errors, e => e.Code == FrifloProfileValidationCodes.ComponentSlotLimitExceeded);
    }

    [Fact]
    public void TagSlotLimit_CountsConcreteClassesMarkersContainmentTagsPlusInternals()
    {
        var baseModel = LoadPilotModel();
        int baseUserTags = CountUserTagSlots(baseModel);
        int tagsToReach256 = FrifloProfileValidator.MaxTagSlots - FrifloProfileValidator.FrifloInternalTagSlots - baseUserTags;

        var atLimitModel = LoadPilotModel();
        AddSyntheticConcreteClasses(atLimitModel, tagsToReach256);

        var pipeline = new ModelGenerationPipeline();
        var atLimit = pipeline.GenerateInMemory(atLimitModel, CreateFrifloGenModel());
        Assert.True(atLimit.Succeeded, string.Join("\n", atLimit.Diagnostics));
        Assert.Contains(atLimit.Warnings, w => w.Code == FrifloProfileValidationCodes.TagSlotLimitNear);

        var overLimitModel = LoadPilotModel();
        AddSyntheticConcreteClasses(overLimitModel, tagsToReach256 + 1);

        var overLimit = pipeline.GenerateInMemory(overLimitModel, CreateFrifloGenModel());
        Assert.False(overLimit.Succeeded);
        Assert.Empty(overLimit.Files);
        Assert.Contains(overLimit.Errors, e => e.Code == FrifloProfileValidationCodes.TagSlotLimitExceeded);
    }

    private static int CountUserComponentSlots(ModelDocument model)
    {
        int count = 0;
        foreach (var cls in model.Package.Classes)
        {
            count += cls.ComponentGroups.Count;
            count += cls.References.Count(r => !r.IsContainment && !r.IsDerivedOpposite);
            count += cls.ValueRelations.Count;
        }
        return count;
    }

    private static int CountUserTagSlots(ModelDocument model)
    {
        int count = 0;
        foreach (var cls in model.Package.Classes)
        {
            if (!cls.IsAbstract) count++;
            count += cls.References.Count(r => r.IsContainment);
        }
        return count;
    }

    [Fact]
    public void ExpectedMaxRelationsHints_WarnAbove100_AndWarnOnUnknownHintId()
    {
        var model = LoadPilotModel();
        var genModel = CreateFrifloGenModel();
        genModel.ExpectedMaxRelations = new Dictionary<string, int>
        {
            ["ref_character_equipped_items"] = 100,       // at threshold -> no warning
            ["vrel_character_inventory_stacks"] = 250,    // > 100 -> high cardinality warning
            ["nonexistent_rel_id"] = 50                   // unknown -> invalid hint warning
        };

        var pipeline = new ModelGenerationPipeline();
        var result = pipeline.GenerateInMemory(model, genModel);

        Assert.True(result.Succeeded, string.Join("\n", result.Diagnostics));
        Assert.Single(result.Warnings, w =>
            w.Code == FrifloProfileValidationCodes.RelationCardinalityHigh &&
            w.ElementId == "vrel_character_inventory_stacks");
        Assert.Single(result.Warnings, w =>
            w.Code == FrifloProfileValidationCodes.RelationHintInvalid &&
            w.ElementId == "nonexistent_rel_id");
    }

    [Fact]
    public void OrderedNonContainmentReference_RejectedInFrifloProfile_AllowedInOop()
    {
        var model = LoadPilotModel();
        model.Package.FindClass("cls_character")!.References.Add(new ReferenceDefinition
        {
            Id = "ref_ordered_favorites",
            Name = "Favorites",
            TargetClassId = "cls_item",
            Cardinality = ReferenceCardinality.ZeroOrMany,
            IsContainment = false,
            DeletePolicy = DeletePolicy.Orphan,
            IsUnique = true,
            IsOrdered = true,
            SerializationKey = "inv.favorites",
            TargetFieldSerializationKey = "item"
        });

        var pipeline = new ModelGenerationPipeline();

        var frifloResult = pipeline.GenerateInMemory(model, CreateFrifloGenModel());
        Assert.False(frifloResult.Succeeded);
        Assert.Empty(frifloResult.Files);
        Assert.Contains(frifloResult.Errors, e => e.Code == FrifloProfileValidationCodes.LinkRelationSemanticsUnsupported);

        var oopGen = CreateFrifloGenModel();
        oopGen.Target = GenerationTarget.MinimalOop;
        var oopResult = pipeline.GenerateInMemory(model, oopGen);
        Assert.True(oopResult.Succeeded, string.Join("\n", oopResult.Diagnostics));
    }

    private static void AddSyntheticGroups(ModelDocument model, int count)
    {
        var character = model.Package.FindClass("cls_character")!;
        for (int i = 0; i < count; i++)
        {
            string grpId = $"grp_syn_{i}";
            character.ComponentGroups.Add(new ComponentGroupDefinition
            {
                Id = grpId,
                Name = $"SyntheticGroup{i}",
                SerializationKey = $"syn.grp.{i}"
            });
            character.Attributes.Add(new AttributeDefinition
            {
                Id = $"attr_syn_{i}",
                Name = $"SyntheticVal{i}",
                TypeId = "dt_int32",
                IsNullable = false,
                DefaultValue = ModelValue.FromInteger(0),
                ComponentGroupId = grpId,
                SerializationKey = $"v{i}"
            });
        }
    }

    private static void AddSyntheticConcreteClasses(ModelDocument model, int count)
    {
        for (int i = 0; i < count; i++)
        {
            model.Package.Classes.Add(new ClassDefinition
            {
                Id = $"cls_syn_{i}",
                Name = $"SyntheticClass{i}",
                IsAbstract = false,
                IsMarker = false,
                TagSerializationKey = $"syn.tag.{i}"
            });
        }
    }
}
