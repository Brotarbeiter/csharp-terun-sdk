// Copyright (c) 2026 Jianbin Liu and Unity2Foxglove contributors.
// SPDX-License-Identifier: Apache-2.0
//
// Module: Runtime/Components/Terun
// Purpose: Provider-neutral runtime scheduler for generated Terun sources.

using System;
using System.Collections.Generic;
using Terun.Core;
using Terun.Foxglove.Unity;
using UnityEngine;

namespace Terun.Core.Unity
{
    [AddComponentMenu("")]
    public sealed partial class FoxgloveLogHub : MonoBehaviour
    {
        private const float ManagerSearchIntervalSeconds = 3f;
        private const float ScanIntervalSeconds = 2f;
        private const float MaxScanIntervalSeconds = 30f;
        private const int MaximumReportedFailures = 256;

        private static FoxgloveLogHub _instance;
        private static readonly object PendingGate = new object();
        private static readonly List<IFoxgloveLogSource> Pending =
            new List<IFoxgloveLogSource>();
        private static readonly HashSet<IFoxgloveLogSource> PendingSet =
            new HashSet<IFoxgloveLogSource>();

        [SerializeField]
        private bool _enableFallbackSceneScan = true;

        private readonly Dictionary<IFoxgloveLogSource, SourceState>
            _sources =
                new Dictionary<IFoxgloveLogSource, SourceState>();
        private readonly List<IFoxgloveLogSource> _stale =
            new List<IFoxgloveLogSource>();
        private readonly List<IFoxgloveLogSource> _deferredAdds =
            new List<IFoxgloveLogSource>();
        private readonly List<IFoxgloveLogSource> _deferredRemoves =
            new List<IFoxgloveLogSource>();
        private readonly List<DeferredTrigger> _deferredTriggers =
            new List<DeferredTrigger>();
        private static TerunTopicBus _topicBus = new TerunTopicBus();
        private static TerunTopicSinkRouter _sinkRouter =
            new TerunTopicSinkRouter();
        private readonly HashSet<string> _reportedFailures =
            new HashSet<string>(StringComparer.Ordinal);
        private readonly Queue<string> _reportedFailureOrder =
            new Queue<string>();

        private FoxgloveManager _manager;
        private bool _iterating;
        private float _managerSearchCooldown;
        private float _scanTimer;
        private float _scanInterval = ScanIntervalSeconds;

        public TerunTopicBus TopicBus => _topicBus;
        public TerunTopicSinkRouter TopicSinkRouter => _sinkRouter;
    }
}
