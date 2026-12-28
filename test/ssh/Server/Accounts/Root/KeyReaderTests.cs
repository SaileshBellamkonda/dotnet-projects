// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.Versioning;

using GoldBull.Ssh.Keys;
using GoldBull.Ssh.Models;
using GoldBull.Ssh.Protocol.Keys;

namespace GoldBull.Ssh.Server.Accounts.Root;

/// <summary>The login keys of an account are read as that account, and nothing of another user gets in.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SupportedOSPlatform("linux")]
[Collection(nameof(KeyHomes))]
public sealed class KeyReaderTests
{
	private const string ALICE_HOME = $"{KeyHomes.HOMES}/{KeyHomes.ALICE}";
	private const string ALICE_SSH = $"{ALICE_HOME}/.ssh";
	private const string ALICE_KEYS = $"{ALICE_SSH}/authorized_keys";
	private const string BOB_HOME = $"{KeyHomes.HOMES}/{KeyHomes.BOB}";
	private const string BOB_SSH = $"{BOB_HOME}/.ssh";

	// Puts, in turn and each in one rename, a file of the user, a symbolic link and a hard link to the other file there.
	private const string SWAP_FILE =
		"""cp -p "$1" "$1.own"; while true; do ln -s "$2" "$1.new"; mv -T "$1.new" "$1"; cp -p "$1.own" "$1.new"; mv -T "$1.new" "$1"; ln "$2" "$1.new"; mv -T "$1.new" "$1"; cp -p "$1.own" "$1.new"; mv -T "$1.new" "$1"; done""";

	// The folder of the user and a link to the other folder, one after the other under the name that is read.
	private const string SWAP_FOLDER =
		"""while true; do mv -T "$1" "$1.own"; ln -s "$2" "$1"; rm "$1"; mv -T "$1.own" "$1"; done""";

	/// <summary>TC-ACCOUNTS-020: the keys of both files are returned, the entry of the library's file alone for a key in both.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-020")]
	public async Task KeyReader_BothFiles_AreUnited()
	{
		KeyHomes.SkipUnlessContainer();
		KeyHomes.Reset(KeyHomes.ALICE);
		(string first, byte[] one) = KeyHomes.NewKey();
		(_, byte[] two) = KeyHomes.NewKey();
		_ = KeyHomes.Write(KeyHomes.ALICE, ".ssh/authorized_keys", first);
		SshHomeAuthorizedKeysStore written = new(static user => KeyHomes.Home(user));
		await written.AddAsync(
			KeyHomes.ALICE,
			new SshAuthorizedKey { Key = new SshPublicKey { KeyType = KeyHomes.TYPE, Blob = two } },
			TestContext.Current.CancellationToken);
		// Written as root, so handed over to the account.
		KeyHomes.Run("chown", "-R", "goldbull-alice:", ALICE_HOME);
		await using ReaderServer server = new();

		IReadOnlyList<byte[]> keys = await server.FindAsync(KeyHomes.ALICE);

		Assert.Equal(2, keys.Count);
		Assert.Contains(one, keys);
		Assert.Contains(two, keys);
	}

	/// <summary>TC-ACCOUNTS-021: an account without key files has no keys, and that is no refusal.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-021")]
	public async Task KeyReader_NoFiles_HaveNoKeys()
	{
		KeyHomes.SkipUnlessContainer();
		KeyHomes.Reset(KeyHomes.ALICE);
		(string mine, byte[] own) = KeyHomes.NewKey();
		await using ReaderServer server = new();

		Assert.Empty(await server.FindAsync(KeyHomes.ALICE));
		Assert.Empty(server.Events);
	}

	/// <summary>TC-ACCOUNTS-022: a name without an account and a malformed name have no keys.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-022")]
	public async Task KeyReader_UnknownAccount_HasNoKeys()
	{
		KeyHomes.SkipUnlessContainer();
		await using ReaderServer server = new();

		Assert.Empty(await server.FindAsync("goldbull-nobody-here"));
		Assert.Empty(await server.FindAsync("goldbull-alice\0"));
		Assert.Empty(server.Events);
	}

