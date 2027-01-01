using System;
using System.IO;
using System.Text; //DS-14
using Lidgren.Network;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Network;
using Robust.Shared.Serialization;
using Robust.Shared.Utility;

namespace Robust.Shared.ViewVariables;

//DS-14 start
internal static class ViewVariablesPayload
{
    internal const int MaxFieldBytes = 512 * 1024;
    internal const int MaxRequestBytes = 2 * MaxFieldBytes + 64;

    private static void CheckSize(long bytes)
    {
        if (bytes < 0 || bytes > MaxFieldBytes)
            throw new InvalidDataException($"Invalid View Variables field size ({bytes} bytes).");
    }

    public static T ReadBlock<T>(NetIncomingMessage buffer, IRobustSerializer serializer)
    {
        var size = buffer.ReadInt32();
        CheckSize(size);
        buffer.AssertAtLeastSize(size);
        using var stream = RobustMemoryManager.GetMemoryStream(size);
        buffer.ReadAlignedMemory(stream, size);
        if (serializer is not RobustSerializer reader)
            throw new InvalidOperationException("The VV reader requires bounded deserialization.");

        return (T) reader.DeserializeViewVariables(stream);
    }

    public static void WriteBlock(NetOutgoingMessage buffer, MemoryStream source)
    {
        CheckSize(source.Length);
        buffer.Write((int) source.Length);
        buffer.Write(source.AsSpan());
    }

    public static string ReadText(NetIncomingMessage buffer)
    {
        var start = buffer.Position;
        if (!buffer.ReadVariableUInt32(out var bytes))
            throw new InvalidDataException("Missing View Variables text length.");

        CheckSize(bytes);
        buffer.AssertAtLeastSize(bytes);
        buffer.Position = start;
        return buffer.ReadString();
    }

    public static void WriteText(NetOutgoingMessage buffer, string? value)
    {
        CheckSize(value == null ? 0 : Encoding.UTF8.GetByteCount(value));
        buffer.Write(value);
    }
}
//DS-14 end

internal abstract class MsgViewVariablesPath : NetMessage
{
    public override MsgGroups MsgGroup => MsgGroups.Command;

    public uint RequestId { get; set; } = 0;
    public string Path { get; set; } = string.Empty;

    public override void ReadFromBuffer(NetIncomingMessage buffer, IRobustSerializer serializer)
    {
        RequestId = buffer.ReadUInt32();
        Path = ViewVariablesPayload.ReadText(buffer); //DS-14
    }

    public override void WriteToBuffer(NetOutgoingMessage buffer , IRobustSerializer serializer)
    {
        buffer.Write(RequestId);
        ViewVariablesPayload.WriteText(buffer, Path); //DS-14
    }
}

internal abstract class MsgViewVariablesPathReq : MsgViewVariablesPath
{
    public Guid Session { get; set; } = Guid.Empty;

    public override void ReadFromBuffer(NetIncomingMessage buffer, IRobustSerializer serializer)
    {
        base.ReadFromBuffer(buffer, serializer);
        Session = buffer.ReadGuid();
    }

    public override void WriteToBuffer(NetOutgoingMessage buffer, IRobustSerializer serializer)
    {
        base.WriteToBuffer(buffer, serializer);
        buffer.Write(Session);
    }
}

internal abstract class MsgViewVariablesPathReqVal : MsgViewVariablesPathReq
{
    public string? Value { get; set; } = null;

    public override void ReadFromBuffer(NetIncomingMessage buffer, IRobustSerializer serializer)
    {
        base.ReadFromBuffer(buffer, serializer);
        Value = ViewVariablesPayload.ReadText(buffer); //DS-14
    }

    public override void WriteToBuffer(NetOutgoingMessage buffer, IRobustSerializer serializer)
    {
        base.WriteToBuffer(buffer, serializer);
        ViewVariablesPayload.WriteText(buffer, Value); //DS-14
    }
}

