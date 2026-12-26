// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Runtime.Versioning;
using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Keys;
using GoldBull.Ssh.Server.Authorization;

namespace GoldBull.Ssh.Server.Accounts.Root;

/// <summary>What the state of an account does to a login, over the wire.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SupportedOSPlatform("linux")]
[Collection(nameof(KeyHomes))]
public sealed class LoginStateTests
{
	// pam_nologin(8).
	private const string NOLOGIN = "/etc/nologin";

	/// <summary>TC-ACCOUNTS-060: a password login carries the account, and its session ends with the connection.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-060")]
	public async Task LoginState_Password_CarriesTheAccountAndItsSession()
	{
		KeyHomes.SkipUnlessContainer();
		PamSessions.Clear();
		await using LoginServer server = await LoginServer.StartAsync();

		IAsyncDisposable connection = await server.PasswordAsync(PamSessions.USER, PamSessions.PASSWORD);

		SshAuthenticatedUser user = Assert.Single(server.Users);
		Assert.Equal((PamSessions.USER, PamSessions.USER), (user.UserName, user.Account?.Name));
		Assert.Equal(["password"], user.Methods);
		Assert.Equal(["open_session " + PamSessions.USER], PamSessions.Lines());

		await connection.DisposeAsync();
		await PamSessions.WaitForAsync("close_session " + PamSessions.USER);
	}

	/// <summary>TC-ACCOUNTS-061: a locked password stops the password, and not a key.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-061")]
	public async Task LoginState_LockedPassword_AllowsAKey()
	{
		KeyHomes.SkipUnlessContainer();
		using SshEcdsaPrivateKey key = Authorize(PamSessions.LOCKED);
		await using LoginServer server = await LoginServer.StartAsync();

		await Assert.ThrowsAnyAsync<SshException>(() => server.PasswordAsync(PamSessions.LOCKED, PamSessions.PASSWORD));
		_ = await server.KeyAsync(PamSessions.LOCKED, key);

		Assert.Equal(["publickey"], Assert.Single(server.Users).Methods);
	}

	/// <summary>TC-ACCOUNTS-062: an expired password or account refuses a key login, and the trail says why.</summary>
	/// <param name="user">The account.</param>
	/// <param name="result">What pam_acct_mgmt(3) answers for it with the common stack of the system.</param>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Theory]
	[InlineData(PamSessions.EXPIRED_PASSWORD, 12)]
	[InlineData(PamSessions.EXPIRED_ACCOUNT, 7)]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-062")]
	public async Task LoginState_Expired_RefusesAKey(string user, int result)
	{
		KeyHomes.SkipUnlessContainer();
		PamSessions.Clear();
		using SshEcdsaPrivateKey key = Authorize(user);
		await using LoginServer server = await LoginServer.StartAsync();

		await Assert.ThrowsAnyAsync<SshException>(() => server.KeyAsync(user, key));

		Assert.Contains($"PAM refused the account with result {result}.", server.Refusals());
		Assert.Empty(PamSessions.Lines());
	}

	/// <summary>TC-ACCOUNTS-063: an expired password or account refuses the right password.</summary>
	/// <param name="user">The account.</param>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Theory]
	[InlineData(PamSessions.EXPIRED_PASSWORD)]
	[InlineData(PamSessions.EXPIRED_ACCOUNT)]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-063")]
	public async Task LoginState_Expired_RefusesThePassword(string user)
	{
		KeyHomes.SkipUnlessContainer();
		await using LoginServer server = await LoginServer.StartAsync();

		await Assert.ThrowsAnyAsync<SshException>(() => server.PasswordAsync(user, PamSessions.PASSWORD));
	}

