// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Connection;

/// <summary>A channel the peer asks to open, not yet answered. The connection's lock guards what changes.</summary>
/// <remarks>Specification: RFC 4254 section 5.1.</remarks>
internal sealed class SshChannelOpenRequest(SshConnection connection, string channelType, byte[] data, uint sender, uint window, uint maximumPacket)
	: ISshChannelOpenRequest
{
	public ISshConnection Connection => connection;

	public string ChannelType => channelType;

	public ReadOnlyMemory<byte> Data => data;

	/// <summary>Gets the number the peer gave the channel.</summary>
	public uint Sender => sender;

	/// <summary>Gets the window the peer granted.</summary>
	public uint Window => window;

	/// <summary>Gets the largest data packet the peer takes.</summary>
	public uint MaximumPacket => maximumPacket;

	/// <summary>Gets or sets a value indicating whether the open was confirmed or refused.</summary>
	public bool IsAnswered { get; set; }

	/// <summary>Gets or sets the channel of an accepted open.</summary>
	public SshChannel? Channel { get; set; }

	public ValueTask<ISshChannel> AcceptAsync(SshChannelOptions? options = null, CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();

		return ValueTask.FromResult<ISshChannel>(connection.Accept(this, options ?? new SshChannelOptions()));
	}
}
