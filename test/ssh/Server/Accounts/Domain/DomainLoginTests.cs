// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.Versioning;
using System.Security.Cryptography;

using GoldBull.Ssh.Authentication.Gssapi;
using GoldBull.Ssh.Client.Authentication;
using GoldBull.Ssh.Client.Features;
using GoldBull.Ssh.Keys;
using GoldBull.Ssh.Models;
using GoldBull.Ssh.Protocol.Keys;
using GoldBull.Ssh.Server.Accounts.Root;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Server.Terminal;

namespace GoldBull.Ssh.Server.Accounts.Domain;

/// <summary>Logins of the accounts of an Active Directory domain, which SSSD gives the system.</summary>
/// <remarks>
/// The domain is the Samba one of container-setup.sh in this folder.
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The host key type owns and disposes of its ECDsa.")]
[SupportedOSPlatform("linux")]
[Collection(nameof(KeyHomes))]
public sealed class DomainLoginTests
{
	private const string ALICE = "domain-alice";
	private const string BOB = "domain-bob";
	private const string CLOSED = "domain-closed";
	private const string REALM = "CORP.GOLDBULL.TEST";

	// The name the keytab of the system holds a host principal for.
	private const string MEMBER = "member.corp.goldbull.test";

	private const string SECRET = "/run/goldbull-domain/password";

	/// <summary>TC-ACCOUNTS-152: a password logs a domain account in, and its programs run as it with its domain groups.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Category", "Domain")]
	[Trait("Case", "TC-ACCOUNTS-152")]
	public async Task DomainLogin_Password_RunsAsTheAccount()
	{
		SkipUnlessDomain();
		await using LoginServer server = await StartAsync();

		ISshConnection connection = (ISshConnection)await server.PasswordAsync(ALICE, await PasswordAsync());

		await AssertRunsAsAliceAsync(connection);
	}

	/// <summary>TC-ACCOUNTS-153: a wrong password of a domain account is refused.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Category", "Domain")]
	[Trait("Case", "TC-ACCOUNTS-153")]
	public async Task DomainLogin_WrongPassword_IsRefused()
	{
		SkipUnlessDomain();
		await using LoginServer server = await StartAsync();
		string wrong = await PasswordAsync() + "x";

		await Assert.ThrowsAnyAsync<SshException>(() => server.PasswordAsync(ALICE, wrong));
	}

	/// <summary>TC-ACCOUNTS-154: a key in the home of a domain account logs it in.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Category", "Domain")]
	[Trait("Case", "TC-ACCOUNTS-154")]
	public async Task DomainLogin_Key_RunsAsTheAccount()
	{
		SkipUnlessDomain();
		await using LoginServer server = await StartAsync();
		using SshEcdsaPrivateKey key = new(ECDsa.Create(ECCurve.NamedCurves.nistP256));
		Authorize(ALICE, key);

		ISshConnection connection = (ISshConnection)await server.KeyAsync(ALICE, key);

		await AssertRunsAsAliceAsync(connection);
	}

	/// <summary>TC-ACCOUNTS-155: the Kerberos ticket of a domain account logs it in.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Category", "Domain")]
	[Trait("Case", "TC-ACCOUNTS-155")]
	public async Task DomainLogin_Ticket_RunsAsTheAccount()
	{
		SkipUnlessDomain();
		await using LoginServer server = await StartAsync();

		ISshConnection connection = (ISshConnection)await server.ConnectAsync(ALICE, Ticket());

		await AssertRunsAsAliceAsync(connection);
		Assert.Contains(server.Users, static user => user.UserName == ALICE && user.Methods.Contains("gssapi-with-mic"));
	}

	/// <summary>TC-ACCOUNTS-156: a ticket does not log in the account of another.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Category", "Domain")]
	[Trait("Case", "TC-ACCOUNTS-156")]
	public async Task DomainLogin_TicketForAnotherAccount_IsRefused()
	{
		SkipUnlessDomain();
		await using LoginServer server = await StartAsync();

		await Assert.ThrowsAnyAsync<SshException>(() => server.ConnectAsync(BOB, Ticket()));
	}

	/// <summary>TC-ACCOUNTS-157: a disabled domain account is refused with its password and with its key.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Category", "Domain")]
	[Trait("Case", "TC-ACCOUNTS-157")]
	public async Task DomainLogin_DisabledAccount_IsRefused()
	{
		SkipUnlessDomain();
		await using LoginServer server = await StartAsync();
		using SshEcdsaPrivateKey key = new(ECDsa.Create(ECCurve.NamedCurves.nistP256));
		Authorize(CLOSED, key);
		string password = await PasswordAsync();

		await Assert.ThrowsAnyAsync<SshException>(() => server.PasswordAsync(CLOSED, password));
		await Assert.ThrowsAnyAsync<SshException>(() => server.KeyAsync(CLOSED, key));
		// The key itself passed: PAM refused the account after it.
		Assert.NotEmpty(server.Refusals());
	}

