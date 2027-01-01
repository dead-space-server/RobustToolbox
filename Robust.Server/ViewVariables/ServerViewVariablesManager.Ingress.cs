// Мёртвый Космос, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-fobos/master/LICENSE.TXT

//DS-14 start
using System;
using System.Collections.Generic;
using Lidgren.Network;
using Prometheus;
using Robust.Shared.IoC;
using Robust.Shared.Network;
using Robust.Shared.Network.Messages;
using Robust.Shared.Timing;
using Robust.Shared.ViewVariables;
using Robust.Shared.ViewVariables.Commands;

namespace Robust.Server.ViewVariables;

internal sealed partial class ServerViewVariablesManager : IInboundMessageGuard
{
    [Dependency] private IGameTiming _clock = default!;

    private static readonly Counter Rejections = Metrics.CreateCounter(
        "robust_vv_rejected_requests",
        "Rejected remote View Variables requests.",
        "reason");

    private readonly Dictionary<INetChannel, RequestBudget> _budgets = new(ReferenceEqualityComparer.Instance);

    private sealed class RequestBudget(TimeSpan now)
    {
        private const int RequestsPerSecond = 32;
        private const int BytesPerSecond = 2 * 1024 * 1024;
        private const int BurstSeconds = 2;
        private double _requests = RequestsPerSecond * BurstSeconds;
        private double _bytes = BytesPerSecond * BurstSeconds;
        private TimeSpan _last = now;
        public TimeSpan NextLog;
        public int Suppressed;

        public bool TryConsume(TimeSpan time, int bytes)
        {
            var elapsed = Math.Max(0, (time - _last).TotalSeconds);
            _last = time;
            _requests = Math.Min(RequestsPerSecond * BurstSeconds, _requests + elapsed * RequestsPerSecond);
            _bytes = Math.Min(BytesPerSecond * BurstSeconds, _bytes + elapsed * BytesPerSecond);
            if (_requests < 1 || _bytes < bytes)
                return false;

            _requests--;
            _bytes -= bytes;
            return true;
        }
    }

    private void InitializeRequestGuard()
    {
        if (_netManager is not NetManager net)
            return;

        net.GuardIncoming<MsgViewVariablesReqSession>(this);
        net.GuardIncoming<MsgViewVariablesReqData>(this);
        net.GuardIncoming<MsgViewVariablesModifyRemote>(this);
        net.GuardIncoming<MsgViewVariablesCloseSession>(this);
        net.GuardIncoming<MsgViewVariablesReadPathReq>(this);
        net.GuardIncoming<MsgViewVariablesWritePathReq>(this);
        net.GuardIncoming<MsgViewVariablesInvokePathReq>(this);
        net.GuardIncoming<MsgViewVariablesListPathReq>(this);
        net.Disconnect += (_, args) => _budgets.Remove(args.Channel);
    }

    bool IInboundMessageGuard.Allow(NetMessage message, NetIncomingMessage buffer)
    {
        var channel = message.MsgChannel;
        var bytes = buffer.LengthBytes - buffer.PositionInBytes;
        if (!channel.IsConnected)
            return false;

        var start = buffer.Position;
        buffer.AssertAtLeastSize(message is MsgViewVariablesReqData ? 8 : 4);
        var id = buffer.ReadUInt32();
        var sessionId = message is MsgViewVariablesReqData ? buffer.ReadUInt32() : id;
        buffer.Position = start;

        if (bytes > ViewVariablesPayload.MaxRequestBytes)
            return Reject(message, id, "size", ViewVariablesResponseCode.InvalidRequest);

        var now = _clock.RealTime;
        var sessionMessage = message is MsgViewVariablesReqData or MsgViewVariablesModifyRemote or MsgViewVariablesCloseSession;
        if (sessionMessage && (!_sessions.TryGetValue(sessionId, out var session) || session.PlayerUser != channel.UserId))
            return Reject(message, id, "session", ViewVariablesResponseCode.NoAccess);

        if (message is MsgViewVariablesCloseSession)
            return true;

        if (!GetBudget(channel, now).TryConsume(now, bytes))
            return Reject(message, id, "rate", ViewVariablesResponseCode.InvalidRequest);

        var command = message switch
        {
            MsgViewVariablesReadPathReq => ViewVariablesReadCommand.Comm,
            MsgViewVariablesWritePathReq => ViewVariablesWriteCommand.Comm,
            MsgViewVariablesInvokePathReq => ViewVariablesInvokeCommand.Comm,
            _ => "vv"
        };
        if (CheckPermissions(channel, command))
            return true;

        if (sessionMessage)
            _closeSession(sessionId, true);

        return Reject(message, id, "permission", ViewVariablesResponseCode.NoAccess);
    }

    private bool Reject(NetMessage message, uint id, string reason, ViewVariablesResponseCode code)
    {
        AuditRejection(message, reason);
        if (message is MsgViewVariablesReqSession or MsgViewVariablesReqData)
        {
            _netManager.ServerSendMessage(new MsgViewVariablesDenySession { RequestId = id, Reason = code },
                message.MsgChannel);
        }
        else if (message is MsgViewVariablesPathReq)
        {
            MsgViewVariablesPathRes response = message switch
            {
                MsgViewVariablesReadPathReq => new MsgViewVariablesReadPathRes(),
                MsgViewVariablesWritePathReq => new MsgViewVariablesWritePathRes(),
                MsgViewVariablesInvokePathReq => new MsgViewVariablesInvokePathRes(),
                MsgViewVariablesListPathReq => new MsgViewVariablesListPathRes(),
                _ => throw new InvalidOperationException()
            };
            response.RequestId = id;
            response.ResponseCode = code;
            _netManager.ServerSendMessage(response, message.MsgChannel);
        }

        return false;
    }

    void IInboundMessageGuard.InvalidPayload(NetMessage message)
        => AuditRejection(message, "payload");

    private RequestBudget GetBudget(INetChannel channel, TimeSpan now)
    {
        if (!_budgets.TryGetValue(channel, out var budget))
            _budgets.Add(channel, budget = new RequestBudget(now));
        return budget;
    }

    private void AuditRejection(NetMessage message, string reason)
    {
        Rejections.WithLabels(reason).Inc();
        var channel = message.MsgChannel;
        var now = _clock.RealTime;
        var budget = GetBudget(channel, now);

        if (now < budget.NextLog)
        {
            budget.Suppressed++;
            return;
        }

        Sawmill.Warning("VV request rejected. User {UserId}, operation {Operation}, reason {Reason}, suppressed {Count}",
            channel.UserId, message.MsgName, reason, budget.Suppressed);
        budget.NextLog = now + TimeSpan.FromSeconds(5);
        budget.Suppressed = 0;
    }
}
//DS-14 end
