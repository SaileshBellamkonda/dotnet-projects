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
[Trait("Category", "Pending")]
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
		await File.WriteAllTextAsync(Store, content, TestContext.Current.CancellationToken);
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
		await File.WriteAllTextAsync(Store, string.Join('\n', HEADER, valid, valid, valid, bad) + "\n", TestContext.Current.CancellationToken);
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
		await File.WriteAllTextAsync(Store, line, TestContext.Current.CancellationToken);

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

	private string Store => Path.Combine(_folder.FullName, "known-hosts");

	private static SshKnownHost Entry(SshKnownHostKind kind) => new() { HostName = HOST, Port = 22, Key = KeyFixtures.PublicKey(), Kind = kind };

	private static (string, int, SshKnownHostKind, string) Describe(SshKnownHost entry) =>
		(entry.HostName, entry.Port, entry.Kind, Convert.ToBase64String(entry.Key.Blob.Span));

	// One entry line as docs/dev/ssh/key-formats.md gives it.
	private static string Line(SshKnownHost entry) =>
		$"{{\"kind\":\"{(entry.Kind == SshKnownHostKind.Revoked ? "revoked" : "trusted")}\",\"host\":\"{entry.HostName}\",\"port\":{entry.Port},\"key\":\"{Convert.ToBase64String(entry.Key.Blob.Span)}\"}}";
}
