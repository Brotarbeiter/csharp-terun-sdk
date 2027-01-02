#if UNITY_5_3_OR_NEWER
using System.Linq;
using Terun.Core;
using Terun.Foxglove.Publishing;
using Terun.Foxglove.Publishing.MessagePack;
using Terun.Foxglove.Schemas;
using Terun.Foxglove.Schemas.PointCloud;
namespace Terun.Foxglove.Unity
{
    public partial class FoxglovePointCloudPublisher
    {
        private bool TryPublishComponentMessagePackDraco(
            global::Foxglove.CompressedPointCloud message,
            ulong unixNs)
        {
            if (message == null || message.Data == null || message.Data.Length == 0)
                return false;

            var view = new ComponentMessagePackCompressedPointCloudView
            {
                Timestamp = FoxgloveTimeUtil.ToFoxgloveTime(unixNs),
                FrameId = message.FrameId ?? string.Empty,
                Pose = new FoxglovePose
                {
                    Position = new FoxgloveVector3(),
                    Orientation = new FoxgloveQuaternion { W = 1d }
                },
                Data = message.Data.ToByteArray(),
                Format = message.Format ?? string.Empty
            };
            if (!ComponentMessagePackCodecRegistry.TryGet(
                    typeof(ComponentMessagePackCompressedPointCloudView),
                    out var entry)
                || !entry.IsAvailable)
            {
                return false;
            }

            PublishMsgPack(entry.Serialize(view), unixNs);
            return true;
        }

        private bool TryPublishComponentMessagePackRaw(PointCloudFrame frame, ulong unixNs, PointCloudPackedDataBuilder.PointCloudLayout layout)
        {
            if (EffectiveEncoding != PublisherEffectiveEncoding.MsgPack) return false;
            var packed = layout == null ? PointCloudPackedDataBuilder.Build(frame) : PointCloudPackedDataBuilder.Build(frame, layout);
            var view = new ComponentMessagePackPointCloudView
            {
                Timestamp = Terun.Foxglove.Schemas.FoxgloveTimeUtil.ToFoxgloveTime(unixNs),
                FrameId = frame.FrameId ?? string.Empty,
                Pose = new FoxglovePose { Position = new FoxgloveVector3(), Orientation = new FoxgloveQuaternion { W = 1d } },
                PointStride = packed.PointStride,
                Data = packed.Data
            };
            foreach (var field in packed.Fields)
                view.Fields.Add(new PackedElementFieldMessage { Name = field.Name, Offset = field.Offset, Type = (int)field.Type });
            if (!ComponentMessagePackCodecRegistry.TryGet(typeof(ComponentMessagePackPointCloudView), out var entry) || !entry.IsAvailable) return false;
            PublishMsgPack(entry.Serialize(view), unixNs);
            return true;
        }
    }
}
#endif
