// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Audit.Tests.Doubles;

/// <summary>The nistp256 exchange under a name of its own; the server's side of it can be made to fail.</summary>
internal sealed class BreakingKeyExchange : ISshKeyExchangeAlgorithm, IDisposable
{
	private const string NAME = "breaking@tests.invalid";

	private readonly ServiceProvider _services = new ServiceCollection().AddSsh().Services.BuildServiceProvider();
	private readonly ISshKeyExchangeAlgorithm _inner;

	/// <summary>Set to make the server's next run fail.</summary>
	public volatile bool Fail;

	public BreakingKeyExchange() => _inner = _services.GetRequiredService<ISshRegistry>().KeyExchanges.TryGet(SshKeyExchangeNames.ECDH_SHA2_NISTP256, out ISshKeyExchangeAlgorithm? method)
		? method
		: throw new InvalidOperationException("The exchange is not there.");

	public string Name => NAME;

	public ISshHash Hash => _inner.Hash;

	public SshSharedSecretEncoding SharedSecretEncoding => _inner.SharedSecretEncoding;

	public SshServerProof ServerProof => _inner.ServerProof;

	public SshHostKeyCapabilities RequiredHostKeyCapabilities => _inner.RequiredHostKeyCapabilities;

	public int SecurityStrength => _inner.SecurityStrength;

	public IReadOnlyList<SshMessageDeclaration> Messages => _inner.Messages;

	/// <summary>Registers the method and makes it the only one offered.</summary>
	public void Only(ISshAlgorithmsBuilder algorithms) => algorithms
		.AddKeyExchange(AuditHost.OWNER, this)
		.UpdateAlgorithmOrder(AuditHost.OWNER, SshAlgorithmCategory.KeyExchange, static _ => [NAME]);

	public ValueTask<SshKeyExchangeResult> RunClientAsync(ISshClientKeyExchangeContext context, CancellationToken cancellationToken = default) =>
		_inner.RunClientAsync(context, cancellationToken);

	public ValueTask<SshKeyExchangeResult> RunServerAsync(ISshServerKeyExchangeContext context, CancellationToken cancellationToken = default) =>
		Fail
			? throw new SshException("The double fails.") { DisconnectReason = SshDisconnectReason.KeyExchangeFailed }
			: _inner.RunServerAsync(context, cancellationToken);

	public void Dispose() => _services.Dispose();
}
