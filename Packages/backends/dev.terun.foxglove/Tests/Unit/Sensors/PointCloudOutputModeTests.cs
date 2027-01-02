// Copyright (c) 2026 Jianbin Liu and Unity2Foxglove contributors.
// SPDX-License-Identifier: Apache-2.0
//
// Module: Tests/Unit/Sensors
// Purpose: PointCloudOutputProfile unknown output mode fail-closed test.

using System.Collections.Generic;
using System.IO;
using System.Linq;
using System;
using Terun.Foxglove.Core;
using Terun.Foxglove.IO;
using Terun.Foxglove.Protocol;
using Terun.Foxglove.Publishing;
using Terun.Foxglove.Schemas;
using Terun.Foxglove.Transport;
using Xunit;

namespace Unity.FoxgloveSDK.UnitTests.Sensors
{
    [Trait("Domain", "Sensors")]
    public sealed class PointCloudOutputModeTests
    {
        [Fact]
                public void UnknownPointCloudOutputModeFailsClosed()
                {
                    Assert.Throws<ArgumentOutOfRangeException>(
                        () => PointCloudOutputProfile.ForMode((PointCloudOutputMode)999));
                }
    }
}
