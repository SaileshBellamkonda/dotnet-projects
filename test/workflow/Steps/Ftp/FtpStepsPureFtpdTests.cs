// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

namespace GoldBull.Workflow.Steps.Ftp;

/// <summary>
/// The steps against pure-ftpd with explicit TLS: the certificate is accepted by its thumbprint or not at all, nothing goes in the clear, and
/// the folder steps act on a link itself and leave what it leads to.
/// </summary>
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2007:Consider calling ConfigureAwait on the awaited task", Justification = "A test has no context to leave.")]
public sealed class FtpStepsPureFtpdTests(PureFtpdFixture server) : IClassFixture<PureFtpdFixture>
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	// The server takes no data connection in the clear, so what arrives went over TLS
	[Fact]
	public async Task UploadAndDownload_SeveralMegabytes_KeepTheContent()
	{
		string folder = NewFolder();
		using TemporaryFolder local = new();
		string source = local.PathOf("source.bin");
		byte[] content = RandomNumberGenerator.GetBytes(5 * 1024 * 1024);
		await File.WriteAllBytesAsync(source, content, Token);
		string hash = Convert.ToHexStringLower(SHA256.HashData(content));
		using ServiceProvider provider = server.Services(options => options.AllowedRoots.Add(local.Root));

		FtpTransferResultV1 sent = await provider.Steps().UploadV1Async(
			new FtpUploadRequestV1(FtpStepsHost.NAME, $"/{folder}/deep/file.bin", source) { CreateRemoteDirectory = true, ComputeSha256 = true },
			cancellationToken: Token);
		FtpTransferResultV1 received = await provider.Steps().DownloadV1Async(
			new FtpDownloadRequestV1(FtpStepsHost.NAME, $"/{folder}/deep/file.bin", local.PathOf("back.bin")) { ComputeSha256 = true },
			cancellationToken: Token);

		Assert.Equal((content.LongLength, content.LongLength), (sent.ByteCount, received.ByteCount));
		Assert.Equal(hash, sent.Sha256, ignoreCase: true);
		Assert.Equal(hash, received.Sha256, ignoreCase: true);
		Assert.Equal(content, await File.ReadAllBytesAsync(local.PathOf("back.bin"), Token));
		Assert.StartsWith(hash, await server.RunAsync($"sha256sum {folder}/deep/file.bin", Token), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("00112233445566778899AABBCCDDEEFF00112233445566778899AABBCCDDEEFF")]
	public async Task Upload_WithoutTheThumbprintOfTheCertificate_IsRefused(string? thumbprint)
	{
		string folder = NewFolder();
		_ = await server.RunAsync($"mkdir {folder}", Token);
		using ServiceProvider provider = server.Services(options: null, ("CertificateThumbprint", thumbprint));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => UploadAsync(provider, $"/{folder}/a.txt"));

		Assert.StartsWith("No TLS connection could be established", failure.Message, StringComparison.Ordinal);
		Assert.Empty(await server.RunAsync($"ls {folder}", Token));
	}

	[Fact]
	public async Task Upload_WithoutTls_IsRefusedByTheServer()
	{
		string folder = NewFolder();
		_ = await server.RunAsync($"mkdir {folder}", Token);
		using ServiceProvider provider = server.Services(static options => options.AllowPlaintext = true, ("Tls", "None"));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => UploadAsync(provider, $"/{folder}/a.txt"));

		Assert.Contains("TLS", failure.Message, StringComparison.Ordinal);
		Assert.Empty(await server.RunAsync($"ls {folder}", Token));
	}

	[Fact]
	public async Task List_Recursive_MarksLinksAndEntersNone()
	{
		string folder = await TreeAsync();
		using ServiceProvider provider = server.Services();

		FtpListResultV1 result = await provider.Steps().ListV1Async(
			new FtpListRequestV1(FtpStepsHost.NAME, $"/{folder}/box", Recursive: true), cancellationToken: Token);

		Assert.Equal(
			[".hidden", "a.csv", "sub", "sub/b.csv", "to-file", "to-folder", "with space"],
			result.Entries.Select(entry => entry.FullPath[$"/{folder}/box/".Length..]).Order(StringComparer.Ordinal));
		Assert.False(result.Truncated);
		Assert.Equal(["to-file", "to-folder"], result.Entries.Where(static entry => entry.IsLink).Select(static entry => entry.Name).Order(StringComparer.Ordinal));
		FtpEntryV1 file = Assert.Single(result.Entries, static entry => entry.Name == "a.csv");
		Assert.Equal(3, file.Size);
		Assert.NotNull(file.ModifiedAt);
	}

	[Fact]
	public async Task Move_OntoALink_ReplacesTheLinkAndKeepsItsTarget()
	{
		string folder = await TreeAsync();
		using ServiceProvider provider = server.Services();

		FtpMoveResultV1 result = await provider.Steps().MoveV1Async(
			new FtpMoveRequestV1(FtpStepsHost.NAME, $"/{folder}/box/a.csv", $"/{folder}/box/to-file", Overwrite: true), cancellationToken: Token);

		Assert.False(result.AlreadyDone);
		Assert.Equal(
			"one kept",
			await server.RunAsync(
				$"test ! -L {folder}/box/to-file && test ! -e {folder}/box/a.csv && echo \"$(cat {folder}/box/to-file) $(cat {folder}/outside/keep.txt)\"", Token));
		Assert.Empty(await server.RunAsync($"ls -A {folder}/box | grep replaced || true", Token));
	}

	[Fact]
	public async Task Delete_ATreeWithLinksOut_KeepsWhatTheyLeadTo()
	{
		string folder = await TreeAsync();
		using ServiceProvider provider = server.Services();

		FtpDeleteResultV1 result = await provider.Steps().DeleteV1Async(
			new FtpDeleteRequestV1(FtpStepsHost.NAME, $"/{folder}/box", Recursive: true), cancellationToken: Token);

		Assert.True(result.Deleted);
		Assert.Equal("outside", await server.RunAsync($"ls {folder}", Token));
		Assert.Equal("kept", await server.RunAsync($"cat {folder}/outside/keep.txt", Token));
	}

	[Fact]
	public async Task Upload_OntoALink_IsRefusedByTheServer()
	{
		string folder = await TreeAsync();
		using ServiceProvider provider = server.Services();

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => UploadAsync(provider, $"/{folder}/box/to-file"));

		Assert.Contains("553", failure.Message, StringComparison.Ordinal);
		Assert.Equal("kept", await server.RunAsync($"cat {folder}/outside/keep.txt", Token));
	}

	private static string NewFolder() => "t" + Guid.NewGuid().ToString("N")[..8];

	// A folder to work in, with links that lead out of it
	private async Task<string> TreeAsync()
	{
		string folder = NewFolder();
		_ = await server.RunAsync(
			$"""
			mkdir -p {folder}/box/sub {folder}/outside
			printf one > {folder}/box/a.csv
			printf two > {folder}/box/sub/b.csv
			printf h > {folder}/box/.hidden
			printf s > '{folder}/box/with space'
			printf kept > {folder}/outside/keep.txt
			ln -s ../outside {folder}/box/to-folder
			ln -s ../outside/keep.txt {folder}/box/to-file
			""",
			Token);
		return folder;
	}

	private static Task<FtpTransferResultV1> UploadAsync(IServiceProvider provider, string path) => provider.Steps().UploadV1Async(
		new FtpUploadRequestV1(FtpStepsHost.NAME, path, InlineContentBase64: "bmV3"), cancellationToken: Token);
}
