// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Fixtures;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// The authentication matrix against a real OpenSSH server: password, public keys of both kinds with and without a passphrase, a key the server does not know, and keyboard-interactive
/// (PAM). The server logs in the container are the second witness: a key login must be a key login in the log of <c>sshd</c>, not a password fallback.
/// </summary>
/// <param name="fixture">The container of the Docker tier.</param>
[Trait("Category", "Docker")]
[Collection(OpenSshCollection.NAME)]
public sealed class OpenSshAuthenticationTests(OpenSshLabFixture fixture)
{
	private const int TIMEOUT_MILLISECONDS = 240_000;

	private static readonly string[] _keysOnly = ["PasswordAuthentication no", "KbdInteractiveAuthentication no"];

	private static readonly string[] _keyboardInteractiveOnly = ["UsePAM yes", "PasswordAuthentication no", "KbdInteractiveAuthentication yes"];

	/// <summary>A password login opens a shell that answers, and the server logs a password login.</summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Password_OpensAShellThatAnswers()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		SshLab lab = await fixture.RequireAsync();
		int before = await lab.CountLogAsync("Accepted password for", ct);

		await AuthenticationScenarios.PasswordLoginAsync(OpenSshLabFixture.EndpointOf(lab), ct);

		Assert.Equal(before + 1, await lab.WaitForLogCountAsync("Accepted password for", before + 1, ct));
	}

	/// <summary>A wrong password is refused with an authentication failure that does not repeat it, and the server counts one failed login for the attempt.</summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task WrongPassword_IsRefused_OnceAndWithoutRevealingIt()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		SshLab lab = await fixture.RequireAsync();

		try
		{
			await lab.ApplySshdConfigAsync(["LogLevel INFO"], ct);
			int before = await lab.CountLogAsync("Failed password for", ct);

			await AuthenticationScenarios.WrongPasswordIsRefusedAsync(OpenSshLabFixture.EndpointOf(lab), ct);

			// The transport does not retry a refused credential: the attempt costs the server exactly one failed login.
			Assert.Equal(before + 1, await lab.WaitForLogCountAsync("Failed password for", before + 1, ct));
			await lab.SyncLogAsync(ct);
			Assert.Equal(before + 1, await lab.CountLogAsync("Failed password for", ct));
		}
		finally
		{
			await lab.RestoreAsync(CancellationToken.None);
		}
	}

	/// <summary>
	/// A public key logs in for every kind the container can make: ed25519 and RSA, the OpenSSH format and the PEM format, with and without a passphrase. The server accepts keys only and no
	/// request carries a password, so a fallback cannot hide a failure; the log names the fingerprint of the very key each login used.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task PublicKey_EveryKindAndFormat_AuthenticatesWhenPasswordLoginIsOff()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		SshLab lab = await fixture.RequireAsync();

		try
		{
			await lab.ApplySshdConfigAsync(_keysOnly, ct);
			SshScenarioEndpoint endpoint = OpenSshLabFixture.EndpointOf(lab);
			int passwordLoginsBefore = await lab.CountLogAsync("Accepted password|Accepted keyboard-interactive", ct);
			(string Name, LabKey Key, string? Passphrase)[] cases =
			[
				("ed25519", await lab.GenerateClientKeyAsync("ed25519", cancellationToken: ct), null),
				("rsa openssh-format", await lab.GenerateClientKeyAsync("rsa", cancellationToken: ct), null),
				("rsa pem", await lab.GenerateClientKeyAsync("rsa", pem: true, cancellationToken: ct), null),
				("ed25519 passphrase", await lab.GenerateClientKeyAsync("ed25519", "nt-pass-ed25519", cancellationToken: ct), "nt-pass-ed25519"),
				("rsa pem passphrase", await lab.GenerateClientKeyAsync("rsa", "nt-pass-rsa-pem", pem: true, cancellationToken: ct), "nt-pass-rsa-pem"),
				("rsa openssh-format passphrase", await lab.GenerateClientKeyAsync("rsa", "nt-pass-rsa-ssh", cancellationToken: ct), "nt-pass-rsa-ssh"),
			];

			List<string> failures = [];
			foreach ((string name, LabKey key, string? passphrase) in cases)
			{
				ClientKeyMaterial material = ClientKeyMaterial.FromExisting(key.PrivateKey, passphrase);
				try
				{
					if (passphrase is null)
					{
						await AuthenticationScenarios.KeyLoginAsync(endpoint, material, ct);
					}
					else
					{
						await AuthenticationScenarios.KeyWithPassphraseLoginAsync(endpoint, material, ct);
					}
				}
				catch (Exception ex) when (ex is not OperationCanceledException)
				{
					failures.Add($"{name}: {ex.GetType().Name}: {ex.Message}");
				}
			}

			Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
			foreach ((string name, LabKey key, _) in cases)
			{
				int accepted = await lab.WaitForLogCountAsync($"Accepted publickey for {SshLabScripts.USER} .*SHA256:{Regex.Escape(key.Fingerprint)}", 1, ct);
				Assert.True(accepted == 1, $"{name}: the server logged {accepted} public key logins for {key.Fingerprint}, not 1.");
			}

			Assert.Equal(passwordLoginsBefore, await lab.CountLogAsync("Accepted password|Accepted keyboard-interactive", ct));
		}
		finally
		{
			await lab.RestoreAsync(CancellationToken.None);
		}
	}

	/// <summary>
	/// A key the server does not know is refused with an authentication failure that does not carry the key; a key with the wrong passphrase cannot be loaded, fails the same way without the
	/// passphrase or the key in the message, and never reaches the server (its log holds only the marker connection the test makes to read it).
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task PublicKey_UnknownOrWithTheWrongPassphrase_IsRefused_AndTheWrongPassphraseNeverReachesTheServer()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		SshLab lab = await fixture.RequireAsync();

		try
		{
			await lab.ApplySshdConfigAsync(_keysOnly, ct);
			SshScenarioEndpoint endpoint = OpenSshLabFixture.EndpointOf(lab);
			LabKey protectedKey = await lab.GenerateClientKeyAsync("ed25519", "nt-right-passphrase", cancellationToken: ct);
			LabKey unknown = await lab.GenerateClientKeyAsync("ed25519", cancellationToken: ct);
			_ = await lab.ExecAsync($": > {SshLabScripts.AUTHORIZED_KEYS}", ct);

			// The reload connects too (its key scans): the count starts once those lines are in the log.
			await lab.SyncLogAsync(ct);
			int connectionLinesBefore = await lab.CountLogAsync("Connection closed by|Accepted|Failed", ct);

			await AuthenticationScenarios.WrongPassphraseIsRefusedAsync(endpoint, ClientKeyMaterial.FromExisting(protectedKey.PrivateKey, "nt-right-passphrase"), ct);
			await lab.SyncLogAsync(ct);
			int connectionLinesAfterPassphrase = await lab.CountLogAsync("Connection closed by|Accepted|Failed", ct);
			await AuthenticationScenarios.UnknownKeyIsRefusedAsync(endpoint, ClientKeyMaterial.FromExisting(unknown.PrivateKey), ct);

			// The marker connection of SyncLogAsync is the one new line; the key that could not be loaded sent nothing.
			Assert.Equal(connectionLinesBefore + 1, connectionLinesAfterPassphrase);
		}
		finally
		{
			await lab.RestoreAsync(CancellationToken.None);
		}
	}

	/// <summary>
	/// A server that accepts keyboard-interactive (PAM) and nothing else: the password answers the prompt and the login works; with keyboard-interactive switched off in the options, or with a
	/// key and no password, the login is refused with an authentication failure.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task KeyboardInteractiveOnly_AcceptsThePasswordAnswerAndNothingElse()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		SshLab lab = await fixture.RequireAsync();

		try
		{
			await lab.ApplySshdConfigAsync(_keyboardInteractiveOnly, ct);
			SshScenarioEndpoint endpoint = OpenSshLabFixture.EndpointOf(lab);
			LabKey key = await lab.GenerateClientKeyAsync("ed25519", cancellationToken: ct);
			_ = await lab.ExecAsync($": > {SshLabScripts.AUTHORIZED_KEYS}", ct);
			int before = await lab.CountLogAsync("Accepted keyboard-interactive/pam", ct);

			await AuthenticationScenarios.KeyboardInteractiveOnlyAsync(endpoint, ct);
			_ = await Assert.ThrowsAsync<DeviceAuthenticationException>(async () => await SshHarness.Factory(endpoint.Pinned()).CreateAsync(endpoint.Request(password: "not-the-password"), ct));
			_ = await Assert.ThrowsAsync<DeviceAuthenticationException>(async () => await SshHarness.Factory(endpoint.Pinned()).CreateAsync(endpoint.Request(withPassword: false, privateKey: key.PrivateKey), ct));

			Assert.Equal(before + 1, await lab.WaitForLogCountAsync("Accepted keyboard-interactive/pam", before + 1, ct));
		}
		finally
		{
			await lab.RestoreAsync(CancellationToken.None);
		}
	}

	/// <summary>
	/// An expired password on a keyboard-interactive (PAM) server: the password answers the first prompt only, the password-change prompt that follows is not answered, and the attempt ends as an
	/// authentication failure with the account exactly as it was. (That the password is typed at most once is proven by the unit tests of the responder; this is the same rule met by a real PAM stack.)
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task KeyboardInteractive_WithAnExpiredPassword_IsRefused_AndTheAccountIsUnchanged()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		SshLab lab = await fixture.RequireAsync();

		try
		{
			await lab.ApplySshdConfigAsync(_keyboardInteractiveOnly, ct);
			await lab.ExpirePasswordAsync(ct);
			string shadowBefore = await lab.ReadShadowEntryAsync(ct);
			SshScenarioEndpoint endpoint = OpenSshLabFixture.EndpointOf(lab);
			int acceptedBefore = await lab.CountLogAsync("Accepted", ct);

			DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(async () => await SshHarness.Factory(endpoint.Pinned()).CreateAsync(endpoint.Request(), ct));

			Assert.DoesNotContain(endpoint.Password, failure.ToString(), StringComparison.Ordinal);
			Assert.Equal(shadowBefore, await lab.ReadShadowEntryAsync(ct));
			await lab.SyncLogAsync(ct);
			Assert.Equal(acceptedBefore, await lab.CountLogAsync("Accepted", ct));
		}
		finally
		{
			await lab.RestoreAsync(CancellationToken.None);
		}
	}
}