	/// <summary>TC-ACCOUNTS-158: a name typed in another case logs in the account under the name the domain gives it.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Category", "Domain")]
	[Trait("Case", "TC-ACCOUNTS-158")]
	public async Task DomainLogin_NameInAnotherCase_IsTheSameAccount()
	{
		SkipUnlessDomain();
		await using LoginServer server = await StartAsync();

		ISshConnection connection = (ISshConnection)await server.PasswordAsync("Domain-Alice", await PasswordAsync());

		await AssertRunsAsAliceAsync(connection);
		Assert.All(server.Users, static user => Assert.Equal(ALICE, user.UserName));
	}

	/// <summary>TC-ACCOUNTS-178: the entry of a domain account restricts its key, whatever case the name is typed in.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Category", "Domain")]
	[Trait("Case", "TC-ACCOUNTS-178")]
	public async Task DomainLogin_KeyUnderANameInAnotherCase_HasTheEntryOfTheAccount()
	{
		SkipUnlessDomain();
		await using LoginServer server = await StartAsync();
		using SshEcdsaPrivateKey key = new(ECDsa.Create(ECCurve.NamedCurves.nistP256));
		Authorize(ALICE, key);
		await (await server.KeyAsync(ALICE, key)).DisposeAsync();

		// An expired entry of the library's file overrides the line of the text file.
		string home = KeyHomes.Home(ALICE);
		await new SshHomeAuthorizedKeysStore(_ => home).AddAsync(
			ALICE,
			new SshAuthorizedKey { Key = key.PublicKey, Expires = DateTimeOffset.UtcNow.AddDays(-1) },
			TestContext.Current.CancellationToken);
		KeyHomes.Own(ALICE, Path.GetDirectoryName(Path.Combine(home, SshHomeAuthorizedKeysStore.KEYS_FILE))!, KeyHomes.FOLDER);
		KeyHomes.Own(ALICE, Path.Combine(home, SshHomeAuthorizedKeysStore.KEYS_FILE), KeyHomes.FILE);

		try
		{
			await Assert.ThrowsAnyAsync<SshException>(() => server.KeyAsync(ALICE, key));
			await Assert.ThrowsAnyAsync<SshException>(() => server.KeyAsync("Domain-Alice", key));
		}
		finally
		{
			File.Delete(Path.Combine(home, SshHomeAuthorizedKeysStore.KEYS_FILE));
		}
	}

	private static void SkipUnlessDomain() => Assert.SkipUnless(
		OperatingSystem.IsLinux() && Environment.IsPrivilegedProcess && File.Exists(SECRET),
		"Needs root on Linux and the domain of Domain/container-setup.sh.");

	private static async Task<string> PasswordAsync() =>
		(await File.ReadAllTextAsync(SECRET, TestContext.Current.CancellationToken)).Trim();

	private static Task<LoginServer> StartAsync() => LoginServer.StartAsync(
		more: static builder =>
		{
			_ = builder.UseTerminalHandler("test");
			_ = builder.AddAuthenticationMethod("test", new SshGssapiWithMicServerMethod([new SshKerberosMechanism()], new RealmMapper()));
		},
		hostName: MEMBER);

	private static SshGssapiWithMicClientMethod Ticket() => new([new SshKerberosMechanism()]);

	private static void Authorize(string user, SshEcdsaPrivateKey key) => _ = KeyHomes.Write(
		user, ".ssh/authorized_keys", $"{KeyHomes.TYPE} {Convert.ToBase64String(key.PublicKey.Blob.Span)}\n");

	// The user, the groups and the home are those the system itself gives the account.
	private static async Task AssertRunsAsAliceAsync(ISshConnection connection)
	{
		string said = await UserSessions.OutputAsync(connection, "id -u; id -un; id -Gn; echo \"$HOME\"");

		Assert.Equal(
			$"{await IdAsync("-u")}\n{ALICE}\n{await IdAsync("-Gn")}\n{KeyHomes.Home(ALICE)}\n",
			said);
		Assert.Contains("domain-operators", said, StringComparison.Ordinal);
	}

	private static async Task<string> IdAsync(string option)
	{
		ProcessStartInfo start = new("id", [option, ALICE]) { RedirectStandardOutput = true };
		using Process process = Process.Start(start)!;
		string said = await process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
		await process.WaitForExitAsync(TestContext.Current.CancellationToken);

		return said.Trim();
	}

	// alice@REALM is the account alice, and no other principal is any account.
	private sealed class RealmMapper : ISshGssPrincipalMapper
	{
		public ValueTask<string?> MapAsync(string principal, string requestedUserName, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(
				principal.EndsWith("@" + REALM, StringComparison.Ordinal) && principal[..^(REALM.Length + 1)] == requestedUserName
					? requestedUserName
					: null);
	}
}
