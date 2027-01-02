// Copyright (c) 2026 Jianbin Liu and Unity2Foxglove contributors.
// SPDX-License-Identifier: Apache-2.0
//
// Module: Tests/Unit/Terun
// Purpose: Verifies IL2CPP link.xml preservation of [TerunService] hosts and Request/Response DTO graphs.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Newtonsoft.Json;
using Terun;
using Unity.FoxgloveSDK.Editor;
using UnityEngine;
using Xunit;

namespace Unity.FoxgloveSDK.UnitTests.Terun
{
    [Trait("Domain", "Terun")]
    public sealed class TerunLinkXmlPreservationTests
    {
        private static readonly Lazy<Assembly> ServiceOnlyProbeAssembly =
            new Lazy<Assembly>(CompileServiceOnlyProbeAssembly);

        [Fact]
        public void CollectTerunServiceDtoLinkTypesPreservesNestedGenericInheritedAndCollectionGraphs()
        {
            var assembly = ServiceOnlyProbeAssembly.Value;
            var assemblyName = assembly.GetName().Name;
            var globalHost = assembly.GetType("GlobalResetHost", throwOnError: true);
            var richHost = assembly.GetType("LinkPreserveProbe.RichServiceHost", throwOnError: true);
            var cycleHost = assembly.GetType("LinkPreserveProbe.CycleOnlyHost", throwOnError: true);

            var entries = new List<(string AsmName, string Ns, string ClassName)>();
            var seen = new HashSet<(string AsmName, string Ns, string ClassName)>();

            TerunLinkXmlPreservation.CollectTerunServiceDtoLinkTypes(globalHost, entries, seen);
            TerunLinkXmlPreservation.CollectTerunServiceDtoLinkTypes(richHost, entries, seen);
            TerunLinkXmlPreservation.CollectTerunServiceDtoLinkTypes(cycleHost, entries, seen);

            Assert.Contains((assemblyName, "", "GlobalResetHost/ResetPoseRequest"), entries);
            Assert.Contains((assemblyName, "", "GlobalResetHost/ResetPoseResponse"), entries);
            Assert.Contains((assemblyName, "LinkPreserveProbe", "RichServiceHost/NestedRequest"), entries);
            Assert.Contains((assemblyName, "LinkPreserveProbe", "RichServiceHost/NestedResponse"), entries);
            Assert.Contains((assemblyName, "LinkPreserveProbe", "RichServiceHost/NestedResponse/DeepLeaf"), entries);
            Assert.Contains((assemblyName, "LinkPreserveProbe", "BaseRequestDto"), entries);
            Assert.Contains((assemblyName, "LinkPreserveProbe", "ListItemDto"), entries);
            Assert.Contains((assemblyName, "LinkPreserveProbe", "DictValueDto"), entries);
            Assert.Contains((assemblyName, "LinkPreserveProbe", "ArrayItemDto"), entries);
            Assert.Contains((assemblyName, "LinkPreserveProbe", "PoseStructDto"), entries);
            Assert.Contains((assemblyName, "LinkPreserveProbe", "ServiceModeEnum"), entries);
            Assert.Contains((assemblyName, "LinkPreserveProbe", "Envelope`1"), entries);
            Assert.Contains((assemblyName, "LinkPreserveProbe", "GenericPayloadDto"), entries);
            Assert.Contains((assemblyName, "LinkPreserveProbe", "PrivatePropDto"), entries);
            Assert.Contains((assemblyName, "LinkPreserveProbe", "CtorParamDto"), entries);
            Assert.Contains((assemblyName, "LinkPreserveProbe", "SelfCycleDto"), entries);
            Assert.DoesNotContain(entries, e => e.ClassName.Contains("IgnoredOnlyDto", StringComparison.Ordinal));
            Assert.DoesNotContain(entries, e => e.AsmName.StartsWith("System", StringComparison.Ordinal) || e.AsmName == "mscorlib" || e.AsmName == "netstandard");
            Assert.DoesNotContain(entries, e => e.AsmName == "Newtonsoft.Json" || e.AsmName == "Unity.FoxgloveSDK");

            var linkXml = TerunCodeGenerator.EmitLinkXml(entries);
            var document = XDocument.Parse(linkXml);
            var probeAssemblyElement = document.Root.Elements("assembly")
                .Single(element => string.Equals((string)element.Attribute("fullname"), assemblyName, StringComparison.Ordinal));
            var preservedFullNames = probeAssemblyElement.Elements("type")
                .Select(element => (string)element.Attribute("fullname"))
                .ToHashSet(StringComparer.Ordinal);

            Assert.Contains("GlobalResetHost/ResetPoseRequest", preservedFullNames);
            Assert.Contains("GlobalResetHost/ResetPoseResponse", preservedFullNames);
            Assert.Contains("LinkPreserveProbe.RichServiceHost/NestedRequest", preservedFullNames);
            Assert.Contains("LinkPreserveProbe.RichServiceHost/NestedResponse/DeepLeaf", preservedFullNames);
            Assert.Contains("LinkPreserveProbe.Envelope`1", preservedFullNames);
            Assert.Contains("LinkPreserveProbe.GenericPayloadDto", preservedFullNames);

            foreach (var (_, ns, cn) in entries)
            {
                var full = string.IsNullOrEmpty(ns) ? cn : ns + "." + cn;
                Assert.Contains("fullname=\"" + full + "\"", linkXml, StringComparison.Ordinal);
            }
        }

