using Newtonsoft.Json;
using Terun.Foxglove.Protocol;
using Terun.Foxglove.Schemas;
namespace Terun.Foxglove.Publishing
{
    // Internal byte-array projections for direct Component MessagePack output.
    // Public JSON DTOs retain their historical Base64 string representation.
    [FoxgloveSchema("foxglove.CompressedImage")]
    internal sealed class ComponentMessagePackCompressedImageView
    {
        [JsonProperty("timestamp")] public FoxgloveTime Timestamp { get; set; }
        [JsonProperty("frame_id")] public string FrameId { get; set; }
        [JsonProperty("data")] public byte[] Data { get; set; }
        [JsonProperty("format")] public string Format { get; set; }
    }

    [FoxgloveSchema("foxglove.CompressedVideo")]
    internal sealed class ComponentMessagePackCompressedVideoView
    {
        [JsonProperty("timestamp")] public FoxgloveTime Timestamp { get; set; }
        [JsonProperty("frame_id")] public string FrameId { get; set; }
        [JsonProperty("data")] public byte[] Data { get; set; }
        [JsonProperty("format")] public string Format { get; set; }
    }
}
