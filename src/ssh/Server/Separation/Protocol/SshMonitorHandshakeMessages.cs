// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Security.Cryptography;

namespace GoldBull.Ssh.Server.Separation.Protocol;

// The first message of the network process and the key exchange, whose server half the monitor runs.

/// <summary>The first message: what the network process is built from and offers.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal sealed class SshMonitorHello : SshMonitorMessage
{
	// Printable US-ASCII, the space between a kind and a name, and the line feed between two names.
	private static readonly SearchValues<byte> NameBytes =
		SearchValues.Create([(byte)'\n', .. Enumerable.Range(' ', '~' - ' ' + 1).Select(static value => (byte)value)]);

	public override SshMonitorMessageType Type => SshMonitorMessageType.Hello;

	public uint ProtocolVersion { get; set; }

	public string Build { get; set; } = "";

	/// <summary>Gets or sets the names the process serves.</summary>
	/// <value>One name a line in UTF-8, each behind the kind it is of, so that a difference can be named.</value>
	public byte[] Manifest { get; set; } = [];

	public override void Serialize(SshMonitorWire wire)
	{
		ProtocolVersion = wire.UInt32(ProtocolVersion);
		Build = wire.Text(Build, SshMonitorMaximum.TEXT);
		Manifest = wire.Bytes(Manifest, SshMonitorMaximum.MANIFEST);

		// Names are printable US-ASCII (RFC 4250 section 4.6.1), and they reach an exception message and a log.
		if (Manifest.AsSpan().IndexOfAnyExcept(NameBytes) >= 0)
		{
			throw SshMonitorWire.Malformed("The names hold a byte that no name may have.");
		}
	}
}

/// <summary>The answer to <see cref="SshMonitorHello"/>, with the identification string the monitor holds.</summary>
internal sealed class SshMonitorWelcome : SshMonitorMessage
{
	public override SshMonitorMessageType Type => SshMonitorMessageType.Welcome;

	public byte[] ServerIdentification { get; set; } = [];

	public override void Serialize(SshMonitorWire wire) =>
		ServerIdentification = wire.Bytes(ServerIdentification, SshMonitorMaximum.IDENTIFICATION);
}

/// <summary>Asks for the server's KEXINIT, which the monitor builds.</summary>
internal sealed class SshMonitorKexInit : SshMonitorSignal
{
	public override SshMonitorMessageType Type => SshMonitorMessageType.KexInit;
}

/// <summary>The server's KEXINIT.</summary>
internal sealed class SshMonitorKexInitReply : SshMonitorMessage
{
	public override SshMonitorMessageType Type => SshMonitorMessageType.KexInitReply;

	public byte[] ServerInit { get; set; } = [];

	public override void Serialize(SshMonitorWire wire) => ServerInit = wire.Bytes(ServerInit, SshMonitorMaximum.KEX, minimum: 1);
}

/// <summary>Starts a key exchange with what the client sent.</summary>
internal sealed class SshMonitorKexStart : SshMonitorMessage
{
	public override SshMonitorMessageType Type => SshMonitorMessageType.KexStart;

	public byte[] ClientIdentification { get; set; } = [];

	public byte[] ClientInit { get; set; } = [];

	public override void Serialize(SshMonitorWire wire)
	{
		ClientIdentification = wire.Bytes(ClientIdentification, SshMonitorMaximum.IDENTIFICATION, minimum: 1);
		ClientInit = wire.Bytes(ClientInit, SshMonitorMaximum.KEX, minimum: 1);
	}
}

/// <summary>A message of the running method, from the client.</summary>
internal sealed class SshMonitorKexMessage : SshMonitorMessage
{
	public override SshMonitorMessageType Type => SshMonitorMessageType.KexMessage;

	public byte[] Payload { get; set; } = [];

	public override void Serialize(SshMonitorWire wire) => Payload = wire.Bytes(Payload, SshMonitorMaximum.KEX, minimum: 1);
}

/// <summary>A message of the running method, to the client.</summary>
internal sealed class SshMonitorKexSend : SshMonitorMessage
{
	public override SshMonitorMessageType Type => SshMonitorMessageType.KexSend;

	public byte[] Payload { get; set; } = [];

	public override void Serialize(SshMonitorWire wire) => Payload = wire.Bytes(Payload, SshMonitorMaximum.KEX, minimum: 1);
}

/// <summary>What the finished key exchange gives the network process.</summary>
internal sealed class SshMonitorKexDone : SshMonitorMessage
{
	public override SshMonitorMessageType Type => SshMonitorMessageType.KexDone;

	public byte[] SharedSecret { get; set; } = [];

	public byte[] ExchangeHash { get; set; } = [];

	public byte[] HostKeyBlob { get; set; } = [];

	public byte[] HostKeySignature { get; set; } = [];

	public override void Serialize(SshMonitorWire wire)
	{
		SharedSecret = wire.Bytes(SharedSecret, SshMonitorMaximum.KEX);
		ExchangeHash = wire.Bytes(ExchangeHash, SshMonitorMaximum.NAME, minimum: 1);
		HostKeyBlob = wire.Bytes(HostKeyBlob, SshMonitorMaximum.KEY_BLOB);
		HostKeySignature = wire.Bytes(HostKeySignature, SshMonitorMaximum.SIGNATURE);
	}

	public override void Erase() => CryptographicOperations.ZeroMemory(SharedSecret);
}
