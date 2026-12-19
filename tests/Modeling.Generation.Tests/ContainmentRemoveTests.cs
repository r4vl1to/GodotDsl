using System.Diagnostics;
using System.Reflection;
using System.Runtime.Loader;
using System.Text;
using Friflo.Engine.ECS;
using Modeling.Core.Model;
using Modeling.Generation;
using Modeling.Generation.Config;
using Xunit;

namespace Modeling.Generation.Tests;

public sealed class ContainmentRemoveTests
{
    [Theory]
    [InlineData(GenerationTarget.FrifloEcs)]
    [InlineData(GenerationTarget.MinimalOop)]
    public void OneOrManyContainment_RemoveRejectsLastElement_AndRespectsOnBeforeRemoveHook(GenerationTarget target)
    {
        var doc = BuildOneOrManyContainmentModel();
        var genModel = new GenModelDocument
        {
            Target = target,
            RootNamespace = $"ContainmentRemoveTest.{target}",
            OutputDirectory = "Generated",
            FactoryName = "PartyFactory",
            EmitDebugDeleteGuard = true
        };

        var pipeline = new ModelGenerationPipeline();
        var result = pipeline.GenerateInMemory(doc, genModel);

        Assert.True(result.Succeeded, string.Join("\n", result.Errors.Select(e => e.Message)));
        Assert.NotEmpty(result.Files);

        string factorySource = result.Files.Single(f => f.RelativePath == "PartyFactory.g.cs").Content;
        Assert.Contains("RemovePartyMembers", factorySource);
        Assert.Contains("OnBeforeRemovePartyMembers", factorySource);
        Assert.Contains("OnAfterRemovePartyMembers", factorySource);
        Assert.Contains("1..*", factorySource);

        // Add a partial hook class that can toggle allow=false to verify OnBeforeRemove rejection at runtime.
        string hookSource = target == GenerationTarget.FrifloEcs
            ? $$"""
              namespace ContainmentRemoveTest.{{target}};
              public static partial class PartyFactory
              {
                  public static bool BlockRemove { get; set; }
                  public static int AfterRemoveCalls { get; private set; }
                  static partial void OnBeforeRemovePartyMembers(global::Friflo.Engine.ECS.Entity owner, global::Friflo.Engine.ECS.Entity target, ref bool allow)
                  {
                      if (BlockRemove) allow = false;
                  }
                  static partial void OnAfterRemovePartyMembers(global::Friflo.Engine.ECS.Entity owner, global::Friflo.Engine.ECS.Entity target)
                  {
                      AfterRemoveCalls++;
                  }
              }
              """
            : $$"""
              namespace ContainmentRemoveTest.{{target}};
              public static partial class PartyFactory
              {
                  public static bool BlockRemove { get; set; }
                  public static int AfterRemoveCalls { get; private set; }
                  static partial void OnBeforeRemovePartyMembers(Party owner, Member target, ref bool allow)
                  {
                      if (BlockRemove) allow = false;
                  }
                  static partial void OnAfterRemovePartyMembers(Party owner, Member target)
                  {
                      AfterRemoveCalls++;
                  }
              }
              """;

        string tempDir = Path.Combine(Path.GetTempPath(), $"godotdsl_containment_remove_{target}_{Guid.NewGuid():N}");
        var alc = new AssemblyLoadContext($"ContainmentRemove_{target}_{Guid.NewGuid():N}", isCollectible: true);
        try
        {
            Directory.CreateDirectory(tempDir);
            var sourcePaths = new List<string>();
            foreach (var file in result.Files)
            {
                string full = Path.Combine(tempDir, Path.Combine(file.RelativePath.Split('/')));
                Directory.CreateDirectory(Path.GetDirectoryName(full)!);
                File.WriteAllText(full, file.Content, new UTF8Encoding(false));
                sourcePaths.Add(full);
            }

            string hookPath = Path.Combine(tempDir, "PartyHooks.cs");
            File.WriteAllText(hookPath, hookSource, new UTF8Encoding(false));
            sourcePaths.Add(hookPath);

            if (target == GenerationTarget.FrifloEcs)
            {
                string programPath = Path.Combine(tempDir, "Program.cs");
                File.WriteAllText(programPath, BuildEcsRunnerProgram(), new UTF8Encoding(false));
                sourcePaths.Add(programPath);

                string exeDll = Path.Combine(tempDir, "PartyRunner.dll");
                CompileToAssembly(sourcePaths, exeDll, includeFriflo: true, isExe: true);
                RunIsolatedDotNetExe(exeDll, tempDir);
            }
            else
            {
                string dllPath = Path.Combine(tempDir, $"PartyTest.{target}.dll");
                CompileToAssembly(sourcePaths, dllPath, includeFriflo: false, isExe: false);

                using var stream = File.OpenRead(dllPath);
                var assembly = alc.LoadFromStream(stream);
                var factoryType = assembly.GetType($"ContainmentRemoveTest.{target}.PartyFactory")!;
                RunOopRuntimeChecks(assembly, factoryType);
            }
        }
        finally
        {
            alc.Unload();
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    private static string BuildEcsRunnerProgram() => """
        using System;
        using Friflo.Engine.ECS;
        using ContainmentRemoveTest.FrifloEcs;

        var store = new EntityStore();
        var party = PartyFactory.CreateParty(store, "Alpha");
        var m1 = PartyFactory.CreateMember(store, "Ana");
        var m2 = PartyFactory.CreateMember(store, "Luis");

        PartyFactory.AddPartyMembers(party, m1);
        PartyFactory.AddPartyMembers(party, m2);

        // Hook rejection blocks removal without detaching.
        PartyFactory.BlockRemove = true;
        bool blocked = false;
        try { PartyFactory.RemovePartyMembers(party, m1); }
        catch (InvalidOperationException) { blocked = true; }
        if (!blocked || PartyFactory.GetPartyMembers(party).Count != 2)
        {
            throw new Exception("Expected OnBeforeRemove hook to block removal.");
        }

        // Removing when count == 2 succeeds, leaves m1 alive with no parent, and clears containment tag.
        PartyFactory.BlockRemove = false;
        if (!PartyFactory.RemovePartyMembers(party, m1))
        {
            throw new Exception("Expected RemovePartyMembers to return true.");
        }
        if (m1.IsNull || !m1.Parent.IsNull || m1.Tags.Has<PartyMemberTag>() || PartyFactory.AfterRemoveCalls != 1)
        {
            throw new Exception("Expected m1 to remain alive, detached, without PartyMemberTag, and hook called once.");
        }

        // Removing the last remaining member MUST fail with clear InvalidOperationException (1..*).
        bool rejectedLast = false;
        try { PartyFactory.RemovePartyMembers(party, m2); }
        catch (InvalidOperationException ex) when (ex.Message.Contains("1..*")) { rejectedLast = true; }
        if (!rejectedLast || m2.Parent != party || PartyFactory.GetPartyMembers(party).Count != 1)
        {
            throw new Exception("Expected 1..* containment to reject removing the last element.");
        }
        """;

    private static void RunIsolatedDotNetExe(string exeDll, string tempDir)
    {
        // Copy runtime dependencies alongside exeDll and write minimal runtimeconfig.json.
        foreach (string dll in new[] { "Runtime.Friflo.dll", "Friflo.Engine.ECS.dll", "Friflo.Json.Fliox.dll", "Friflo.Json.Fliox.Annotation.dll", "Friflo.Json.Burst.dll" })
        {
            string src = Path.Combine(AppContext.BaseDirectory, dll);
            if (File.Exists(src))
            {
                File.Copy(src, Path.Combine(tempDir, dll), overwrite: true);
            }
        }

        string coreLibDir = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
        string runtimeVersion = Path.GetFileName(coreLibDir);
        string dotnetRoot = Directory.GetParent(coreLibDir)!.Parent!.Parent!.FullName;
        string dotnetExe = Path.Combine(dotnetRoot, OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet");

        string runtimeConfigPath = Path.ChangeExtension(exeDll, ".runtimeconfig.json");
        File.WriteAllText(
            runtimeConfigPath,
            $$"""
            {
              "runtimeOptions": {
                "tfm": "net11.0",
                "framework": {
                  "name": "Microsoft.NETCore.App",
                  "version": "{{runtimeVersion}}"
                }
              }
            }
            """,
            new UTF8Encoding(false));

        var psi = new ProcessStartInfo
        {
            FileName = dotnetExe,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        psi.ArgumentList.Add("exec");
        psi.ArgumentList.Add(exeDll);

        using var proc = Process.Start(psi)!;
        string stdout = proc.StandardOutput.ReadToEnd();
        string stderr = proc.StandardError.ReadToEnd();
        proc.WaitForExit();
        Assert.True(proc.ExitCode == 0, $"Isolated ECS runner failed (exit {proc.ExitCode}):\n{stdout}\n{stderr}");
    }

    private static void RunOopRuntimeChecks(Assembly assembly, Type factoryType)
    {
        var contextType = assembly.GetType($"{factoryType.Namespace}.PartyContext")!;
        var context = Activator.CreateInstance(contextType)!;
        var createParty = factoryType.GetMethod("CreateParty")!;
        var createMember = factoryType.GetMethod("CreateMember")!;
        var addMember = factoryType.GetMethod("AddPartyMembers")!;
        var removeMember = factoryType.GetMethod("RemovePartyMembers")!;
        var getMembers = factoryType.GetMethod("GetPartyMembers")!;
        var blockProp = factoryType.GetProperty("BlockRemove")!;
        var afterCallsProp = factoryType.GetProperty("AfterRemoveCalls")!;

        var party = createParty.Invoke(null, [context, "Alpha"])!;
        var m1 = createMember.Invoke(null, [context, "Ana"])!;
        var m2 = createMember.Invoke(null, [context, "Luis"])!;

        addMember.Invoke(null, [party, m1]);
        addMember.Invoke(null, [party, m2]);

        // Hook rejection blocks removal.
        blockProp.SetValue(null, true);
        var hookEx = Assert.Throws<TargetInvocationException>(() => removeMember.Invoke(null, [party, m1]));
        Assert.IsType<InvalidOperationException>(hookEx.InnerException);

        // Removing when count == 2 succeeds and clears ContainerOwner & ContainmentTag.
        blockProp.SetValue(null, false);
        Assert.True((bool)removeMember.Invoke(null, [party, m1])!);
        Assert.Null(m1.GetType().GetProperty("ContainerOwner")!.GetValue(m1));
        Assert.Null(m1.GetType().GetProperty("ContainmentTag")!.GetValue(m1));
        Assert.Equal(1, (int)afterCallsProp.GetValue(null)!);

        // Removing the last remaining member MUST fail with clear InvalidOperationException (1..*).
        var lastEx = Assert.Throws<TargetInvocationException>(() => removeMember.Invoke(null, [party, m2]));
        Assert.IsType<InvalidOperationException>(lastEx.InnerException);
        Assert.Contains("1..*", lastEx.InnerException!.Message);
        Assert.Same(party, m2.GetType().GetProperty("ContainerOwner")!.GetValue(m2));
        var remaining = (System.Collections.ICollection)getMembers.Invoke(null, [party])!;
        Assert.Single(remaining);
    }

    private static ModelDocument BuildOneOrManyContainmentModel() => new()
    {
        SchemaVersion = 1,
        Package = new ModelPackage
        {
            Id = "pkg_party",
            Name = "Party",
            DataTypes =
            [
                new DataTypeDefinition { Id = "dt_string", Name = "String", PrimitiveKind = PrimitiveKind.String }
            ],
            Classes =
            [
                new ClassDefinition
                {
                    Id = "cls_party",
                    Name = "Party",
                    TagSerializationKey = "party.tag.party",
                    ComponentGroups =
                    [
                        new ComponentGroupDefinition { Id = "grp_party", Name = "PartyData", SerializationKey = "party.party_data" }
                    ],
                    Attributes =
                    [
                        new AttributeDefinition
                        {
                            Id = "attr_party_name",
                            Name = "Name",
                            TypeId = "dt_string",
                            DefaultValue = ModelValue.FromString(""),
                            ComponentGroupId = "grp_party",
                            SerializationKey = "name"
                        }
                    ],
                    References =
                    [
                        new ReferenceDefinition
                        {
                            Id = "ref_party_members",
                            Name = "Members",
                            TargetClassId = "cls_member",
                            Cardinality = ReferenceCardinality.OneOrMany,
                            IsContainment = true,
                            ContainmentTagName = "PartyMemberTag",
                            ContainmentTagSerializationKey = "party.tag.party_member",
                            DeletePolicy = DeletePolicy.Cascade,
                            IsUnique = true,
                            IsOrdered = false
                        }
                    ]
                },
                new ClassDefinition
                {
                    Id = "cls_member",
                    Name = "Member",
                    TagSerializationKey = "party.tag.member",
                    ComponentGroups =
                    [
                        new ComponentGroupDefinition { Id = "grp_member", Name = "MemberData", SerializationKey = "party.member_data" }
                    ],
                    Attributes =
                    [
                        new AttributeDefinition
                        {
                            Id = "attr_member_name",
                            Name = "Name",
                            TypeId = "dt_string",
                            DefaultValue = ModelValue.FromString(""),
                            ComponentGroupId = "grp_member",
                            SerializationKey = "name"
                        }
                    ]
                }
            ]
        }
    };

    private static void CompileToAssembly(List<string> sourcePaths, string outputDll, bool includeFriflo, bool isExe)
    {
        string coreLibDir = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
        string dotnetRoot = Directory.GetParent(coreLibDir)!.Parent!.Parent!.FullName;
        string dotnetExe = Path.Combine(dotnetRoot, OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet");
        string cscDll = Directory.GetDirectories(Path.Combine(dotnetRoot, "sdk"))
            .OrderByDescending(d => Path.GetFileName(d), StringComparer.Ordinal)
            .Select(d => Path.Combine(d, "Roslyn", "bincore", "csc.dll"))
            .First(File.Exists);

        var refs = new List<string>();
        string refPackRoot = Path.Combine(dotnetRoot, "packs", "Microsoft.NETCore.App.Ref");
        if (Directory.Exists(refPackRoot))
        {
            string? refDir = Directory.GetDirectories(refPackRoot)
                .OrderByDescending(d => Path.GetFileName(d), StringComparer.Ordinal)
                .SelectMany(d => Directory.GetDirectories(Path.Combine(d, "ref")))
                .OrderByDescending(d => Path.GetFileName(d), StringComparer.Ordinal)
                .FirstOrDefault();
            if (!string.IsNullOrEmpty(refDir))
            {
                refs.AddRange(Directory.GetFiles(refDir, "*.dll"));
            }
        }

        if (includeFriflo)
        {
            foreach (string dll in new[] { "Runtime.Friflo.dll", "Friflo.Engine.ECS.dll", "Friflo.Json.Fliox.dll", "Friflo.Json.Fliox.Annotation.dll", "Friflo.Json.Burst.dll" })
            {
                string full = Path.Combine(AppContext.BaseDirectory, dll);
                if (File.Exists(full))
                {
                    refs.Add(full);
                }
            }
        }

        string rspPath = outputDll + ".rsp";
        var sb = new StringBuilder();
        sb.AppendLine("-nologo");
        sb.AppendLine(isExe ? "-target:exe" : "-target:library");
        sb.AppendLine("-nullable:enable");
        sb.AppendLine("-langversion:latest");
        sb.AppendLine("-warn:11");
        sb.AppendLine("-nowarn:1701,1702");
        sb.AppendLine("-warnaserror");
        sb.AppendLine($"-out:\"{outputDll}\"");
        foreach (string r in refs.Distinct(StringComparer.Ordinal))
        {
            sb.AppendLine($"-r:\"{r}\"");
        }

        foreach (string s in sourcePaths)
        {
            sb.AppendLine($"\"{s}\"");
        }

        File.WriteAllText(rspPath, sb.ToString(), new UTF8Encoding(false));

        var psi = new ProcessStartInfo
        {
            FileName = dotnetExe,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        psi.ArgumentList.Add("exec");
        psi.ArgumentList.Add(cscDll);
        psi.ArgumentList.Add($"@{rspPath}");

        using var process = Process.Start(psi)!;
        string stdout = process.StandardOutput.ReadToEnd();
        string stderr = process.StandardError.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, $"Compilation failed:\n{stdout}\n{stderr}");
    }
}
