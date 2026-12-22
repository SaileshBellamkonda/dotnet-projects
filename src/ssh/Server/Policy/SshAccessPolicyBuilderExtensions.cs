// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Policy;

/// <summary>
/// Adds the access policy to a server.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public static class SshAccessPolicyBuilderExtensions
{
	/// <summary>Adds one <see cref="SshAccessPolicy"/> as authorization, path and forwarding policy.</summary>
	/// <remarks>
	/// Registering all three together keeps a part from being decided by no policy of the application. A held request
	/// needs an approver, which <c>UseApprover</c> selects. A server does not start with a rule that cannot be read.
	/// </remarks>
	/// <param name="builder">The server builder.</param>
	/// <param name="owner">The name of the caller, under which the registrations are recorded.</param>
	/// <param name="name">The name of the policy.</param>
	/// <param name="configure">Adds the rules.</param>
	/// <returns>The same builder.</returns>
	/// <exception cref="ArgumentException">Thrown when the builder is <see langword="null"/>, or the owner or name is blank.</exception>
	public static ISshServerBuilder AddAccessPolicy(this ISshServerBuilder builder, string owner, string name, Action<SshAccessPolicyOptions> configure) =>
		throw new NotImplementedException();
}
