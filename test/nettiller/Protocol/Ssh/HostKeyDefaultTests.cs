// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections;
using System.Security.Cryptography;

using Microsoft.Extensions.Logging.Abstractions;

using Renci.SshNet;
using Renci.SshNet.Common;
using Renci.SshNet.Security;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// The host key handler on the paths that end in an exception: the SSH library starts every presented key as trusted, so a handler that stops before it decides must leave it untrusted.
/// </summary>
public sealed class HostKeyDefaultTests
{
	private const string HOST = "device.example.test";

	private const int PORT = 22;

	[Fact]
	public void OnHostKeyReceived_WhenLookingUpThePinThrows_LeavesTheKeyUntrusted()
	{
		// Arrange
		using PasswordAuthenticationMethod authentication = new("netops", "not-a-real-password");
		ConnectionInfo connectionInfo = new(HOST, PORT, "netops", authentication);
		using SshConnectionContext context = new(connectionInfo, HOST, PORT, SshHostKeyVerificationMode.Strict, new ThrowingPins(), [], NullLogger.Instance);
		using RSA rsa = RSA.Create(2048);
		using RsaKey key = new(rsa.ExportRSAPrivateKey());
		HostKeyEventArgs args = new(new KeyHostAlgorithm("ssh-rsa", key));

		// Act
		InvalidOperationException failure = Assert.Throws<InvalidOperationException>(() => context.OnHostKeyReceived(sender: null, args));

		// Assert
		Assert.Equal(ThrowingPins.MESSAGE, failure.Message);
		Assert.False(args.CanTrust);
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
