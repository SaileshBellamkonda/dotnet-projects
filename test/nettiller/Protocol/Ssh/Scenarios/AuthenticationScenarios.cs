// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// The authentication matrix: what logs in and what does not, and that a refusal says nothing a log or a bug report must not carry. A scenario has no test-framework attribute or ambient
/// context, so the same scenario runs against an in-process server and a container.
/// </summary>
internal static class AuthenticationScenarios
{
	private static readonly TimeSpan _readTimeout = TimeSpan.FromSeconds(20);

	/// <summary>A password login opens a shell that answers.</summary>
	internal static async Task PasswordLoginAsync(SshScenarioEndpoint endpoint, CancellationToken cancellationToken)
	{
		await using IDeviceTransport transport = await SshHarness.Factory(endpoint.Pinned()).CreateAsync(endpoint.Request(), cancellationToken);

		await AssertShellAnswersAsync(transport, cancellationToken);
	}

	/// <summary>A private key without a passphrase logs in, with no password in the request.</summary>
	internal static async Task KeyLoginAsync(SshScenarioEndpoint endpoint, ClientKeyMaterial key, CancellationToken cancellationToken)
	{
		await using IDeviceTransport transport = await SshHarness.Factory(endpoint.Pinned())
			.CreateAsync(endpoint.Request(withPassword: false, privateKey: key.PrivateKey), cancellationToken);

		await AssertShellAnswersAsync(transport, cancellationToken);
	}

	/// <summary>A private key protected by a passphrase logs in when the request carries the passphrase.</summary>
	internal static async Task KeyWithPassphraseLoginAsync(SshScenarioEndpoint endpoint, ClientKeyMaterial key, CancellationToken cancellationToken)
	{
		Assert.NotNull(key.Passphrase);
		await using IDeviceTransport transport = await SshHarness.Factory(endpoint.Pinned())
			.CreateAsync(endpoint.Request(withPassword: false, privateKey: key.PrivateKey, passphrase: key.Passphrase), cancellationToken);

		await AssertShellAnswersAsync(transport, cancellationToken);
	}

	/// <summary>A wrong password is an authentication failure that does not repeat the password.</summary>
	internal static async Task WrongPasswordIsRefusedAsync(SshScenarioEndpoint endpoint, CancellationToken cancellationToken)
	{
		const string wrong = "not-the-password-9f3a";

		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(
			async () => await SshHarness.Factory(endpoint.Pinned()).CreateAsync(endpoint.Request(password: wrong), cancellationToken));

		AssertNoSecret(failure, wrong, endpoint.Password);
	}

	/// <summary>A key the server does not know is an authentication failure that does not carry the key.</summary>
	internal static async Task UnknownKeyIsRefusedAsync(SshScenarioEndpoint endpoint, ClientKeyMaterial unknownKey, CancellationToken cancellationToken)
	{
		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(
			async () => await SshHarness.Factory(endpoint.Pinned()).CreateAsync(endpoint.Request(withPassword: false, privateKey: unknownKey.PrivateKey), cancellationToken));

		AssertNoSecret(failure, unknownKey.PrivateKey[30..90], endpoint.Password);
	}

	/// <summary>A key with the wrong passphrase cannot be loaded: an authentication failure that does not carry the passphrase or the parser's message.</summary>
	internal static async Task WrongPassphraseIsRefusedAsync(SshScenarioEndpoint endpoint, ClientKeyMaterial key, CancellationToken cancellationToken)
	{
		const string wrong = "wrong-passphrase-71c2";

		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(
			async () => await SshHarness.Factory(endpoint.Pinned()).CreateAsync(endpoint.Request(withPassword: false, privateKey: key.PrivateKey, passphrase: wrong), cancellationToken));

		AssertNoSecret(failure, wrong, key.Passphrase!, key.PrivateKey[40..100]);
	}

	/// <summary>A request with neither a password nor a key is refused before a socket is opened.</summary>
	internal static async Task NoMethodIsRefusedBeforeConnectingAsync(SshScenarioEndpoint endpoint, Func<int> acceptedConnections, CancellationToken cancellationToken)
	{
		int before = acceptedConnections();

		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(
			async () => await SshHarness.Factory(endpoint.Pinned()).CreateAsync(endpoint.Request(withPassword: false), cancellationToken));

		Assert.Contains("not configured", failure.Message, StringComparison.OrdinalIgnoreCase);
		Assert.Equal(before, acceptedConnections());
	}

	/// <summary>A request without a user name is refused before a socket is opened.</summary>
	internal static async Task NoUserNameIsRefusedBeforeConnectingAsync(SshScenarioEndpoint endpoint, Func<int> acceptedConnections, CancellationToken cancellationToken)
	{
		int before = acceptedConnections();

		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(
			async () => await SshHarness.Factory(endpoint.Pinned()).CreateAsync(SshHarness.Request(endpoint.Host, endpoint.Port, username: " "), cancellationToken));

		Assert.Contains("user name", failure.Message, StringComparison.OrdinalIgnoreCase);
		Assert.Equal(before, acceptedConnections());
	}

	/// <summary>Keyboard-interactive login works for a server that offers nothing else, and is refused when the options switch it off.</summary>
	internal static async Task KeyboardInteractiveOnlyAsync(SshScenarioEndpoint endpoint, CancellationToken cancellationToken)
	{
		SshOptions allowed = endpoint.Pinned();
		await using (IDeviceTransport transport = await SshHarness.Factory(allowed).CreateAsync(endpoint.Request(), cancellationToken))
		{
			await AssertShellAnswersAsync(transport, cancellationToken);
		}

		SshOptions refused = endpoint.Pinned();
		refused.AllowKeyboardInteractive = false;
		_ = await Assert.ThrowsAsync<DeviceAuthenticationException>(async () => await SshHarness.Factory(refused).CreateAsync(endpoint.Request(), cancellationToken));
	}

	internal static async Task AssertShellAnswersAsync(IDeviceTransport transport, CancellationToken cancellationToken)
	{
		Assert.True(transport.IsAlive);
		string token = "nt-" + Guid.NewGuid().ToString("N")[..12];
		await transport.WriteAsync("echo " + token + "\n", cancellationToken);
		string output = await SshHarness.ReadUntilAsync(transport, token, _readTimeout, cancellationToken);
		Assert.Contains(token, output, StringComparison.Ordinal);
	}

	private static void AssertNoSecret(Exception failure, params ReadOnlySpan<string> secrets)
	{
		string text = failure.ToString();
		foreach (string secret in secrets)
		{
			Assert.DoesNotContain(secret, text, StringComparison.Ordinal);
		}
	}
}
