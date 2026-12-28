// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Runtime.Versioning;

using GoldBull.Ssh.Keys;
using GoldBull.Ssh.Models;
using GoldBull.Ssh.Protocol.Keys;

namespace GoldBull.Ssh.Server.Accounts.Root;

/// <summary>The login keys of an account are written as that account, and nothing lands outside its home folder.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SupportedOSPlatform("linux")]
[Collection(nameof(KeyHomes))]
public sealed class KeyWriterTests
{
	private const string ALICE_HOME = $"{KeyHomes.HOMES}/{KeyHomes.ALICE}";
	private const string ALICE_SSH = $"{ALICE_HOME}/.ssh";
	private const string ALICE_TEXT = $"{ALICE_SSH}/authorized_keys";
	private const string ALICE_STORE = $"{ALICE_HOME}/.goldbull-ssh";
	private const string ALICE_LIBRARY = $"{ALICE_STORE}/authorized_keys.json";
	private const string BOB_HOME = $"{KeyHomes.HOMES}/{KeyHomes.BOB}";
	private const string BOB_FOLDER = $"{BOB_HOME}/.goldbull-ssh";

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	/// <summary>TC-PKACCOUNTS-001: the folder and the file that a change makes are the account's and nobody else's.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-PKACCOUNTS-001")]
	public async Task KeyWriter_NewFile_IsTheAccountsOnly()
	{
		KeyHomes.SkipUnlessContainer();
		KeyHomes.Reset(KeyHomes.ALICE);
		(_, byte[] blob) = KeyHomes.NewKey();
		await using ReaderServer server = new();

		await server.Store.AddAsync(KeyHomes.ALICE, Key(blob), Token);

		// Mode 700 and 600, owned by the account although the server runs as root.
		Assert.Equal($"{KeyHomes.ALICE} 700", await StatusAsync(ALICE_STORE));
		Assert.Equal($"{KeyHomes.ALICE} 600", await StatusAsync(ALICE_LIBRARY));
		Assert.Equal(blob, Assert.Single(await server.FindAsync(KeyHomes.ALICE)));
	}

	/// <summary>TC-PKACCOUNTS-002: a folder that is a link takes no write to where it leads.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-PKACCOUNTS-002")]
	public async Task KeyWriter_LinkedFolder_IsRefused()
	{
		KeyHomes.SkipUnlessContainer();
		KeyHomes.Reset(KeyHomes.ALICE);
		KeyHomes.Reset(KeyHomes.BOB);
		KeyHomes.MakeFolder(KeyHomes.ALICE, BOB_FOLDER);
		_ = Directory.CreateSymbolicLink(ALICE_STORE, BOB_FOLDER);
		(_, byte[] blob) = KeyHomes.NewKey();
		await using ReaderServer server = new();

		SshKeyException refused = await Assert.ThrowsAsync<SshKeyException>(async () => await server.Store.AddAsync(KeyHomes.ALICE, Key(blob), Token));

		Assert.Contains("symbolic link", refused.Message, StringComparison.Ordinal);
		Assert.Empty(Directory.GetFileSystemEntries(BOB_FOLDER));
		// A removal through a linked folder of the text file changes nothing either.
		KeyHomes.Reset(KeyHomes.ALICE);
		KeyHomes.MakeFolder(KeyHomes.ALICE, $"{BOB_HOME}/.ssh");
		(string line, byte[] other) = KeyHomes.NewKey();
		await File.WriteAllTextAsync($"{BOB_HOME}/.ssh/authorized_keys", line, Token);
		KeyHomes.Own(KeyHomes.ALICE, $"{BOB_HOME}/.ssh/authorized_keys", KeyHomes.FILE);
		_ = Directory.CreateSymbolicLink(ALICE_SSH, $"{BOB_HOME}/.ssh");

		_ = await Assert.ThrowsAsync<SshKeyException>(async () => await server.Store.RemoveAsync(KeyHomes.ALICE, Public(other), Token));

		Assert.Equal(line, await File.ReadAllTextAsync($"{BOB_HOME}/.ssh/authorized_keys", Token));
	}

