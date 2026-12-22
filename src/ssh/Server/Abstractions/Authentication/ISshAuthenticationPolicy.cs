// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Authentication;

/// <summary>
/// Says which methods a user has to pass.
/// </summary>
/// <remarks>
/// <para>
/// Without a policy any one registered method is enough. An unknown user is answered like an existing one, so that the
/// reply does not tell which accounts exist. An instance is safe to use from several threads at once.
/// </para>
/// <para>
/// Specification: RFC 4252 sections 4, 5.1 and 5.2.
/// </para>
/// </remarks>
public interface ISshAuthenticationPolicy
{
	/// <summary>Gets what a user has to pass.</summary>
	/// <param name="userName">The user name of the request, which is untrusted.</param>
	/// <param name="remoteEndPoint">The address of the client, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the requirement. An exception fails the request.</returns>
	ValueTask<SshAuthenticationRequirement> GetRequirementAsync(string userName, EndPoint? remoteEndPoint, CancellationToken cancellationToken = default);
}