	/// <summary>TC-ACCOUNTS-064: the file that stops logins stops them, since the service file names its module.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-064")]
	public async Task LoginState_NologinFile_RefusesTheLogin()
	{
		KeyHomes.SkipUnlessContainer();
		using SshEcdsaPrivateKey key = Authorize(PamSessions.USER);
		await using LoginServer server = await LoginServer.StartAsync();
		await File.WriteAllTextAsync(NOLOGIN, "No logins now.\n", TestContext.Current.CancellationToken);

		try
		{
			await Assert.ThrowsAnyAsync<SshException>(() => server.KeyAsync(PamSessions.USER, key));
			await Assert.ThrowsAnyAsync<SshException>(() => server.PasswordAsync(PamSessions.USER, PamSessions.PASSWORD));
		}
		finally
		{
			File.Delete(NOLOGIN);
		}

		_ = await server.KeyAsync(PamSessions.USER, key);
	}

	/// <summary>TC-ACCOUNTS-065: an account whose shell lets nobody in still logs in, for SFTP and forwarding.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-065")]
	public async Task LoginState_NologinShell_LogsIn()
	{
		KeyHomes.SkipUnlessContainer();
		await using LoginServer server = await LoginServer.StartAsync();

		_ = await server.PasswordAsync(PamSessions.CLOSED_SHELL, PamSessions.PASSWORD);

		Assert.Equal("/usr/sbin/nologin", Assert.Single(server.Users).Account?.Shell);
	}

	/// <summary>TC-ACCOUNTS-066: a named account with user id 0 logs in by a key and not by its password.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-066")]
	public async Task LoginState_NamedUserIdZero_LogsInByAKeyAlone()
	{
		KeyHomes.SkipUnlessContainer();
		using SshEcdsaPrivateKey key = Authorize(KeyHomes.TOOR);
		await using LoginServer server = await LoginServer.StartAsync(
			options => options.PrivilegedAccounts.Add(KeyHomes.TOOR), administrators: true);

		await Assert.ThrowsAnyAsync<SshException>(() => server.PasswordAsync(KeyHomes.TOOR, PamSessions.PASSWORD));
		_ = await server.KeyAsync(KeyHomes.TOOR, key);

		Assert.Equal("0", Assert.Single(server.Users).Account?.Id);
	}

	/// <summary>TC-ACCOUNTS-067: account checks that fail refuse the login.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The double holds nothing.")]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-067")]
	public async Task LoginState_FailingChecks_RefuseTheLogin()
	{
		KeyHomes.SkipUnlessContainer();
		using SshEcdsaPrivateKey key = Authorize(PamSessions.USER);
		await using LoginServer server = await LoginServer.StartAsync(policy: new FailingChecks());

		await Assert.ThrowsAnyAsync<SshException>(() => server.KeyAsync(PamSessions.USER, key));

		Assert.Contains("The account could not be checked.", server.Refusals());
	}

	// Writes a key of the account into its text file.
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The key owns the key it is given.")]
	private static SshEcdsaPrivateKey Authorize(string user)
	{
		KeyHomes.Reset(user);
		SshEcdsaPrivateKey key = new(ECDsa.Create(ECCurve.NamedCurves.nistP256));
		_ = KeyHomes.Write(user, ".ssh/authorized_keys", $"{KeyHomes.TYPE} {Convert.ToBase64String(key.PublicKey.Blob.Span)}\n");

		return key;
	}

	private sealed class FailingChecks : ISshAccountPolicy, ISshAccountLogin
	{
		public ISshAccountLogin BeginLogin() => this;

		public ValueTask<Authentication.SshPasswordVerification> VerifyAsync(
			Authentication.SshPasswordAttempt attempt,
			CancellationToken cancellationToken = default) => throw new IOException("No check.");

		public ValueTask<Authentication.SshPasswordVerification> ChangeAsync(
			Authentication.SshPasswordAttempt attempt,
			ReadOnlyMemory<char> newPassword,
			CancellationToken cancellationToken = default) => throw new IOException("No check.");

		public ValueTask<string?> FindRefusalAsync(SshAuthenticatedUser user, CancellationToken cancellationToken = default) =>
			throw new IOException("No check.");

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}
}
