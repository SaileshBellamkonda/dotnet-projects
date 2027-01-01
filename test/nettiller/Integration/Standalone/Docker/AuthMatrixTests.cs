// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;

using GoldBull.Ssh.Authentication;
using GoldBull.Ssh.Client.Authentication;
using GoldBull.Ssh.Client.Connections;

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// T2, lab rows: the authentication matrix against a real OpenSSH server that the test class owns and reconfigures: public keys (ECDSA and RSA, inline and from a file, with and without a
/// passphrase), keyboard-interactive only, a rotated password and an expired one. Each outcome was traced from the code and observed before it was asserted. <c>PerSourcePenalties no</c> is part of every
/// configuration the lab applies, because OpenSSH 10.3 penalizes a source address for failed logins and these rows fail on purpose from one address.
/// </summary>
/// <param name="fixture">The lab server of this class.</param>
[Trait("Category", "Docker")]
[Collection(SshLabCollection.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class AuthMatrixTests(SshLabFixture fixture) : IClassFixture<SshLabFixture>
{
	private const int TIMEOUT_MILLISECONDS = 240_000;

	private const string KEY_ONLY_PASSWORD_HINT = "PasswordAuthentication no";

	private static readonly string[] _keysOnly = [KEY_ONLY_PASSWORD_HINT, "KbdInteractiveAuthentication no"];

	private static readonly string[] _keyboardInteractiveOnly = ["UsePAM yes", KEY_ONLY_PASSWORD_HINT, "KbdInteractiveAuthentication yes"];

	#region Public key

	/// <summary>
	/// Verifies public key authentication for every kind of key NetTiller is given: ECDSA and RSA keys, traditional PEM and encrypted PKCS#8, inline (<c>PrivateKey</c>) and from a file (<c>PrivateKeyPath</c>),
	/// with and without a passphrase. The server accepts keys only, so a password fallback cannot hide a failure, and the log of the server must name the fingerprint of the very key each client used.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task PublicKey_EveryKindAndSource_AuthenticatesWhenPasswordLoginIsOff()
	{
		// Arrange
		SshLab lab = await fixture.RequireAsync();
		CancellationToken testToken = TestContext.Current.CancellationToken;
		using LabTempDirectory directory = new();

		try
		{
			await lab.ApplySshdConfigAsync(_keysOnly, testToken);
			int otherLoginsBefore = await lab.CountLogAsync("Accepted password|Accepted keyboard-interactive", testToken);
			(string Name, LabKey Key, string? Passphrase, bool FromFile)[] cases =
			[
				("ecdsa pem inline", await lab.GenerateClientKeyAsync("ecdsa", pem: true, cancellationToken: testToken), null, false),
				("ecdsa pem file", await lab.GenerateClientKeyAsync("ecdsa", pem: true, cancellationToken: testToken), null, true),
				("rsa pem inline", await lab.GenerateClientKeyAsync("rsa", pem: true, cancellationToken: testToken), null, false),
				("rsa pem file", await lab.GenerateClientKeyAsync("rsa", pem: true, cancellationToken: testToken), null, true),
				("ecdsa pkcs8 passphrase inline", (await lab.GenerateClientKeyAsync("ecdsa", pem: true, cancellationToken: testToken)).Protect("nt-pass-ecdsa"), "nt-pass-ecdsa", false),
				("rsa pkcs8 passphrase inline", (await lab.GenerateClientKeyAsync("rsa", pem: true, cancellationToken: testToken)).Protect("nt-pass-rsa"), "nt-pass-rsa", false),
				("rsa pkcs8 passphrase file", (await lab.GenerateClientKeyAsync("rsa", pem: true, cancellationToken: testToken)).Protect("nt-pass-rsa-file"), "nt-pass-rsa-file", true),
			];

			// Act
			List<string> failures = [];
			foreach ((string name, LabKey key, string? passphrase, bool fromFile) in cases)
			{
				using LabClient client = KeyClient(lab, key, passphrase, fromFile ? directory.WritePrivateFile($"{key.Fingerprint[..8].Replace('/', '_')}.key", key.PrivateKey) : null);
				DeviceProbeResult probe = await client.Client.TestConnectionAsync(client.Target, testToken);
				if (!probe.Connected)
				{
					failures.Add($"{name}: probe {probe.ErrorKind}: {probe.Error}");
					continue;
				}

				CommandResult user = await client.Client.SendCommandAsync(client.Target, "id -un", cancellationToken: testToken);
				if (!string.Equals(user.Output.Trim(), SshLabScripts.USER, StringComparison.Ordinal))
				{
					failures.Add($"{name}: id -un printed '{user.Output.Trim()}'");
				}
			}

			// Assert
			Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
			foreach ((string name, LabKey key, _, _) in cases)
			{
				// Two logins per key (the probe and the command): the server saw the key, not a password.
				int accepted = await lab.WaitForLogCountAsync($"Accepted publickey for {SshLabScripts.USER} .*SHA256:{Regex.Escape(key.Fingerprint)}", 2, testToken);
				Assert.True(accepted == 2, $"{name}: the server logged {accepted} public key logins for {key.Fingerprint}, not 2.");
			}

			Assert.Equal(otherLoginsBefore, await lab.CountLogAsync("Accepted password|Accepted keyboard-interactive", testToken));
		}
		finally
		{
			await lab.RestoreAsync(CancellationToken.None);
		}
	}

	/// <summary>
	/// Verifies that a passphrase-protected key with the wrong passphrase fails before any connection is made, with a <see cref="DeviceAuthenticationException"/> that names neither the passphrase nor any
	/// byte of the key, in its message, in the exception it carries, or in what the client logged; and that the server never saw a connection.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task PublicKey_WithTheWrongPassphrase_FailsToLoadTheKeyWithoutRevealingAnything()
	{
		// Arrange
		SshLab lab = await fixture.RequireAsync();
		CancellationToken testToken = TestContext.Current.CancellationToken;
		const string WRONG = "nt-wrong-passphrase";

		try
		{
			await lab.ApplySshdConfigAsync(_keysOnly, testToken);
			LabKey key = await lab.GenerateClientKeyAsync("ecdsa", pem: true, cancellationToken: testToken);
			key = key.Protect("nt-right-passphrase");
			using LabClient client = KeyClient(lab, key, WRONG);

			// The reload connects too (its key scans): the count starts once those lines are in the log.
			await lab.SyncLogAsync(testToken);
			int closedBefore = await lab.CountLogAsync("Connection closed by|Accepted|Failed", testToken);

			// Act
			DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => client.Client.SendCommandAsync(client.Target, "id -un", cancellationToken: testToken));
			DeviceProbeResult probe = await client.Client.TestConnectionAsync(client.Target, testToken);
			await lab.SyncLogAsync(testToken);

			// Assert
			Assert.Contains("Failed to load the configured private key", failure.Message, StringComparison.Ordinal);
			Assert.False(probe.Connected);
			Assert.Equal(nameof(DeviceAuthenticationException), probe.ErrorKind);
			string everything = failure + "\n" + probe.Error + "\n" + string.Join('\n', client.Logs.Entries);
			Assert.DoesNotContain(WRONG, everything, StringComparison.Ordinal);
			Assert.DoesNotContain("nt-right-passphrase", everything, StringComparison.Ordinal);
			Assert.DoesNotContain(key.PrivateKey.Split('\n')[1], everything, StringComparison.Ordinal);

			// The marker connection of SyncLogAsync is the one new line; nothing else may have reached the server.
			Assert.Equal(closedBefore + 1, await lab.CountLogAsync("Connection closed by|Accepted|Failed", testToken));
		}
		finally
		{
			await lab.RestoreAsync(CancellationToken.None);
		}
	}

	/// <summary>
	/// Verifies the refusal of a key the server does not know, and the fall-through to the password: a client with only that key is refused with a <see cref="DeviceAuthenticationException"/>; a client that also
	/// has the password (the server accepts both) logs in with the password, which the server's log confirms.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task PublicKey_NotKnownToTheServer_IsRefused_AndTheConfiguredPasswordIsUsedInstead()
	{
		// Arrange
		SshLab lab = await fixture.RequireAsync();
		CancellationToken testToken = TestContext.Current.CancellationToken;

		try
		{
			LabKey key = await lab.GenerateClientKeyAsync("ecdsa", pem: true, cancellationToken: testToken);
			_ = await lab.ExecAsync($": > {SshLabScripts.AUTHORIZED_KEYS}", testToken);
			using LabClient keyOnly = KeyClient(lab, key);
			using LabClient keyAndPassword = KeyClient(lab, key, withPassword: true);
			int passwordLogins = await lab.CountLogAsync("Accepted password", testToken);
			int keyLogins = await lab.CountLogAsync("Accepted publickey", testToken);

			// Act
			DeviceAuthenticationException refused = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => keyOnly.Client.SendCommandAsync(keyOnly.Target, "id -un", cancellationToken: testToken));
			CommandResult viaPassword = await keyAndPassword.Client.SendCommandAsync(keyAndPassword.Target, "id -un", cancellationToken: testToken);

			// Assert
			Assert.Contains("Authentication to", refused.Message, StringComparison.Ordinal);
			Assert.Equal(SshLabScripts.USER, viaPassword.Output.Trim());
			_ = await lab.WaitForLogCountAsync("Accepted password", passwordLogins + 1, testToken);
			Assert.Equal(keyLogins, await lab.CountLogAsync("Accepted publickey", testToken));
		}
		finally
		{
			await lab.RestoreAsync(CancellationToken.None);
		}
	}

	/// <summary>
	/// Verifies the converse: a client that has only a password is refused by a server that accepts keys only, quickly and with a <see cref="DeviceAuthenticationException"/> (not a hang or a connection
	/// error), and the probe reports the same as data.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Password_AgainstAServerThatAcceptsKeysOnly_IsRefused()
	{
		// Arrange
		SshLab lab = await fixture.RequireAsync();
		CancellationToken testToken = TestContext.Current.CancellationToken;

		try
		{
			await lab.ApplySshdConfigAsync(_keysOnly, testToken);
			using LabClient client = LabClient.Create(lab.Target);

			// Act
			DeviceProbeResult probe = await client.Client.TestConnectionAsync(client.Target, testToken);
			DeviceAuthenticationException refused = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => client.Client.SendCommandAsync(client.Target, "id -un", cancellationToken: testToken));

			// Assert
			Assert.False(probe.Connected);
			Assert.Equal(nameof(DeviceAuthenticationException), probe.ErrorKind);
			Assert.Contains("Authentication to", refused.Message, StringComparison.Ordinal);
			Assert.True(probe.Duration < TimeSpan.FromSeconds(10), $"The refusal took {probe.Duration}.");
		}
		finally
		{
			await lab.RestoreAsync(CancellationToken.None);
		}
	}

	#endregion

	#region Keyboard-interactive

	/// <summary>
	/// Verifies a server that accepts keyboard-interactive (PAM) and nothing else: the password is given to the prompt and the client connects; with <c>AllowKeyboardInteractive</c> off, with a wrong
	/// password, and with a key and no password it is refused with a <see cref="DeviceAuthenticationException"/> (a key-only client has no keyboard-interactive method at all).
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task KeyboardInteractiveOnly_AcceptsThePasswordAnswerAndNothingElse()
	{
		// Arrange
		SshLab lab = await fixture.RequireAsync();
		CancellationToken testToken = TestContext.Current.CancellationToken;

		try
		{
			await lab.ApplySshdConfigAsync(_keyboardInteractiveOnly, testToken);
			LabKey key = await lab.GenerateClientKeyAsync("ecdsa", pem: true, cancellationToken: testToken);
			_ = await lab.ExecAsync($": > {SshLabScripts.AUTHORIZED_KEYS}", testToken);
			using LabClient accepted = LabClient.Create(lab.Target);
			using LabClient disallowed = LabClient.Create(lab.Target, configureSsh: ssh => ssh.AllowKeyboardInteractive = false);
			using LabClient wrongPassword = LabClient.Create(lab.Target, options => options.Password = "not-the-password");
			using LabClient keyOnly = KeyClient(lab, key);
			int loginsBefore = await lab.CountLogAsync("Accepted keyboard-interactive/pam", testToken);

			// Act
			CommandResult user = await accepted.Client.SendCommandAsync(accepted.Target, "id -un", cancellationToken: testToken);
			DeviceAuthenticationException noMethod = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => disallowed.Client.SendCommandAsync(disallowed.Target, "id -un", cancellationToken: testToken));
			DeviceAuthenticationException badPassword = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => wrongPassword.Client.SendCommandAsync(wrongPassword.Target, "id -un", cancellationToken: testToken));
			DeviceAuthenticationException noPassword = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => keyOnly.Client.SendCommandAsync(keyOnly.Target, "id -un", cancellationToken: testToken));

			// Assert
			Assert.Equal(SshLabScripts.USER, user.Output.Trim());
			Assert.All([noMethod, badPassword, noPassword], failure => Assert.Contains("Authentication to", failure.Message, StringComparison.Ordinal));
			Assert.Equal(loginsBefore + 1, await lab.WaitForLogCountAsync("Accepted keyboard-interactive/pam", loginsBefore + 1, testToken));
		}
		finally
		{
			await lab.RestoreAsync(CancellationToken.None);
		}
	}

	#endregion

	#region Rotated and expired passwords

	/// <summary>
	/// Verifies a password that was rotated on the server (<c>chpasswd</c>): the old one is refused with a <see cref="DeviceAuthenticationException"/> by the probe and by a command, each costing the server
	/// exactly one connection that fails authentication (the client does not retry a refused credential), a series of refusals does not lock the source address out (the lab turns the penalties off), and the new
	/// password works.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Password_RotatedOnTheServer_IsRefusedOncePerAttempt_AndTheNewPasswordWorks()
	{
		// Arrange
		SshLab lab = await fixture.RequireAsync();
		CancellationToken testToken = TestContext.Current.CancellationToken;
		const string ROTATED = "nt-lab-rotated-password-1";

		try
		{
			await lab.ApplySshdConfigAsync(["LogLevel INFO"], testToken);
			await lab.SetPasswordAsync(ROTATED, testToken);
			using LabClient oldPassword = LabClient.Create(lab.Target);
			using LabClient newPassword = LabClient.Create(lab.Target, options => options.Password = ROTATED);
			// Any method counts: a keyboard-interactive attempt with the same refused password would be a second failure of the account. A client that disconnects says so to the server, one that only closes the
			// socket does not, and sshd words the two differently.
			const string FAILED = "Failed [a-z/-]+( for)? ";
			const string ENDED = "(Connection closed by|Disconnected from) authenticating user";
			int failedBefore = await lab.CountLogAsync(FAILED, testToken);
			int endedBefore = await lab.CountLogAsync(ENDED, testToken);

			// Act
			DeviceProbeResult probe = await oldPassword.Client.TestConnectionAsync(oldPassword.Target, testToken);
			DeviceAuthenticationException refused = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => oldPassword.Client.SendCommandAsync(oldPassword.Target, "id -un", cancellationToken: testToken));
			_ = await lab.WaitForLogCountAsync(ENDED, endedBefore + 2, testToken);
			await lab.SyncLogAsync(testToken);
			int failedAfterTwo = await lab.CountLogAsync(FAILED, testToken);
			int endedAfterTwo = await lab.CountLogAsync(ENDED, testToken);
			for (int attempt = 0; attempt < 5; attempt++)
			{
				_ = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => oldPassword.Client.SendCommandAsync(oldPassword.Target, "id -un", cancellationToken: testToken));
			}

			await lab.SyncLogAsync(testToken);
			int failedAfterSeven = await lab.CountLogAsync(FAILED, testToken);
			int endedAfterSeven = await lab.CountLogAsync(ENDED, testToken);
			CommandResult worked = await newPassword.Client.SendCommandAsync(newPassword.Target, "id -un", cancellationToken: testToken);
			string effective = await lab.ExecAsync($"sshd.pam -T -f {SshLabScripts.CONFIG_FILE} | grep -i '^persourcepenalties '", testToken);

			// Assert
			Assert.False(probe.Connected);
			Assert.Equal(nameof(DeviceAuthenticationException), probe.ErrorKind);
			Assert.Contains("Authentication to", refused.Message, StringComparison.Ordinal);
			Assert.Equal(failedBefore + 2, failedAfterTwo);
			Assert.Equal(endedBefore + 2, endedAfterTwo);
			Assert.Equal(failedBefore + 7, failedAfterSeven);
			Assert.Equal(endedBefore + 7, endedAfterSeven);
			Assert.Equal(SshLabScripts.USER, worked.Output.Trim());
			Assert.Equal("persourcepenalties no", effective);
		}
		finally
		{
			await lab.RestoreAsync(CancellationToken.None);
		}
	}

	/// <summary>
	/// Verifies what NetTiller does with an expired password on a keyboard-interactive (PAM) server: the password answers the first prompt only, PAM's password-change prompt ("Current password" first) is presented to the handler
	/// and left unanswered, and the attempt ends as a <see cref="DeviceAuthenticationException"/> with the account exactly as it was.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The handler is <c>SshKeyboardInteractiveResponder</c>, which answers a password prompt with the account password and refuses every other prompt of the exchange: answering every prompt with the account password would type it into the password-change prompts (a PAM stack that accepts an
	/// unchanged password would let the probe set the password to itself, and a verification-code prompt would be answered with it too).
	/// </para>
	/// <para>
	/// The responder throws on the first refused prompt, so the recorder wraps NetTiller's own handler: it records every prompt
	/// after the handler ran (or threw) together with whether the prompt got a response. That is what makes "the password-change prompt was presented and not answered" an observation, and not the absence of a record. The exchange
	/// stops at the first refused prompt: when PAM sends its change prompts one per round (the likely case), "New password" and "Retype new password" are never presented, so the assertions do not ask for them. The assertion
	/// that the shadow entry is unchanged is weak on its own (PAM refuses to "change" a password to itself); it is kept as a guard, and the answered-prompt count is the evidence.
	/// </para>
	/// </remarks>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task KeyboardInteractive_WithAnExpiredPassword_AnswersOnlyTheFirstPromptAndIsRefused()
	{
		// Arrange
		SshLab lab = await fixture.RequireAsync();
		CancellationToken testToken = TestContext.Current.CancellationToken;
		List<(string Request, bool Answered)> prompts = [];

		try
		{
			await lab.ApplySshdConfigAsync(_keyboardInteractiveOnly, testToken);
			await lab.ExpirePasswordAsync(testToken);
			string shadowBefore = await lab.ReadShadowEntryAsync(testToken);
			using LabClient client = LabClient.Create(lab.Target, configureSsh: ssh => ssh.ConfigureConnectionIdentity = identity => RecordPrompts(identity, prompts));

			// Act
			DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => client.Client.SendCommandAsync(client.Target, "id -un", cancellationToken: testToken));
			string shadowAfter = await lab.ReadShadowEntryAsync(testToken);

			// Assert
			Assert.Contains("Authentication to", failure.Message, StringComparison.Ordinal);
			lock (prompts)
			{
				Assert.True(prompts.Count >= 2, $"Expected the password prompt and PAM's password-change prompt to be presented; saw: {string.Join(" | ", prompts.Select(static prompt => prompt.Request))}");
				Assert.True(prompts[0].Answered, $"The first prompt '{prompts[0].Request}' was left unanswered.");
				Assert.Equal(1, prompts.Count(static prompt => prompt.Answered));
				Assert.Contains(prompts.Skip(1), static prompt => prompt.Request.Contains("password", StringComparison.OrdinalIgnoreCase) && !prompt.Answered);
			}

			// PAM would also have refused to "change" the password to itself, so this alone proves little; the count above is the evidence.
			Assert.Equal(shadowBefore, shadowAfter);
		}
		finally
		{
			await lab.RestoreAsync(CancellationToken.None);
		}
	}


	// NetTiller's own handler throws on a refused round, so it is wrapped and not followed: every prompt is recorded with whether it got an answer.
	private static SshConnectionIdentity RecordPrompts(SshConnectionIdentity identity, List<(string Request, bool Answered)> prompts)
	{
		// Neither is null: the handler field is private to the method type, and the factory always sets the credentials before the identity hook runs.
		FieldInfo handler = typeof(SshKeyboardInteractiveAuthenticationMethod).GetField("_handler", BindingFlags.Instance | BindingFlags.NonPublic)!;
		SshCredentialSet credentials = identity.Credentials!;
		return identity with
		{
			Credentials = new SshCredentialSet
			{
				Methods =
				[
					.. credentials.Methods.Select(method => method is SshKeyboardInteractiveAuthenticationMethod interactive
						? new SshKeyboardInteractiveAuthenticationMethod(new PromptRecorder((ISshPromptHandler)handler.GetValue(interactive)!, prompts))
						: method),
				],
			},
		};
	}

	private sealed class PromptRecorder(ISshPromptHandler netTiller, List<(string Request, bool Answered)> prompts) : ISshPromptHandler
	{
		public async ValueTask<IReadOnlyList<char[]>?> AnswerAsync(SshPromptRequest request, CancellationToken cancellationToken = default)
		{
			IReadOnlyList<char[]>? answers = null;
			try
			{
				answers = await netTiller.AnswerAsync(request, cancellationToken);
				return answers;
			}
			finally
			{
				lock (prompts)
				{
					prompts.AddRange(request.Round.Prompts.Select((prompt, index) => (prompt.Text, answers is not null && index < answers.Count && answers[index].Length > 0)));
				}
			}
		}
	}

	/// <summary>
	/// Verifies what NetTiller does with an expired password on a server without PAM (the default of this image), traced and observed: the password login is accepted, then the server runs <c>passwd</c> in place of the shell and
	/// asks for the old password, so no prompt ever appears. The open ends as soon as that question has arrived, with a <see cref="DeviceAuthenticationException"/> (not retriable) and long before the 20 second wait for the first
	/// output. The enable secret (here equal to the password) is never typed into <c>passwd</c>: the shadow entry is byte-identical afterwards, and the session transcript holds no masked secret and neither the password nor the
	/// secret appear in what the client logged or threw.
	/// </summary>
	/// <remarks>
	/// The only write of the open is the Enter key every open starts with. The transcript shows it echoed before the question, the question is still the last thing on the screen, and the account is unchanged.
	/// A server with PAM asks through keyboard-interactive instead (see <see cref="KeyboardInteractive_WithAnExpiredPassword_AnswersOnlyTheFirstPromptAndIsRefused"/>).
	/// </remarks>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Password_Expired_FailsAtOnceAsAnAuthenticationFailure_AndNothingIsTypedIntoPasswd()
	{
		// Arrange
		SshLab lab = await fixture.RequireAsync();
		CancellationToken testToken = TestContext.Current.CancellationToken;
		using LabTempDirectory sessionLogs = new();

		try
		{
			await lab.ExpirePasswordAsync(testToken);
			string shadowBefore = await lab.ReadShadowEntryAsync(testToken);
			using LabClient client = LabClient.Create(lab.Target, options =>
			{
				options.PrivilegedModeSecret = lab.Target.Secret;
				options.SessionLogDirectory = sessionLogs.Path;
			});
			int acceptedBefore = await lab.CountLogAsync("Accepted password", testToken);
			long start = Stopwatch.GetTimestamp();

			// Act
			DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => client.Client.SendCommandAsync(client.Target, "id -un", cancellationToken: testToken));
			TimeSpan elapsed = Stopwatch.GetElapsedTime(start);
			int expiredLines = await lab.WaitForLogCountAsync("User nt password has expired", 1, testToken);
			int accepted = await lab.WaitForLogCountAsync("Accepted password", acceptedBefore + 1, testToken);
			string shadowAfter = await lab.ReadShadowEntryAsync(testToken);

			// Assert
			Assert.InRange(elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(10));
			Assert.False(failure.IsRetriable);
			Assert.Equal(NetTillerFailureKind.AuthenticationFailed, failure.FailureKind);
			Assert.Contains("has expired", failure.Message, StringComparison.Ordinal);
			Assert.True(expiredLines >= 1);
			Assert.Equal(acceptedBefore + 1, accepted);
			Assert.Equal(shadowBefore, shadowAfter);
			string transcript = sessionLogs.ReadTranscriptText();
			Assert.Contains("Your password has expired", transcript, StringComparison.Ordinal);
			Assert.Contains("Current password:", transcript, StringComparison.Ordinal);
			Assert.DoesNotContain("********", transcript, StringComparison.Ordinal);
			string everything = failure + "\n" + transcript + "\n" + string.Join('\n', client.Logs.Entries);
			Assert.DoesNotContain(lab.Target.Password, everything.Replace("Current password:", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);
		}
		finally
		{
			await lab.RestoreAsync(CancellationToken.None);
		}
	}

	#endregion

	/// <summary>Creates a client that logs in with a private key (inline, or from a file), with no password unless asked, no enable secret, and the same pin and timeouts as every lab client.</summary>
	private static LabClient KeyClient(SshLab lab, LabKey key, string? passphrase = null, string? file = null, bool withPassword = false) =>
		LabClient.Create(lab.Target, options =>
		{
			options.Password = withPassword ? lab.Target.Password : null;
			options.PrivilegedModeSecret = null;
			options.PrivateKeyPassphrase = passphrase;
			if (file is null)
			{
				options.PrivateKey = key.PrivateKey;
			}
			else
			{
				options.PrivateKeyPath = file;
			}
		});
}
