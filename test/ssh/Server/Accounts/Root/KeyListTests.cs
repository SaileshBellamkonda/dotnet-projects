// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Runtime.Versioning;
using System.Security.Cryptography;

using GoldBull.Ssh.Audit;
using GoldBull.Ssh.Keys;
using GoldBull.Ssh.Models;
using GoldBull.Ssh.Protocol.Keys;
using GoldBull.Ssh.PublicKeys;

namespace GoldBull.Ssh.Server.Accounts.Root;

/// <summary>The public key subsystem of a separated server lists and changes the files of the logged-in account.</summary>
/// <remarks>Specification: RFC 4819 sections 4.1 to 4.3.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SupportedOSPlatform("linux")]
[Collection(nameof(KeyHomes))]
public sealed class KeyListTests
{
	private const string HOME = $"{KeyHomes.HOMES}/{PamSessions.USER}";
	private const string TEXT = $"{HOME}/.ssh/authorized_keys";
	private const string LIBRARY = $"{HOME}/.goldbull-ssh/authorized_keys.json";

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	/// <summary>TC-PKACCOUNTS-009: a key in both files, or twice in one, is listed once, with the attributes of the library.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-PKACCOUNTS-009")]
	public async Task KeyList_BothFiles_ListsEachKeyOnce()
	{
		KeyHomes.SkipUnlessContainer();
		Clear();
		(string shared, byte[] one) = KeyHomes.NewKey();
		(string twice, byte[] two) = KeyHomes.NewKey();
		_ = KeyHomes.Write(PamSessions.USER, ".ssh/authorized_keys", shared + twice + twice);
		await using LoginServer server = await StartAsync();
		await using SshPublicKeyClient client = await OpenAsync(server);
		await client.AddAsync(
			new SshAuthorizedKey { Key = Public(one), Options = [new SshAuthorizedKeyOption("comment", "library", false)] },
			overwrite: true,
			Token);

		IReadOnlyList<SshAuthorizedKey> listed = await client.ListAsync(cancellationToken: Token);

		Assert.Equal(2, listed.Count);
		SshAuthorizedKey united = Assert.Single(listed, key => key.Key.Blob.Span.SequenceEqual(one));
		Assert.Contains(united.Options, static option => option.Name == "comment" && option.Value == "library");
		Assert.Single(listed, key => key.Key.Blob.Span.SequenceEqual(two));
	}

	/// <summary>TC-PKACCOUNTS-010: the subsystem writes as the account, removes from both files and audits the change.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-PKACCOUNTS-010")]
	public async Task KeyList_Changes_AreMadeAsTheAccount()
	{
		KeyHomes.SkipUnlessContainer();
		Clear();
		(string line, byte[] blob) = KeyHomes.NewKey();
		(_, byte[] added) = KeyHomes.NewKey();
		(string restricted, byte[] held) = KeyHomes.NewKey();
		_ = KeyHomes.Write(PamSessions.USER, ".ssh/authorized_keys", line + "no-pty " + restricted);
		await using LoginServer server = await StartAsync();
		await using SshPublicKeyClient client = await OpenAsync(server);

		await client.AddAsync(new SshAuthorizedKey { Key = Public(added) }, cancellationToken: Token);
		Assert.Equal(PamSessions.USER, await SftpSessions.OwnerAsync(LIBRARY));
		await client.RemoveAsync(Public(blob), cancellationToken: Token);

		// A key that a line restricts is not the user's to remove.
		SshPublicKeySubsystemException refused = await Assert.ThrowsAsync<SshPublicKeySubsystemException>(
			() => client.RemoveAsync(Public(held), cancellationToken: Token));
		Assert.Equal(SshPublicKeyStatus.AccessDenied, refused.Status);
		Assert.Equal("no-pty " + restricted, await File.ReadAllTextAsync(TEXT, Token));
		Assert.Equal(2, (await client.ListAsync(cancellationToken: Token)).Count);
		Assert.Equal(
			["add", "remove"],
			server.Trail()
				.Where(static one => one.Type == SshAuditEventTypes.AUTHORIZED_KEY && one.Outcome == SshAuditOutcome.Success)
				.Select(static one => one.Action));
	}

	/// <summary>TC-PKACCOUNTS-011: a login with a restricted key gets no publickey subsystem.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The key owns the algorithm object and is disposed of.")]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-PKACCOUNTS-011")]
	public async Task KeyList_RestrictedKey_IsRefusedTheSubsystem()
	{
		KeyHomes.SkipUnlessContainer();
		Clear();
		using SshEcdsaPrivateKey key = new(ECDsa.Create(ECCurve.NamedCurves.nistP256));
		_ = KeyHomes.Write(
			PamSessions.USER,
			".ssh/authorized_keys",
			$"no-pty {KeyHomes.TYPE} {Convert.ToBase64String(key.PublicKey.Blob.Span)}\n");
		await using LoginServer server = await StartAsync();
		ISshConnection connection = (ISshConnection)await server.KeyAsync(PamSessions.USER, key);

		_ = await Assert.ThrowsAnyAsync<SshException>(async () => await SshPublicKeyClient.OpenAsync(connection, cancellationToken: Token));

		Assert.False(File.Exists(LIBRARY));
	}

	/// <summary>TC-PKACCOUNTS-013: a login with a key that expires gets no publickey subsystem, with accounts too.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The key owns the algorithm object and is disposed of.")]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-PKACCOUNTS-013")]
	public async Task KeyList_TimeLimitedKey_IsRefusedTheSubsystem()
	{
		KeyHomes.SkipUnlessContainer();
		Clear();
		using SshEcdsaPrivateKey key = new(ECDsa.Create(ECCurve.NamedCurves.nistP256));
		_ = KeyHomes.Write(
			PamSessions.USER,
			".ssh/authorized_keys",
			$"expiry-time=\"20990101\" {KeyHomes.TYPE} {Convert.ToBase64String(key.PublicKey.Blob.Span)}\n");
		await using LoginServer server = await StartAsync();
		ISshConnection connection = (ISshConnection)await server.KeyAsync(PamSessions.USER, key);

		_ = await Assert.ThrowsAnyAsync<SshException>(async () => await SshPublicKeyClient.OpenAsync(connection, cancellationToken: Token));

		Assert.False(File.Exists(LIBRARY));
	}

	private static Task<LoginServer> StartAsync() =>
		LoginServer.StartAsync(
			more: static builder => builder.ConfigureChannels(static channels => channels.AddPublicKeySubsystem("test")),
			childOptions: ["--publickeys"]);

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The server disposes of its connections.")]
	private static async Task<SshPublicKeyClient> OpenAsync(LoginServer server) =>
		await SshPublicKeyClient.OpenAsync(await UserSessions.LoginAsync(server), cancellationToken: Token);

	// Leaves the home of the account without key files.
	private static void Clear()
	{
		foreach (string folder in new[] { $"{HOME}/.ssh", $"{HOME}/.goldbull-ssh" })
		{
			if (Directory.Exists(folder))
			{
				Directory.Delete(folder, recursive: true);
			}
		}
	}

	private static SshPublicKey Public(byte[] blob) => new() { KeyType = KeyHomes.TYPE, Blob = blob };
}
