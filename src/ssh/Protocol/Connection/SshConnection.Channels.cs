// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Protocol.Negotiation;
using GoldBull.Ssh.Protocol.Packets;
using GoldBull.Ssh.Protocol.Transport;

namespace GoldBull.Ssh.Protocol.Connection;

// The peer's opens, the channel numbers and what the channels may use of the connection.
// Specification: RFC 4254 sections 5.1 and 6.1; RFC 8308 section 3.3.
public sealed partial class SshConnection
{
	// What a packet holds besides the fields a caller gives, generously.
	private const int PACKET_MARGIN = 1024;
	private const int MAXIMUM_DESCRIPTION = 1024;

	private uint _nextNumber;
	private int _slots;
	private int _givenUp;
	private int _pendingOpens;
	private int _forwarding;
	private long _tasksRunning;
	private int _reservations;
	private long _reserved;

	/// <summary>Accepts an open of the peer. Takes the lock.</summary>
	internal SshChannel Accept(SshChannelOpenRequest request, SshChannelOptions options)
	{
		uint maximumReceived = PacketSize(options);

		lock (Gate)
		{
			ThrowIfEnded();

			if (request.IsAnswered)
			{
				throw new InvalidOperationException("The channel open was already answered.");
			}

			// Before the open is taken as answered, so that the throw of the handler refuses it.
			ThrowIfForwardingFull(options);
			request.IsAnswered = true;
			_pendingOpens--;
			SshChannel channel = CreateChannel(request.ChannelType, options, maximumReceived);
			request.Channel = channel;
			channel.Confirm(request.Sender, request.Window, request.MaximumPacket, request.Data.Span);
			Reply(
				SshMessageNumbers.CHANNEL_OPEN_CONFIRMATION,
				SshConnectionMessages.Confirmation(request.Sender, channel.Number, channel.WindowSize, maximumReceived, options.Data.Span));

			return channel;
		}
	}

	/// <summary>Frees the place and the budget of a closed channel. The caller holds the lock.</summary>
	internal void Release(SshChannel channel)
	{
		_slots--;
		_reservations--;
		_reserved -= channel.Reservation;

		if (channel.IsForwarding)
		{
			_forwarding--;
		}
	}

	// Forwarded connections come from whoever reaches a listener, so they do not get every place. The caller holds the lock.
	private void ThrowIfForwardingFull(SshChannelOptions options)
	{
		if (!options.IsForwarding || _forwarding < _maximumForwarding)
		{
			return;
		}

		Refused(nameof(SshLimits.MaximumForwardingChannels));

		throw new SshChannelOpenException($"The connection has no room for another forwarded channel. Limit reached: {nameof(SshLimits.MaximumForwardingChannels)}.")
		{
			FailureReason = SshChannelOpenFailureReason.ResourceShortage,
		};
	}

	// RFC 4254 section 5.1 has no way to withdraw an open. Its number waits for the answer; its place and budget are given
	// back at once, for as many opens as there are places, so that a silent peer leaves a bounded amount behind. Without
	// flow control the peer may still confirm the one channel there is to be, so the place stays.
	/// <summary>Frees the place and the budget of an open this side no longer waits for. The caller holds the lock.</summary>
	internal bool TryGiveUpPlace(SshChannel channel)
	{
		if (_givenUp >= _maximumChannels || _transport.IsFlowControlDisabled)
		{
			return false;
		}

		_givenUp++;
		Release(channel);

		return true;
	}

	/// <summary>Counts that the peer has answered a given-up open. The caller holds the lock.</summary>
	internal void ForgetGivenUp() => _givenUp--;

	/// <summary>Refuses a field that no packet of the connection could carry.</summary>
	internal void CheckDataSize(int length, string parameter)
	{
		if (length > _transport.MaximumPacketLength - PACKET_MARGIN)
		{
			throw new ArgumentException("The data is larger than a packet can carry.", parameter);
		}
	}

	// RFC 4254 section 5.2: a packet of the size asked for fits one the transport accepts.
	private uint PacketSize(SshChannelOptions options)
	{
		uint size = options.MaximumPacketSize ?? _defaultPacketSize;
		ArgumentOutOfRangeException.ThrowIfZero(size, nameof(options));
		CheckDataSize(options.Data.Length, nameof(options));

		return (uint)Math.Min(size, _transport.MaximumPacketLength - PACKET_MARGIN);
	}

	// The caller holds the lock and has counted the slot. Every channel that can still be opened keeps a share of the
	// budget, so that no channel is left without window by the ones before it.
	private SshChannel CreateChannel(string channelType, SshChannelOptions options, uint maximumReceived)
	{
		long share = Math.Min(maximumReceived, _bufferBudget / _maximumChannels);
		long available = _bufferBudget - _reserved - ((_maximumChannels - _reservations - 1) * share);
		uint window = (uint)Math.Clamp(available, 0, options.WindowSize ?? _defaultWindowSize);
		long reservation = Math.Max(window, share);

		while (_channels.ContainsKey(_nextNumber))
		{
			_nextNumber++;
		}

		// A session under another name follows the rules of a session from here on.
		string type = options.IsSession ? SshChannelTypes.SESSION : channelType;
		SshChannel channel = new(this, type, _nextNumber++, window, maximumReceived, reservation, [.. options.RequestHandlers ?? []])
		{
			IsForwarding = options.IsForwarding,
		};

		if (options.IsProgramRunning)
		{
			channel.ProgramRuns();
		}

		if (channel.IsForwarding)
		{
			_forwarding++;
		}

		_channels.Add(channel.Number, channel);
		Active(channel);
		_reservations++;
		_reserved += reservation;

		return channel;
	}

