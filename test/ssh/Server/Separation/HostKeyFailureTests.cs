// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Server.Doubles;

namespace GoldBull.Ssh.Server.Separation;

/// <summary>A host key provider that fails is its own failure, not a key exchange that ran.</summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class HostKeyFailureTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public HostKeyFailureTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Fact]
	[Trait("Case", "TC-SRVAUTH-018")]
	public async Task ProviderThatThrowsForItsArgument_IsNotAuditedAsAKeyExchange()
	{
		AuditRecorder audit = new();
		BrokenProvider provider = new();
		await using ServerHost host = await ServerHost.StartAsync(
			Token,
			builder =>
			{
				builder.AddHostKeyProvider(ServerHost.OWNER, "broken", provider);
				builder.ConfigureGovernance(governance => governance.AddAuditSink(ServerHost.OWNER, "test", audit));
			});
		// Only the connection meets the failure; the start has asked already.
		provider.Broken = true;

		await Assert.ThrowsAnyAsync<SshException>(() => ClientPeer.HandshakeAsync(host.Listener.Connect(), Token));
		await Waiting.UntilAsync(() => audit.Events.Any(static entry => entry.Type == SshAuditEventTypes.DISCONNECT), Token);

		Assert.DoesNotContain(audit.Events, static entry => entry.Type == SshAuditEventTypes.KEY_EXCHANGE);
	}

	private sealed class BrokenProvider : ISshHostKeyProvider
	{
		public bool Broken { get; set; }

		public ValueTask<IReadOnlyList<ISshSigner>> GetHostKeysAsync(CancellationToken cancellationToken = default) =>
			Broken ? throw new ArgumentException("The provider is broken.") : ValueTask.FromResult<IReadOnlyList<ISshSigner>>([]);
	}
}
