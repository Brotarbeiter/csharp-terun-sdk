// Copyright (c) 2026 Jianbin Liu and Unity2Foxglove contributors.
// SPDX-License-Identifier: Apache-2.0

using System;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Terun.Foxglove.Editor;
using Terun.Foxglove.Schemas;
using Terun.Foxglove.SourceGenerators;
using Xunit;

namespace Unity.FoxgloveSDK.UnitTests.Terun
{
    [CollectionDefinition("TerunSchemaRegistry")]
    public sealed class TerunSchemaRegistryCollectionDefinition
    {
    }

}
