// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text;

using GoldBull.Ssh.Protocol.Doubles;

namespace GoldBull.Ssh.Protocol.Keys;

/// <summary>Changes of the keys of a home folder (a GoldBull design).</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SshHomeAuthorizedKeysWriteTests : IDisposable
{
	private readonly KeyHome _home = new();

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	public void Dispose() => _home.Dispose();

	[Fact]
	[Trait("Case", "TC-AUTHKEYS-010")]
	public async Task Add_WritesTheLibraryFileForItsOwnerOnly_AndReplacesTheOptions()
	{
		SshPublicKey key = KeyFixtures.PublicKey();
		SshHomeAuthorizedKeysStore store = _home.Store();

		await store.AddAsync("ada", new SshAuthorizedKey { Key = key, Owner = "first" }, Token);
		await store.AddAsync("ada", new SshAuthorizedKey { Key = key, Owner = "second" }, Token);

		Assert.Equal("second", Assert.Single(await store.FindAsync("ada", Token)).Owner);
		Assert.False(System.IO.File.Exists(_home.TextPath));

		if (!OperatingSystem.IsWindows())
		{
			Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, System.IO.File.GetUnixFileMode(_home.KeysPath));
			Assert.Equal(
				UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute,
				System.IO.File.GetUnixFileMode(Path.GetDirectoryName(_home.KeysPath)!));
		}
	}

	[Fact]
	[Trait("Case", "TC-AUTHKEYS-010")]
	public async Task Add_ForAUserWithoutAHome_IsRefused() => await Assert.ThrowsAsync<ArgumentException>(
		() => _home.Store().AddAsync("nobody", new SshAuthorizedKey { Key = KeyFixtures.PublicKey() }, Token).AsTask());

	[Fact]
	[Trait("Case", "TC-AUTHKEYS-011")]
	public async Task Remove_TakesTheKeyOutOfBothFiles_AndLeavesEveryOtherByte()
	{
		SshPublicKey gone = KeyFixtures.PublicKey();
		SshPublicKey kept = KeyFixtures.PublicKey();
		byte[] before = [.. "# "u8.ToArray(), .. Encoding.UTF8.GetBytes(KeyHome.Text(gone)), .. " in a comment, caf"u8.ToArray(), 0xE9, .. "\r\n\r\n"u8.ToArray()];
		byte[] between = Encoding.UTF8.GetBytes($"frobnicate {KeyHome.Text(kept)}\nnot a key \"\n  {KeyHome.Text(kept)}   comment  \r\n");
		byte[] after = Encoding.UTF8.GetBytes("# no line end");
		byte[] text =
		[
			.. before,
			.. Encoding.UTF8.GetBytes($"{KeyHome.Text(gone)} one\r\n"),
			.. between,
			.. Encoding.UTF8.GetBytes($"environment=\"A=b\" {KeyHome.Text(gone)}\ncommand=\"unterminated {KeyHome.Text(gone)}\n"),
			.. after,
		];
		await _home.WriteTextAsync(string.Empty, Token);
		await System.IO.File.WriteAllBytesAsync(_home.TextPath, text, Token);
		SshHomeAuthorizedKeysStore store = _home.Store();
		await store.AddAsync("ada", new SshAuthorizedKey { Key = gone }, Token);
		await store.AddAsync("ada", new SshAuthorizedKey { Key = kept, Owner = "Ada" }, Token);

		Assert.True(await store.RemoveAsync("ada", gone, Token));

		byte[] expected = [.. before, .. between, .. after];
		Assert.Equal(expected, await System.IO.File.ReadAllBytesAsync(_home.TextPath, Token));
		Assert.Equal("Ada", Assert.Single(await store.FindAsync("ada", Token), key => key.Owner is not null).Owner);
		Assert.DoesNotContain(await store.FindAsync("ada", Token), key => key.Key.Blob.Span.SequenceEqual(gone.Blob.Span));
		Assert.False(await store.RemoveAsync("ada", gone, Token));
	}

	// The decoder of base64 passes over these, so a line that another reader takes for the key must go with it.
	[Theory]
	[InlineData("\t", " ")]
	[InlineData("\r", " ")]
	[InlineData("\r", "\t")]
	[Trait("Case", "TC-AUTHKEYS-011")]
	public async Task Remove_TakesALineWithATabOrACarriageReturnInTheKey(string inside, string separator)
	{
		SshPublicKey key = KeyFixtures.PublicKey();
		string line = KeyHome.Text(key);
		line = line.Insert(line.Length - 8, inside).Replace(" ", separator, StringComparison.Ordinal);
		await _home.WriteTextAsync($"{line}\n# kept\n", Token);

		Assert.True(await _home.Store().RemoveAsync("ada", key, Token));

		Assert.Equal("# kept\n", await System.IO.File.ReadAllTextAsync(_home.TextPath, Token));
	}

	[Fact]
	[Trait("Case", "TC-AUTHKEYS-011")]
	public async Task Remove_OfAKeyThatIsNowhere_MakesNothing()
	{
		Assert.False(await _home.Store().RemoveAsync("ada", KeyFixtures.PublicKey(), Token));
		Assert.False(await _home.Store().RemoveAsync("nobody", KeyFixtures.PublicKey(), Token));

		Assert.Empty(Directory.GetFileSystemEntries(_home.Folder));
	}

	// A removal that stops after one file must not leave the key with fewer restrictions than it had.
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-AUTHKEYS-012")]
	public async Task Remove_ThatCannotWriteAFile_LeavesItAsItWas(bool text)
	{
		SshPublicKey key = KeyFixtures.PublicKey();
		string line = $"{KeyHome.Text(key)}\n";
		await _home.WriteTextAsync(line, Token);
		await _home.Store().AddAsync("ada", new SshAuthorizedKey { Key = key, Owner = "Ada" }, Token);
		byte[] keys = await System.IO.File.ReadAllBytesAsync(_home.KeysPath, Token);
		FailingAccess files = new(text ? _home.TextPath : _home.KeysPath);

		await Assert.ThrowsAsync<SshKeyException>(() => _home.Store(files: files).RemoveAsync("ada", key, Token).AsTask());

		Assert.Equal(keys, await System.IO.File.ReadAllBytesAsync(_home.KeysPath, Token));
		Assert.Equal(text ? line : string.Empty, await System.IO.File.ReadAllTextAsync(_home.TextPath, Token));
		Assert.Equal("Ada", Assert.Single(await _home.Store().FindAsync("ada", Token)).Owner);
	}

	[Fact]
	[Trait("Case", "TC-AUTHKEYS-012")]
	public async Task Remove_WithALibraryFileThatDoesNotParse_ChangesNothing()
	{
		SshPublicKey key = KeyFixtures.PublicKey();
		string line = $"{KeyHome.Text(key)}\n";
		await _home.WriteTextAsync(line, Token);
		await _home.WriteKeysAsync("nonsense\n", Token);

		await Assert.ThrowsAsync<SshKeyException>(() => _home.Store().RemoveAsync("ada", key, Token).AsTask());

		Assert.Equal(line, await System.IO.File.ReadAllTextAsync(_home.TextPath, Token));
	}

	[Fact]
	[Trait("Case", "TC-AUTHKEYS-010")]
	public async Task ChangesAtTheSameTime_AreAllKept()
	{
		SshPublicKey[] keys = [.. Enumerable.Range(0, 8).Select(static _ => KeyFixtures.PublicKey())];

		await Task.WhenAll(keys.Select(key => _home.Store().AddAsync("ada", new SshAuthorizedKey { Key = key }, Token).AsTask()));

		Assert.Equal(keys.Length, (await _home.Store().FindAsync("ada", Token)).Count);
	}

	private sealed class FailingAccess(string failing) : ISshKeyFileAccess
	{
		private readonly SshKeyFileAccess _files = new();

		public ValueTask<Stream?> OpenReadAsync(string path, CancellationToken cancellationToken = default) =>
			_files.OpenReadAsync(path, cancellationToken);

		public ValueTask<IAsyncDisposable> LockAsync(string path, CancellationToken cancellationToken = default) =>
			_files.LockAsync(path, cancellationToken);

		public ValueTask ReplaceAsync(string path, ReadOnlyMemory<byte> content, CancellationToken cancellationToken = default) =>
			path == failing ? throw new SshKeyException("The disk is full.") : _files.ReplaceAsync(path, content, cancellationToken);
	}
}
