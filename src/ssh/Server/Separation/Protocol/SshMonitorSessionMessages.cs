// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.Ssh.Server.Separation.Protocol;

// Session resume, the publickey subsystem, the proof of host keys, events and the end of the connection.

/// <summary>Asks for the secret of a new resumable session.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal sealed class SshMonitorResumableOpen : SshMonitorMessage
{
	public override SshMonitorMessageType Type => SshMonitorMessageType.ResumableOpen;

	public uint ReplaySize { get; set; }

	public override void Serialize(SshMonitorWire wire) => ReplaySize = wire.UInt32(ReplaySize);
}

/// <summary>A session that can be held.</summary>
internal sealed class SshMonitorResumable : SshMonitorMessage
{
	public override SshMonitorMessageType Type => SshMonitorMessageType.Resumable;

	/// <summary>Gets or sets the stream the monitor issued for the session.</summary>
	public uint SessionId { get; set; }

	/// <summary>Gets or sets the secret; empty when the session cannot be resumed.</summary>
	public byte[] Secret { get; set; } = [];

	public override void Serialize(SshMonitorWire wire)
	{
		SessionId = wire.UInt32(SessionId);
		Secret = wire.Bytes(Secret, SshMonitorMaximum.SECRET);
	}

	public override void Erase() => CryptographicOperations.ZeroMemory(Secret);
}

/// <summary>Attaches a held session of the same user.</summary>
internal sealed class SshMonitorAttach : SshMonitorMessage
{
	public override SshMonitorMessageType Type => SshMonitorMessageType.Attach;

	public byte[][] Secrets { get; set; } = [];

	public byte[] NextSecret { get; set; } = new byte[SshMonitorMaximum.SECRET];

	/// <summary>Gets or sets how many bytes the client says it has read.</summary>
	public ulong ClientRead { get; set; }

	public override void Serialize(SshMonitorWire wire)
	{
		Secrets = wire.Blobs(Secrets, SshMonitorMaximum.CANDIDATES, SshMonitorMaximum.SECRET, SshMonitorMaximum.SECRET);
		NextSecret = wire.Bytes(NextSecret, SshMonitorMaximum.SECRET, SshMonitorMaximum.SECRET);
		ClientRead = wire.UInt64(ClientRead);

		if (Secrets.Length == 0)
		{
			throw SshMonitorWire.Malformed("An attach offers no secret.");
		}
	}

	public override void Erase()
	{
		foreach (byte[]? secret in Secrets)
		{
			CryptographicOperations.ZeroMemory(secret);
		}

		CryptographicOperations.ZeroMemory(NextSecret);
	}
}

/// <summary>The session that was attached.</summary>
internal sealed class SshMonitorAttached : SshMonitorMessage
{
	public override SshMonitorMessageType Type => SshMonitorMessageType.Attached;

	public uint SessionId { get; set; }

	/// <summary>Gets or sets how many bytes of the client the monitor took.</summary>
	public ulong Accepted { get; set; }

	/// <summary>Gets or sets the replay size of the session, which is the window of its channel.</summary>
	public uint ReplaySize { get; set; }

	public override void Serialize(SshMonitorWire wire)
	{
		SessionId = wire.UInt32(SessionId);
		Accepted = wire.UInt64(Accepted);
		ReplaySize = wire.UInt32(ReplaySize);
	}
}

/// <summary>The transport is lost; held sessions stay.</summary>
internal sealed class SshMonitorTransportLost : SshMonitorSignal
{
	public override SshMonitorMessageType Type => SshMonitorMessageType.TransportLost;
}

/// <summary>An option of a key.</summary>
internal sealed class SshMonitorKeyOption : SshMonitorPart
{
	public string Name { get; set; } = "";

	public byte[] Value { get; set; } = [];

	public bool Critical { get; set; }