	/// <summary>TC-ACCOUNTS-023: the keys of an account with user id 0 are read only when the settings name it.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-023")]
	public async Task KeyReader_RootAccount_OnlyWhenNamed()
	{
		KeyHomes.SkipUnlessContainer();
		KeyHomes.Reset(KeyHomes.TOOR);
		(string line, byte[] blob) = KeyHomes.NewKey();
		_ = KeyHomes.Write(KeyHomes.TOOR, ".ssh/authorized_keys", line);
		await using ReaderServer unnamed = new();
		await using ReaderServer named = new(static options => options.PrivilegedAccounts.Add(KeyHomes.TOOR));

		Assert.Empty(await unnamed.FindAsync(KeyHomes.TOOR));
		Assert.Equal(blob, Assert.Single(await named.FindAsync(KeyHomes.TOOR)));
	}

	/// <summary>TC-ACCOUNTS-024: the reader runs as the account: a file only root can read gives no keys.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-024")]
	public async Task KeyReader_FileOnlyRootReads_IsRefused()
	{
		KeyHomes.SkipUnlessContainer();
		KeyHomes.Reset(KeyHomes.ALICE);
		(string mine, byte[] own) = KeyHomes.NewKey();
		await using ReaderServer server = new();
		KeyHomes.Own("root", KeyHomes.Write(KeyHomes.ALICE, ".ssh/authorized_keys", mine), KeyHomes.FILE);

		await server.RefusesAsync(KeyHomes.ALICE, "cannot be opened");
	}

	/// <summary>TC-ACCOUNTS-025: the reader has the supplementary groups of the account.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-025")]
	public async Task KeyReader_SupplementaryGroup_IsTaken()
	{
		KeyHomes.SkipUnlessContainer();
		KeyHomes.Reset(KeyHomes.ALICE);
		(string mine, byte[] own) = KeyHomes.NewKey();
		await using ReaderServer server = new();
		string path = KeyHomes.Write(KeyHomes.ALICE, ".ssh/authorized_keys", mine);
		KeyHomes.Run("chown", "root:goldbull-keys", path);
		KeyHomes.Run("chmod", "640", path);

		Assert.Equal(own, Assert.Single(await server.FindAsync(KeyHomes.ALICE)));
	}

	/// <summary>TC-ACCOUNTS-026: a key file that is a symbolic link to the file of another user gives no keys.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-026")]
	public async Task KeyReader_LinkToAnothersFile_IsRefused()
	{
		KeyHomes.SkipUnlessContainer();
		KeyHomes.Reset(KeyHomes.ALICE);
		KeyHomes.Reset(KeyHomes.BOB);
		(string mine, byte[] own) = KeyHomes.NewKey();
		(string theirs, byte[] other) = KeyHomes.NewKey();
		string bobs = KeyHomes.Write(KeyHomes.BOB, ".ssh/authorized_keys", theirs);
		await using ReaderServer server = new();
		KeyHomes.MakeFolder(KeyHomes.ALICE, ALICE_SSH);
		KeyHomes.Own(KeyHomes.BOB, BOB_HOME, "755");
		KeyHomes.Own(KeyHomes.BOB, BOB_SSH, "755");
		KeyHomes.Own(KeyHomes.BOB, bobs, "644");
		_ = File.CreateSymbolicLink(ALICE_KEYS, bobs);

		await server.RefusesAsync(KeyHomes.ALICE, "symbolic link");
	}

	/// <summary>TC-ACCOUNTS-027: a symbolic link among the folders below the home gives no keys.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-027")]
	public async Task KeyReader_LinkedFolder_IsRefused()
	{
		KeyHomes.SkipUnlessContainer();
		KeyHomes.Reset(KeyHomes.ALICE);
		KeyHomes.Reset(KeyHomes.BOB);
		(string mine, byte[] own) = KeyHomes.NewKey();
		(string theirs, byte[] other) = KeyHomes.NewKey();
		string bobs = KeyHomes.Write(KeyHomes.BOB, ".ssh/authorized_keys", theirs);
		await using ReaderServer server = new();
		KeyHomes.Own(KeyHomes.BOB, BOB_HOME, "755");
		KeyHomes.Own(KeyHomes.BOB, BOB_SSH, "755");
		KeyHomes.Own(KeyHomes.BOB, bobs, "644");
		_ = Directory.CreateSymbolicLink(ALICE_SSH, BOB_SSH);

		await server.RefusesAsync(KeyHomes.ALICE, "symbolic link");
	}

