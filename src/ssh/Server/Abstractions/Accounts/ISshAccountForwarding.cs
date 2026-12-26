// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Server.Accounts;

/// <summary>
/// A request of a session that makes an endpoint for its programs, such as agent or X11 forwarding, on a server with
/// operating system accounts.
/// </summary>
/// <remarks>
/// <para>
/// Such a server does not run the request handler of the feature. The server judges the request as it judges the handler
/// and the forwarding, has the process of the account listen with the registered listener factory of
/// <see cref="ProtocolName"/>, and opens a channel to the client for each connection. A package registers one beside its
/// handler, under the same builder name.
/// </para>
/// <para>Specification: RFC 4254 section 6.3; RFC 9987 section 7.</para>
/// </remarks>
public interface ISshAccountForwarding
{
	/// <summary>Gets the name of the request of the session.</summary>
	/// <value>The request name of the handler this stands for.</value>
	string RequestName { get; }

	/// <summary>Gets the protocol name of the listener factory that makes the endpoint.</summary>
	/// <value>The name the factory is registered under, which also names the forwarding the policies are asked about.</value>
	string ProtocolName { get; }

	/// <summary>Reads what a client asked for.</summary>
	/// <param name="data">The data of the request.</param>
	/// <param name="request">What to make, when the data is as written.</param>
	/// <returns><see langword="true"/> when the data is as written.</returns>
	bool TryRead(ReadOnlyMemory<byte> data, [NotNullWhen(true)] out SshAccountForwardingRequest? request);
}
