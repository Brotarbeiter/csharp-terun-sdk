// Copyright (c) 2026 Jianbin Liu and Unity2Foxglove contributors.
// SPDX-License-Identifier: Apache-2.0
//
// Module: Tests/Unit/Terun
// Purpose: Prevents a wildcard-only or retired-builder MessagePack compile surface.

using System;
using System.IO;
using Terun.Foxglove.Editor;
using Terun.Foxglove.Schemas.MsgPack;
using Xunit;

namespace Unity.FoxgloveSDK.UnitTests.Terun
{
    [Trait("Domain", "Terun")]
    public sealed class TerunMessagePackCompileSurfaceTests
    {
        [Fact]
        public void UnitProjectLinksTheMaintainedDescriptorReader()
        {
            Assert.NotNull(typeof(TerunGenerationModel).Assembly.GetType(
                "Terun.Foxglove.Editor.TerunReflectionTypeShapeBuilder"));
        }

        [Fact]
        public void BothTestSurfacesCompileTheExactSdkMessagePackReaderFiles()
        {
            var limits = new FoxgloveMsgPackReadLimits(34, 64, 64, 64);
            Assert.True(new FoxgloveMsgPackReader(NestedArray(33), limits).TrySkipValue());
            Assert.True(new FoxgloveMsgPackReader(NestedArray(34), limits).TrySkipValue());
            Assert.False(new FoxgloveMsgPackReader(NestedArray(35), limits).TrySkipValue());
        }

        private static byte[] NestedArray(int depth)
        {
            var payload = new byte[depth + 1];
            for (var index = 0; index < depth; index++)
                payload[index] = 0x91;
            payload[depth] = 0xc0;
            return payload;
        }
    }
}