	/// <summary>TC-ACCOUNTS-028: a home that is a link is resolved: to a folder of the user it is read, to one of another user it is refused.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-028")]
	public async Task KeyReader_LinkedHome_IsResolvedAndChecked()
	{
		KeyHomes.SkipUnlessContainer();
		KeyHomes.Reset(KeyHomes.ALICE);
		(string mine, byte[] own) = KeyHomes.NewKey();
		await using ReaderServer server = new();
		const string TARGET = ALICE_HOME + "-moved";
		KeyHomes.MakeFolder(KeyHomes.ALICE, TARGET);
		KeyHomes.MakeFolder(KeyHomes.ALICE, TARGET + "/.ssh");
		await File.WriteAllTextAsync(TARGET + "/.ssh/authorized_keys", mine, TestContext.Current.CancellationToken);
		KeyHomes.Own(KeyHomes.ALICE, TARGET + "/.ssh/authorized_keys", KeyHomes.FILE);
		Directory.Delete(ALICE_HOME);
		_ = Directory.CreateSymbolicLink(ALICE_HOME, TARGET);

		try
		{
			Assert.Equal(own, Assert.Single(await server.FindAsync(KeyHomes.ALICE)));

			KeyHomes.Own(KeyHomes.BOB, TARGET, "755");
			await server.RefusesAsync(KeyHomes.ALICE, "another user");
		}
		finally
		{
			Directory.Delete(ALICE_HOME);
			Directory.Delete(TARGET, recursive: true);
			KeyHomes.Reset(KeyHomes.ALICE);
		}
	}

	/// <summary>TC-ACCOUNTS-029: a key file that is a hard link to the file of another user gives no keys.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-029")]
	public async Task KeyReader_HardLinkToAnothersFile_IsRefused()
	{
		KeyHomes.SkipUnlessContainer();
		KeyHomes.Reset(KeyHomes.ALICE);
		KeyHomes.Reset(KeyHomes.BOB);
		(string mine, byte[] own) = KeyHomes.NewKey();
		(string theirs, byte[] other) = KeyHomes.NewKey();
		string bobs = KeyHomes.Write(KeyHomes.BOB, ".ssh/authorized_keys", theirs);
		await using ReaderServer server = new();
		KeyHomes.Own(KeyHomes.BOB, bobs, "644");
		KeyHomes.MakeFolder(KeyHomes.ALICE, ALICE_SSH);
		KeyHomes.Run("ln", bobs, ALICE_KEYS);

		await server.RefusesAsync(KeyHomes.ALICE, "another user");
	}

	/// <summary>TC-ACCOUNTS-030: a named pipe in the place of a key file gives no keys and does not hold the reader.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-030")]
	public async Task KeyReader_Fifo_IsRefusedWithoutWaiting()
	{
		KeyHomes.SkipUnlessContainer();
		KeyHomes.Reset(KeyHomes.ALICE);
		(string mine, byte[] own) = KeyHomes.NewKey();
		await using ReaderServer server = new();
		KeyHomes.MakeFolder(KeyHomes.ALICE, ALICE_SSH);
		KeyHomes.Run("mkfifo", ALICE_KEYS);
		KeyHomes.Own(KeyHomes.ALICE, ALICE_KEYS, KeyHomes.FILE);

		await server.RefusesAsync(KeyHomes.ALICE, "not a regular file");
	}

	/// <summary>TC-ACCOUNTS-031: a folder in the place of a key file gives no keys.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-031")]
	public async Task KeyReader_FolderInPlaceOfFile_IsRefused()
	{
		KeyHomes.SkipUnlessContainer();
		KeyHomes.Reset(KeyHomes.ALICE);
		(string mine, byte[] own) = KeyHomes.NewKey();
		await using ReaderServer server = new();
		KeyHomes.MakeFolder(KeyHomes.ALICE, ALICE_SSH);
		KeyHomes.MakeFolder(KeyHomes.ALICE, ALICE_KEYS);

		await server.RefusesAsync(KeyHomes.ALICE, "not a regular file");
	}

