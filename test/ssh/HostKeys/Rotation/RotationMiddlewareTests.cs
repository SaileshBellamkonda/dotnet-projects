// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: none (GoldBull design).

using GoldBull.Ssh.HostKeys.Rotation.Doubles;
using GoldBull.Ssh.Middleware;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Server.Middleware;

namespace GoldBull.Ssh.HostKeys.Rotation;

/// <summary>Server middleware and the proof of host keys.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Doubles live as long as the server of the test.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RotationMiddlewareTests : IDisposable
{
	// Both names of the request begin so.
	private const string PROOF = "hostkeys-prove";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly TestKey _current = TestKey.Ecdsa();
	private readonly TestKey _other = TestKey.Ecdsa();

	public RotationMiddlewareTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public void Dispose()
	{
		_timeout.Dispose();
		_current.Dispose();
		_other.Dispose();
	}

	[Fact]
	[Trait("Case", "TC-MWREQ-022")]
	public async Task ARefusedProof_KeepsTheStoredKeys_AndTheConnectionStaysUsable()
	{
		Refusing refusing = new();
		InMemoryCarrierConnector connector = new();
		RotationStore store = new(RotationHost.Known(_current));
		await using RotationServer server = await RotationServer.StartAsync(
			connector,
			[_current.Key, _other.Key],
			Token,
			also: builder => builder.AddMiddleware(RotationHost.OWNER, "refusing", refusing));
		await using RotationClient client = new(connector, store);

		await using ISshConnection connection = await client.ConnectAsync(Token);
		await refusing.Asked.Task.WaitAsync(Token);
		await RotationHost.SettleAsync(connection, Token);

		Assert.False(store.Holds(_other.Blob));
		Assert.True(store.Holds(_current.Blob));
		await RotationHost.SettleAsync(connection, Token);
	}

	private sealed class Refusing : ISshServerMiddleware<SshRequestMiddlewareContext>
	{
		public TaskCompletionSource Asked { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public ValueTask InvokeAsync(
			SshRequestMiddlewareContext context,
			SshMiddlewareNext<SshRequestMiddlewareContext> next,
			CancellationToken cancellationToken = default)
		{
			if (context.Name?.StartsWith(PROOF, StringComparison.Ordinal) != true)
			{
				return next(context, cancellationToken);
			}

			_ = Asked.TrySetResult();

			return ValueTask.CompletedTask;
		}
	}
}
