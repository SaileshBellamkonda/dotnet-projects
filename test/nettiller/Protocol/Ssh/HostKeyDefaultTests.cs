// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections;

using GoldBull.Ssh.Client.Connections;

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// The host key check on the path that ends in an exception: a check that stops before it decides must not let the client go on, so no credential leaves this side.
/// </summary>
[Collection(SshExclusiveCollection.NAME)]
public sealed class HostKeyDefaultTests
{
	[Fact]
	public async Task Connect_WhenLookingUpThePinThrows_SendsNoCredential()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: cancellationToken);
		using SshConnectionContext context = SshConnectionContextFactory.Create(
			CarrierServer.HOST,
			server.Port,
			new SshCredentials(CarrierServerOptions.DEFAULT_USER, CarrierServerOptions.DEFAULT_PASSWORD, null, null, null),
			new SshConnectionSettings(1, true, SshHostKeyVerificationMode.Strict, new ThrowingPins(), null, NullLogger.Instance),
			SshHarness.Stack.Registry);

		// Act
		_ = await Assert.ThrowsAnyAsync<Exception>(async () => await SshHarness.Stack.Client.ConnectAsync(context.Identity, cancellationToken));

		// Assert
		Assert.NotNull(context.HostKeyFingerprintSha256);
		Assert.Empty(server.AuthAttempts);
	}

	/// <summary>A set of pins whose lookup always fails.</summary>
	private sealed class ThrowingPins : IReadOnlyDictionary<string, string>
	{
		internal const string MESSAGE = "The pin lookup failed.";

		public string this[string key] => throw new InvalidOperationException(MESSAGE);

		public IEnumerable<string> Keys => throw new InvalidOperationException(MESSAGE);

		public IEnumerable<string> Values => throw new InvalidOperationException(MESSAGE);

		public int Count => throw new InvalidOperationException(MESSAGE);

		public bool ContainsKey(string key) => throw new InvalidOperationException(MESSAGE);

		public bool TryGetValue(string key, [MaybeNullWhen(false)] out string value) => throw new InvalidOperationException(MESSAGE);

		public IEnumerator<KeyValuePair<string, string>> GetEnumerator() => throw new InvalidOperationException(MESSAGE);

		IEnumerator IEnumerable.GetEnumerator() => throw new InvalidOperationException(MESSAGE);
	}
}
