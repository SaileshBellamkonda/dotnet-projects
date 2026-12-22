// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Policy;

/// <summary>
/// Decides from a list of rules what a user may do, run, forward and reach.
/// </summary>
/// <remarks>
/// <para>
/// A deny rule wins over every other rule. Where no rule matches, the answer is to abstain, so that the server denies
/// unless another policy allows. It also allows what only prepares or steers an allowed session: opening a
/// <c>session</c> channel, <c>pty-req</c>, <c>window-change</c>, <c>signal</c> and <c>break</c>. Anything else needs a
/// rule or another policy.
/// </para>
/// <para>
/// An instance is safe to use from several threads at once.
/// </para>
/// <para>
/// Specification: RFC 4251 section 9.4.3; RFC 4254 sections 5, 6 and 7.
/// </para>
/// </remarks>
public sealed class SshAccessPolicy : ISshAuthorizationPolicy, ISshPathPolicy, ISshForwardingPolicy
{
	/// <summary>Initializes a new instance of the <see cref="SshAccessPolicy"/> class.</summary>
	/// <param name="options">The rules; they are copied.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="options"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when a network cannot be read or a folder is empty.</exception>
	public SshAccessPolicy(SshAccessPolicyOptions options) => throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshAuthorizationRequest request, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshPathRequest request, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask<SshForwardingDecision> AuthorizeAsync(SshForwardingContext context, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();
}