	public override void Serialize(SshMonitorWire wire)
	{
		Name = wire.Text(Name, SshMonitorMaximum.HOST);
		Value = wire.Bytes(Value, SshMonitorMaximum.OPTION_VALUE);
		Critical = wire.Boolean(Critical);
	}
}

/// <summary>Asks for the keys of the account; each comes as a <see cref="SshMonitorKeyEntry"/>, then a reply ends them.</summary>
internal sealed class SshMonitorKeyList : SshMonitorSignal
{
	public override SshMonitorMessageType Type => SshMonitorMessageType.KeyList;
}

/// <summary>One key of the account.</summary>
internal sealed class SshMonitorKeyEntry : SshMonitorMessage
{
	public override SshMonitorMessageType Type => SshMonitorMessageType.KeyEntry;

	public byte[] KeyBlob { get; set; } = [];

	public SshMonitorKeyOption[] Options { get; set; } = [];

	public override void Serialize(SshMonitorWire wire)
	{
		KeyBlob = wire.Bytes(KeyBlob, SshMonitorMaximum.KEY_BLOB, minimum: 1);
		Options = wire.Parts(Options, SshMonitorMaximum.KEY_OPTIONS);
	}
}

/// <summary>Adds a key to the account.</summary>
internal sealed class SshMonitorKeyAdd : SshMonitorMessage
{
	public override SshMonitorMessageType Type => SshMonitorMessageType.KeyAdd;

	public byte[] KeyBlob { get; set; } = [];

	public SshMonitorKeyOption[] Options { get; set; } = [];

	public bool Overwrite { get; set; }

	public override void Serialize(SshMonitorWire wire)
	{
		KeyBlob = wire.Bytes(KeyBlob, SshMonitorMaximum.KEY_BLOB, minimum: 1);
		Options = wire.Parts(Options, SshMonitorMaximum.KEY_OPTIONS);
		Overwrite = wire.Boolean(Overwrite);
	}
}

/// <summary>Removes a key from the account.</summary>
internal sealed class SshMonitorKeyRemove : SshMonitorMessage
{
	public override SshMonitorMessageType Type => SshMonitorMessageType.KeyRemove;

	public byte[] KeyBlob { get; set; } = [];

	public override void Serialize(SshMonitorWire wire) =>
		KeyBlob = wire.Bytes(KeyBlob, SshMonitorMaximum.KEY_BLOB, minimum: 1);
}

/// <summary>Asks for proofs of the monitor's own host keys; the monitor builds the data it signs.</summary>
internal sealed class SshMonitorHostKeyProof : SshMonitorMessage
{
	public override SshMonitorMessageType Type => SshMonitorMessageType.HostKeyProof;

	public byte Form { get; set; }

	public byte[][] Keys { get; set; } = [];

	public override void Serialize(SshMonitorWire wire)
	{
		Form = wire.Byte(Form);
		Keys = wire.Blobs(Keys, SshMonitorMaximum.HOST_KEYS, SshMonitorMaximum.KEY_BLOB, minimum: 1);
	}
}

/// <summary>The proofs, one for each key asked for.</summary>
internal sealed class SshMonitorHostKeyProofReply : SshMonitorMessage
{
	public override SshMonitorMessageType Type => SshMonitorMessageType.HostKeyProofReply;

	public byte[][] Proofs { get; set; } = [];

	public override void Serialize(SshMonitorWire wire) =>
		Proofs = wire.Blobs(Proofs, SshMonitorMaximum.HOST_KEYS, SshMonitorMaximum.SIGNATURE, minimum: 1);
}

/// <summary>The events the network process may report; it cannot report a login or a decision.</summary>
internal enum SshMonitorReportType : byte
{
	Connection = 1,
	KeyExchange = 2,
	Channel = 3,
	Subsystem = 4,
	Disconnect = 5,
	EventsLost = 6,
}

/// <summary>A named value of a report.</summary>
internal sealed class SshMonitorField : SshMonitorPart
{
	public string Name { get; set; } = "";

	public string Value { get; set; } = "";

