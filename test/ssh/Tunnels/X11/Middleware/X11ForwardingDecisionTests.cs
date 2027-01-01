// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: none (GoldBull design).

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

using GoldBull.Ssh.TestKit.Peers;
using GoldBull.Ssh.Tunnels.X11.Doubles;

namespace GoldBull.Ssh.Tunnels.X11.Middleware;

/// <summary>X11 forwarding judged by the server: policies, approval, key restriction and the audit trail.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Doubles live as long as the server of the test.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class X11ForwardingDecisionTests : IDisposable
{
	private const string APPROVED = "policy-decision/approval Success";
	private const string DECLINED = "policy-decision/approval Denied";
	private const string DENIED = "policy-decision/forward-listen Denied";
	private const string LISTENING = "forwarding/listen Success";
	private const string NOT_LISTENING = "forwarding/listen Failure";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly Judge _judge = new();
	private readonly Factory _factory = new();

	public X11ForwardingDecisionTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Fact]
	[Trait("Case", "TC-MWFIX-004")]
	public async Task HeldForwarding_ThatIsApproved_IsListenedOn()
	{
		_judge.Decides = static _ => SshForwardingDecision.RequireApproval;

		Assert.True(await RequestAsync(cancellationToken: Token));

		Assert.Equal(1, _judge.Asked);
		Assert.Equal([APPROVED, LISTENING], _judge.Events);
		Assert.Equal(1, _factory.Opened());
	}

	[Fact]
	[Trait("Case", "TC-MWFIX-005")]
	public async Task HeldForwarding_ThatIsDeclined_IsRefused()
	{
		_judge.Decides = static _ => SshForwardingDecision.RequireApproval;
		_judge.Approves = false;

		Assert.False(await RequestAsync(cancellationToken: Token));

		Assert.Equal([DECLINED, DENIED], _judge.Events);
		Assert.Equal(0, _factory.Opened());
	}

	[Theory]
	[Trait("Case", "TC-MWFIX-006")]
	[InlineData(false)]
	[InlineData(true)]
	public async Task DeniedForwarding_IsRefused_AndRecordedOnce(bool throws)
	{
		_judge.Decides = _ => throws ? throw new InvalidOperationException("The policy fails.") : SshForwardingDecision.Deny;

		Assert.False(await RequestAsync(cancellationToken: Token));

		Assert.Equal([DENIED], _judge.Events);
		Assert.Equal(0, _factory.Opened());
	}

	[Fact]
	[Trait("Case", "TC-MWFIX-007")]
	public async Task AllowedForwarding_IsRecordedOnce()
	{
		Assert.True(await RequestAsync(cancellationToken: Token));

		Assert.Equal(0, _judge.Asked);
		Assert.Equal([LISTENING], _judge.Events);
		Assert.Equal(1, _factory.Opened());
	}

	[Fact]
	[Trait("Case", "TC-MWFIX-008")]
	public async Task EndpointThatCannotBeOpened_IsRecordedAsAFailure()
	{
		_factory.Fails = true;

		Assert.False(await RequestAsync(cancellationToken: Token));

		Assert.Equal([NOT_LISTENING], _judge.Events);
	}

	[Fact]
	[Trait("Case", "TC-MWFIX-009")]
	public async Task ForwardingThatCannotBeRecorded_IsRefused_AndClosed()
	{
		_judge.RejectsForwarding = true;

		Assert.False(await RequestAsync(cancellationToken: Token));

		Assert.Equal((1, 1), (_factory.Opened(), _factory.Closed()));
	}

	[Fact]
	[Trait("Case", "TC-MWFIX-010")]
	public async Task KeyThatForbidsTheForwarding_IsRefused_BeforeThePoliciesAreAsked()
	{
		_judge.Decides = static _ => SshForwardingDecision.RequireApproval;

		Assert.False(await RequestAsync(restricted: true, cancellationToken: Token));

		Assert.Equal((0, 0), (_judge.Judged, _judge.Asked));
		Assert.Equal(["policy-decision/x11-req Denied"], _judge.Events);
		Assert.Equal(0, _factory.Opened());
	}

	private void Configure(ISshServerBuilder builder)
	{
		builder.ConfigureGovernance(governance => governance.AddAuditSink(X11Client.OWNER, "judge", _judge));
		builder.UseApprover(X11Client.OWNER, _judge);
		builder.UsePublicKeyVerifier(X11Client.OWNER, new Restricted());
		builder.ConfigureForwarding(forwarding =>
		{
			_ = forwarding.AddForwardingPolicy(X11Client.OWNER, "judge", _judge);
			_ = forwarding.RemoveForwardingListenerFactory(X11Client.OWNER, SshX11ListenerFactory.PROTOCOL_NAME).AddForwardingListenerFactory(X11Client.OWNER, _factory);
		});
	}

	private async Task<bool> RequestAsync(bool restricted = false, CancellationToken cancellationToken = default)
	{
		await using X11Server server = await X11Server.StartAsync(permitted: true, cancellationToken, configure: Configure);
		await using X11Client client = new(server.Connector, x11Forwarding: false);
		using SshEcdsaPrivateKey key = new(ECDsa.Create(ECCurve.NamedCurves.nistP256));
		ISshConnection connection = await client.ConnectAsync(cancellationToken, restricted ? new SshPublicKeyAuthenticationMethod(key) : null);
		await using ISshChannel session = await connection.OpenChannelAsync("session", cancellationToken: cancellationToken);
		byte[] data = new PeerDataWriter()
			.WriteBoolean(false).WriteString("MIT-MAGIC-COOKIE-1").WriteString("00112233445566778899aabbccddeeff").WriteUInt32(0).ToArray();

		return await session.SendRequestAsync(new SshRequest("x11-req", data, WantReply: true), cancellationToken);
	}

	// Records the forwarding events and what was decided about them; the rest of a connection's trail is left out.
	private sealed class Judge : ISshForwardingPolicy, ISshApprover, ISshAuditSink
	{
		private readonly ConcurrentQueue<string> _events = new();
		private int _asked;
		private int _judged;

		public Func<SshForwardingContext, SshForwardingDecision> Decides { get; set; } = static _ => SshForwardingDecision.Allow;

		public bool Approves { get; set; } = true;

		public bool RejectsForwarding { get; set; }

		public int Asked => Volatile.Read(ref _asked);

		public int Judged => Volatile.Read(ref _judged);

		public IReadOnlyList<string> Events => [.. _events];

		public ValueTask<SshForwardingDecision> AuthorizeAsync(SshForwardingContext context, CancellationToken cancellationToken = default)
		{
			Interlocked.Increment(ref _judged);

			return ValueTask.FromResult(Decides(context));
		}

		public ValueTask<SshApproval> ApproveAsync(SshApprovalRequest request, CancellationToken cancellationToken = default)
		{
			Interlocked.Increment(ref _asked);

			return ValueTask.FromResult(new SshApproval { Approved = Approves, Approver = "boss" });
		}

		public ValueTask WriteAsync(SshAuditEvent auditEvent, SshAuditChainLink? chain = null, CancellationToken cancellationToken = default)
		{
			if (RejectsForwarding && auditEvent.Type == SshAuditEventTypes.FORWARDING)
			{
				throw new IOException("The sink cannot write.");
			}

			// The allowance of the channel request itself is recorded as before and is not of the forwarding.
			if (auditEvent.Type == SshAuditEventTypes.FORWARDING
				|| (auditEvent.Type == SshAuditEventTypes.POLICY_DECISION
					&& (auditEvent.Outcome == SshAuditOutcome.Denied || auditEvent.Action == "approval")))
			{
				_events.Enqueue($"{auditEvent.Type}/{auditEvent.Action} {auditEvent.Outcome}");
			}

			return ValueTask.CompletedTask;
		}
	}

	// A listener factory that counts what it opened and what was closed again.
	private sealed class Factory : ISshForwardingListenerFactory
	{
		private int _opened;
		private int _closed;

		public string ProtocolName => SshX11ListenerFactory.PROTOCOL_NAME;

		public bool Fails { get; set; }

		public int Opened() => Volatile.Read(ref _opened);

		public int Closed() => Volatile.Read(ref _closed);

		public ValueTask<ISshForwardingListener> ListenAsync(SshForwardingEndpoint binding, CancellationToken cancellationToken = default)
		{
			if (Fails)
			{
				throw new IOException("No endpoint can be made.");
			}

			Interlocked.Increment(ref _opened);

			return ValueTask.FromResult<ISshForwardingListener>(new Listener(this, binding));
		}

		private sealed class Listener(Factory factory, SshForwardingEndpoint binding) : ISshForwardingListener
		{
			private int _disposed;

			public SshForwardingEndpoint Binding => binding with { Port = 6010 };

			public async ValueTask<ISshForwardedConnection> AcceptAsync(CancellationToken cancellationToken = default)
			{
				await Task.Delay(Timeout.Infinite, cancellationToken);

				throw new InvalidOperationException("Nothing connects.");
			}

			public ValueTask DisposeAsync()
			{
				if (Interlocked.Exchange(ref _disposed, 1) == 0)
				{
					Interlocked.Increment(ref factory._closed);
				}

				return ValueTask.CompletedTask;
			}
		}
	}

	// Accepts every key, with the attributes that forbid both kinds of forwarding.
	private sealed class Restricted : ISshPublicKeyVerifier
	{
		public ValueTask<SshPublicKeyVerification> VerifyAsync(SshPublicKeyAttempt attempt, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshPublicKeyVerification
			{
				Accepted = true,
				Options = [new SshAuthorizedKeyOption("agent", "", IsCritical: true), new SshAuthorizedKeyOption("x11", "", IsCritical: true)],
			});
	}
}