        [Fact]
        public void CombinedScanPreservesServiceOnlyHostAndNestedDtoTypesInTerunTypes()
        {
            var assembly = ServiceOnlyProbeAssembly.Value;
            var assemblyName = assembly.GetName().Name;

            var method = typeof(TerunCodeGenerator).GetMethod(
                "ScanTerunMembersAndServices",
                BindingFlags.Static | BindingFlags.NonPublic,
                binder: null,
                new[] { typeof(bool) },
                modifiers: null);
            Assert.NotNull(method);

            var scan = method.Invoke(null, new object[] { true });
            Assert.NotNull(scan);
            var terunTypesField = scan.GetType().GetField("TerunTypes", BindingFlags.Instance | BindingFlags.Public);
            Assert.NotNull(terunTypesField);

            var terunTypes = Assert.IsType<List<(string AsmName, string Ns, string ClassName)>>(terunTypesField.GetValue(scan));
            Assert.Contains((assemblyName, "", "GlobalResetHost"), terunTypes);
            Assert.Contains((assemblyName, "", "GlobalResetHost/ResetPoseRequest"), terunTypes);
            Assert.Contains((assemblyName, "", "GlobalResetHost/ResetPoseResponse"), terunTypes);
            Assert.Contains((assemblyName, "LinkPreserveProbe", "RichServiceHost"), terunTypes);
            Assert.Contains((assemblyName, "LinkPreserveProbe", "RichServiceHost/NestedRequest"), terunTypes);
            Assert.Contains((assemblyName, "LinkPreserveProbe", "Envelope`1"), terunTypes);
            Assert.Equal(terunTypes.Count, terunTypes.Distinct().Count());
        }

        [Fact]
        public void CollectTerunTypesFromAssembliesPreservesServiceOnlyHostAndNestedDtosInIsolation()
        {
            var assembly = ServiceOnlyProbeAssembly.Value;
            var assemblyName = assembly.GetName().Name;

            var types = TerunLinkXmlPreservation.CollectTerunTypesFromAssemblies(new[] { assembly });

            Assert.Contains((assemblyName, "", "GlobalResetHost"), types);
            Assert.Contains((assemblyName, "", "GlobalResetHost/ResetPoseRequest"), types);
            Assert.Contains((assemblyName, "", "GlobalResetHost/ResetPoseResponse"), types);
            Assert.Contains((assemblyName, "LinkPreserveProbe", "RichServiceHost"), types);
            Assert.Contains((assemblyName, "LinkPreserveProbe", "RichServiceHost/NestedRequest"), types);
            Assert.Contains((assemblyName, "LinkPreserveProbe", "Envelope`1"), types);
            Assert.Equal(types.Count, types.Distinct().Count());
        }

        [Fact]
        public void CollectTerunServiceDtoLinkTypesTerminatesOnExpandingRecursiveGenericGraph()
        {
            var assembly = ServiceOnlyProbeAssembly.Value;
            var assemblyName = assembly.GetName().Name;
            var expandingHost = assembly.GetType("LinkPreserveProbe.ExpandingGenericHost", throwOnError: true);

            var entries = new List<(string AsmName, string Ns, string ClassName)>();
            var seen = new HashSet<(string AsmName, string Ns, string ClassName)>();

            TerunLinkXmlPreservation.CollectTerunServiceDtoLinkTypes(expandingHost, entries, seen);

            Assert.Contains((assemblyName, "LinkPreserveProbe", "ExpandingEnvelope`1"), entries);
            Assert.Contains((assemblyName, "LinkPreserveProbe", "ExpandingPayloadDto"), entries);
        }

