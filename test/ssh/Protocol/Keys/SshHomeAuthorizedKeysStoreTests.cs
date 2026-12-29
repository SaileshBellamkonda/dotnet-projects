// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Protocol.Doubles;

namespace GoldBull.Ssh.Protocol.Keys;

/// <summary>The keys of a home folder, read from both files (the precedence is a GoldBull design).</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SshHomeAuthorizedKeysStoreTests : IDisposable
{
	private const string HEADER = "{\"format\":\"goldbull.authorized-keys\",\"version\":1}\n";

	private readonly KeyHome _home = new();

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	public void Dispose() => _home.Dispose();

	[Fact]
	[Trait("Case", "TC-AUTHKEYS-008")]
	public async Task Keys_OfBothFiles_AreReturned_WithTheLibraryEntryAlone_ForAKeyInBoth()
	{
		SshPublicKey both = KeyFixtures.PublicKey();
		SshPublicKey own = KeyFixtures.PublicKey();
		SshPublicKey text = KeyFixtures.PublicKey();
		await _home.WriteKeysAsync(HEADER + KeyHome.Entry(both, ",\"owner\":\"Ada\"") + KeyHome.Entry(own), Token);
		await _home.WriteTextAsync($"no-pty {KeyHome.Text(both)}\n{KeyHome.Text(text)}\n", Token);

		IReadOnlyList<SshAuthorizedKey> keys = await _home.Store().FindAsync("ada", Token);

		Assert.Equal([both.Blob.ToArray(), own.Blob.ToArray(), text.Blob.ToArray()], keys.Select(static key => key.Key.Blob.ToArray()));
		Assert.Equal("Ada", keys[0].Owner);
		Assert.Empty(keys[0].Options);
	}

	[Theory]
	[InlineData(",\"expires\":\"2000-01-01T00:00:00Z\"")]
	[InlineData(",\"options\":[{\"name\":\"frobnicate\",\"value\":\"\",\"critical\":true}]")]
	[Trait("Case", "TC-AUTHKEYS-008")]
	public async Task LibraryEntryThatIsNotInForce_DoesNotFallBackToTheTextLine(string members)
	{
		SshPublicKey key = KeyFixtures.PublicKey();
		await _home.WriteKeysAsync(HEADER + KeyHome.Entry(key, members), Token);
		await _home.WriteTextAsync($"{KeyHome.Text(key)}\n", Token);

		Assert.Empty(await _home.Store().FindAsync("ada", Token));
	}

	[Fact]
	[Trait("Case", "TC-AUTHKEYS-008")]
	public async Task ExpiredAndRejectedLines_GiveNoKey()
	{
		SshPublicKey good = KeyFixtures.PublicKey();
		await _home.WriteTextAsync(
			$"expiry-time=\"20000101\" {KeyHome.Text(KeyFixtures.PublicKey())}\r\nfrobnicate {KeyHome.Text(KeyFixtures.PublicKey())}\r\n{KeyHome.Text(good)}",
			Token);

		SshAuthorizedKey key = Assert.Single(await _home.Store().FindAsync("ada", Token));

		Assert.Equal(good.Blob.ToArray(), key.Key.Blob.ToArray());
	}

	[Fact]
	[Trait("Case", "TC-AUTHKEYS-009")]
	public async Task MissingFiles_AndUsersWithoutAHome_HaveNoKeys()
	{
		Assert.Empty(await _home.Store().FindAsync("ada", Token));
		await _home.WriteTextAsync($"{KeyHome.Text(KeyFixtures.PublicKey())}\n", Token);
		await System.IO.File.WriteAllTextAsync(_home.TextPath + "2", $"{KeyHome.Text(KeyFixtures.PublicKey())}\n", Token);

		Assert.Single(await _home.Store().FindAsync("ada", Token));
		Assert.Empty(await _home.Store().FindAsync("nobody", Token));
	}

	[Theory]
	[InlineData("nonsense\n")]
	[InlineData("{\"format\":\"goldbull.authorized-keys\",\"version\":2}\n")]
	[Trait("Case", "TC-AUTHKEYS-009")]
	public async Task LibraryFileThatDoesNotParse_GivesNoKeyOfEitherFile(string content)
	{
		await _home.WriteKeysAsync(content, Token);
		await _home.WriteTextAsync($"{KeyHome.Text(KeyFixtures.PublicKey())}\n", Token);

		await Assert.ThrowsAsync<SshKeyException>(() => _home.Store().FindAsync("ada", Token).AsTask());
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-AUTHKEYS-009")]
	public async Task FileThatIsTooLarge_GivesNoKey(bool text)
	{
		string large = new('#', 4096);
		await _home.WriteTextAsync(text ? large : $"{KeyHome.Text(KeyFixtures.PublicKey())}\n", Token);
		await _home.WriteKeysAsync(text ? HEADER : large, Token);

		SshKeyException failure = await Assert.ThrowsAsync<SshKeyException>(
			() => _home.Store(new SshKeyStoreOptions { MaximumFileSize = 2048 }).FindAsync("ada", Token).AsTask());

		Assert.Equal(SshKeyFailure.LimitExceeded, failure.Failure);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-AUTHKEYS-009")]
	public async Task FileThatOthersCanWrite_OrThatIsALink_GivesNoKey(bool link)
	{
		Assert.SkipWhen(OperatingSystem.IsWindows(), "Unix modes and links.");
		await _home.WriteTextAsync($"{KeyHome.Text(KeyFixtures.PublicKey())}\n", Token);

		if (link)
		{
			string target = _home.TextPath + ".target";
			System.IO.File.Move(_home.TextPath, target);
			_ = System.IO.File.CreateSymbolicLink(_home.TextPath, target);
		}
		else if (!OperatingSystem.IsWindows())
		{
			System.IO.File.SetUnixFileMode(_home.TextPath, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupWrite);
		}

		SshKeyException failure = await Assert.ThrowsAsync<SshKeyException>(() => _home.Store().FindAsync("ada", Token).AsTask());

		Assert.Equal(SshKeyFailure.UnsafePermissions, failure.Failure);
	}

	[Fact]
	[Trait("Case", "TC-AUTHKEYS-009")]
	public async Task FileOverTheLimitOfAHomeFile_GivesNoKey_WhateverTheOptionsAllow()
	{
		await _home.WriteTextAsync(new string('#', SshHomeAuthorizedKeysStore.MAXIMUM_FILE_SIZE + 1), Token);

		SshKeyException failure = await Assert.ThrowsAsync<SshKeyException>(() => _home.Store().FindAsync("ada", Token).AsTask());

		Assert.Equal(SshKeyFailure.LimitExceeded, failure.Failure);
	}

	// A named pipe that nobody writes to would hold an open for ever.
	[Theory]
	[InlineData("read")]
	[InlineData("write")]
	[InlineData("lock")]
	[Trait("Case", "TC-AUTHKEYS-009")]
	public async Task NamedPipeInTheWayOfAFile_IsRefused_WithoutWaiting(string use)
	{
		Assert.SkipUnless(OperatingSystem.IsLinux(), "Named pipes of Linux.");
		string path = Path.Combine(_home.Folder, "keys");
		using (Process maker = Process.Start("mkfifo", [use == "lock" ? path + ".lock" : path]))
		{
			await maker.WaitForExitAsync(Token);
			Assert.Equal(0, maker.ExitCode);
		}

		SshKeyFileAccess files = new();
		Task asked = Task.Run(
			async () =>
			{
				switch (use)
				{
					case "read":
						_ = await files.OpenReadAsync(path, Token);

						break;
					case "write":
						await files.ReplaceAsync(path, "x"u8.ToArray(), Token);

						break;
					default:
						_ = await files.LockAsync(path, Token);

						break;
				}
			},
			Token);

		SshKeyException failure = await Assert.ThrowsAsync<SshKeyException>(() => asked.WaitAsync(TimeSpan.FromSeconds(10), Token));

		Assert.Equal(SshKeyFailure.UnsafePermissions, failure.Failure);
	}

	[Fact]
	[Trait("Case", "TC-AUTHKEYS-009")]
	public async Task LockFileThatIsADanglingLink_IsRefused_AndItsTargetIsNotMade()
	{
		Assert.SkipWhen(OperatingSystem.IsWindows(), "Links of Unix.");
		string path = Path.Combine(_home.Folder, "keys");
		string target = Path.Combine(_home.Folder, "elsewhere");
		_ = System.IO.File.CreateSymbolicLink(path + ".lock", target);

		SshKeyException failure = await Assert.ThrowsAsync<SshKeyException>(async () => await new SshKeyFileAccess().LockAsync(path, Token));

		Assert.Equal(SshKeyFailure.UnsafePermissions, failure.Failure);
		Assert.False(System.IO.File.Exists(target));
	}
}
