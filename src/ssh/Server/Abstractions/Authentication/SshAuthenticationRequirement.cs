// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Authentication;

/// <summary>
/// The methods that complete a user's authentication.
/// </summary>
/// <remarks>
/// <para>
/// One sequence has to be passed. The server offers the first method of each sequence that has not been passed yet. A
/// requirement that sets nothing admits nobody.
/// </para>
/// <para>
/// Specification: RFC 4252 sections 5.1 and 5.2.
/// </para>
/// </remarks>
public sealed class SshAuthenticationRequirement
{
	/// <summary>Gets the sequences of method names.</summary>
	/// <value>Each is passed in its order. A method that appears twice needs two different credentials.</value>
	public IReadOnlyList<IReadOnlyList<string>> Sequences { get; init; } = [];

	/// <summary>Gets a value that indicates whether the user needs no authentication.</summary>
	/// <value><see langword="true"/> to accept the <c>none</c> request.</value>
	public bool AllowsNone { get; init; }

	/// <summary>Gets a value that indicates whether the user can have an empty password.</summary>
	/// <value>
	/// <see langword="true"/> to give an empty password to the password verifier. Without it, the default, an empty
	/// password is refused and the verifier is not asked.
	/// </value>
	public bool AllowsEmptyPassword { get; init; }
}
