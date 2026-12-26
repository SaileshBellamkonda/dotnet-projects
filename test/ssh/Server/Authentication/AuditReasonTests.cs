// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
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

	/// <summary>TC-AUTHPW-028: a check of the name that fails is not told as its answer.</summary>
	/// <param name="part">What fails.</param>
	/// <param name="accepted">Whether the method takes the credential.</param>
	/// <param name="reason">What the trail says.</param>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Theory]
	[InlineData("lookup", false, "The account could not be looked up.")]
	[InlineData("lookup", true, "The account could not be looked up.")]
	[InlineData("administrator check", false, "Whether the name is that of an administrator could not be checked.")]
	[Trait("Case", "TC-AUTHPW-028")]
	public async Task Audit_NameCheckThatFails_SaysSo(string part, bool accepted, string reason)
	{
		Trail trail = new();
		SshServerAuthenticationSettings settings = new()
		{
			Methods = [new Word(accepted)],
			Accounts = part == "lookup" ? new NoLookup() : null,
			IsAdministrator = part == "lookup" ? static _ => false : static _ => throw new InvalidOperationException("Gone."),
		};
		await using AuthenticationSession session = await AuthenticationSession.StartAsync(_ => settings, Token, audit: trail);

		_ = Replies.Failure(await session.Client.AuthenticateAsync("alice", "word", [], Token));

		// An accepted credential is refused at the end, by an event of its own.
		Assert.Contains(trail.Events, one => one.Properties.GetValueOrDefault("reason") == reason
			&& one.Type == (accepted ? SshAuditEventTypes.POLICY_DECISION : SshAuditEventTypes.AUTHENTICATION));
		Assert.DoesNotContain(trail.Events, static one => one.Properties.GetValueOrDefault("reason") == "There is no account of the name.");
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

	private sealed class Trail : ISshAuditRecorder
	{
		public ConcurrentQueue<SshAuditEvent> Events { get; } = new();

		public ValueTask<bool> RecordAsync(SshAuditEvent auditEvent, CancellationToken cancellationToken = default)
		{
			Events.Enqueue(auditEvent);

			return ValueTask.FromResult(true);
		}
	}

	private sealed class NoLookup : ISshAccountProvider
	{
		public ValueTask<SshAccount?> FindAsync(string userName, CancellationToken cancellationToken = default) =>
			throw new InvalidOperationException("The directory is gone.");
	}

	private sealed class Word(bool accepted) : ISshServerAuthenticationMethod
	{
		public string Name => "word";

		public SshTransportProtections RequiredProtection => SshTransportProtections.None;

		public IReadOnlyList<SshMessageDeclaration> Messages => [];

		public ValueTask<SshServerAuthenticationResult> AuthenticateAsync(
			ISshServerAuthenticationContext context,
			CancellationToken cancellationToken = default) => ValueTask.FromResult(new SshServerAuthenticationResult
			{
				Decision = accepted ? SshServerAuthenticationDecision.Accepted : SshServerAuthenticationDecision.Rejected,
			});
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
