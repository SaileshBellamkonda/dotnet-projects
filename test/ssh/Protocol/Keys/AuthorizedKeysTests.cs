// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Protocol.Doubles;

namespace GoldBull.Ssh.Protocol.Keys;

/// <summary>The authorized-keys file, with the attributes of RFC 4819 section 4.1 (the format is a GoldBull design).</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AuthorizedKeysTests
{
	private const string HEADER = "{\"format\":\"goldbull.authorized-keys\",\"version\":1}";

	[Fact]
	[Trait("Case", "TC-KEYS-029")]
	public async Task Keys_ComeBackWithTheirAttributes_ForTheirUserOnly()
	{
		CancellationToken token = TestContext.Current.CancellationToken;
		DirectoryInfo folder = Directory.CreateTempSubdirectory("ssh-stores-");

		try
		{
			string path = Path.Combine(folder.FullName, "authorized-keys");
			SshAuthorizedKey restricted = new()
			{
				Key = KeyFixtures.PublicKey(),
				Owner = "Ada",
				Expires = new DateTimeOffset(2027, 1, 31, 0, 0, 0, TimeSpan.Zero),
				Options =
				[
					new SshAuthorizedKeyOption("command-override", "uptime", IsCritical: true),
					new SshAuthorizedKeyOption("from", "192.0.2.0/24", IsCritical: true),
					new SshAuthorizedKeyOption("port-forward", string.Empty, IsCritical: false),
				],
			};
			SshAuthorizedKey plain = new() { Key = KeyFixtures.PublicKey() };
			SshAuthorizedKey other = new() { Key = KeyFixtures.PublicKey() };
			SshAuthorizedKeysFile store = new(path);
			await store.AddAsync("ada", restricted, token);
			await store.AddAsync("ada", plain, token);
			await store.AddAsync("bob", other, token);

			// The clock is fixed before the expiry, so that the case does not change with the date it runs on.
			SshKeyStoreOptions before = new() { TimeProvider = ClockAt(restricted.Expires!.Value.AddDays(-1)) };
			IReadOnlyList<SshAuthorizedKey> read = await new SshAuthorizedKeysFile(path, before).FindAsync("ada", token);

			Assert.Equal(2, read.Count);
			Assert.Equal(restricted.Key.Blob.ToArray(), read[0].Key.Blob.ToArray());
			Assert.Equal(restricted.Options, read[0].Options);
			Assert.Equal((restricted.Owner, restricted.Expires), (read[0].Owner, read[0].Expires));
			Assert.Equal(plain.Key.Blob.ToArray(), read[1].Key.Blob.ToArray());
			Assert.Empty(read[1].Options);
		}
		finally
		{
			KeyFixtures.Discard(folder);
		}
	}

	// An expired key no longer authenticates, so a lookup does not hand it out; it stays in the file to be removed.
	[Fact]
	[Trait("Case", "TC-KEYS-029")]
	public async Task ExpiredKey_IsNotReturned_ButCanBeRemoved()
	{
		CancellationToken token = TestContext.Current.CancellationToken;
		DirectoryInfo folder = Directory.CreateTempSubdirectory("ssh-stores-");

		try
		{
			DateTimeOffset now = new(2027, 1, 31, 0, 0, 0, TimeSpan.Zero);
			ManualTimeProvider clock = ClockAt(now);
			SshAuthorizedKeysFile store = new(Path.Combine(folder.FullName, "authorized-keys"), new SshKeyStoreOptions { TimeProvider = clock });
			SshAuthorizedKey past = new() { Key = KeyFixtures.PublicKey(), Expires = now.AddDays(-1) };
			SshAuthorizedKey due = new() { Key = KeyFixtures.PublicKey(), Expires = now };
			SshAuthorizedKey later = new() { Key = KeyFixtures.PublicKey(), Expires = now.AddTicks(1) };
			SshAuthorizedKey never = new() { Key = KeyFixtures.PublicKey() };

			foreach (SshAuthorizedKey key in (SshAuthorizedKey[])[past, due, later, never])
			{
				await store.AddAsync("ada", key, token);
			}

			Assert.Equal(Blobs(later, never), Blobs([.. await store.FindAsync("ada", token)]));

			clock.Advance(TimeSpan.FromTicks(1));

			Assert.Equal(Blobs(never), Blobs([.. await store.FindAsync("ada", token)]));
			Assert.True(await store.RemoveAsync("ada", past.Key, token));
		}
		finally
		{
			KeyFixtures.Discard(folder);
		}
	}

	// A restriction that nothing would enforce must not leave the key usable without it.
	[Fact]
	[Trait("Case", "TC-KEYS-029")]
	public async Task UnknownCriticalOption_WithholdsItsEntryOnly()
	{
		CancellationToken token = TestContext.Current.CancellationToken;
		DirectoryInfo folder = Directory.CreateTempSubdirectory("ssh-stores-");

		try
		{
			string path = Path.Combine(folder.FullName, "authorized-keys");
			SshPublicKey restricted = KeyFixtures.PublicKey();
			SshPublicKey plain = KeyFixtures.PublicKey();
			await KeyFixtures.WriteStoreAsync(
				path,
				HEADER + "\n"
					+ Line(restricted, ",\"options\":[{\"name\":\"only@goldbull.test\",\"value\":\"x\",\"critical\":true}]")
					+ Line(plain, ",\"options\":[{\"name\":\"note@goldbull.test\",\"value\":\"x\",\"critical\":false}]"),
				token);
			SshAuthorizedKeysFile store = new(path);

			SshAuthorizedKey read = Assert.Single(await store.FindAsync("ada", token));

			Assert.Equal(plain.Blob.ToArray(), read.Key.Blob.ToArray());
			await Assert.ThrowsAnyAsync<ArgumentException>(async () => await store.AddAsync(
				"ada",
				new SshAuthorizedKey { Key = plain, Options = [new SshAuthorizedKeyOption("restrict-all", string.Empty, IsCritical: true)] },
				token));

			// The withheld entry is still there to be removed.
			Assert.True(await store.RemoveAsync("ada", restricted, token));
			Assert.False(await store.RemoveAsync("ada", restricted, token));
			Assert.False(await store.RemoveAsync("bob", plain, token));
			Assert.Single(await store.FindAsync("ada", token));
			Assert.Empty(await store.FindAsync("Ada", token));
		}
		finally
		{
			KeyFixtures.Discard(folder);
		}
	}

	[Theory]
	[InlineData(",\"options\":[{\"name\":\"from\",\"value\":\"x\"}]")]
	[InlineData(",\"options\":[{\"name\":\"from\",\"value\":\"x\",\"critical\":\"true\"}]")]
	[InlineData(",\"options\":[{\"name\":\"from\",\"value\":\"x\",\"critical\":true,\"more\":1}]")]
	[InlineData(",\"options\":[{\"name\":\"from\",\"value\":\"x\",\"critical\":true,\"critical\":false}]")]
	[InlineData(",\"options\":{}")]
	[InlineData(",\"options\":null")]
	[InlineData(",\"expires\":\"2027-01-31T00:00:00+01:00\"")]
	[InlineData(",\"expires\":\"tomorrow\"")]
	[InlineData(",\"owner\":7")]
	[Trait("Case", "TC-KEYS-029")]
	public async Task MalformedRestriction_RejectsTheFile(string members)
	{
		CancellationToken token = TestContext.Current.CancellationToken;
		DirectoryInfo folder = Directory.CreateTempSubdirectory("ssh-stores-");

		try
		{
			string path = Path.Combine(folder.FullName, "authorized-keys");
			await KeyFixtures.WriteStoreAsync(path, HEADER + "\n" + Line(KeyFixtures.PublicKey(), members), token);

			SshKeyException exception = await Assert.ThrowsAnyAsync<SshKeyException>(
				async () => await new SshAuthorizedKeysFile(path).FindAsync("bob", token));

			Assert.Matches(@"\b2\b", exception.Message);
		}
		finally
		{
			KeyFixtures.Discard(folder);
		}
	}

	private static ManualTimeProvider ClockAt(DateTimeOffset time)
	{
		ManualTimeProvider clock = new();
		clock.Advance(time - DateTimeOffset.UnixEpoch);

		return clock;
	}

	private static string[] Blobs(params SshAuthorizedKey[] keys) => [.. keys.Select(static key => Convert.ToBase64String(key.Key.Blob.Span))];

	private static string Line(SshPublicKey key, string members) =>
		$"{{\"user\":\"ada\",\"key\":\"{Convert.ToBase64String(key.Blob.Span)}\"{members}}}\n";
}
