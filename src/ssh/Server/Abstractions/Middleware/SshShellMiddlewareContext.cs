// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.ObjectModel;

using GoldBull.Ssh.Channels;

namespace GoldBull.Ssh.Server.Middleware;

/// <summary>
/// A shell that is about to start.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshShellMiddlewareContext : SshRequestMiddlewareContext
{
	/// <summary>Gets the pseudo-terminal of the session.</summary>
	/// <value><see langword="null"/> when there is none.</value>
	public SshTerminalRequest? Terminal { get; init; }

	/// <summary>Gets the environment variables the client set.</summary>
	/// <value>Name and value; untrusted.</value>
	public IReadOnlyDictionary<string, string> Environment { get; init; } = ReadOnlyDictionary<string, string>.Empty;
}
