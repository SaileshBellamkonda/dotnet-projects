// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Client.Connections;

/// <summary>
/// A forwarding that the server listens for.
/// </summary>
/// <remarks>
/// <para>
/// Disposing it asks the server to stop listening and waits for the answer; until then the server can still open
/// channels for it, and they are accepted. Channels that are open stay open.
/// </para>
/// <para>
/// Specification: RFC 4254 section 7.1.
/// </para>
/// </remarks>
public interface ISshRemoteForwarding : IAsyncDisposable
{
	/// <summary>Gets the place the server listens on.</summary>
	/// <value>The address asked for, with the port the server took when port 0 was asked for.</value>
	SshForwardingEndpoint Binding { get; }

	/// <summary>Gets a task that completes when the forwarding was cancelled or its connection ended.</summary>
	/// <value>It does not fail.</value>
	Task Closed { get; }
}