internal abstract class MsgViewVariablesPathRes : MsgViewVariablesPath
{
    public string[] Response { get; set; } = Array.Empty<string>();
    public ViewVariablesResponseCode ResponseCode { get; set; } = ViewVariablesResponseCode.Ok;

    internal MsgViewVariablesPathRes()
    {
    }

    internal MsgViewVariablesPathRes(MsgViewVariablesPathReq req)
    {
        Path = req.Path;
        RequestId = req.RequestId;
    }

    public override void ReadFromBuffer(NetIncomingMessage buffer, IRobustSerializer serializer)
    {
        base.ReadFromBuffer(buffer, serializer);
        ResponseCode = (ViewVariablesResponseCode) buffer.ReadUInt16();
        var length = buffer.ReadInt32();

        //DS-14 start
        var maxItems = this is MsgViewVariablesListPathRes ? ViewVariablesManager.MaxListPathResponseLength : 1;
        if ((uint) length > maxItems)
            throw new InvalidDataException("Invalid VV response count.");
        //DS-14 end
        buffer.AssertAtLeastSize(length * NetMessageExt.MinSizeOfString);
        Response = new string[length];

        for (var i = 0; i < length; i++)
        {
            Response[i] = ViewVariablesPayload.ReadText(buffer); //DS-14
        }
    }

    public override void WriteToBuffer(NetOutgoingMessage buffer, IRobustSerializer serializer)
    {
        base.WriteToBuffer(buffer, serializer);
        buffer.Write((ushort)ResponseCode);
        buffer.Write(Response.Length);

        foreach (var value in Response)
        {
            ViewVariablesPayload.WriteText(buffer, value); //DS-14
        }
    }
}

internal sealed class MsgViewVariablesReadPathReq : MsgViewVariablesPathReq
{
}

internal sealed class MsgViewVariablesReadPathRes : MsgViewVariablesPathRes
{
    public MsgViewVariablesReadPathRes()
    {
    }

    public MsgViewVariablesReadPathRes(MsgViewVariablesReadPathReq req) : base(req)
    {
    }
}

internal sealed class MsgViewVariablesWritePathReq : MsgViewVariablesPathReqVal
{
}

internal sealed class MsgViewVariablesWritePathRes : MsgViewVariablesPathRes
{
    public MsgViewVariablesWritePathRes()
    {
    }

    public MsgViewVariablesWritePathRes(MsgViewVariablesWritePathReq req) : base(req)
    {
    }
}

internal sealed class MsgViewVariablesInvokePathReq : MsgViewVariablesPathReqVal
{
}

internal sealed class MsgViewVariablesInvokePathRes : MsgViewVariablesPathRes
{
    public MsgViewVariablesInvokePathRes()
    {
    }

    public MsgViewVariablesInvokePathRes(MsgViewVariablesInvokePathReq req) : base(req)
    {
    }
}

internal sealed class MsgViewVariablesListPathReq : MsgViewVariablesPathReq
{
    public VVListPathOptions Options { get; set; }

    public override void ReadFromBuffer(NetIncomingMessage buffer, IRobustSerializer serializer)
    {
        base.ReadFromBuffer(buffer, serializer);
        Options = ViewVariablesPayload.ReadBlock<VVListPathOptions>(buffer, serializer); //DS-14
    }

    public override void WriteToBuffer(NetOutgoingMessage buffer, IRobustSerializer serializer)
    {
        base.WriteToBuffer(buffer, serializer);
        using var stream = new MemoryStream(); //DS-14
        serializer.Serialize(stream, Options);
        ViewVariablesPayload.WriteBlock(buffer, stream); //DS-14
    }
}

internal sealed class MsgViewVariablesListPathRes : MsgViewVariablesPathRes
{
    public MsgViewVariablesListPathRes()
    {
    }

    public MsgViewVariablesListPathRes(MsgViewVariablesListPathReq req) : base(req)
    {
    }
}
