// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.Ssh.Server.Separation.Protocol;

// Sessions, forwarding and streams of a logged in connection. Streams and sessions are named by ids the monitor issued.

/// <summary>Opens a session.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal sealed class SshMonitorOpenSession : SshMonitorSignal
{
	public override SshMonitorMessageType Type => SshMonitorMessageType.OpenSession;
}

/// <summary>Asks for a connection to an address or a Unix socket path.</summary>
internal sealed class SshMonitorOpenConnect : SshMonitorMessage
{
	public override SshMonitorMessageType Type => SshMonitorMessageType.OpenConnect;

	public string ChannelType { get; set; } = "";

	/// <summary>Gets or sets the host name, address or socket path asked for.</summary>
	public string Host { get; set; } = "";

	public ushort Port { get; set; }

	public string OriginatorAddress { get; set; } = "";

	public ushort OriginatorPort { get; set; }

	public override void Serialize(SshMonitorWire wire)
	{
		ChannelType = wire.Name(ChannelType);
		Host = wire.Text(Host, SshMonitorMaximum.PATH);
		Port = wire.UInt16(Port);
		OriginatorAddress = wire.Text(OriginatorAddress, SshMonitorMaximum.HOST);
		OriginatorPort = wire.UInt16(OriginatorPort);
	}
}

/// <summary>Asks for a listener.</summary>
internal sealed class SshMonitorListen : SshMonitorMessage
{
	public override SshMonitorMessageType Type => SshMonitorMessageType.Listen;

	public string ProtocolName { get; set; } = "";

	public string Address { get; set; } = "";

	public ushort Port { get; set; }

	public override void Serialize(SshMonitorWire wire)
	{
		ProtocolName = wire.Name(ProtocolName);
		Address = wire.Text(Address, SshMonitorMaximum.PATH);
		Port = wire.UInt16(Port);
	}
}

/// <summary>Ends a listener.</summary>
internal sealed class SshMonitorCancelListen : SshMonitorMessage
{
	public override SshMonitorMessageType Type => SshMonitorMessageType.CancelListen;

	public string ProtocolName { get; set; } = "";

	public string Address { get; set; } = "";

	public ushort Port { get; set; }

	public override void Serialize(SshMonitorWire wire)
	{
		ProtocolName = wire.Name(ProtocolName);
		Address = wire.Text(Address, SshMonitorMaximum.PATH);
		Port = wire.UInt16(Port);
	}
}

/// <summary>A listener that is up.</summary>
internal sealed class SshMonitorListening : SshMonitorMessage
{
	public override SshMonitorMessageType Type => SshMonitorMessageType.Listening;

	public uint ListenerId { get; set; }

	public string Address { get; set; } = "";

	public ushort Port { get; set; }

	public override void Serialize(SshMonitorWire wire)
	{
		ListenerId = wire.UInt32(ListenerId);
		Address = wire.Text(Address, SshMonitorMaximum.PATH);
		Port = wire.UInt16(Port);
	}
}

/// <summary>A connection a listener accepted.</summary>
internal sealed class SshMonitorIncoming : SshMonitorMessage
{
	public override SshMonitorMessageType Type => SshMonitorMessageType.Incoming;

	public uint ListenerId { get; set; }

	public uint StreamId { get; set; }

	public string ConnectedAddress { get; set; } = "";

	public ushort ConnectedPort { get; set; }

	public string OriginatorAddress { get; set; } = "";

	public ushort OriginatorPort { get; set; }

	public override void Serialize(SshMonitorWire wire)
	{
		ListenerId = wire.UInt32(ListenerId);
		StreamId = wire.UInt32(StreamId);
		ConnectedAddress = wire.Text(ConnectedAddress, SshMonitorMaximum.PATH);
		ConnectedPort = wire.UInt16(ConnectedPort);
		OriginatorAddress = wire.Text(OriginatorAddress, SshMonitorMaximum.HOST);
		OriginatorPort = wire.UInt16(OriginatorPort);
	}
}

/// <summary>A channel request of a session, with its type-specific data as the client sent it.</summary>
internal sealed class SshMonitorSessionRequest : SshMonitorMessage
{
	public override SshMonitorMessageType Type => SshMonitorMessageType.SessionRequest;

	public uint SessionId { get; set; }

	public string RequestName { get; set; } = "";

	public bool WantReply { get; set; }

	public byte[] Data { get; set; } = [];

	public override void Serialize(SshMonitorWire wire)
	{
		SessionId = wire.UInt32(SessionId);
		RequestName = wire.Name(RequestName);
		WantReply = wire.Boolean(WantReply);
		Data = wire.Bytes(Data, SshMonitorMaximum.REQUEST_DATA);
	}
}

/// <summary>How the program of a session ended.</summary>
internal sealed class SshMonitorSessionExit : SshMonitorMessage
{
	public override SshMonitorMessageType Type => SshMonitorMessageType.SessionExit;