        [Fact]
        public void CollectTerunServiceDtoLinkTypesPreservesDistinctGenericTypeArguments()
        {
            var assembly = ServiceOnlyProbeAssembly.Value;
            var assemblyName = assembly.GetName().Name;
            var multiGenericHost = assembly.GetType("LinkPreserveProbe.MultiGenericHost", throwOnError: true);

            var entries = new List<(string AsmName, string Ns, string ClassName)>();
            var seen = new HashSet<(string AsmName, string Ns, string ClassName)>();

            TerunLinkXmlPreservation.CollectTerunServiceDtoLinkTypes(multiGenericHost, entries, seen);

            Assert.Contains((assemblyName, "LinkPreserveProbe", "Envelope`1"), entries);
            Assert.Contains((assemblyName, "LinkPreserveProbe", "GenericPayloadAlpha"), entries);
            Assert.Contains((assemblyName, "LinkPreserveProbe", "GenericPayloadBeta"), entries);
            Assert.Contains((assemblyName, "LinkPreserveProbe", "GenericPayloadGamma"), entries);
        }

        [Theory]
        [InlineData("Assembly-CSharp", "", "FoxgloveDemoSetup/ResetPoseRequest")]
        [InlineData("Assembly-CSharp", "Demo.Sub", "Outer/Mid/Leaf")]
        [InlineData("Assembly-CSharp", "Demo", "Envelope`1")]
        [InlineData("Assembly-CSharp", "Demo", "Outer`1/Inner`2")]
        public void EmitLinkXmlAcceptsValidUnityLinkerNestedAndGenericIdentities(
            string asmName,
            string ns,
            string className)
        {
            var linkXml = TerunCodeGenerator.EmitLinkXml(
                new List<(string AsmName, string Ns, string ClassName)>
                {
                    (asmName, ns, className),
                });

            var expectedFullName = string.IsNullOrEmpty(ns) ? className : ns + "." + className;
            var document = XDocument.Parse(linkXml);
            var emitted = document.Root.Elements("assembly")
                .Single(element => string.Equals((string)element.Attribute("fullname"), asmName, StringComparison.Ordinal))
                .Elements("type")
                .Select(element => (string)element.Attribute("fullname"))
                .ToArray();

            Assert.Equal(new[] { expectedFullName }, emitted);
        }

        [Theory]
        [InlineData("Assembly-CSharp", "", "FoxgloveDemoSetup+ResetPoseRequest")]
        [InlineData("Assembly-CSharp", "Demo", "Envelope<Int32>")]
        [InlineData("Assembly-CSharp", "Demo", "Outer//Inner")]
        [InlineData("Assembly-CSharp", "Demo", "/Leading")]
        [InlineData("Assembly-CSharp", "Demo", "Envelope`0")]
        [InlineData("Assembly-CSharp", "Demo", "Envelope`abc")]
        [InlineData("Assembly-CSharp", "Demo", "`1")]
        [InlineData("Assembly-CSharp", "Demo..Bad", "ValidType")]
        [InlineData("", "Demo", "ValidType")]
        public void EmitLinkXmlRejectsMalformedLinkerTypeIdentities(
            string asmName,
            string ns,
            string className)
        {
            var error = Assert.Throws<InvalidOperationException>(() =>
                TerunCodeGenerator.EmitLinkXml(
                    new List<(string AsmName, string Ns, string ClassName)>
                    {
                        (asmName, ns, className),
                    }));

            Assert.Contains("TERUN623", error.Message, StringComparison.Ordinal);
        }

