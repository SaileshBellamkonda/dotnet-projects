// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.Ssh.Server.Separation.Protocol;

// The global requests that the server's code sends the client. The monitor asks and the network process, which holds the
// connection, sends them and says what the client answered.

/// <summary>What became of a global request of the server.</summary>
internal enum SshMonitorGlobalOutcome : byte
{
	Ended,
	Answered,
	TooLarge,
}

/// <summary>Has the network process send the client a global request.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal sealed class SshMonitorGlobalRequest : SshMonitorMessage
{
	public override SshMonitorMessageType Type => SshMonitorMessageType.GlobalRequest;

	/// <summary>Gets or sets the number the monitor gave the request, by which the answer names it.</summary>
	public uint RequestId { get; set; }

	public string Name { get; set; } = "";

	public bool WantReply { get; set; }

	public byte[] Data { get; set; } = [];

	public override void Serialize(SshMonitorWire wire)
	{
		RequestId = wire.UInt32(RequestId);
		Name = wire.Name(Name);
		WantReply = wire.Boolean(WantReply);
		Data = wire.Bytes(Data, SshMonitorMaximum.ROUND);
	}

	public override void Erase() => CryptographicOperations.ZeroMemory(Data);
}

/// <summary>What the network process says the client answered; the client could say as much itself.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal sealed class SshMonitorGlobalReply : SshMonitorMessage
{
	public override SshMonitorMessageType Type => SshMonitorMessageType.GlobalReply;

	public uint RequestId { get; set; }

	public byte Outcome { get; set; }

	public bool Succeeded { get; set; }

	public byte[] Data { get; set; } = [];

	public override void Serialize(SshMonitorWire wire)
	{
		RequestId = wire.UInt32(RequestId);
		Outcome = wire.Byte(Outcome);
		Succeeded = wire.Boolean(Succeeded);
		Data = wire.Bytes(Data, SshMonitorMaximum.ROUND);
	}

	public override void Erase() => CryptographicOperations.ZeroMemory(Data);
}
