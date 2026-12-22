// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Testing;

/// <summary>An authentication request that a fake server got.</summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed record SshFakeAuthentication
{
	/// <summary>Gets the user.</summary>
	/// <value>The name in the request.</value>
	public required string UserName { get; init; }

	/// <summary>Gets the method.</summary>
	/// <value>Such as <c>password</c>.</value>
	public required string Method { get; init; }

	/// <summary>Gets whether the request was accepted.</summary>
	/// <value><see langword="true"/> when the script accepts it.</value>
	public required bool Accepted { get; init; }
}
