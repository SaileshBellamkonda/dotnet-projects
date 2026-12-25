// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Authorization;

namespace GoldBull.Ssh.Server.Policy;

/// <summary>
/// A request that waits for approval. It has exactly one of three subjects.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshApprovalRequest
{
	/// <summary>
	/// Initializes a new instance of the <see cref="SshApprovalRequest"/> class for a held channel open or request.
	/// </summary>
	/// <param name="authorization">What is held.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="authorization"/> is <see langword="null"/>.</exception>
	public SshApprovalRequest(SshAuthorizationRequest authorization)
	{
		ArgumentNullException.ThrowIfNull(authorization);
		User = authorization.User;
		Authorization = authorization;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="SshApprovalRequest"/> class for a held use of a path.
	/// </summary>
	/// <param name="path">What is held.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="path"/> is <see langword="null"/>.</exception>
	public SshApprovalRequest(SshPathRequest path)
	{
		ArgumentNullException.ThrowIfNull(path);
		User = path.User;
		Path = path;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="SshApprovalRequest"/> class for a held forwarding.
	/// </summary>
	/// <param name="user">The user who asks.</param>
	/// <param name="forwarding">What is held.</param>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	public SshApprovalRequest(SshAuthenticatedUser user, SshForwardingContext forwarding)
	{
		ArgumentNullException.ThrowIfNull(user);
		ArgumentNullException.ThrowIfNull(forwarding);
		User = user;
		Forwarding = forwarding;
	}

	/// <summary>Gets the user who asks.</summary>
	/// <value>The authenticated user.</value>
	public SshAuthenticatedUser User { get; }

	/// <summary>Gets the held channel open or request.</summary>
	/// <value><see langword="null"/> for another subject. Its data stays valid until the approver's task completes.</value>
	public SshAuthorizationRequest? Authorization { get; }

	/// <summary>Gets the held use of a path.</summary>
	/// <value>Set for a file service; <see langword="null"/> for another subject.</value>
	public SshPathRequest? Path { get; }

	/// <summary>Gets the held forwarding.</summary>
	/// <value>Set for a forwarding target or listener; <see langword="null"/> for another subject.</value>
	public SshForwardingContext? Forwarding { get; }
}
