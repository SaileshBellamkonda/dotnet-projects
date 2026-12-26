// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Server.Doubles;

namespace GoldBull.Ssh.Server.Authentication;

/// <summary>The reason an audit event gives for a refused password.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AuditReasonTests : IDisposable
{
	private const string PASSWORD = "canary-password-4c1";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public AuditReasonTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	/// <summary>TC-AUTHPW-026: what a verifier says of a refusal is in the event, and the password is not.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Case", "TC-AUTHPW-026")]
	public async Task Audit_RejectionWithAReason_IsRecorded()
	{
		SshAuditEvent refused = await RefusedAsync(new Verifier("The account is closed."));

		Assert.Equal("The account is closed.", refused.Properties["reason"]);
		Assert.DoesNotContain(PASSWORD, string.Join(' ', refused.Properties.Values), StringComparison.Ordinal);
	}

	/// <summary>TC-AUTHPW-027: a verifier that fails leaves a reason that says no more than that.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Case", "TC-AUTHPW-027")]
	public async Task Audit_VerifierThatFails_IsRecorded()
	{
		SshAuditEvent refused = await RefusedAsync(new Verifier(reason: null));

		Assert.Equal("The attempt could not be checked.", refused.Properties["reason"]);
	}

	private async Task<SshAuditEvent> RefusedAsync(ISshPasswordVerifier verifier)
	{
		AuditRecorder audit = new();
		await using ServerHost host = await AuthServer.StartAsync(
			Token,
			builder => builder.WithPasswords(verifier).ConfigureGovernance(governance => governance.AddAuditSink(ServerHost.OWNER, "test", audit)));
		await using ClientPeer peer = await ClientPeer.HandshakeAsync(host.Listener.Connect(), Token);

		_ = Replies.Failure(await peer.PasswordAsync("alice", PASSWORD, Token));
		await Waiting.UntilAsync(() => audit.Authentications.Any(), Token);

		return Assert.Single(audit.Authentications);
	}

	// Without a reason it fails, as a verifier whose store is gone does.
	private sealed class Verifier(string? reason) : ISshPasswordVerifier
	{
		public ValueTask<SshPasswordVerification> VerifyAsync(SshPasswordAttempt attempt, CancellationToken cancellationToken = default) => reason is null
			? throw new InvalidOperationException("The store is gone.")
			: ValueTask.FromResult(new SshPasswordVerification { Reason = reason });

		public ValueTask<SshPasswordVerification> ChangeAsync(
			SshPasswordAttempt attempt,
			ReadOnlyMemory<char> newPassword,
			CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshPasswordVerification());
	}
}
