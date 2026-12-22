// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Agent;

/// <summary>
/// Makes the endpoints at which programs on a server reach a forwarded agent.
/// </summary>
/// <remarks>
/// <para>
/// An endpoint can be reached only by the account that runs the session, and it is removed when the session ends.
/// </para>
/// <para>
/// Specification: RFC 9987 sections 7 and 10.
/// </para>
/// </remarks>
public sealed class SshAgentListenerFactory : ISshForwardingListenerFactory
{
	/// <summary>The protocol name under which the factory is registered and policies are asked.</summary>
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
	public const string PROTOCOL_NAME = "agent";

	/// <summary>Initializes a new instance of the <see cref="SshAgentListenerFactory"/> class.</summary>
	/// <param name="options">The settings.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="options"/> is <see langword="null"/>.</exception>
	public SshAgentListenerFactory(SshAgentForwardingOptions options) => throw new NotImplementedException();

	/// <inheritdoc/>
	public string ProtocolName => PROTOCOL_NAME;

	/// <inheritdoc/>
	public ValueTask<ISshForwardingListener> ListenAsync(SshForwardingEndpoint binding, CancellationToken cancellationToken = default) => throw new NotImplementedException();
}
