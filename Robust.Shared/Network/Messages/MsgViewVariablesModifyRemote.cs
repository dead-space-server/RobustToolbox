using System.IO;
using Lidgren.Network;
using Robust.Shared.IoC;
using Robust.Shared.Serialization;
using Robust.Shared.ViewVariables;

#nullable disable

namespace Robust.Shared.Network.Messages
{
    public sealed class MsgViewVariablesModifyRemote : NetMessage
    {
        public override MsgGroups MsgGroup => MsgGroups.Command;

        /// <summary>
        ///     The session ID of the session to modify.
        /// </summary>
        public uint SessionId { get; set; }

        /// <summary>
        ///     Whether the value is meant to be "reinterpreted" on the server.
        /// </summary>
        /// <remarks>
        ///     Modifying a remote prototype needs that we send an object of type <see cref="ViewVariablesBlobMembers.PrototypeReferenceToken"/>.
        ///     Setting this flag to true will make the server index and use the actual prototype the <see cref="Value"/> refers to.
        /// </remarks>
        public bool ReinterpretValue { get; set; }

        /// <summary>
        ///     Same deal as <see cref="ViewVariablesSessionRelativeSelector.PropertyIndex"/>.
        /// </summary>
        public object[] PropertyIndex { get; set; }

        /// <summary>
        ///     The new value of the property.
        /// </summary>
        public object Value { get; set; }

        public override void ReadFromBuffer(NetIncomingMessage buffer, IRobustSerializer serializer)
        {
            SessionId = buffer.ReadUInt32();
            //DS-14 start
            PropertyIndex = ViewVariablesPayload.ReadBlock<object[]>(buffer, serializer);
            Value = ViewVariablesPayload.ReadBlock<object>(buffer, serializer);
            //DS-14 end
            ReinterpretValue = buffer.ReadBoolean();
        }

        public override void WriteToBuffer(NetOutgoingMessage buffer, IRobustSerializer serializer)
        {
            buffer.Write(SessionId);

            //DS-14 start
            using var stream = new MemoryStream();
            serializer.Serialize(stream, PropertyIndex);
            ViewVariablesPayload.WriteBlock(buffer, stream);

            stream.SetLength(0);
            serializer.Serialize(stream, Value);
            ViewVariablesPayload.WriteBlock(buffer, stream);
            //DS-14 end

            buffer.Write(ReinterpretValue);
        }
    }
}
