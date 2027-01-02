// Copyright (c) 2026 Jianbin Liu and Unity2Rerun contributors.
// SPDX-License-Identifier: Apache-2.0
//
// Module: Runtime/Components/Manager
// Purpose: Resolves the recording file.

using System;
using System.IO;
using Terun.Rerun.Core;
using UnityEngine;

namespace Terun.Rerun.Unity
{
    public partial class RerunManager
    {
        private string ResolvePath() => RerunRecordingPath.Build(
            _recordingDirectory,
            _recordingPrefix,
            Path.Combine(Application.dataPath, ".."),
            Application.persistentDataPath,
            DateTime.UtcNow);
    }
}
