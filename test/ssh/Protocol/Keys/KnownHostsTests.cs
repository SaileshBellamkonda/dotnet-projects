// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Protocol.Doubles;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Protocol.Keys;

/// <summary>The key stores and the known-hosts file (RFC 4251 section 4.1; the file format is a GoldBull design).</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class KnownHostsTests : IDisposable
{
	private const string HOST = "server.example";
	private const string HEADER = "{\"format\":\"goldbull.known-hosts\",\"version\":1}";

	private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("ssh-stores-");

	public void Dispose() => KeyFixtures.Discard(_folder);

	[Fact]
	[Trait("Case", "TC-KEYS-025")]
	public async Task Entries_ComeBackFromAReopenedFile()
	{
		SshKnownHost[] entries = [Entry(SshKnownHostKind.Trusted), Entry(SshKnownHostKind.CertificateAuthority), Entry(SshKnownHostKind.Revoked)];
		SshKnownHostsFile store = new(Store);

		foreach (SshKnownHost entry in entries)
		{
			await store.AddAsync(entry, TestContext.Current.CancellationToken);
		}

		IReadOnlyList<SshKnownHost> read = await new SshKnownHostsFile(Store).FindAsync(HOST, 22, TestContext.Current.CancellationToken);

		Assert.Equal(entries.Select(Describe), read.Select(Describe));
		string[] lines = await File.ReadAllLinesAsync(Store, TestContext.Current.CancellationToken);
		Assert.Equal(4, lines.Length);
		Assert.Contains("\"version\":1", lines[0], StringComparison.Ordinal);
	}

	[Fact]
	[Trait("Case", "TC-KEYS-026")]
	public async Task HigherVersion_IsRejectedAndNeverRewritten()
	{
		string content = "{\"format\":\"goldbull.known-hosts\",\"version\":2}\n" + Line(Entry(SshKnownHostKind.Revoked)) + "\n";
		await KeyFixtures.WriteStoreAsync(Store, content, TestContext.Current.CancellationToken);
		SshKnownHostsFile store = new(Store);

		await Assert.ThrowsAnyAsync<SshKeyException>(async () => await store.FindAsync(HOST, 22, TestContext.Current.CancellationToken));
		await Assert.ThrowsAnyAsync<SshKeyException>(
			async () => await store.AddAsync(Entry(SshKnownHostKind.Trusted), TestContext.Current.CancellationToken));

		Assert.Equal(content, await File.ReadAllTextAsync(Store, TestContext.Current.CancellationToken));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-KEYS-027")]
	public async Task MalformedLine_RejectsTheFileWithItsNumber(bool tooLong)
	{
		string valid = Line(Entry(SshKnownHostKind.Trusted));
		string bad = tooLong ? valid.Replace(HOST, new string('a', 70_000), StringComparison.Ordinal) : "{\"kind\":\"revoked\",";
		await KeyFixtures.WriteStoreAsync(Store, string.Join('\n', HEADER, valid, valid, valid, bad) + "\n", TestContext.Current.CancellationToken);
		SshKnownHostsFile store = new(Store);

		SshKeyException exception = await Assert.ThrowsAnyAsync<SshKeyException>(
			async () => await store.FindAsync(HOST, 22, TestContext.Current.CancellationToken));

		Assert.Matches(@"\b5\b", exception.Message);
	}

	[Fact]
	[Trait("Case", "TC-KEYS-028")]
	public async Task FileOfAnotherFormat_IsRejectedByBothStores()
	{
		string line = $"{HOST} ecdsa-sha2-nistp256 {Convert.ToBase64String(KeyFixtures.PublicKey().Blob.Span)}\n";
		await KeyFixtures.WriteStoreAsync(Store, line, TestContext.Current.CancellationToken);

		await Assert.ThrowsAnyAsync<SshKeyException>(
			async () => await new SshKnownHostsFile(Store).FindAsync(HOST, 22, TestContext.Current.CancellationToken));
		await Assert.ThrowsAnyAsync<SshKeyException>(
			async () => await new SshAuthorizedKeysFile(Store).FindAsync("ada", TestContext.Current.CancellationToken));
	}

	[Fact]
	[Trait("Case", "TC-KEYS-030")]
	public void ConsumerStores_ReplaceTheBuiltInOnes()
	{
		FakeKnownHostStore hosts = new();
		FakeAuthorizedKeyStore keys = new();
		ServiceCollection services = new();
		services.AddSsh().ConfigureAuthentication(scope => scope
			.UseKnownHostStore(TestHost.OWNER, hosts)
			.UseAuthorizedKeyStore(TestHost.OWNER, keys));
		using ServiceProvider provider = services.BuildServiceProvider();

		TestHost.Start(provider);

		Assert.Same(hosts, Assert.Single(provider.GetServices<ISshKnownHostStore>()));
		Assert.Same(keys, Assert.Single(provider.GetServices<ISshAuthorizedKeyStore>()));
	}

	[Fact]
	[Trait("Case", "TC-KEYS-031")]
	public async Task ConcurrentWriters_LoseNothing_AndReadersSeeWholeFiles()
	{
		CancellationToken token = TestContext.Current.CancellationToken;
		await new SshKnownHostsFile(Store).AddAsync(Entry(SshKnownHostKind.Trusted), token);

		Task writers = Task.WhenAll(Enumerable.Range(0, 2).Select(_ => Task.Run(
			async () =>
			{
				SshKnownHostsFile store = new(Store);

				for (int index = 0; index < 20; index++)
				{
					await store.AddAsync(Entry(SshKnownHostKind.Trusted), token);
				}
			},
			token)));

		while (!writers.IsCompleted)
		{
			Assert.NotEmpty(await new SshKnownHostsFile(Store).FindAsync(HOST, 22, token));
		}

		await writers;
		Assert.Equal(41, (await new SshKnownHostsFile(Store).FindAsync(HOST, 22, token)).Count);
	}

	// Each of these breaks one rule of docs/dev/ssh/key-formats.md in line 2.
	[Theory]
	[InlineData("unknown member")]
	[InlineData("repeated member")]
	[InlineData("missing member")]
	[InlineData("kind")]
	[InlineData("port")]
	[InlineData("host")]
	[InlineData("base64")]
	[InlineData("blob")]
	[InlineData("blank")]
	[InlineData("surrogate")]
	[InlineData("utf-8")]
	[Trait("Case", "TC-KEYS-027")]
	public async Task LineThatBreaksTheFormat_RejectsTheFile(string kind)
	{
		string valid = Line(Entry(SshKnownHostKind.Trusted));
		string key = Convert.ToBase64String(KeyFixtures.PublicKey().Blob.Span);
		string bad = kind switch
		{
			"unknown member" => valid[..^1] + ",\"note\":\"x\"}",
			"repeated member" => valid[..^1] + ",\"port\":22}",
			"missing member" => valid.Replace("\"port\":22,", string.Empty, StringComparison.Ordinal),
			"kind" => valid.Replace("trusted", "Trusted", StringComparison.Ordinal),
			"port" => valid.Replace("\"port\":22", "\"port\":65536", StringComparison.Ordinal),
			"host" => valid.Replace(HOST, string.Empty, StringComparison.Ordinal),
			"base64" => "{\"kind\":\"revoked\",\"host\":\"a\",\"port\":22,\"key\":\"!!\"}",
			"blob" => "{\"kind\":\"revoked\",\"host\":\"a\",\"port\":22,\"key\":\"AAAA\"}",
			"blank" => string.Empty,
			"surrogate" => "{\"kind\":\"revoked\",\"host\":\"\\ud800\",\"port\":22,\"key\":\"" + key + "\"}",
			_ => valid,
		};
		byte[] content = System.Text.Encoding.UTF8.GetBytes(string.Join('\n', HEADER, bad, valid) + "\n");

		if (kind == "utf-8")
		{
			content[HEADER.Length + 3] = 0xff;
		}

		await KeyFixtures.WriteStoreAsync(Store, content, TestContext.Current.CancellationToken);

		SshKeyException exception = await Assert.ThrowsAnyAsync<SshKeyException>(
			async () => await new SshKnownHostsFile(Store).FindAsync(HOST, 22, TestContext.Current.CancellationToken));

		Assert.Matches(@"\b2\b", exception.Message);
	}

	[Theory]
	[InlineData("")]
	[InlineData("{\"format\":\"goldbull.known-hosts\"}\n")]
	[InlineData("{\"format\":\"goldbull.known-hosts\",\"version\":1,\"x\":1}\n")]
	[InlineData("{\"format\":\"goldbull.authorized-keys\",\"version\":1}\n")]
	[InlineData("\uFEFF" + HEADER + "\n")]
	[Trait("Case", "TC-KEYS-026")]
	public async Task FileWithoutOurHeader_IsRejectedAndNeverRewritten(string content)
	{
		CancellationToken token = TestContext.Current.CancellationToken;
		await KeyFixtures.WriteStoreAsync(Store, content, token);
		byte[] before = await File.ReadAllBytesAsync(Store, token);
		SshKnownHostsFile store = new(Store);

		await Assert.ThrowsAnyAsync<SshKeyException>(async () => await store.FindAsync(HOST, 22, token));
		await Assert.ThrowsAnyAsync<SshKeyException>(async () => await store.RemoveAsync(Entry(SshKnownHostKind.Trusted), token));

		Assert.Equal(before, await File.ReadAllBytesAsync(Store, token));
	}

	[Fact]
	[Trait("Case", "TC-KEYS-025")]
	public async Task Lookup_IgnoresTheCaseOfTheName_AndReadsHandEditedLineEnds()
	{
		CancellationToken token = TestContext.Current.CancellationToken;
		SshKnownHost entry = Entry(SshKnownHostKind.Trusted);
		byte[] unregistered = new PeerDataWriter().WriteString("unknown@goldbull.test").WriteString("x").ToArray();
		string other = $"{{\"kind\":\"revoked\",\"host\":\"SERVER.example\",\"port\":22,\"key\":\"{Convert.ToBase64String(unregistered)}\"}}";
		await KeyFixtures.WriteStoreAsync(Store, $"{HEADER}\r\n{Line(entry)}\r\n{other}", token);
		SshKnownHostsFile store = new(Store);

		IReadOnlyList<SshKnownHost> read = await store.FindAsync("Server.Example", 22, token);

		Assert.Equal([SshKnownHostKind.Trusted, SshKnownHostKind.Revoked], read.Select(static found => found.Kind));
		Assert.Equal("unknown@goldbull.test", read[1].Key.KeyType);
		Assert.EndsWith(":3", read[1].Source, StringComparison.Ordinal);
		Assert.Empty(await store.FindAsync(HOST, 23, token));
		Assert.Empty(await store.FindAsync("other.example", 22, token));
		Assert.Empty(await new SshKnownHostsFile(Store + "-absent").FindAsync(HOST, 22, token));
		Assert.Empty(await new SshKnownHostsFile(Path.Combine(Store + "-absent", "known-hosts")).FindAsync(HOST, 22, token));
	}

	// A key that changed is added beside the old one or replaces exactly the one named; nothing else moves.
	[Fact]
	[Trait("Case", "TC-KEYS-025")]
	public async Task ReplaceAndRemove_TouchOnlyTheNamedEntry()
	{
		CancellationToken token = TestContext.Current.CancellationToken;
		SshKnownHost old = Entry(SshKnownHostKind.Trusted);
		SshKnownHost kept = Entry(SshKnownHostKind.Revoked);
		SshKnownHost changed = Entry(SshKnownHostKind.Trusted);
		SshKnownHostsFile absent = new(Store + "-absent");
		Assert.False(await absent.RemoveAsync(old, token));
		Assert.False(await absent.ReplaceAsync(old, changed, token));
		Assert.False(File.Exists(Store + "-absent"));
		SshKnownHostsFile store = new(Store);
		await store.AddAsync(old, token);
		await store.AddAsync(kept, token);

		Assert.False(await store.ReplaceAsync(changed, old, token));
		Assert.True(await store.ReplaceAsync(old, changed, token));
		Assert.Equal([Describe(changed), Describe(kept)], (await store.FindAsync(HOST, 22, token)).Select(Describe));

		Assert.True(await store.RemoveAsync(changed, token));
		Assert.False(await store.RemoveAsync(changed, token));
		Assert.Equal([Describe(kept)], (await store.FindAsync(HOST, 22, token)).Select(Describe));
	}

	[Fact]
	[Trait("Case", "TC-KEYS-024")]
	public async Task StoreFile_IsForItsOwnerOnly_AlsoAfterAChange()
	{
		CancellationToken token = TestContext.Current.CancellationToken;
		SshKnownHostsFile store = new(Store);
		await store.AddAsync(Entry(SshKnownHostKind.Trusted), token);
		AssertOwnerOnly();

		if (!OperatingSystem.IsWindows())
		{
			File.SetUnixFileMode(Store, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
		}

		await store.AddAsync(Entry(SshKnownHostKind.Trusted), token);

		AssertOwnerOnly();
	}

	[Fact]
	[Trait("Case", "TC-KEYS-027")]
	public async Task EntryThatTheFileCouldNotHold_IsRefusedAndChangesNothing()
	{
		CancellationToken token = TestContext.Current.CancellationToken;
		SshKnownHostsFile store = new(Store);
		SshPublicKey key = KeyFixtures.PublicKey();

		foreach (SshKnownHost entry in (SshKnownHost[])[
			new() { HostName = new string('a', 70_000), Port = 22, Key = key, Kind = SshKnownHostKind.Trusted },
			new() { HostName = string.Empty, Port = 22, Key = key, Kind = SshKnownHostKind.Trusted },
			new() { HostName = HOST, Port = 0, Key = key, Kind = SshKnownHostKind.Trusted },
			new() { HostName = HOST, Port = 22, Key = key, Kind = (SshKnownHostKind)7 },
			new() { HostName = HOST, Port = 22, Key = new SshPublicKey { KeyType = "ssh-rsa", Blob = key.Blob }, Kind = SshKnownHostKind.Trusted }])
		{
			await Assert.ThrowsAnyAsync<ArgumentException>(async () => await store.AddAsync(entry, token));
		}

		Assert.False(File.Exists(Store));
		Assert.Throws<ArgumentException>(static () => new SshKnownHostsFile(string.Empty));
	}

	// A store says what is trusted and what is refused, so one that other users can change is not believed.
	[Theory]
	[InlineData(UnixFileMode.GroupWrite)]
	[InlineData(UnixFileMode.OtherWrite)]
	[Trait("Case", "TC-KEYS-024")]
	public async Task StoreThatOthersCanWrite_IsRefused_UnlessTheCheckIsOff(UnixFileMode write)
	{
		if (OperatingSystem.IsWindows())
		{
			Assert.Skip("Windows has no file modes.");
			return;
		}

		CancellationToken token = TestContext.Current.CancellationToken;
		await new SshKnownHostsFile(Store).AddAsync(Entry(SshKnownHostKind.Trusted), token);
		File.SetUnixFileMode(Store, UnixFileMode.UserRead | UnixFileMode.UserWrite | write);
		byte[] before = await File.ReadAllBytesAsync(Store, token);
		SshKnownHostsFile store = new(Store);

		SshKeyException[] refused =
		[
			await Assert.ThrowsAnyAsync<SshKeyException>(async () => await store.FindAsync(HOST, 22, token)),
			await Assert.ThrowsAnyAsync<SshKeyException>(async () => await store.AddAsync(Entry(SshKnownHostKind.Trusted), token)),
			await Assert.ThrowsAnyAsync<SshKeyException>(async () => await new SshAuthorizedKeysFile(Store).FindAsync("ada", token)),
		];

		Assert.All(refused, static exception => Assert.Equal(SshKeyFailure.UnsafePermissions, exception.Failure));
		Assert.Equal(before, await File.ReadAllBytesAsync(Store, token));
		Assert.Single(await new SshKnownHostsFile(Store, new SshKeyStoreOptions { CheckPermissions = false }).FindAsync(HOST, 22, token));
	}

	// A file is read whole, so its size is bounded, and a change never makes one that could not be read again.
	[Fact]
	[Trait("Case", "TC-KEYS-023")]
	public async Task StoreOverTheSizeLimit_IsRefused_AndNeverGrowsPastIt()
	{
		CancellationToken token = TestContext.Current.CancellationToken;
		await new SshKnownHostsFile(Store).AddAsync(Entry(SshKnownHostKind.Trusted), token);
		int size = (int)new FileInfo(Store).Length;
		SshKnownHostsFile atTheLimit = new(Store, new SshKeyStoreOptions { MaximumFileSize = size });
		SshKnownHostsFile overTheLimit = new(Store, new SshKeyStoreOptions { MaximumFileSize = size - 1 });

		Assert.Single(await atTheLimit.FindAsync(HOST, 22, token));
		SshKeyException grown = await Assert.ThrowsAnyAsync<SshKeyException>(
			async () => await atTheLimit.AddAsync(Entry(SshKnownHostKind.Trusted), token));
		SshKeyException large = await Assert.ThrowsAnyAsync<SshKeyException>(async () => await overTheLimit.FindAsync(HOST, 22, token));

		Assert.Equal((SshKeyFailure.LimitExceeded, SshKeyFailure.LimitExceeded), (grown.Failure, large.Failure));
		Assert.Equal(size, new FileInfo(Store).Length);
		Assert.Throws<ArgumentOutOfRangeException>(() => new SshKnownHostsFile(Store, new SshKeyStoreOptions { MaximumFileSize = 0 }));
	}

	// A damaged key matches no host key, so a damaged revocation would sit in the file and refuse nothing.
	[Theory]
	[InlineData("trusted")]
	[InlineData("revoked")]
	[Trait("Case", "TC-KEYS-027")]
	public async Task EntryWithADamagedKey_IsRefusedWhenReadAndWhenWritten(string kind)
	{
		CancellationToken token = TestContext.Current.CancellationToken;
		byte[] blob = KeyFixtures.PublicKey().Blob.ToArray();
		blob[^1] ^= 1;
		SshPublicKey damaged = new() { KeyType = "ecdsa-sha2-nistp256", Blob = blob };
		SshKnownHostsFile store = new(Store);

		await Assert.ThrowsAnyAsync<ArgumentException>(
			async () => await store.AddAsync(new SshKnownHost { HostName = HOST, Port = 22, Key = damaged, Kind = SshKnownHostKind.Revoked }, token));
		await Assert.ThrowsAnyAsync<ArgumentException>(
			async () => await new SshAuthorizedKeysFile(Store).AddAsync("ada", new SshAuthorizedKey { Key = damaged }, token));
		Assert.False(File.Exists(Store));

		await KeyFixtures.WriteStoreAsync(
			Store,
			$"{HEADER}\n{{\"kind\":\"{kind}\",\"host\":\"{HOST}\",\"port\":22,\"key\":\"{Convert.ToBase64String(blob)}\"}}\n",
			token);
		SshKeyException exception = await Assert.ThrowsAnyAsync<SshKeyException>(async () => await store.FindAsync(HOST, 22, token));

		Assert.Equal(SshKeyFailure.Malformed, exception.Failure);
		Assert.Matches(@"\b2\b", exception.Message);
	}

	// The store contracts promise one exception type for a file that cannot be read or written.
	[Fact]
	[Trait("Case", "TC-KEYS-025")]
	public async Task FileSystemFailure_IsAKeyFailure()
	{
		CancellationToken token = TestContext.Current.CancellationToken;
		SshKnownHostsFile folder = new(_folder.FullName);
		SshKnownHostsFile nowhere = new(Path.Combine(Store + "-absent", "known-hosts"));

		SshKeyException read = await Assert.ThrowsAnyAsync<SshKeyException>(async () => await folder.FindAsync(HOST, 22, token));
		SshKeyException written = await Assert.ThrowsAnyAsync<SshKeyException>(
			async () => await nowhere.AddAsync(Entry(SshKnownHostKind.Trusted), token));

		Assert.IsType<UnauthorizedAccessException>(read.InnerException);
		Assert.IsType<DirectoryNotFoundException>(written.InnerException);
	}

	// Only another holder of the file is worth waiting for. A link to itself never opens, so it fails at once.
	[Theory]
	[InlineData("")]
	[InlineData(".lock")]
	[Trait("Case", "TC-KEYS-031")]
	public async Task FailureThatIsNoSharingConflict_IsNotRetried(string suffix)
	{
		if (OperatingSystem.IsWindows())
		{
			Assert.Skip("A symbolic link needs a privilege on Windows.");
			return;
		}

		CancellationToken token = TestContext.Current.CancellationToken;
		File.CreateSymbolicLink(Store + suffix, Store + suffix);
		SshKnownHostsFile store = new(Store);

		SshKeyException exception = await Assert.ThrowsAnyAsync<SshKeyException>(
			async () => await store.AddAsync(Entry(SshKnownHostKind.Trusted), token).AsTask().WaitAsync(TimeSpan.FromSeconds(10), token));

		Assert.IsType<IOException>(exception.InnerException);
	}

	private void AssertOwnerOnly()
	{
		if (!OperatingSystem.IsWindows())
		{
			Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(Store));
			return;
		}

		System.Security.Principal.SecurityIdentifier? owner = System.Security.Principal.WindowsIdentity.GetCurrent().User;

		foreach (System.Security.AccessControl.FileSystemAccessRule rule in System.IO.FileSystemAclExtensions
			.GetAccessControl(new FileInfo(Store))
			.GetAccessRules(true, true, typeof(System.Security.Principal.SecurityIdentifier))
			.Cast<System.Security.AccessControl.FileSystemAccessRule>())
		{
			Assert.Equal(owner, rule.IdentityReference);
		}
	}

	private string Store => Path.Combine(_folder.FullName, "known-hosts");

	private static SshKnownHost Entry(SshKnownHostKind kind) => new() { HostName = HOST, Port = 22, Key = KeyFixtures.PublicKey(), Kind = kind };

	private static (string, int, SshKnownHostKind, string) Describe(SshKnownHost entry) =>
		(entry.HostName, entry.Port, entry.Kind, Convert.ToBase64String(entry.Key.Blob.Span));

	// One entry line as docs/dev/ssh/key-formats.md gives it.
	private static string Line(SshKnownHost entry) =>
		$"{{\"kind\":\"{(entry.Kind == SshKnownHostKind.Revoked ? "revoked" : "trusted")}\",\"host\":\"{entry.HostName}\",\"port\":{entry.Port},\"key\":\"{Convert.ToBase64String(entry.Key.Blob.Span)}\"}}";
}