	public override void Serialize(SshMonitorWire wire)
	{
		Name = wire.Name(Name);
		Value = wire.Text(Value, SshMonitorMaximum.REPORT_VALUE);
	}
}

/// <summary>An event as the network process saw it, which the monitor records as reported and not as fact.</summary>
internal sealed class SshMonitorReport : SshMonitorMessage
{
	public override SshMonitorMessageType Type => SshMonitorMessageType.Report;

	public SshMonitorReportType Event { get; set; } = SshMonitorReportType.Connection;

	public bool Failed { get; set; }

	public SshMonitorField[] Fields { get; set; } = [];

	public override void Serialize(SshMonitorWire wire)
	{
		Event = wire.Choice(Event);
		Failed = wire.Boolean(Failed);
		Fields = wire.Parts(Fields, SshMonitorMaximum.REPORT_FIELDS);

		if (Fields.Select(static field => field.Name).Distinct(StringComparer.Ordinal).Count() != Fields.Length)
		{
			throw SshMonitorWire.Malformed("A field is repeated.");
		}
	}
}

/// <summary>What a handler or a subsystem of the network process is about to do.</summary>
internal enum SshMonitorAuthorizeKind : byte
{
	ChannelOpen = 1,
	ChannelRequest = 2,
	GlobalRequest = 3,
	Subsystem = 4,
}

/// <summary>Asks the policies about what the client asked of a handler or a subsystem in the network process.</summary>
/// <remarks>It carries what the client sent; the user, the connection and the target are the monitor's to find.</remarks>
internal sealed class SshMonitorAuthorize : SshMonitorMessage
{
	public override SshMonitorMessageType Type => SshMonitorMessageType.Authorize;

	public SshMonitorAuthorizeKind Kind { get; set; } = SshMonitorAuthorizeKind.ChannelOpen;

	/// <summary>Gets or sets the session a request is of, or zero.</summary>
	public uint SessionId { get; set; }

	public string ChannelType { get; set; } = "";

	public string RequestName { get; set; } = "";

	public byte[] Data { get; set; } = [];

	public override void Serialize(SshMonitorWire wire)
	{
		Kind = wire.Choice(Kind);
		SessionId = wire.UInt32(SessionId);
		ChannelType = wire.Text(ChannelType, SshMonitorMaximum.NAME);
		RequestName = wire.Text(RequestName, SshMonitorMaximum.NAME);
		Data = wire.Bytes(Data, SshMonitorMaximum.REQUEST_DATA);
	}
}

/// <summary>Ends the connection.</summary>
internal sealed class SshMonitorDisconnect : SshMonitorMessage
{
	public override SshMonitorMessageType Type => SshMonitorMessageType.Disconnect;

	public uint Reason { get; set; }

	public string Description { get; set; } = "";

	public override void Serialize(SshMonitorWire wire)
	{
		Reason = wire.UInt32(Reason);
		Description = wire.Text(Description, SshMonitorMaximum.TEXT);
	}
}

/// <summary>The request was done.</summary>
internal sealed class SshMonitorDone : SshMonitorSignal
{
	public override SshMonitorMessageType Type => SshMonitorMessageType.Done;
}

/// <summary>Why a request was refused.</summary>
internal enum SshMonitorRefusal : byte
{
	Denied = 1,
	Failed = 2,
	Unsupported = 3,
	Shortage = 4,
	Unreachable = 5,
}

/// <summary>The request was refused; this is no violation of the protocol.</summary>
internal sealed class SshMonitorRefused : SshMonitorMessage
{
	public override SshMonitorMessageType Type => SshMonitorMessageType.Refused;

	public SshMonitorRefusal Reason { get; set; } = SshMonitorRefusal.Denied;

	public string Description { get; set; } = "";

	public override void Serialize(SshMonitorWire wire)
	{
		Reason = wire.Choice(Reason);
		Description = wire.Text(Description, SshMonitorMaximum.TEXT);
	}
}
