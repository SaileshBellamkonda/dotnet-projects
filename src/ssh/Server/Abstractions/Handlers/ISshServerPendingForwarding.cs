// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Handlers;

/// <summary>
/// An endpoint that was opened for a session and serves nothing yet. It is started, or disposed, which closes it; once
/// started it lives as long as the handler decides, and disposing it does nothing.
/// </summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
public interface ISshServerPendingForwarding : IAsyncDisposable
{
	/// <summary>Gets what is listened on.</summary>
	/// <value>With the port or the path the listener took.</value>
	SshForwardingEndpoint Binding { get; }

	/// <summary>Starts serving the endpoint.</summary>
	void Start();
}
