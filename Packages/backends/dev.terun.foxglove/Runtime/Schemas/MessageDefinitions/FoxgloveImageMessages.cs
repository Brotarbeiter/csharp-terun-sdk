// Copyright (c) 2026 Jianbin Liu and Unity2Foxglove contributors.
// SPDX-License-Identifier: Apache-2.0
//
// Module: Runtime/Schemas/MessageDefinitions
// Purpose: foxglove.CompressedImage DTO for camera frame publishing.

using Newtonsoft.Json;

namespace Terun.Foxglove.Schemas
{
    /// <summary>foxglove.CompressedImage message.</summary>
    [Terun.Foxglove.Protocol.FoxgloveSchema("foxglove.CompressedImage")]
    [Terun.Foxglove.Publishing.MessagePack.ComponentMessagePackIgnore]
    public class CompressedImageMessage
    {
        /// <summary>Timestamp of the image.</summary>
        [JsonProperty("timestamp")] public FoxgloveTime Timestamp { get; set; }
        /// <summary>Frame of reference for the image.</summary>
        [JsonProperty("frame_id")] public string FrameId { get; set; }
        /// <summary>Base64-encoded compressed image data. Use Convert.ToBase64String(bytes) before assigning.</summary>
        [JsonProperty("data")] public string Data { get; set; }
        /// <summary>Image format: "jpeg", "png", "webp", or "avif".</summary>
        [JsonProperty("format")] public string Format { get; set; }
    }
}