	public uint SessionId { get; set; }

	public bool HasExitStatus { get; set; }

	public uint ExitStatus { get; set; }

	public string SignalName { get; set; } = "";

	public bool CoreDumped { get; set; }

	public string ErrorMessage { get; set; } = "";

	public override void Serialize(SshMonitorWire wire)
	{
		SessionId = wire.UInt32(SessionId);
		HasExitStatus = wire.Boolean(HasExitStatus);
		ExitStatus = wire.UInt32(ExitStatus);
		SignalName = wire.Text(SignalName, SshMonitorMaximum.NAME);
		CoreDumped = wire.Boolean(CoreDumped);
		ErrorMessage = wire.Text(ErrorMessage, SshMonitorMaximum.TEXT);
	}
}

/// <summary>Asks for an agent endpoint for the programs of a session.</summary>
internal sealed class SshMonitorAgentForward : SshMonitorMessage
{
	public override SshMonitorMessageType Type => SshMonitorMessageType.AgentForward;

	public uint SessionId { get; set; }

	public override void Serialize(SshMonitorWire wire) => SessionId = wire.UInt32(SessionId);
}

/// <summary>Asks for an X11 display for the programs of a session.</summary>
internal sealed class SshMonitorX11Forward : SshMonitorMessage
{
	public override SshMonitorMessageType Type => SshMonitorMessageType.X11Forward;

	public uint SessionId { get; set; }

	public bool SingleConnection { get; set; }

	public string AuthenticationProtocol { get; set; } = "";

	public string Cookie { get; set; } = "";

	public uint Screen { get; set; }

	public override void Serialize(SshMonitorWire wire)
	{
		SessionId = wire.UInt32(SessionId);
		SingleConnection = wire.Boolean(SingleConnection);
		AuthenticationProtocol = wire.Name(AuthenticationProtocol);
		Cookie = wire.Name(Cookie, SshMonitorMaximum.COOKIE);
		Screen = wire.UInt32(Screen);
	}
}

/// <summary>The path of an agent socket or the name of a display.</summary>
internal sealed class SshMonitorEndpoint : SshMonitorMessage
{
	public override SshMonitorMessageType Type => SshMonitorMessageType.Endpoint;

	public string Name { get; set; } = "";

	public override void Serialize(SshMonitorWire wire) => Name = wire.Text(Name, SshMonitorMaximum.PATH);
}

/// <summary>A session or stream that is open.</summary>
internal sealed class SshMonitorOpened : SshMonitorMessage
{
	public override SshMonitorMessageType Type => SshMonitorMessageType.Opened;

	public uint Id { get; set; }

	public override void Serialize(SshMonitorWire wire) => Id = wire.UInt32(Id);
}

/// <summary>Which output of a stream data is of.</summary>
internal enum SshMonitorDataKind : byte
{
	Output = 1,
	Error = 2,
}

/// <summary>Bytes of a stream.</summary>
internal sealed class SshMonitorData : SshMonitorMessage
{
	public override SshMonitorMessageType Type => SshMonitorMessageType.Data;

	public uint StreamId { get; set; }

	public SshMonitorDataKind Kind { get; set; } = SshMonitorDataKind.Output;

	public byte[] Data { get; set; } = [];

	public override void Serialize(SshMonitorWire wire)
	{
		StreamId = wire.UInt32(StreamId);
		Kind = wire.Choice(Kind);

		// Not empty: a message always pays for itself with credit.
		Data = wire.Bytes(Data, SshMonitorMaximum.DATA, minimum: 1);
	}

	public override void Erase() => CryptographicOperations.ZeroMemory(Data);
}

/// <summary>Lets the other side send more bytes of a stream.</summary>
internal sealed class SshMonitorCredit : SshMonitorMessage
{
	public override SshMonitorMessageType Type => SshMonitorMessageType.Credit;

	public uint StreamId { get; set; }

	public uint Bytes { get; set; }

	public override void Serialize(SshMonitorWire wire)
	{
		StreamId = wire.UInt32(StreamId);
		Bytes = wire.UInt32(Bytes);
	}
}

/// <summary>What of a stream ends.</summary>
internal enum SshMonitorCloseMode : byte
{
	CompleteWrites = 1,
	Close = 2,
}

/// <summary>Ends the writes of a stream or the stream.</summary>
internal sealed class SshMonitorClose : SshMonitorMessage
{
	public override SshMonitorMessageType Type => SshMonitorMessageType.Close;

	public uint StreamId { get; set; }

	public SshMonitorCloseMode Mode { get; set; } = SshMonitorCloseMode.Close;

	public override void Serialize(SshMonitorWire wire)
	{
		StreamId = wire.UInt32(StreamId);
		Mode = wire.Choice(Mode);
	}
}
