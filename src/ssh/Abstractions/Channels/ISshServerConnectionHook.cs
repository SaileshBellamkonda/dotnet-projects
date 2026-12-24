// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Channels;

/// <summary>
/// Takes part in the connections of a server, as host key rotation does.
/// </summary>
/// <remarks>
/// <para>
/// A server asks every hook registered in its container, under its name, once for each connection, after
/// authentication and before the connection starts. With none registered nothing is different. The global requests a
/// hook answers are put to the authorization policy of the server like any other.
/// </para>
/// <para>
/// An implementation is safe to call for several connections at once.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
[Experimental("GBSSH007", UrlFormat = "https://saileshbellamkonda.github.io/dotnet-projects/ssh/host-key-rotation.html")]
public interface ISshServerConnectionHook
{
	/// <summary>Takes up one connection.</summary>
	/// <param name="setup">What is known of the connection.</param>
	/// <returns>The part the hook takes, or <see langword="null"/> to take none.</returns>
	ISshConnectionHookSession? Attach(SshServerConnectionSetup setup);
}
