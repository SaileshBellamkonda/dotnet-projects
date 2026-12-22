// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Protocol.Doubles;

namespace GoldBull.Ssh.Protocol.Keys;

/// <summary>The authorized-keys file, with the attributes of RFC 4819 section 4.1 (the format is a GoldBull design).</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Pending")]
public sealed class AuthorizedKeysTests
{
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

			IReadOnlyList<SshAuthorizedKey> read = await new SshAuthorizedKeysFile(path).FindAsync("ada", token);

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
}