	/// <summary>TC-PKACCOUNTS-003: a key file or lock file that is a link is refused.</summary>
	/// <param name="name">The name below the library folder that is a link.</param>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Theory]
	[InlineData("authorized_keys.json")]
	[InlineData("authorized_keys.json.lock")]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-PKACCOUNTS-003")]
	public async Task KeyWriter_LinkedFile_IsRefused(string name)
	{
		KeyHomes.SkipUnlessContainer();
		KeyHomes.Reset(KeyHomes.ALICE);
		string target = KeyHomes.Write(KeyHomes.ALICE, "elsewhere", "kept");
		KeyHomes.MakeFolder(KeyHomes.ALICE, ALICE_STORE);
		_ = File.CreateSymbolicLink($"{ALICE_STORE}/{name}", target);
		(_, byte[] blob) = KeyHomes.NewKey();
		await using ReaderServer server = new();

		_ = await Assert.ThrowsAsync<SshKeyException>(async () => await server.Store.AddAsync(KeyHomes.ALICE, Key(blob), Token));

		Assert.Equal("kept", await File.ReadAllTextAsync(target, Token));
	}

	/// <summary>TC-PKACCOUNTS-004: writers of one file wait for each other, so no key is lost.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-PKACCOUNTS-004")]
	public async Task KeyWriter_ConcurrentWriters_LoseNoKey()
	{
		KeyHomes.SkipUnlessContainer();
		KeyHomes.Reset(KeyHomes.ALICE);
		byte[][] blobs = [.. Enumerable.Range(0, 8).Select(static _ => KeyHomes.NewKey().Blob)];
		// Two servers, so that the processes are not held to one slot of an account.
		await using ReaderServer first = new(static options => options.KeyReadTimeout = TimeSpan.FromMinutes(1));
		await using ReaderServer second = new(static options => options.KeyReadTimeout = TimeSpan.FromMinutes(1));

		await Task.WhenAll(blobs.Select((blob, index) =>
			(index % 2 == 0 ? first : second).Store.AddAsync(KeyHomes.ALICE, Key(blob), Token).AsTask()));

		IReadOnlyList<byte[]> found = await first.FindAsync(KeyHomes.ALICE);
		Assert.Equal(blobs.Length, found.Count);
		Assert.All(blobs, blob => Assert.Contains(blob, found));
		Assert.Empty(Directory.GetFiles(ALICE_STORE, "*.tmp"));
	}

	/// <summary>TC-PKACCOUNTS-005: a change that fails part-way leaves what was there and no temporary file.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-PKACCOUNTS-005")]
	public async Task KeyWriter_FailurePartWay_KeepsTheOldFile()
	{
		KeyHomes.SkipUnlessContainer();
		KeyHomes.Reset(KeyHomes.ALICE);
		(string line, byte[] blob) = KeyHomes.NewKey();
		_ = KeyHomes.Write(KeyHomes.ALICE, ".ssh/authorized_keys", line);
		await using ReaderServer server = new();
		// Makes the folder, the library file and its lock file.
		await server.Store.AddAsync(KeyHomes.ALICE, Key(blob), Token);
		string before = await File.ReadAllTextAsync(ALICE_LIBRARY, Token);
		// The account can no longer make a file in the folder; the lock file that is there still opens.
		KeyHomes.Own(KeyHomes.ALICE, ALICE_STORE, "500");

		_ = await Assert.ThrowsAsync<SshKeyException>(async () => await server.Store.AddAsync(KeyHomes.ALICE, Key(KeyHomes.NewKey().Blob), Token));
		_ = await Assert.ThrowsAsync<SshKeyException>(async () => await server.Store.RemoveAsync(KeyHomes.ALICE, Public(blob), Token));

		Assert.Equal(before, await File.ReadAllTextAsync(ALICE_LIBRARY, Token));
		Assert.Empty(Directory.GetFiles(ALICE_STORE, "*.tmp"));
		Assert.Empty(Directory.GetFiles(ALICE_SSH, "*.tmp"));
		// The removal got as far as the text file, and the library entry still restricts the key.
		Assert.Equal("", await File.ReadAllTextAsync(ALICE_TEXT, Token));
	}

