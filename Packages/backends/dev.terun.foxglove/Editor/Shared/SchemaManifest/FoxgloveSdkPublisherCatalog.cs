// Copyright (c) 2026 Jianbin Liu and Unity2Foxglove contributors.
// SPDX-License-Identifier: Apache-2.0
//
// Module: Editor/Shared/SchemaManifest
// Purpose: Explicit SDK-owned publisher coverage catalog for schema evidence.

using System;
using System.Collections.Generic;
using Terun.Foxglove.Publishing;

namespace Terun.Foxglove.Editor
{
    /// <summary>
    /// Editor-facing registry metadata for SDK-owned publishers and their
    /// transport-neutral serialization capabilities.
    /// </summary>
    public static class FoxgloveSdkPublisherCatalog
    {
        private static readonly Unity2FoxgloveSdkTypedPublisherEntry[]
            EntriesArray =
            {
                Concrete(
                    "Terun.Foxglove.Unity.FoxgloveTransformPublisher",
                    "dedicatedPublisher",
                    "/tf",
                    "foxglove.FrameTransform",
                    supportsJson: true,
                    supportsProtobuf: true,
                    "Transform publisher for frame transforms."),
                Concrete(
                    "Terun.Foxglove.Unity.FoxgloveSceneCubePublisher",
                    "dedicatedPublisher",
                    "/scene",
                    "foxglove.SceneUpdate",
                    supportsJson: true,
                    supportsProtobuf: true,
                    "Scene cube smoke publisher for 3D visualization."),
                Concrete(
                    "Terun.Foxglove.Unity.FoxgloveCameraCalibrationPublisher",
                    "dedicatedPublisher",
                    "/unity/camera/calibration",
                    "foxglove.CameraCalibration",
                    supportsJson: true,
                    supportsProtobuf: true,
                    "Camera calibration publisher for Unity Camera intrinsics.",
                    messagePackSupportMode: "unsupported"),
                Concrete(
                    "Terun.Foxglove.Unity.FoxgloveLaserScanPublisher",
                    "dedicatedPublisher",
                    "/unity/laser_scan",
                    "foxglove.LaserScan",
                    supportsJson: true,
                    supportsProtobuf: true,
                    "Laser scan publisher.",
                    messagePackSupportMode: "unsupported"),
                Concrete(
                    "Terun.Foxglove.Unity.FoxglovePointCloudPublisher",
                    "dedicatedPublisher",
                    PointCloudOutputModeDefaults.RawTopic,
                    PointCloudOutputModeDefaults.RawSchema,
                    supportsJson: true,
                    supportsProtobuf: true,
                    "Raw point-cloud profile."),
                Concrete(
                    "Terun.Foxglove.Unity.FoxglovePointCloudPublisher",
                    "dedicatedPublisher",
                    PointCloudOutputModeDefaults.DracoTopic,
                    PointCloudOutputModeDefaults.DracoSchema,
                    supportsJson: false,
                    supportsProtobuf: true,
                    "Draco compressed point-cloud profile."),
                Concrete(
                    "Terun.Foxglove.Unity.FoxgloveCameraPublisher",
                    "dedicatedPublisher",
                    CameraOutputModeDefaults.JpegTopic,
                    CameraOutputModeDefaults.JpegSchema,
                    supportsJson: true,
                    supportsProtobuf: true,
                    "JPEG camera profile."),
                Concrete(
                    "Terun.Foxglove.Unity.FoxgloveCameraPublisher",
                    "dedicatedPublisher",
                    CameraOutputModeDefaults.H264Topic,
                    CameraOutputModeDefaults.H264Schema,
                    supportsJson: false,
                    supportsProtobuf: true,
                    "Compressed video camera profile."),
                Concrete(
                    "Terun.Foxglove.Unity.FoxgloveCompressedVideoCameraPublisher",
                    "dedicatedPublisher",
                    "/unity/camera/video",
                    "foxglove.CompressedVideo",
                    supportsJson: false,
                    supportsProtobuf: true,
                    "Legacy standalone compressed video publisher.",
                    messagePackSupportMode: "unsupported"),
                Concrete(
                    "Terun.Foxglove.Unity.FoxgloveCompressedPointCloudPublisher",
                    "dedicatedPublisher",
                    PointCloudOutputModeDefaults.DracoTopic,
                    PointCloudOutputModeDefaults.DracoSchema,
                    supportsJson: false,
                    supportsProtobuf: true,
                    "Legacy standalone Draco point-cloud publisher."),
                Template(
                    "Terun.Foxglove.Unity.FoxglovePublisher<TMessage>",
                    "jsonTyped",
                    supportsJson: true,
                    supportsProtobuf: false,
                    "Generic JSON publisher template; its concrete schema is supplied by TMessage.",
                    messagePackSupportMode: "generatedCodec"),
                Template(
                    "Terun.Foxglove.Unity.ProtobufPublisher<T>",
                    "protobufTyped",
                    supportsJson: false,
                    supportsProtobuf: true,
                    "Generic protobuf publisher template; its concrete schema is supplied by T.")
            };

        public static IReadOnlyList<Unity2FoxgloveSdkTypedPublisherEntry>
            Entries { get; } = Array.AsReadOnly(EntriesArray);

        private static Unity2FoxgloveSdkTypedPublisherEntry Concrete(
            string publisherTypeFullName,
            string publisherFamily,
            string defaultTopic,
            string foxgloveSchemaName,
            bool supportsJson,
            bool supportsProtobuf,
            string productNote,
            string messagePackSupportMode = "always")
            => new Unity2FoxgloveSdkTypedPublisherEntry(
                publisherTypeFullName,
                "concretePublisher",
                publisherFamily,
                defaultTopic,
                foxgloveSchemaName,
                supportsJson,
                supportsProtobuf,
                supportsMsgPack: messagePackSupportMode == "always",
                isTemplate: false,
                productNote,
                messagePackSupportMode);

        private static Unity2FoxgloveSdkTypedPublisherEntry Template(
            string publisherTypeFullName,
            string publisherFamily,
            bool supportsJson,
            bool supportsProtobuf,
            string productNote,
            string messagePackSupportMode = "unsupported")
            => new Unity2FoxgloveSdkTypedPublisherEntry(
                publisherTypeFullName,
                "genericTemplate",
                publisherFamily,
                "",
                "",
                supportsJson,
                supportsProtobuf,
                supportsMsgPack: messagePackSupportMode == "always" || messagePackSupportMode == "generatedCodec",
                isTemplate: true,
                productNote,
                messagePackSupportMode);
    }
}
