// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Server.Tests.Doubles;

/// <summary>
/// A path policy that records what it is asked and denies what a test names.
/// </summary>
internal sealed class RecordingPathPolicy : ISshPathPolicy
{
	/// <summary>Gets what was asked, each as the operation and the path.</summary>
	public ConcurrentQueue<string> Asked { get; } = new();

	/// <summary>Gets the user named by each question, in order.</summary>
	public ConcurrentQueue<SshAuthenticatedUser> Users { get; } = new();

	/// <summary>Gets or sets what is denied; nothing by default.</summary>
	public Func<SshPathRequest, bool> Denies { get; set; } = _ => false;

	/// <summary>Gets or sets what is decided about everything else.</summary>
	public SshAuthorizationDecision Otherwise { get; set; } = SshAuthorizationDecision.Allow;

	public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshPathRequest request, CancellationToken cancellationToken = default)
	{
		Asked.Enqueue($"{request.Operation} {request.Path}");
		Users.Enqueue(request.User);

		return ValueTask.FromResult(Denies(request) ? SshAuthorizationDecision.Deny : Otherwise);
	}
}
