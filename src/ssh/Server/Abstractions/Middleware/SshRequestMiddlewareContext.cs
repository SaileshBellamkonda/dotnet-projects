// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Authorization;

namespace GoldBull.Ssh.Server.Middleware;

/// <summary>
/// A request of a user that the built-in checks allow.
/// </summary>
/// <remarks>
/// <para>
/// A channel open or a request of a consumer is judged with this context as it is.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public class SshRequestMiddlewareContext : SshServerContext
{
	/// <summary>Gets the kind of thing.</summary>
	/// <value>A login, a channel or a request.</value>
	public required SshAuthorizationKind Kind { get; init; }

	/// <summary>Gets the user.</summary>
	/// <value>The authenticated user.</value>
	public required SshAuthenticatedUser User { get; init; }

	/// <summary>Gets what is asked for.</summary>
	/// <value>The channel type of an open or the name of a request; <see langword="null"/> for a login.</value>
	public string? Name { get; init; }
}