	/// <summary>TC-PKACCOUNTS-006: a name without an account changes nothing.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-PKACCOUNTS-006")]
	public async Task KeyWriter_UnknownAccount_IsRefused()
	{
		KeyHomes.SkipUnlessContainer();
		(_, byte[] blob) = KeyHomes.NewKey();
		await using ReaderServer server = new();

		_ = await Assert.ThrowsAsync<SshKeyException>(async () => await server.Store.AddAsync("goldbull-nobody-here", Key(blob), Token));
		_ = await Assert.ThrowsAsync<SshKeyException>(async () => await server.Store.RemoveAsync("goldbull-nobody-here", Public(blob), Token));
	}

	/// <summary>TC-PKACCOUNTS-007: a removal takes the key out of both files and keeps every other byte.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-PKACCOUNTS-007")]
	public async Task KeyWriter_Remove_TakesTheKeyFromBoth()
	{
		KeyHomes.SkipUnlessContainer();
		KeyHomes.Reset(KeyHomes.ALICE);
		(string line, byte[] blob) = KeyHomes.NewKey();
		(string kept, byte[] other) = KeyHomes.NewKey();
		_ = KeyHomes.Write(KeyHomes.ALICE, ".ssh/authorized_keys", $"# mine\r\n{line}unreadable line\n{kept}");
		await using ReaderServer server = new();
		await server.Store.AddAsync(KeyHomes.ALICE, Key(blob), Token);

		Assert.True(await server.Store.RemoveAsync(KeyHomes.ALICE, Public(blob), Token));

		Assert.Equal($"# mine\r\nunreadable line\n{kept}", await File.ReadAllTextAsync(ALICE_TEXT, Token));
		Assert.Equal(other, Assert.Single(await server.FindAsync(KeyHomes.ALICE)));
		Assert.False(await server.Store.RemoveAsync(KeyHomes.ALICE, Public(blob), Token));
	}

	/// <summary>TC-PKACCOUNTS-008: a key that an expired line holds back is not added without that line's limit.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-PKACCOUNTS-008")]
	public async Task KeyWriter_HeldBackKey_IsNotAdded()
	{
		KeyHomes.SkipUnlessContainer();
		KeyHomes.Reset(KeyHomes.ALICE);
		(string line, byte[] blob) = KeyHomes.NewKey();
		_ = KeyHomes.Write(KeyHomes.ALICE, ".ssh/authorized_keys", "expiry-time=\"20000101\" " + line);
		await using ReaderServer server = new();

		SshKeyException refused = await Assert.ThrowsAsync<SshKeyException>(async () => await server.Store.AddAsync(KeyHomes.ALICE, Key(blob), Token));

		Assert.Contains("holds the key back", refused.Message, StringComparison.Ordinal);
		Assert.Empty(await server.FindAsync(KeyHomes.ALICE));
	}

	private static SshPublicKey Public(byte[] blob) => new() { KeyType = KeyHomes.TYPE, Blob = blob };

	private static SshAuthorizedKey Key(byte[] blob) => new() { Key = Public(blob) };

	private static async Task<string> StatusAsync(string path)
	{
		using System.Diagnostics.Process process = System.Diagnostics.Process.Start(
			new System.Diagnostics.ProcessStartInfo("/usr/bin/stat", ["-c", "%U %a", path]) { RedirectStandardOutput = true })!;
		string status = await process.StandardOutput.ReadToEndAsync(Token);
		await process.WaitForExitAsync(Token);

		return status.Trim();
	}
}