        private static Assembly CompileServiceOnlyProbeAssembly()
        {
            const string source = @"
using System.Collections.Generic;
using Newtonsoft.Json;
using Terun;
using UnityEngine;

public partial class GlobalResetHost : MonoBehaviour
{
    public sealed class ResetPoseRequest
    {
    }

    public sealed class ResetPoseResponse
    {
        public string status;
        public string reason;
    }

    [TerunService(
        ""/link_probe/global_reset"",
        Type = ""LinkProbe.GlobalReset"",
        RequestSchemaName = ""LinkProbe.GlobalResetRequest"",
        ResponseSchemaName = ""LinkProbe.GlobalResetResponse"")]
    private ResetPoseResponse ResetPose(ResetPoseRequest request) => new ResetPoseResponse { status = ""ok"" };
}

namespace LinkPreserveProbe
{
    public enum ServiceModeEnum { Idle = 0, Active = 1 }
    public struct PoseStructDto { public float X; public float Y; }
    public class BaseRequestDto { public ServiceModeEnum Mode { get; set; } }
    public sealed class ListItemDto { public int Id { get; set; } }
    public sealed class DictValueDto { public string Tag { get; set; } }
    public sealed class ArrayItemDto { public double Score { get; set; } }
    public sealed class GenericPayloadDto { public string Detail { get; set; } }
    public sealed class PrivatePropDto { public int Code { get; set; } }
    public sealed class CtorParamDto { public bool Ready { get; set; } }
    public sealed class IgnoredOnlyDto { public int Unused { get; set; } }

    public sealed class SelfCycleDto
    {
        public SelfCycleDto Next { get; set; }
    }

    public sealed class Envelope<T>
    {
        public T Payload { get; set; }
    }

    public partial class RichServiceHost : MonoBehaviour
    {
        public sealed class NestedRequest : BaseRequestDto
        {
            public List<ListItemDto> Items { get; set; }
            public Dictionary<string, DictValueDto> Labels { get; set; }
            public ArrayItemDto[] Samples { get; set; }
            public PoseStructDto? Pose { get; set; }
            public Envelope<GenericPayloadDto> Box { get; set; }

            [JsonProperty(""private_prop"")]
            private PrivatePropDto Hidden { get; set; }

            [JsonIgnore]
            public IgnoredOnlyDto Ignored { get; set; }

            public NestedRequest() { }

            [JsonConstructor]
            private NestedRequest(CtorParamDto ctorParam) { }
        }

        public sealed class NestedResponse
        {
            public sealed class DeepLeaf { public string Message { get; set; } }
            public DeepLeaf Leaf { get; set; }
        }

        [TerunService(
            ""/link_probe/rich"",
            Type = ""LinkProbe.Rich"",
            RequestSchemaName = ""LinkProbe.RichRequest"",
            ResponseSchemaName = ""LinkProbe.RichResponse"")]
        private NestedResponse Handle(NestedRequest request) => new NestedResponse();
    }

    public sealed class CycleOnlyHost
    {
        [TerunService(""/link_probe/cycle"")]
        private void HandleCycle(SelfCycleDto node) { }
    }

    public sealed class ExpandingPayloadDto { public int Value { get; set; } }

    public sealed class ExpandingEnvelope<T>
    {
        public T Item { get; set; }
        public ExpandingEnvelope<List<T>> Next { get; set; }
    }

    public sealed class ExpandingGenericHost
    {
        [TerunService(""/link_probe/expanding"")]
        private void HandleExpanding(ExpandingEnvelope<ExpandingPayloadDto> envelope) { }
    }

    public sealed class GenericPayloadAlpha { public string A { get; set; } }
    public sealed class GenericPayloadBeta { public int B { get; set; } }
    public sealed class GenericPayloadGamma { public double C { get; set; } }

    public sealed class MultiGenericRequest
    {
        public Envelope<GenericPayloadAlpha> First { get; set; }
        public Envelope<GenericPayloadBeta> Second { get; set; }
        public Envelope<Envelope<GenericPayloadGamma>> Nested { get; set; }
    }

    public sealed class MultiGenericHost
    {
        [TerunService(""/link_probe/multi_generic"")]
        private void HandleMulti(MultiGenericRequest request) { }
    }
}
";

            var trustedAssemblies =
                AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string
                ?? string.Empty;
            var references = trustedAssemblies
                .Split(Path.PathSeparator)
                .Where(path => !string.IsNullOrWhiteSpace(path))
                .Select(path => MetadataReference.CreateFromFile(path))
                .Concat(new[]
                {
                    MetadataReference.CreateFromFile(typeof(TerunAttribute).Assembly.Location),
                    MetadataReference.CreateFromFile(typeof(MonoBehaviour).Assembly.Location),
                    MetadataReference.CreateFromFile(typeof(JsonPropertyAttribute).Assembly.Location),
                })
                .GroupBy(reference => reference.Display, StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First());

            var compilation = CSharpCompilation.Create(
                "TerunLinkXmlPreservationProbe_" + Guid.NewGuid().ToString("N"),
                new[] { CSharpSyntaxTree.ParseText(source) },
                references,
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

            using var image = new MemoryStream();
            var emit = compilation.Emit(image);
            Assert.True(
                emit.Success,
                string.Join(Environment.NewLine, emit.Diagnostics.Select(d => d.ToString())));
            return Assembly.Load(image.ToArray());
        }
    }
}
