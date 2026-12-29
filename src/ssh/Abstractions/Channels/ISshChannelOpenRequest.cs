// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Channels;

/// <summary>
/// A channel the peer asks to open, not yet answered.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4254 section 5.1.
/// </para>
/// </remarks>
public interface ISshChannelOpenRequest
{
	/// <summary>Gets the connection the request came on.</summary>
	/// <value>The connection.</value>
	ISshConnection Connection { get; }

	/// <summary>Gets the channel type asked for.</summary>
	/// <value>The name.</value>
	string ChannelType { get; }

	/// <summary>Gets the type-specific fields of the open.</summary>
	/// <value>Untrusted bytes, valid until the handler's task completes.</value>
	ReadOnlyMemory<byte> Data { get; }

	/// <summary>Accepts the channel. It can be called once.</summary>
	/// <param name="options">The settings of the channel, or <see langword="null"/> for the defaults.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the open channel.</returns>
	/// <exception cref="InvalidOperationException">Thrown when the request was already accepted.</exception>
	ValueTask<ISshChannel> AcceptAsync(SshChannelOptions? options = null, CancellationToken cancellationToken = default);
}