	// The caller holds the lock.
	private void ReceiveOpen(ref SshDataReader reader, ReadOnlySpan<byte> body)
	{
		ReadOnlySpan<byte> type = reader.ReadString();
		uint sender = reader.ReadUInt32();
		uint window = reader.ReadUInt32();
		uint maximumPacket = reader.ReadUInt32();
		byte[] data = body[^reader.Remaining..].ToArray();
		string name = NameOf(type);
		LatchFlowControl();
		ISshChannelHandler? handler = null;
		SshChannelOpenFailureReason? refusal =

			// Section 6.1: a client takes no session from a server.
			!IsServer && name == SshChannelTypes.SESSION ? SshChannelOpenFailureReason.AdministrativelyProhibited
			: !_handlers.TryGetValue(name, out handler) ? SshChannelOpenFailureReason.UnknownChannelType
			: maximumPacket == 0 ? SshChannelOpenFailureReason.AdministrativelyProhibited
			: null;

		if (refusal is null && FullAt() is string limit)
		{
			Refused(limit);
			refusal = SshChannelOpenFailureReason.ResourceShortage;
		}

		if (refusal is SshChannelOpenFailureReason reason)
		{
			ReplyRefused(name, sender, reason, null);

			return;
		}

		_slots++;
		_pendingOpens++;
		// The handler may take its time to decide.
		Active(null);
		TaskStarted();
		SshChannelOpenRequest request = new(this, name, data, sender, window, maximumPacket);
		_ = Task.Run(() => ServeAsync(handler!, request));
	}

	/// <summary>Gets a value indicating whether more work of the application can be started. The caller holds the lock.</summary>
	internal bool HasRoomForTask => _tasksRunning < _maximumTasks;

	/// <summary>Counts work of the application that started. The caller holds the lock.</summary>
	internal void TaskStarted() => _tasksRunning++;

	/// <summary>Counts work of the application that ended. The caller holds the lock.</summary>
	internal void TaskEnded() => _tasksRunning--;

	// RFC 8308 section 3.3: without flow control there is one channel at a time. The caller holds the lock.
	private bool HasRoom() => _slots < _maximumChannels && (_slots == 0 || !_transport.IsFlowControlDisabled);

	// What stands in the way of one more channel of the peer, or null when nothing does. The caller holds the lock.
	private string? FullAt() =>
		!HasRoom() ? ChannelBound()
		// Gaps CON-G5, OPS-G10.
		: _pendingOpens >= _maximumPendingOpens ? nameof(SshLimits.MaximumPendingChannelOpens)
		: !HasRoomForTask ? nameof(SshLimits.MaximumChannels)
		: null;

	// Which of the two keeps a further channel out, once HasRoom says one does. The caller holds the lock.
	private string ChannelBound() => _slots >= _maximumChannels ? nameof(SshLimits.MaximumChannels) : SshExtensionInfo.NO_FLOW_CONTROL;

	private void ReplyRefused(string channelType, uint sender, SshChannelOpenFailureReason reason, string? description)
	{
		SshConnectionTelemetry.CountRefused(IsServer, channelType, reason);

		if (string.IsNullOrEmpty(description))
		{
			description = "The channel was not accepted.";
		}
		else if (description.Length > MAXIMUM_DESCRIPTION)
		{
			description = description[..MAXIMUM_DESCRIPTION];
		}

		Reply(SshMessageNumbers.CHANNEL_OPEN_FAILURE, SshConnectionMessages.OpenFailure(sender, reason, description));
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A handler's failure refuses or closes its channel and never ends the connection.")]
	private async Task ServeAsync(ISshChannelHandler handler, SshChannelOpenRequest request)
	{
		SshChannelOpenException? refusal = null;

		try
		{
			await handler.HandleAsync(request, _closing).ConfigureAwait(false);
		}
		catch (Exception exception)
		{
			// Only a refusal carries something for the peer; of any other failure it learns nothing.
			refusal = exception as SshChannelOpenException;
		}

		lock (Gate)
		{
			TaskEnded();

			if (request.Channel is SshChannel channel)
			{
				channel.CloseForHandler();
			}
			else
			{
				request.IsAnswered = true;
				_pendingOpens--;
				_slots--;

				if (_end is null)
				{
					ReplyRefused(request.ChannelType, request.Sender, refusal?.FailureReason ?? SshChannelOpenFailureReason.AdministrativelyProhibited, refusal?.Description);
				}
			}
		}
	}
}