	/// <summary>TC-ACCOUNTS-032: a home, folder or file owned by another user gives no keys; one owned by root is taken.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-032")]
	public async Task KeyReader_WrongOwner_IsRefused()
	{
		KeyHomes.SkipUnlessContainer();
		KeyHomes.Reset(KeyHomes.ALICE);
		(string mine, byte[] own) = KeyHomes.NewKey();
		await using ReaderServer server = new();
		string path = KeyHomes.Write(KeyHomes.ALICE, ".ssh/authorized_keys", mine);

		foreach (string part in new[] { path, ALICE_SSH, ALICE_HOME })
		{
			KeyHomes.Run("chmod", "a+rX", part);
			KeyHomes.Run("chown", KeyHomes.BOB, part);
			await server.RefusesAsync(KeyHomes.ALICE, "another user");
			KeyHomes.Run("chown", "root", part);
			Assert.Equal(own, Assert.Single(await server.FindAsync(KeyHomes.ALICE)));
		}
	}

	/// <summary>TC-ACCOUNTS-033: a home, folder or file that its group or others can write gives no keys.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-033")]
	public async Task KeyReader_WritableByOthers_IsRefused()
	{
		KeyHomes.SkipUnlessContainer();
		KeyHomes.Reset(KeyHomes.ALICE);
		(string mine, byte[] own) = KeyHomes.NewKey();
		await using ReaderServer server = new();
		string path = KeyHomes.Write(KeyHomes.ALICE, ".ssh/authorized_keys", mine);

		foreach (string part in new[] { path, ALICE_SSH, ALICE_HOME })
		{
			foreach (string bit in new[] { "g+w", "o+w" })
			{
				KeyHomes.Run("chmod", bit, part);
				await server.RefusesAsync(KeyHomes.ALICE, "can be written by its group or by others");
				KeyHomes.Run("chmod", "go-w", part);
			}
		}

		Assert.Equal(own, Assert.Single(await server.FindAsync(KeyHomes.ALICE)));
	}

	/// <summary>TC-ACCOUNTS-034: a key file that cannot be used gives no keys of either file.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-034")]
	public async Task KeyReader_OneRefusedFile_RefusesBoth()
	{
		KeyHomes.SkipUnlessContainer();
		KeyHomes.Reset(KeyHomes.ALICE);
		(string mine, byte[] own) = KeyHomes.NewKey();
		await using ReaderServer server = new();
		_ = KeyHomes.Write(KeyHomes.ALICE, ".ssh/authorized_keys", mine);
		string json = KeyHomes.Write(KeyHomes.ALICE, ".goldbull-ssh/authorized_keys.json", "[]");
		KeyHomes.Run("chmod", "o+w", json);

		await server.RefusesAsync(KeyHomes.ALICE, "can be written");

		KeyHomes.Run("chmod", "o-w", json);
		await File.WriteAllTextAsync(json, "not json", TestContext.Current.CancellationToken);
		_ = await Assert.ThrowsAsync<SshKeyException>(() => server.FindAsync(KeyHomes.ALICE));
	}

	/// <summary>TC-ACCOUNTS-035: a key file over the size limit gives no keys.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-035")]
	public async Task KeyReader_OverLargeFile_IsRefused()
	{
		KeyHomes.SkipUnlessContainer();
		KeyHomes.Reset(KeyHomes.ALICE);
		(string mine, byte[] own) = KeyHomes.NewKey();
		await using ReaderServer server = new();
		_ = KeyHomes.Write(KeyHomes.ALICE, ".ssh/authorized_keys", mine + new string('#', 1024 * 1024));

		await server.RefusesAsync(KeyHomes.ALICE, "larger than");
	}

	/// <summary>TC-ACCOUNTS-036: while a key file is swapped with links to the file of another user, no lookup returns a key of that user.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-036")]
	public async Task KeyReader_SwappedFile_NeverGivesAnothersKey()
	{
		KeyHomes.SkipUnlessContainer();
		KeyHomes.Reset(KeyHomes.ALICE);
		KeyHomes.Reset(KeyHomes.BOB);
		(string mine, byte[] own) = KeyHomes.NewKey();
		(string theirs, byte[] other) = KeyHomes.NewKey();
		string bobs = KeyHomes.Write(KeyHomes.BOB, ".ssh/authorized_keys", theirs);
		await using ReaderServer server = new();
		KeyHomes.Own(KeyHomes.BOB, BOB_HOME, "755");
		KeyHomes.Own(KeyHomes.BOB, BOB_SSH, "755");
		KeyHomes.Own(KeyHomes.BOB, bobs, "644");
		string path = KeyHomes.Write(KeyHomes.ALICE, ".ssh/authorized_keys", mine);

		await NeverOthersAsync(server, other, SWAP_FILE, path, bobs);
	}

