using System.Text;
using Modeling.Core.Model;
using Modeling.Core.Serialization;
using Modeling.Core.Validation;
using Modeling.Generation;
using Modeling.Generation.Config;
using Modeling.Generation.Emitters;
using Modeling.Generation.Output;
using Modeling.Generation.Profiles;
using Modeling.Generation.Validation;
using Xunit;

namespace Modeling.Generation.Tests;

public sealed class FrifloGeneratorAndManifestTests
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

    private static GenModelDocument CreatePilotGenModel(string outputDirectory = "Generated") => new()
    {
        SchemaVersion = 1,
        Target = GenerationTarget.FrifloEcs,
        RootNamespace = "Pilot.Inventory.EcsGenerated.Generated",
        OutputDirectory = outputDirectory,
        FactoryName = "InventoryFactory",
        EmitDebugDeleteGuard = true
    };

    [Fact]
    public void GenerateInMemory_IsDeterministic_UsesLfOnly_AndProducesExpectedArtifacts()
    {
        var pipeline = new ModelGenerationPipeline();
        var model = LoadPilotModel();
        var genModel = CreatePilotGenModel();

        var run1 = pipeline.GenerateInMemory(model, genModel);
        var run2 = pipeline.GenerateInMemory(model, genModel);

        Assert.True(run1.Succeeded, string.Join("\n", run1.Diagnostics));
        Assert.True(run2.Succeeded);
        Assert.Equal(run1.Files.Count, run2.Files.Count);

        for (int i = 0; i < run1.Files.Count; i++)
        {
            Assert.Equal(run1.Files[i].RelativePath, run2.Files[i].RelativePath);
            Assert.Equal(run1.Files[i].Content, run2.Files[i].Content);
            Assert.DoesNotContain("\r", run1.Files[i].Content);
            Assert.EndsWith("\n", run1.Files[i].Content);
        }

        Assert.Contains(run1.Files, f => f.RelativePath == "InventoryFactory.g.cs");
        Assert.Contains(run1.Files, f => f.RelativePath == "InventorySerialization.g.cs");
        Assert.Contains(run1.Files, f => f.RelativePath == "Components/CharacterStats.g.cs");
        Assert.Contains(run1.Files, f => f.RelativePath == "Relations/CharacterEquippedItemsLink.g.cs");
        Assert.Contains(run1.Files, f => f.RelativePath == "Relations/CharacterInventoryStacksRelation.g.cs");
    }

    [Fact]
    public void CommittedEcsPilotGeneratedFolder_MatchesPipelineOutputByteForByte_WithZeroManualEdits()
    {
        string repoRoot = GetRepoRoot();
        string projectDir = Path.Combine(repoRoot, "samples", "Pilot.Inventory.EcsGenerated");
        string genModelPath = Path.Combine(projectDir, "inventory.genmodel.json");
        string committedGeneratedDir = Path.Combine(projectDir, "Generated");

        var genModel = GenModelSerializer.LoadFromFile(genModelPath);
        string modelPath = Path.GetFullPath(Path.Combine(projectDir, genModel.ModelPath!));
        var model = ModelSerializer.LoadFromFile(modelPath);

        string tempDir = Path.Combine(Path.GetTempPath(), $"godotdsl-sync-{Guid.NewGuid():N}");
        try
        {
            var tempGenModel = GenModelSerializer.Deserialize(GenModelSerializer.Serialize(genModel));
            tempGenModel.OutputDirectory = tempDir;

            var pipeline = new ModelGenerationPipeline();
            var result = pipeline.GenerateToDirectory(model, tempGenModel);
            Assert.True(result.Succeeded, string.Join("\n", result.Diagnostics));

            var expectedFiles = Directory.GetFiles(tempDir, "*", SearchOption.AllDirectories)
                .Select(p => Path.GetRelativePath(tempDir, p).Replace('\\', '/'))
                .OrderBy(p => p, StringComparer.Ordinal)
                .ToList();

            var actualFiles = Directory.GetFiles(committedGeneratedDir, "*", SearchOption.AllDirectories)
                .Select(p => Path.GetRelativePath(committedGeneratedDir, p).Replace('\\', '/'))
                .OrderBy(p => p, StringComparer.Ordinal)
                .ToList();

            Assert.Equal(expectedFiles, actualFiles);

            foreach (var relPath in expectedFiles)
            {
                byte[] expectedBytes = File.ReadAllBytes(Path.Combine(tempDir, relPath));
                byte[] actualBytes = File.ReadAllBytes(Path.Combine(committedGeneratedDir, relPath));
                Assert.Equal(expectedBytes, actualBytes);
            }
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public void StrictManifest_DeletesOnlyPreviousManifestOrphans_NeverDeletesUnlistedFiles()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"godotdsl-manifest-{Guid.NewGuid():N}");
        try
        {
            var pipeline = new ModelGenerationPipeline();
            var model = LoadPilotModel();
            var genModel = CreatePilotGenModel(tempDir);

            // First generation
            var first = pipeline.GenerateToDirectory(model, genModel);
            Assert.True(first.Succeeded);
            Assert.Empty(first.WriteReport!.DeletedOrphans);

            string questBoundTagPath = Path.Combine(tempDir, "Tags", "QuestBoundTag.g.cs");
            Assert.True(File.Exists(questBoundTagPath));

            // Add an unlisted *.g.cs file inside outputDirectory (must NEVER be deleted!)
            string unlistedPath = Path.Combine(tempDir, "UnlistedCustom.g.cs");
            File.WriteAllText(unlistedPath, "// hand-placed file not in manifest\n", new UTF8Encoding(false));

            // Remove QuestBound marker from model and regenerate
            model.Package.Classes.RemoveAll(c => c.Id == "cls_quest_bound");
            var second = pipeline.GenerateToDirectory(model, genModel);

            Assert.True(second.Succeeded);
            Assert.Contains("Tags/QuestBoundTag.g.cs", second.WriteReport!.DeletedOrphans);
            Assert.False(File.Exists(questBoundTagPath));
            Assert.True(File.Exists(unlistedPath));
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public void StrictManifest_RejectsPathTraversalAndRootedPaths_WithoutDeletingOutsideOutputDir()
    {
        string outerDir = Path.Combine(Path.GetTempPath(), $"godotdsl-traversal-{Guid.NewGuid():N}");
        string outputDir = Path.Combine(outerDir, "Generated");
        string innocentOutsideFile = Path.Combine(outerDir, "innocent.txt");

        try
        {
            Directory.CreateDirectory(outputDir);
            File.WriteAllText(innocentOutsideFile, "do not delete\n");

            string maliciousManifest = """
            {
              "schemaVersion": 1,
              "target": "FrifloEcs",
              "files": [
                "../innocent.txt"
              ]
            }
            """;
            File.WriteAllText(Path.Combine(outputDir, GenerationManifest.DefaultFileName), maliciousManifest);

            var pipeline = new ModelGenerationPipeline();
            var model = LoadPilotModel();
            var genModel = CreatePilotGenModel(outputDir);

            Assert.Throws<InvalidOperationException>(() => pipeline.GenerateToDirectory(model, genModel));
            Assert.True(File.Exists(innocentOutsideFile));

            // Also test rooted path
            string rootedManifest = $$"""
            {
              "schemaVersion": 1,
              "target": "FrifloEcs",
              "files": [
                "{{innocentOutsideFile.Replace("\\", "\\\\")}}"
              ]
            }
            """;
            File.WriteAllText(Path.Combine(outputDir, GenerationManifest.DefaultFileName), rootedManifest);

            Assert.Throws<InvalidOperationException>(() => pipeline.GenerateToDirectory(model, genModel));
            Assert.True(File.Exists(innocentOutsideFile));
        }
        finally
        {
            if (Directory.Exists(outerDir))
            {
                Directory.Delete(outerDir, recursive: true);
            }
        }
    }

    [Fact]
    public void Pipeline_ProfileValidatorError_BlocksEmissionAndPreservesExistingFiles()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"godotdsl-profval-{Guid.NewGuid():N}");
        try
        {
            var pipeline = new ModelGenerationPipeline();
            var model = LoadPilotModel();
            var genModel = CreatePilotGenModel(tempDir);

            var ok = pipeline.GenerateToDirectory(model, genModel);
            Assert.True(ok.Succeeded);
            string factoryPath = Path.Combine(tempDir, "InventoryFactory.g.cs");
            string beforeContent = File.ReadAllText(factoryPath);

            // Plug in a failing profile validator
            pipeline.RegisterProfileValidator(new AlwaysFailFrifloValidator());
            var blocked = pipeline.GenerateToDirectory(model, genModel);

            Assert.False(blocked.Succeeded);
            Assert.Null(blocked.WriteReport);
            Assert.Empty(blocked.Files);
            Assert.Contains(blocked.Errors, e => e.Code == "TEST_PROFILE_BLOCK");
            Assert.Equal(beforeContent, File.ReadAllText(factoryPath));
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public void SupportedSubsetValidator_RejectsUnsupportedM2Features_WithZeroFilesEmitted()
    {
        var pipeline = new ModelGenerationPipeline();
        var genModel = CreatePilotGenModel();

        // 1. Cardinality OneOrMany
        var m1 = LoadPilotModel();
        m1.Package.FindClass("cls_character")!.References.Add(new ReferenceDefinition
        {
            Id = "ref_one_or_many",
            Name = "RequiredItems",
            TargetClassId = "cls_item",
            Cardinality = ReferenceCardinality.OneOrMany,
            IsContainment = false,
            DeletePolicy = DeletePolicy.Orphan,
            SerializationKey = "inv.req_items",
            TargetFieldSerializationKey = "item"
        });
        var r1 = pipeline.GenerateInMemory(m1, genModel);
        Assert.False(r1.Succeeded);
        Assert.Empty(r1.Files);
        Assert.Contains(r1.Errors, e => e.Code == GenerationValidationCodes.UnsupportedFeature);

        // 2. DeletePolicy.Restrict
        var m2 = LoadPilotModel();
        m2.Package.FindClass("cls_character")!.References
            .First(r => r.Id == "ref_character_guild").DeletePolicy = DeletePolicy.Restrict;
        var r2 = pipeline.GenerateInMemory(m2, genModel);
        Assert.False(r2.Succeeded);
        Assert.Empty(r2.Files);
        Assert.Contains(r2.Errors, e => e.Code == GenerationValidationCodes.UnsupportedFeature);

        // 3. ReassignPolicy.Reject
        var m3 = LoadPilotModel();
        m3.Package.FindClass("cls_character")!.References
            .First(r => r.Id == "ref_character_guild").ReassignPolicy = ReassignPolicy.Reject;
        var r3 = pipeline.GenerateInMemory(m3, genModel);
        Assert.False(r3.Succeeded);
        Assert.Empty(r3.Files);
        Assert.Contains(r3.Errors, e => e.Code == GenerationValidationCodes.UnsupportedFeature);

        // 4. DuplicateTargetPolicy.Replace
        var m4 = LoadPilotModel();
        m4.Package.FindClass("cls_character")!.References
            .First(r => r.Id == "ref_character_equipped_items").DuplicateTargetPolicy = DuplicateTargetPolicy.Replace;
        var r4 = pipeline.GenerateInMemory(m4, genModel);
        Assert.False(r4.Succeeded);
        Assert.Empty(r4.Files);
        Assert.Contains(r4.Errors, e => e.Code == GenerationValidationCodes.UnsupportedFeature);

        // 5. IsUnique = false on Friflo ILinkRelation
        var m5 = LoadPilotModel();
        m5.Package.FindClass("cls_character")!.References.Add(new ReferenceDefinition
        {
            Id = "ref_non_unique",
            Name = "Wishlist",
            TargetClassId = "cls_item",
            Cardinality = ReferenceCardinality.ZeroOrMany,
            IsContainment = false,
            DeletePolicy = DeletePolicy.Orphan,
            IsUnique = false,
            IsOrdered = false,
            SerializationKey = "inv.wishlist",
            TargetFieldSerializationKey = "item"
        });
        var r5 = pipeline.GenerateInMemory(m5, genModel);
        Assert.False(r5.Succeeded);
        Assert.Empty(r5.Files);
        Assert.Contains(r5.Errors, e => e.Code == FrifloProfileValidationCodes.LinkRelationSemanticsUnsupported);

        // 6. Containment with DeletePolicy.Orphan
        var m6 = LoadPilotModel();
        m6.Package.FindClass("cls_character")!.References
            .First(r => r.Id == "ref_character_backpack_items").DeletePolicy = DeletePolicy.Orphan;
        var r6 = pipeline.GenerateInMemory(m6, genModel);
        Assert.False(r6.Succeeded);
        Assert.Empty(r6.Files);
        Assert.Contains(r6.Errors, e => e.Code == GenerationValidationCodes.UnsupportedFeature);

        // 7. 1:1 Opposite with OppositeConflictPolicy.Reject
        var m7 = LoadPilotModel();
        m7.Package.FindClass("cls_guild")!.References.Add(new ReferenceDefinition
        {
            Id = "ref_guild_leader",
            Name = "Leader",
            TargetClassId = "cls_character",
            Cardinality = ReferenceCardinality.ZeroOrOne,
            IsContainment = false,
            DeletePolicy = DeletePolicy.Orphan,
            OppositeReferenceId = "ref_char_leads",
            IsDerivedOpposite = false,
            ReassignPolicy = ReassignPolicy.Replace,
            OppositeConflictPolicy = OppositeConflictPolicy.Reject,
            SerializationKey = "inv.guild_leader",
            TargetFieldSerializationKey = "leader"
        });
        m7.Package.FindClass("cls_character")!.References.Add(new ReferenceDefinition
        {
            Id = "ref_char_leads",
            Name = "LeadsGuild",
            TargetClassId = "cls_guild",
            Cardinality = ReferenceCardinality.ZeroOrOne,
            IsContainment = false,
            DeletePolicy = DeletePolicy.Orphan,
            OppositeReferenceId = "ref_guild_leader",
            IsDerivedOpposite = true
        });
        var r7 = pipeline.GenerateInMemory(m7, genModel);
        Assert.False(r7.Succeeded);
        Assert.Empty(r7.Files);
        Assert.Contains(r7.Errors, e => e.Code == GenerationValidationCodes.UnsupportedFeature);
    }

    [Fact]
    public void FrifloReservedName_EmitsWarningAndUsesGlobalQualification()
    {
        var model = LoadPilotModel();
        model.Package.Classes.Add(new ClassDefinition
        {
            Id = "cls_position",
            Name = "Position",
            IsAbstract = false,
            IsMarker = false,
            TagSerializationKey = "inv.tag.position",
            ComponentGroups =
            [
                new ComponentGroupDefinition { Id = "grp_position", Name = "Position", SerializationKey = "inv.position" }
            ],
            Attributes =
            [
                new AttributeDefinition
                {
                    Id = "attr_pos_x",
                    Name = "X",
                    TypeId = "dt_int32",
                    IsNullable = false,
                    DefaultValue = ModelValue.FromInteger(0),
                    ComponentGroupId = "grp_position",
                    SerializationKey = "x"
                }
            ]
        });

        var pipeline = new ModelGenerationPipeline();
        var result = pipeline.GenerateInMemory(model, CreatePilotGenModel());

        Assert.True(result.Succeeded, string.Join("\n", result.Diagnostics));
        Assert.Contains(result.Warnings, w => w.Code == ValidationCodes.FrifloReservedName);

        var factoryFile = Assert.Single(result.Files, f => f.RelativePath == "InventoryFactory.g.cs");
        Assert.Contains("new global::Pilot.Inventory.EcsGenerated.Generated.Position {", factoryFile.Content);
    }

    [Fact]
    public void GateScenarios_NewClassWithTwoReferences_AndExplicitUniqueByLinkAttribute_GenerateCleanly()
    {
        var model = LoadPilotModel();

        // Gate 1 style: new class with 0 component groups and 2 references (One + ZeroOrMany)
        model.Package.Classes.Add(new ClassDefinition
        {
            Id = "cls_trade_offer",
            Name = "TradeOffer",
            IsAbstract = false,
            IsMarker = false,
            TagSerializationKey = "inv.tag.trade_offer",
            References =
            [
                new ReferenceDefinition
                {
                    Id = "ref_offer_seller",
                    Name = "Seller",
                    TargetClassId = "cls_character",
                    Cardinality = ReferenceCardinality.One,
                    IsContainment = false,
                    DeletePolicy = DeletePolicy.Orphan,
                    ReassignPolicy = ReassignPolicy.Replace,
                    SerializationKey = "inv.offer_seller",
                    TargetFieldSerializationKey = "seller"
                },
                new ReferenceDefinition
                {
                    Id = "ref_offer_items",
                    Name = "OfferedItems",
                    TargetClassId = "cls_item",
                    Cardinality = ReferenceCardinality.ZeroOrMany,
                    IsContainment = false,
                    DeletePolicy = DeletePolicy.Orphan,
                    SerializationKey = "inv.offer_items",
                    TargetFieldSerializationKey = "item"
                }
            ]
        });

        // Gate 3 style: relation with explicit LinkAttribute (no SourceTargetAttributeId) + UniqueBy
        model.Package.FindClass("cls_character")!.References.Add(new ReferenceDefinition
        {
            Id = "ref_char_quick_slots",
            Name = "QuickSlots",
            TargetClassId = "cls_item",
            Cardinality = ReferenceCardinality.ZeroOrMany,
            IsContainment = false,
            DeletePolicy = DeletePolicy.Orphan,
            SerializationKey = "inv.quick_slots",
            TargetFieldSerializationKey = "item",
            LinkAttributes =
            [
                new LinkAttributeDefinition
                {
                    Id = "lattr_quick_slot_idx",
                    Name = "SlotIndex",
                    TypeId = "dt_int32",
                    SourceTargetAttributeId = null,
                    SerializationKey = "slot_index"
                }
            ],
            UniqueBy = ["lattr_quick_slot_idx"],
            DuplicateTargetPolicy = DuplicateTargetPolicy.RejectIfLinkAttributesDiffer
        });

        var pipeline = new ModelGenerationPipeline();
        var result = pipeline.GenerateInMemory(model, CreatePilotGenModel());

        Assert.True(result.Succeeded, string.Join("\n", result.Diagnostics));
        Assert.Contains(result.Files, f => f.RelativePath == "Tags/TradeOfferTag.g.cs");
        Assert.Contains(result.Files, f => f.RelativePath == "Relations/TradeOfferSellerLink.g.cs");
        Assert.Contains(result.Files, f => f.RelativePath == "Relations/TradeOfferOfferedItemsLink.g.cs");
        Assert.Contains(result.Files, f => f.RelativePath == "Relations/CharacterQuickSlotsLink.g.cs");

        var factoryFile = Assert.Single(result.Files, f => f.RelativePath == "InventoryFactory.g.cs");
        Assert.Contains("CreateTradeOffer(global::Friflo.Engine.ECS.EntityStore store, global::Friflo.Engine.ECS.Entity seller)", factoryFile.Content);
        Assert.Contains("TryAddCharacterQuickSlots(global::Friflo.Engine.ECS.Entity owner, global::Friflo.Engine.ECS.Entity target, int slotIndex)", factoryFile.Content);
    }

    private sealed class AlwaysFailFrifloValidator : IProfileValidator
    {
        public GenerationTarget Target => GenerationTarget.FrifloEcs;

        public IReadOnlyList<ValidationDiagnostic> Validate(ModelDocument document, GenModelDocument genModel) =>
        [
            new ValidationDiagnostic(
                ValidationSeverity.Error,
                "TEST_PROFILE_BLOCK",
                "Blocked by test profile validator.",
                "<test>",
                "Profile")
        ];
    }
}
