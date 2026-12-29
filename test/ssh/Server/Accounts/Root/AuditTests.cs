// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Runtime.Versioning;
using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Keys;

namespace GoldBull.Ssh.Server.Accounts.Root;

/// <summary>What the audit trail of a server with accounts says about logins.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SupportedOSPlatform("linux")]
[Collection(nameof(KeyHomes))]
public sealed class AuditTests
{
	/// <summary>TC-ACCOUNTS-111: each refusal of a password says in the trail why, and never the password.</summary>
	/// <param name="user">The user.</param>
	/// <param name="password">The password offered.</param>
	/// <param name="reason">What the trail says.</param>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Theory]
	[InlineData("goldbull-nobody-here", PamSessions.PASSWORD, "There is no account of the name.")]
	[InlineData(PamSessions.USER, "wrong-Password-9", "PAM refused the password with result 7.")]
	[InlineData(PamSessions.LOCKED, PamSessions.PASSWORD, "PAM refused the password with result 7.")]
	[InlineData(PamSessions.EMPTY, "", "The password is empty or cannot be used.")]
	[InlineData(KeyHomes.TOOR, PamSessions.PASSWORD, "An account with user id 0 logs in only when it is named, by a key or Kerberos.")]
	[InlineData(PamSessions.EXPIRED_PASSWORD, PamSessions.PASSWORD, "PAM refused the account with result 12.")]
	[InlineData(PamSessions.EXPIRED_ACCOUNT, PamSessions.PASSWORD, "PAM refused the account with result 7.")]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-111")]
	public async Task Audit_RefusedPassword_SaysWhy(string user, string password, string reason)
	{
		ArgumentNullException.ThrowIfNull(password);
		KeyHomes.SkipUnlessContainer();
		await using LoginServer server = await LoginServer.StartAsync(administrators: true);

		await Assert.ThrowsAnyAsync<SshException>(() => server.PasswordAsync(user, password));

		SshAuditEvent refused = Assert.Single(
			server.Trail(),
			static one => one.Type == SshAuditEventTypes.AUTHENTICATION && one.Method == "password");
		Assert.Equal(SshAuditOutcome.Failure, refused.Outcome);
		Assert.Equal(reason, refused.Properties["reason"]);

		if (password.Length > 0)
		{
			Assert.DoesNotContain(server.Trail(), one => one.ToString().Contains(password, StringComparison.Ordinal)
				|| one.Properties.Values.Any(value => value.Contains(password, StringComparison.Ordinal)));
		}
	}

	/// <summary>TC-ACCOUNTS-112: a login says in the trail which user id it is and whether PAM took a password.</summary>
	/// <param name="byPassword">Whether it logs in by a password, and otherwise by a key.</param>
	/// <param name="loginType">What the trail says.</param>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Theory]
	[InlineData(true, "password")]
	[InlineData(false, "account-only")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The key owns the key it is given.")]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-112")]
	public async Task Audit_Login_SaysWhoseAndHow(bool byPassword, string loginType)
	{
		KeyHomes.SkipUnlessContainer();
		KeyHomes.Reset(PamSessions.USER);
		using SshEcdsaPrivateKey key = new(ECDsa.Create(ECCurve.NamedCurves.nistP256));
		_ = KeyHomes.Write(
			PamSessions.USER, ".ssh/authorized_keys", $"{KeyHomes.TYPE} {Convert.ToBase64String(key.PublicKey.Blob.Span)}\n");
		await using LoginServer server = await LoginServer.StartAsync();

		_ = await (byPassword ? server.PasswordAsync(PamSessions.USER, PamSessions.PASSWORD) : server.KeyAsync(PamSessions.USER, key));

		SshAuditEvent passed = Assert.Single(
			server.Trail(),
			static one => one.Type == SshAuditEventTypes.AUTHENTICATION && one.Outcome == SshAuditOutcome.Success);
		Assert.Equal(Assert.Single(server.Users).Account!.Id, passed.Properties["uid"]);
		Assert.Equal(loginType, passed.Properties["login-type"]);
	}
}
