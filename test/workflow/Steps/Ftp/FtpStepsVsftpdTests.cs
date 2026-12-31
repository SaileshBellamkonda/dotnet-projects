// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Security.Cryptography;

using GoldBull.Workflow.Steps.Ftp.Internal;

namespace GoldBull.Workflow.Steps.Ftp;

/// <summary>
/// The steps against vsftpd with implicit TLS: data connections have to resume the session of the control connection, folders are listed with
/// LIST for want of MLSD, and an upload onto a link reaches what it leads to.
/// </summary>
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2007:Consider calling ConfigureAwait on the awaited task", Justification = "A test has no context to leave.")]
public sealed class FtpStepsVsftpdTests(VsftpdFixture server) : IClassFixture<VsftpdFixture>
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	// After an upload the server is asked for the size, and its record of the session shows that it answered
	[Fact]
	public async Task UploadAndDownload_SeveralMegabytes_AskForTheSizeAndKeepTheContent()
	{
		string folder = NewFolder();
		_ = await server.RunAsync($"mkdir {folder}", Token);
		byte[] content = RandomNumberGenerator.GetBytes(3 * 1024 * 1024 + 17);
		using TemporaryFolder local = new();
		string source = local.PathOf("source.bin");
		await File.WriteAllBytesAsync(source, content, Token);
		using ServiceProvider provider = server.Services(options => options.AllowedRoots.Add(local.Root));

		FtpTransferResultV1 sent = await provider.Steps().UploadV1Async(
			new FtpUploadRequestV1(FtpStepsHost.NAME, $"/{folder}/file.bin", source) { ComputeSha256 = true }, cancellationToken: Token);
		FtpTransferResultV1 received = await provider.Steps().DownloadV1Async(
			new FtpDownloadRequestV1(FtpStepsHost.NAME, $"/{folder}/file.bin", local.PathOf("back.bin")) { ComputeSha256 = true },
			cancellationToken: Token);

		string hash = Convert.ToHexStringLower(SHA256.HashData(content));
		Assert.Equal((content.LongLength, content.LongLength), (sent.ByteCount, received.ByteCount));
		Assert.Equal(hash, sent.Sha256, ignoreCase: true);
		Assert.Equal(hash, received.Sha256, ignoreCase: true);
		string record = await server.RunAsync($"grep -A2 'SIZE /{folder}/file.bin' {VsftpdFixture.LOG_FILE}", Token);
		Assert.Contains($"\"213 {content.Length}\"", record, StringComparison.Ordinal);
	}

	// The control for the test above: by IP address .NET resumes no session, and the server then takes no data connection.
	// The TLS of Windows resumes one for an address too.
	[Fact]
	public async Task Upload_ByIpAddress_IsRefusedUnlessWindowsResumesTheSession()
	{
		Assert.SkipUnless(server.Host == "localhost", "The server is reached by an IP address anyway on a remote Docker engine.");
		string folder = NewFolder();
		_ = await server.RunAsync($"mkdir {folder}", Token);
		using ServiceProvider provider = server.Services(options: null, ("Host", IPAddress.Loopback.ToString()));

		if (OperatingSystem.IsWindows())
		{
			_ = await UploadAsync(provider, $"/{folder}/a.txt");

			return;
		}

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => UploadAsync(provider, $"/{folder}/a.txt"));

		Assert.Contains("522", failure.Message, StringComparison.Ordinal);
	}

	// .NET keeps one TLS session for a host name, and this server wants the one of the control connection on each data connection
	[Fact]
	public async Task List_AfterASignInToAnotherServerOfTheSameName_KeepsItsDataConnections()
	{
		string folder = await TreeAsync();
		await using FakeFtpsServer other = new();
		await using IFtpConnection session = await FluentFtpConnection.OpenAsync(Settings(server.Port, FtpTlsMode.Implicit, server.Password, server.Thumbprint), Token);

		await using IFtpConnection second = await FluentFtpConnection.OpenAsync(
			Settings(other.Port, FtpTlsMode.Explicit, FtpStepsHost.PASSWORD, other.Thumbprint), Token);

		Assert.NotNull(await session.EnterAsync($"/{folder}/box/sub", Token));
		List<string> names = [];
		await foreach (FtpRemoteEntry entry in session.ListAsync(Token))
		{
			names.Add(entry.Name);
		}

		Assert.Equal(["b.csv"], names);
	}

	[Fact]
	public async Task List_WithoutMlsd_TakesNamesAsTheyAreAndEntersNoLink()
	{
		string folder = await TreeAsync();
		using ServiceProvider provider = server.Services();

		FtpListResultV1 result = await provider.Steps().ListV1Async(
			new FtpListRequestV1(FtpStepsHost.NAME, $"/{folder}/box", Recursive: true), cancellationToken: Token);

		Assert.Equal(
			[" lead", ".hidden", "a.csv", "sub", "sub/b.csv", "to-file", "to-folder", "trail "],
			result.Entries.Select(entry => entry.FullPath[$"/{folder}/box/".Length..]).Order(StringComparer.Ordinal));
		Assert.False(result.Truncated);
		Assert.Equal(["to-file", "to-folder"], result.Entries.Where(static entry => entry.IsLink).Select(static entry => entry.Name).Order(StringComparer.Ordinal));
		Assert.All(result.Entries, static entry => Assert.Null(entry.ModifiedAt));
		Assert.Equal(3, Assert.Single(result.Entries, static entry => entry.Name == "a.csv").Size);
	}

	[Fact]
	public async Task Move_ToAnotherFolderAndAgain_IsDoneOnce()
	{
		string folder = await TreeAsync();
		using ServiceProvider provider = server.Services();
		FtpMoveRequestV1 request = new(FtpStepsHost.NAME, $"/{folder}/box/a.csv", $"/{folder}/outside/keep.txt", Overwrite: true);

		FtpMoveResultV1 first = await provider.Steps().MoveV1Async(request, cancellationToken: Token);
		FtpMoveResultV1 second = await provider.Steps().MoveV1Async(request, cancellationToken: Token);

		Assert.False(first.AlreadyDone);
		Assert.True(second.AlreadyDone);
		Assert.Equal("one", await server.RunAsync($"test ! -e {folder}/box/a.csv && cat {folder}/outside/keep.txt", Token));
		Assert.Equal("keep.txt", await server.RunAsync($"ls -A {folder}/outside", Token));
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

	// What the README warns of: the server follows the link, and the step does not look for one
	[Fact]
	public async Task Upload_OntoALink_WritesToWhatItLeadsTo()
	{
		string folder = await TreeAsync();
		using ServiceProvider provider = server.Services();

		_ = await UploadAsync(provider, $"/{folder}/box/to-file");

		Assert.Equal("new", await server.RunAsync($"test -L {folder}/box/to-file && cat {folder}/outside/keep.txt", Token));
	}

	private FtpConnectionSettings Settings(int port, FtpTlsMode tls, string password, string thumbprint) => new()
	{
		Host = server.Host,
		Port = port,
		UserName = FtpServerFixture.USER,
		Password = password,
		Tls = tls,
		CertificateThumbprint = thumbprint,
	};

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
			printf l > '{folder}/box/ lead'
			printf t > '{folder}/box/trail '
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
