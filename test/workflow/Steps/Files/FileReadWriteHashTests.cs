// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Workflow.Steps.Files;

/// <summary>
/// Tests of <c>Files/Read</c>, <c>Files/Write</c> and <c>Files/Hash</c>. The digests of "abc" are the examples of FIPS 180. A file past its limit fails
/// the step, and a refused write leaves no file.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FileReadWriteHashTests
{
	private const string ABC_SHA256 = "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";

	[Fact]
	public async Task Read_Text_ReturnsContentSizeAndDigest()
	{
		using FilesStepsHost host = new();

		FileReadResultV1 result = await host.ReadAsync(FilesStepsHost.Put(host.Root, "a.txt", "abc")).ConfigureAwait(true);

		Assert.Equal("abc", result.Content);
		Assert.Equal(3, result.ByteCount);
		Assert.Equal(ABC_SHA256, result.Sha256);
	}

	[Fact]
	public async Task Read_BytesThatAreNotText_NeedBase64()
	{
		using FilesStepsHost host = new();
		string path = Path.Join(host.Root, "a.bin");
		File.WriteAllBytes(path, [0xFF, 0xFE, 0x00]);

		await Assert.ThrowsAsync<StepFailureException>(() => host.ReadAsync(path)).ConfigureAwait(true);
		FileReadResultV1 result = await host.ReadAsync(path, asBase64: true).ConfigureAwait(true);

		Assert.Equal("//4A", result.Content);
		Assert.Equal(3, result.ByteCount);
	}

	[Fact]
	public async Task Read_AtTheInlineLimit_Succeeds_AndOnePastIt_Fails()
	{
		using FilesStepsHost host = new(options => options.MaxInlineBytes = 4);

		Assert.Equal("1234", (await host.ReadAsync(FilesStepsHost.Put(host.Root, "fits.txt", "1234")).ConfigureAwait(true)).Content);
		await Assert.ThrowsAsync<StepFailureException>(() => host.ReadAsync(FilesStepsHost.Put(host.Root, "large.txt", "12345"))).ConfigureAwait(true);
	}

	[Theory]
	[InlineData("missing.txt")]
	[InlineData(".")]
	public async Task Read_WhatIsNotAFile_Fails(string name)
	{
		using FilesStepsHost host = new();

		await Assert.ThrowsAsync<StepFailureException>(() => host.ReadAsync(Path.Join(host.Root, name))).ConfigureAwait(true);
	}

	[Fact]
	public async Task Write_Text_WritesUtf8WithoutAByteOrderMark()
	{
		using FilesStepsHost host = new();
		string path = Path.Join(host.Root, "a.txt");

		FileWriteResultV1 result = await host.WriteAsync(path, "abc").ConfigureAwait(true);

		Assert.Equal("abc"u8.ToArray(), await FilesStepsHost.BytesAsync(path).ConfigureAwait(true));
		Assert.Equal(path, result.Path);
		Assert.Equal(3, result.ByteCount);
		Assert.Equal(ABC_SHA256, result.Sha256);
	}

	[Fact]
	public async Task Write_Base64_WritesTheBytes()
	{
		using FilesStepsHost host = new();
		string path = Path.Join(host.Root, "a.bin");

		await host.WriteAsync(path, base64: "//4A").ConfigureAwait(true);

		Assert.Equal([0xFF, 0xFE, 0x00], await FilesStepsHost.BytesAsync(path).ConfigureAwait(true));
	}

	[Theory]
	[InlineData(null, null)]
	[InlineData("a", "YQ==")]
	[InlineData(null, "not base64")]
	public async Task Write_WithoutExactlyOneUsableContent_FailsAndWritesNothing(string? text, string? base64)
	{
		using FilesStepsHost host = new();
		string path = Path.Join(host.Root, "a.txt");

		await Assert.ThrowsAsync<StepFailureException>(() => host.WriteAsync(path, text, base64)).ConfigureAwait(true);

		Assert.False(File.Exists(path));
	}

	[Fact]
	public async Task Write_OverAnExistingFile_NeedsOverwrite_AndMayBeRepeated()
	{
		using FilesStepsHost host = new();
		string path = FilesStepsHost.Put(host.Root, "a.txt", "old");

		await Assert.ThrowsAsync<StepFailureException>(() => host.WriteAsync(path, "new")).ConfigureAwait(true);
		Assert.Equal("old", await FilesStepsHost.TextAsync(path).ConfigureAwait(true));

		await host.WriteAsync(path, "new", overwrite: true).ConfigureAwait(true);
		await host.WriteAsync(path, "new", overwrite: true).ConfigureAwait(true);

		Assert.Equal("new", await FilesStepsHost.TextAsync(path).ConfigureAwait(true));
	}

	[Theory]
	[InlineData("12345", null)]
	[InlineData(null, "MTIzNDU=")]
	public async Task Write_PastTheFileLimit_FailsAndLeavesNoFile(string? text, string? base64)
	{
		using FilesStepsHost host = new(options => options.MaxFileBytes = 4);

		await Assert.ThrowsAsync<StepFailureException>(() => host.WriteAsync(Path.Join(host.Root, "a.txt"), text, base64)).ConfigureAwait(true);

		Assert.Empty(Directory.EnumerateFileSystemEntries(host.Root));
	}

	[Theory]
	[InlineData(FileHashAlgorithm.Sha256, ABC_SHA256)]
	[InlineData(FileHashAlgorithm.Sha384, "cb00753f45a35e8bb5a03d699ac65007272c32ab0eded1631a8b605a43ff5bed8086072ba1e7cc2358baeca134c825a7")]
	[InlineData(FileHashAlgorithm.Sha512, "ddaf35a193617abacc417349ae20413112e6fa4e89a97ea20a9eeee64b55d39a2192992a274fc1a836ba3c23a3feebbd454d4423643ce80e2a9ac94fa54ca49f")]
	public async Task Hash_GivesTheDigestInLowerCaseHex(FileHashAlgorithm algorithm, string digest)
	{
		using FilesStepsHost host = new();

		FileHashResultV1 result = await host.HashAsync(FilesStepsHost.Put(host.Root, "a.txt", "abc"), algorithm).ConfigureAwait(true);

		Assert.Equal(digest, result.Digest);
		Assert.Equal(3, result.ByteCount);
	}

	[Fact]
	public async Task Hash_PastTheFileLimit_Fails()
	{
		using FilesStepsHost host = new(options => options.MaxFileBytes = 4);

		await Assert.ThrowsAsync<StepFailureException>(() => host.HashAsync(FilesStepsHost.Put(host.Root, "a.txt", "12345"))).ConfigureAwait(true);
	}
}