	/// <summary>TC-ACCOUNTS-037: while the key folder is swapped with a link to that of another user, no lookup returns a key of that user.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-037")]
	public async Task KeyReader_SwappedFolder_NeverGivesAnothersKey()
	{
		KeyHomes.SkipUnlessContainer();
		KeyHomes.Reset(KeyHomes.ALICE);
		KeyHomes.Reset(KeyHomes.BOB);
		(string mine, byte[] own) = KeyHomes.NewKey();
		(string theirs, byte[] other) = KeyHomes.NewKey();
		string bobs = KeyHomes.Write(KeyHomes.BOB, ".ssh/authorized_keys", theirs);
		await using ReaderServer server = new();
		KeyHomes.Own(KeyHomes.BOB, BOB_HOME, "755");
		KeyHomes.Own(KeyHomes.BOB, BOB_SSH, "755");
		KeyHomes.Own(KeyHomes.BOB, bobs, "644");
		_ = KeyHomes.Write(KeyHomes.ALICE, ".ssh/authorized_keys", mine);

		await NeverOthersAsync(server, other, SWAP_FOLDER, ALICE_SSH, BOB_SSH);
	}

	/// <summary>TC-ACCOUNTS-038: a lookup that takes longer than the limit is refused and recorded.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-038")]
	public async Task KeyReader_SlowReader_IsRefused()
	{
		KeyHomes.SkipUnlessContainer();
		await using ReaderServer server = new(static options => options.KeyReadTimeout = TimeSpan.FromMilliseconds(1));

		await server.RefusesAsync(KeyHomes.ALICE, "took too long");
	}

	/// <summary>TC-ACCOUNTS-039: a reader that ends without an answer refuses the lookup.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-039")]
	public async Task KeyReader_ReaderThatCannotWork_IsRefused()
	{
		KeyHomes.SkipUnlessContainer();
		await using ReaderServer server = new(readerHasAccounts: false);

		await server.RefusesAsync(KeyHomes.ALICE, "could not be read");
	}

	/// <summary>TC-ACCOUNTS-040: lookups beyond the number of readers wait and then answer.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-040")]
	public async Task KeyReader_MoreLookupsThanReaders_AllAnswer()
	{
		KeyHomes.SkipUnlessContainer();
		KeyHomes.Reset(KeyHomes.ALICE);
		(string mine, byte[] own) = KeyHomes.NewKey();
		await using ReaderServer server = new(static options => options.MaximumKeyReaders = 2);
		_ = KeyHomes.Write(KeyHomes.ALICE, ".ssh/authorized_keys", mine);

		IReadOnlyList<byte[]>[] answers = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => server.FindAsync(KeyHomes.ALICE)));

		Assert.All(answers, keys => Assert.Equal(own, Assert.Single(keys)));
	}

	/// <summary>TC-ACCOUNTS-046: the services of the application are made in a reader after it took the account.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-046")]
	public async Task KeyReader_ApplicationServices_AreMadeAsTheAccount()
	{
		KeyHomes.SkipUnlessContainer();
		KeyHomes.Reset(KeyHomes.ALICE);
		(string mine, byte[] own) = KeyHomes.NewKey();
		_ = KeyHomes.Write(KeyHomes.ALICE, ".ssh/authorized_keys", mine);
		await using ReaderServer server = new(refusesRootServices: true);

		Assert.Equal(own, Assert.Single(await server.FindAsync(KeyHomes.ALICE)));
	}

	// Looks the keys up while a shell of this test swaps what is at the path: the other key never comes out.
	private static async Task NeverOthersAsync(ReaderServer server, byte[] other, string script, string path, string target)
	{
		using Process swapper = Process.Start(new ProcessStartInfo("sh", ["-c", script, "swap", path, target]))!;

		try
		{
			for (int i = 0; i < 100; i++)
			{
				try
				{
					Assert.DoesNotContain(await server.FindAsync(KeyHomes.ALICE), key => key.AsSpan().SequenceEqual(other));
				}
				catch (SshKeyException)
				{
					// A refusal gives no key.
				}
			}

			// The swapping went on all the time.
			Assert.False(swapper.HasExited);
		}
		finally
		{
			swapper.Kill(entireProcessTree: true);
			await swapper.WaitForExitAsync(TestContext.Current.CancellationToken);
		}
	}
}
