// Copyright (c) 2026 Jianbin Liu and Unity2Foxglove contributors.
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Terun.Foxglove.Unity;

namespace Unity2Foxglove.Tests.EditMode.RuntimeContracts
{
    public sealed class PublisherPipelineOwnershipTests
    {
        private const BindingFlags Declared = BindingFlags.Instance | BindingFlags.Static
            | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        private const string PublishingNamespace = "Terun.Foxglove.Publishing";
        private const string UnityNamespace = "Terun.Foxglove.Unity";

        [Test]
        public void CameraOwnsPipelinesAndDelegatesCodecAndCaptureState()
        {
            var camera = typeof(FoxgloveCameraPublisher);
            RequirePublisherField(camera, "_videoPublishPipeline", PublishingNamespace + ".CameraVideoPublishPipeline");
            RequirePublisherField(camera, "_jpegPublishPipeline", PublishingNamespace + ".CameraJpegPublishPipeline");
            RequirePublisherField(camera, "_outputModeRuntimeLock", PublishingNamespace + ".CameraOutputModeRuntimeLock");
            RequirePublisherField(camera, "_diagnostics", PublishingNamespace + ".CameraPublishDiagnostics");
            RequirePublisherField(camera, "_backpressureGate", PublishingNamespace + ".CameraBackpressureGate");
            RequirePublisherField(camera, "_captureResources", UnityNamespace + ".CameraCaptureResources");

            foreach (var pipeline in new[] { "Video", "Jpeg" })
            {
                var factory = camera.GetMethod("Ensure" + pipeline + "PublishPipeline", Declared, null, Type.EmptyTypes, null);
                Assert.That(factory, Is.Not.Null, pipeline);
                Assert.That(factory.IsPrivate && !factory.IsStatic, Is.True, pipeline);
                Assert.That(factory.ReturnType.FullName, Is.EqualTo(PublishingNamespace + ".Camera" + pipeline + "PublishPipeline"));
            }

            RejectPublisherMembers(camera,
                "CreateH264Options", "CreateH265Options", "CreateOpenH264Options", "CreateMediaFoundationH264Options",
                "CreateVideoSidecarConfig", "ResolveEncoderFrameRate", "ValidateCapturedVideoFrame",
                "_videoSidecar", "_videoSidecarMode", "_videoSidecarWidth", "_videoSidecarHeight",
                "_runtimeOutputMode", "_warnedRuntimeOutputModeSwitch",
                "JpegEncodeRequest", "JpegEncodeResult", "EncodeJpegRequest", "_jpegEncodeQueue",
                "_completedJpegQueue", "_jpegWorker", "EncodeJpegWorkerLoop",
                "_lastRenderMs", "_videoSubmitFailureCount", "LogCameraDiagnosticsIfNeeded", "LogVideoDiagnosticsIfNeeded",
                "_lastDropCount", "_cooldownUntilSec", "_backpressureSkipLogCount",
                "_backpressureBaselineInitialized", "LogBackpressureSkip", "_readbackTimingGate", "_readbackRequestTicks",
                "_sourceCam", "_captureCam", "_captureRT", "_texture2D");
        }

        [Test]
        public void PointCloudOwnsTypedPipelinesAndDelegatesWorkerAndQueueState()
        {
            var publisher = typeof(FoxglovePointCloudPublisher);
            RequirePublisherField(publisher, "_diagnostics", PublishingNamespace + ".PointCloudPublishDiagnostics");
            RequirePublisherField(publisher, "_transformPointCloudSource", UnityNamespace + ".TransformPointCloudSource");
            RequirePublisherField(publisher, "_publishState", PublishingNamespace + ".PointCloudPublishState");
            RequirePublisherField(publisher, "_pendingFrameSlot", PublishingNamespace + ".PointCloudPendingFrameSlot");

            foreach (var codec in new[] { "Draco", "PackedPointCloud" })
            {
                var name = codec == "Draco" ? "_dracoEncodePipeline" : "_packedPointCloudPipeline";
                var field = publisher.GetField(name, Declared);
                Assert.That(field, Is.Not.Null, name);
                Assert.That(field.IsStatic, Is.False, name);
                var type = field.FieldType;
                Assert.That(type.GetGenericTypeDefinition().FullName,
                    Is.EqualTo(PublishingNamespace + ".PointCloudEncodePipeline`2"), name);
                var payload = PublishingNamespace + "." + (codec == "Draco" ? "DracoEncode" : codec);
                Assert.That(type.GetGenericArguments().Select(t => t.FullName),
                    Is.EqualTo(new[] { payload + "Request", payload + "Result" }), name);
            }

            RejectPublisherMembers(publisher,
                "DracoEncodeRequest", "DracoEncodeResult", "PackedPointCloudRequest", "PackedPointCloudResult",
                "EncodeDracoRequest", "EncodePackedPointCloudRequest", "BuildPackedPointCloudPayload",
                "RunDracoEncodeWorker", "RunPackedPointCloudWorker", "_dracoEncodeWorker", "_packedPointCloudWorker",
                "_diagnosticFrames", "_diagnosticDrops", "RecordPointCloudPrepared", "LogPointCloudDiagnosticsIfReady",
                "CreateFrameFromTransforms", "AddPoint", "RosRollPitchYawDegreesToQuaternion",
                "_hasPreparedPublishDemand", "_hasSourceDrivenFrames", "_pendingFrame", "_pendingFrameGate", "_warnedPendingDrop");
        }

        private static void RequirePublisherField(Type owner, string name, string expectedFullName)
        {
            var field = owner.GetField(name, Declared);
            Assert.That(field, Is.Not.Null, name);
            Assert.That(field.IsStatic, Is.False, name);
            Assert.That(field.FieldType.FullName, Is.EqualTo(expectedFullName), name);
        }

        private static void RejectPublisherMembers(Type owner, params string[] names)
        {
            foreach (var name in names)
                Assert.That(owner.GetMember(name, Declared), Is.Empty, owner.Name + "." + name);
        }
    }
}
