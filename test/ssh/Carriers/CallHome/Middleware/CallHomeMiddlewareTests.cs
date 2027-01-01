// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: none (GoldBull design).

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Net;

using GoldBull.Ssh.Carriers.CallHome.Doubles;
using GoldBull.Ssh.Client.Middleware;
using GoldBull.Ssh.Middleware;

namespace GoldBull.Ssh.Carriers.CallHome.Middleware;

/// <summary>The connect middleware of a call home client is asked once the caller is known and before any credential.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The listener, the servers and the test's end close what is made.")]
public sealed class CallHomeMiddlewareTests : IDisposable
{
	private const string OWNER = "Contoso.Ssh.Tests";

	private static readonly IPAddress _home = IPAddress.Parse("192.0.2.10");

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly Gate _gate = new();
	private readonly Events _events = new();

	public CallHomeMiddlewareTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Fact]
	[Trait("Case", "TC-MWCLI-006")]
	public async Task TrustedCaller_IsAskedAboutOnceBeforeTheCredential_AndAnUnknownOneNever()
	{
		await using PeerSshServer known = new();
		await using PeerSshServer stranger = new();
		await using CallHomeHost host = await HostAsync(Registration.Of(known, "device-1"), Token);
		int credentials = -1;
		_gate.Asked = () => credentials = known.Passwords.Count;
		Task<SshConnection> serving = known.AcceptAsync(host.Source.Dial(_home), Token);

		await host.Listener.AcceptAsync(Token);
		await serving;

		SshConnectMiddlewareContext asked = Assert.Single(_gate.Calls);
		Assert.Equal((true, 0, "device-1"), (asked.CallHome, asked.Hop, asked.Identity!.HostName));
		Assert.Equal(0, credentials);

		Task<SshConnection> unknown = stranger.AcceptAsync(host.Source.Dial(_home), Token);
		await Assert.ThrowsAnyAsync<SshHostKeyException>(() => host.Listener.AcceptAsync(Token).AsTask());
		await Assert.ThrowsAnyAsync<Exception>(() => unknown);

		Assert.Single(_gate.Calls);
	}

	[Fact]
	[Trait("Case", "TC-MWCLI-007")]
	public async Task RefusedCaller_GetsNoCredentialAndIsClosed()
	{
		await using PeerSshServer server = new();
		await using CallHomeHost host = await HostAsync(Registration.Of(server, "device-1"), Token);
		_gate.Refuse = true;
		Task<SshConnection> serving = server.AcceptAsync(host.Source.Dial(_home), Token);

		await Assert.ThrowsAsync<SshClientMiddlewareRefusedException>(() => host.Listener.AcceptAsync(Token).AsTask());

		// The server waits for an authentication request, which the closed carrier never brings.
		await Assert.ThrowsAnyAsync<Exception>(() => serving);
		Assert.False(Token.IsCancellationRequested);
		Assert.Empty(server.Passwords);
		SshAuditEvent denied = Assert.Single(_events.All, static item => item.Outcome == SshAuditOutcome.Denied);
		Assert.Equal(SshAuditEventTypes.CONNECTION, denied.Type);
		Assert.EndsWith("gate", denied.Properties["middleware"], StringComparison.Ordinal);
	}

	private async Task<CallHomeHost> HostAsync(SshConnectionIdentity server, CancellationToken cancellationToken = default)
	{
		SshCallHomeListenerOptions options = new();
		options.Servers.Add(server);

		CallHomeHost host = new(options, builder =>
		{
			builder.ConfigureGovernance(governance => governance.AddAuditSink(OWNER, "test", _events));
			builder.AddMiddleware(OWNER, "gate", _gate);
		});
		await host.Listener.StartAsync(cancellationToken);

		return host;
	}

	private sealed class Gate : ISshClientMiddleware<SshConnectMiddlewareContext>
	{
		private readonly ConcurrentQueue<SshConnectMiddlewareContext> _calls = new();

		public IReadOnlyList<SshConnectMiddlewareContext> Calls => [.. _calls];

		public Action? Asked { get; set; }

		public bool Refuse { get; set; }

		public ValueTask InvokeAsync(
			SshConnectMiddlewareContext context,
			SshMiddlewareNext<SshConnectMiddlewareContext> next,
			CancellationToken cancellationToken = default)
		{
			_calls.Enqueue(context);
			Asked?.Invoke();

			return Refuse ? ValueTask.CompletedTask : next(context, cancellationToken);
		}
	}

	private sealed class Events : ISshAuditSink
	{
		private readonly ConcurrentQueue<SshAuditEvent> _events = new();

		public IReadOnlyList<SshAuditEvent> All => [.. _events];

		public ValueTask WriteAsync(SshAuditEvent auditEvent, SshAuditChainLink? chain = null, CancellationToken cancellationToken = default)
		{
			_events.Enqueue(auditEvent);

			return ValueTask.CompletedTask;
		}
	}
}
