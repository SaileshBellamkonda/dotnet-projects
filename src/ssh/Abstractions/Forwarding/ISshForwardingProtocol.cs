// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Models;

namespace GoldBull.Ssh.Forwarding;

/// <summary>
/// The messages of one kind of forwarding: its channel types, the requests that set it up and their fields.
/// </summary>
/// <remarks>
/// <para>
/// TCP forwarding is one implementation. A consumer adds another under <c>name@domain</c> channel types and request
/// names. The libraries open and accept the channels, ask the policies, and use the connector or the listener of the
/// same <see cref="Name"/>; this contract only says what travels.
/// </para>
/// <para>
/// A protocol is known by its <see cref="Name"/>, as every registered item is. A connector and a listener factory have no
/// name of their own: their <c>ProtocolName</c> says which protocol they serve and holds that <see cref="Name"/>.
/// </para>
/// <para>
/// An instance is shared and safe to call from several threads at once. Encoded data it returns is handed over and not
/// changed afterwards. Data it decodes is untrusted and not used after the call returns.
/// </para>
/// <para>
/// Specification: RFC 4254 section 7; RFC 4251 section 6.
/// </para>
/// </remarks>
public interface ISshForwardingProtocol
{
	/// <summary>Gets the name that ties the protocol to its connector and listener.</summary>
	/// <value>It does not travel. It does not change.</value>
	string Name { get; }

	/// <summary>Gets the type of the channel that is opened to reach a target.</summary>
	/// <value>For example <c>direct-tcpip</c>.</value>
	string DirectChannelType { get; }

	/// <summary>Gets the type of the channel that is opened for a connection a listener took.</summary>
	/// <value>For example <c>forwarded-tcpip</c>.</value>
	string ForwardedChannelType { get; }

	/// <summary>Gets the name of the global request that asks the peer to listen.</summary>
	/// <value>For example <c>tcpip-forward</c>.</value>
	string ListenRequestName { get; }

	/// <summary>Gets the name of the global request that ends the listening.</summary>
	/// <value>For example <c>cancel-tcpip-forward</c>.</value>
	string CancelRequestName { get; }

	/// <summary>Encodes the fields of a channel open.</summary>
	/// <param name="open">The target and the originator.</param>
	/// <returns>The encoded fields.</returns>
	ReadOnlyMemory<byte> EncodeChannelOpen(SshForwardingOpen open);

	/// <summary>Decodes the fields of a channel open.</summary>
	/// <param name="data">The fields.</param>
	/// <returns>The target and the originator.</returns>
	/// <exception cref="SshException">Thrown when the data is malformed; the open is then refused.</exception>
	SshForwardingOpen DecodeChannelOpen(ReadOnlySpan<byte> data);

	/// <summary>Encodes the fields of a listen or cancel request.</summary>
	/// <param name="binding">The place to listen on.</param>
	/// <returns>The encoded fields.</returns>
	ReadOnlyMemory<byte> EncodeBinding(SshForwardingEndpoint binding);

	/// <summary>Decodes the fields of a listen or cancel request.</summary>
	/// <param name="data">The fields.</param>
	/// <returns>The place to listen on.</returns>
	/// <exception cref="SshException">Thrown when the data is malformed; the request is then refused.</exception>
	SshForwardingEndpoint DecodeBinding(ReadOnlySpan<byte> data);

	/// <summary>Encodes the response fields of a successful listen request.</summary>
	/// <param name="requested">The place that was asked for.</param>
	/// <param name="bound">The place the listener has.</param>
	/// <returns>The encoded fields, empty when the reply carries none.</returns>
	ReadOnlyMemory<byte> EncodeListenReply(SshForwardingEndpoint requested, SshForwardingEndpoint bound);

	/// <summary>Decodes the response fields of a successful listen request.</summary>
	/// <param name="requested">The place that was asked for.</param>
	/// <param name="data">The response fields.</param>
	/// <returns>The place the peer listens on.</returns>
	/// <exception cref="SshException">Thrown when the data is malformed; the forwarding then fails.</exception>
	SshForwardingEndpoint DecodeListenReply(SshForwardingEndpoint requested, ReadOnlySpan<byte> data);
}
