// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.Versioning;

namespace GoldBull.Ssh.Agent;

/// <summary>
/// An agent endpoint on a Unix domain socket that only its owner can reach.
/// </summary>
/// <remarks>
/// <para>
/// The listener makes a directory of its own with mode 0700 and the socket in it with mode 0600. Disposing it removes
/// both.
/// </para>
/// <para>
/// Specification: RFC 9987 sections 6 and 10.
/// </para>
/// </remarks>
[UnsupportedOSPlatform("windows")]
public sealed class SshUnixAgentListener : ISshAgentListener
{
	/// <summary>
	/// Initializes a new instance of the <see cref="SshUnixAgentListener"/> class, which listens from then on.
	/// </summary>
	/// <param name="parentDirectory">
	/// The directory in which the listener makes its own; <see langword="null"/> for the temporary directory.
	/// </param>
	/// <param name="access">
	/// What limits the access besides the file modes, or <see langword="null"/> for nothing besides them. Every process of
	/// the owning user, and of the superuser, can then connect and ask the agent that serves the endpoint to use its keys.
	/// </param>
	/// <exception cref="IOException">
	/// Thrown when the socket cannot be made or its access cannot be limited to its owner. Nothing is then left behind.
	/// </exception>
	public SshUnixAgentListener(string? parentDirectory = null, ISshAgentAccessControl? access = null) => throw new NotImplementedException();

	/// <inheritdoc/>
	public string Address => string.Empty;

	/// <inheritdoc/>
	public ValueTask<ISshDuplex> AcceptAsync(CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => throw new NotImplementedException();
}
