// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Workflow.Steps.Ftp;

/// <summary>
/// The folder steps with the real client against <see cref="FakeFtpsServer"/>, once as a server with MLSD and MLST and once as one without:
/// what is read, which commands change something, and how much of a listing is taken before the step gives up.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2007:Consider calling ConfigureAwait on the awaited task", Justification = "A test has no context to leave.")]
public sealed class FtpFoldersTests
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task List_Recursive_TakesNamesAsTheyAreAndEntersNoLink(bool described)
	{
		await using FakeFtpsServer server = Tree(described);
		using ServiceProvider provider = Services(server);

		FtpListResultV1 result = await ListAsync(provider, "/in", recursive: true);

		Assert.Equal(
			["/in/ lead", "/in/a.csv", "/in/shortcut", "/in/sub", "/in/sub/c.csv", "/in/trail "],
			result.Entries.Select(static entry => entry.FullPath).Order(StringComparer.Ordinal));
		Assert.False(result.Truncated);
		FtpEntryV1 link = Assert.Single(result.Entries, static entry => entry.IsLink);
		Assert.Equal(("shortcut", false, 0L), (link.Name, link.IsDirectory, link.Size));
		FtpEntryV1 file = Assert.Single(result.Entries, static entry => entry.Name == "a.csv");
		DateTimeOffset? written = described ? new DateTimeOffset(2026, 3, 4, 5, 6, 7, TimeSpan.Zero) : null;
		Assert.Equal((2L, written), (file.Size, file.ModifiedAt));
		Assert.Equal(described ? "MLSD" : "LIST", server.Verbs.Last(static verb => verb is "MLSD" or "LIST"));
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task List_ARelativePath_IsReadFromTheFolderOfTheSignIn(bool described)
	{
		await using FakeFtpsServer server = Tree(described);
		using ServiceProvider provider = Services(server);

		FtpListResultV1 result = await ListAsync(provider, "in", recursive: true);

		Assert.Contains("in/sub/c.csv", result.Entries.Select(static entry => entry.FullPath));
	}

	[Theory]
	[InlineData(true, "/in/a.csv", true, false, 2)]
	[InlineData(true, "/in/sub", true, true, 0)]
	[InlineData(true, "/in/shortcut", true, true, 0)]
	[InlineData(true, "/in/missing", false, false, 0)]
	[InlineData(false, "/in/a.csv", true, false, 2)]
	[InlineData(false, "/in/shortcut", true, true, 0)]
	[InlineData(false, "/in/missing", false, false, 0)]
	public async Task Exists_FollowsLinks(bool described, string path, bool exists, bool folder, long size)
	{
		await using FakeFtpsServer server = Tree(described);
		using ServiceProvider provider = Services(server);

		FtpExistsResultV1 result = await provider.Steps().ExistsV1Async(new FtpExistsRequestV1(FtpStepsHost.NAME, path), cancellationToken: Token);

		Assert.Equal((exists, folder, size), (result.Exists, result.IsDirectory, result.Size));
	}

	// MLST describes the link itself, so SIZE, which follows it, says what it leads to
	[Theory]
	[InlineData("/keep/d.csv", true, 4)]
	[InlineData("/keep/gone.csv", false, 0)]
	public async Task Exists_ALinkToNoFolder_AnswersForTheFileItLeadsTo(string target, bool exists, long size)
	{
		await using FakeFtpsServer server = Tree(described: true);
		server.Links["/in/alias"] = target;
		using ServiceProvider provider = Services(server);

		FtpExistsResultV1 result = await provider.Steps().ExistsV1Async(new FtpExistsRequestV1(FtpStepsHost.NAME, "/in/alias"), cancellationToken: Token);

		Assert.Equal((exists, false, size), (result.Exists, result.IsDirectory, result.Size));
	}

	[Fact]
	public async Task Move_WhenTheServerRefusesToRenameTheSource_SendsNoDestination()
	{
		await using FakeFtpsServer server = Tree(described: true);
		server.RefusedVerb = "RNFR";
		using ServiceProvider provider = Services(server);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => provider.Steps().MoveV1Async(
			new FtpMoveRequestV1(FtpStepsHost.NAME, "/in/a.csv", "/keep/a.csv"), cancellationToken: Token));

		Assert.Contains("550", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("RNTO", server.Verbs);
	}

	// Every change depends on knowing the current folder, so a server that does not name it is not worked with
	[Fact]
	public async Task AServerThatDoesNotNameTheCurrentFolder_IsNotWorkedWith()
	{
		await using FakeFtpsServer server = Tree(described: true);
		server.FolderReply = "257 you are somewhere";
		using ServiceProvider provider = Services(server);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => DeleteAsync(provider, "/in"));

		Assert.Contains("current one", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(server.Verbs, static verb => verb is "DELE" or "RMD");
	}

	// The size that a server states is checked before the transfer, and the content is held to the limit all the same
	[Fact]
	public async Task Download_OfMoreThanTheServerStated_StopsAtTheLimit()
	{
		await using FakeFtpsServer server = Tree(described: false);
		server.SizeReply = "213 1";
		using ServiceProvider provider = Services(server, static options => options.MaxInlineBytes = 3);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => provider.Steps().DownloadV1Async(
			new FtpDownloadRequestV1(FtpStepsHost.NAME, "/keep/d.csv", ReturnInlineContent: true), cancellationToken: Token));

		Assert.Contains("MaxInlineBytes", failure.Message, StringComparison.Ordinal);
		Assert.Contains("RETR", server.Verbs);
	}

	// Without SIZE and MLST only the listing of the folder says whether a file is there
	[Fact]
	public async Task Exists_OnAServerWithoutSizeAndMlst_ReadsTheListing()
	{
		await using FakeFtpsServer server = Tree(described: false);
		server.KnowsSize = false;
		using ServiceProvider provider = Services(server);

		FtpExistsResultV1 result = await provider.Steps().ExistsV1Async(new FtpExistsRequestV1(FtpStepsHost.NAME, "/in/a.csv"), cancellationToken: Token);

		Assert.Equal((true, false, 2L), (result.Exists, result.IsDirectory, result.Size));
	}

	// The search for one entry reads its folder, which is held to the same limit as any other listing
	[Fact]
	public async Task Exists_SearchingAFolderOverTheLimit_IsRefused()
	{
		await using FakeFtpsServer server = Tree(described: false);
		server.KnowsSize = false;
		using ServiceProvider provider = Services(server, static options => options.MaxListVisitedEntries = 3);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => provider.Steps().ExistsV1Async(
			new FtpExistsRequestV1(FtpStepsHost.NAME, "/in/a.csv"), cancellationToken: Token));

		Assert.Contains("MaxListVisitedEntries", failure.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task Delete_ATree_RemovesTheLinkByNameAndNothingBehindIt(bool described)
	{
		await using FakeFtpsServer server = Tree(described);
		using ServiceProvider provider = Services(server);

		FtpDeleteResultV1 result = await DeleteAsync(provider, "/in");

		Assert.True(result.Deleted);
		Assert.Equal(["/keep/d.csv"], server.Files.Keys);
		Assert.Empty(server.Links);
		Assert.Contains("DELE ./shortcut", server.Commands.Select(static entry => entry.Command));
		Assert.Contains("DELE ./ lead", server.Commands.Select(static entry => entry.Command));
		Assert.Contains("DELE ./trail ", server.Commands.Select(static entry => entry.Command));

		// Every removal follows the check of the folder it happens in, with nothing in between
		List<string> verbs = [.. server.Verbs];
		Assert.All(
			Enumerable.Range(0, verbs.Count).Where(index => verbs[index] is "DELE" or "RMD"),
			index => Assert.Equal(("CWD", "PWD"), (verbs[index - 2], verbs[index - 1])));
	}

	// Such a server lists the link as a folder, but says where it led once it is entered
	[Fact]
	public async Task Delete_ALinkThatTheServerCallsAFolder_IsRefused()
	{
		await using FakeFtpsServer server = Tree(described: true);
		server.LinkDescribedAsFolder = "/in/shortcut";
		using ServiceProvider provider = Services(server);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => DeleteAsync(provider, "/in"));

		Assert.Contains("link", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(server.Verbs, static verb => verb is "DELE" or "RMD");
		Assert.True(server.Files.ContainsKey("/keep/d.csv"));
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task Move_WithOverwrite_ReplacesTheFile(bool described)
	{
		await using FakeFtpsServer server = Tree(described);
		using ServiceProvider provider = Services(server);

		_ = await provider.Steps().MoveV1Async(
			new FtpMoveRequestV1(FtpStepsHost.NAME, "/in/a.csv", "/keep/d.csv", Overwrite: true), cancellationToken: Token);

		Assert.Equal("12", Encoding.UTF8.GetString(server.Files["/keep/d.csv"]));
		Assert.DoesNotContain("/in/a.csv", server.Files.Keys);
		Assert.DoesNotContain(server.Files.Keys, static path => path.Contains(".replaced-", StringComparison.Ordinal));
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task CreateDirectory_CreatesTheMissingFolders(bool described)
	{
		await using FakeFtpsServer server = Tree(described);
		using ServiceProvider provider = Services(server);

		FtpCreateDirectoryResultV1 result = await provider.Steps().CreateDirectoryV1Async(
			new FtpCreateDirectoryRequestV1(FtpStepsHost.NAME, "/in/new/2026"), cancellationToken: Token);

		Assert.True(result.Created);
		Assert.Equal(["/in/new", "/in/new/2026"], server.Folders.Keys.Order(StringComparer.Ordinal));
	}

	// The server sends entries for as long as it is read; a step that collected them first would never end
	[Theory]
	[InlineData(true, "type=file;size=1; f")]
	[InlineData(false, "-rw-r--r--    1 ftp      ftp      1 Mar 04  2026 f")]
	public async Task List_AListingWithoutEnd_StopsAtTheBound(bool described, string line)
	{
		await using FakeFtpsServer server = Tree(described);
		long sent = 0;
		server.Listing = async (data, token) =>
		{
			byte[] lines = Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat(line + "\r\n", 1_000)));
			while (true)
			{
				await data.WriteAsync(lines, token);
				sent += lines.Length;
			}
		};
		using ServiceProvider provider = Services(server, static options => options.MaxListVisitedEntries = 500);

		FtpListResultV1 result = await ListAsync(provider, "/in");

		Assert.True(result.Truncated);
		Assert.Equal(500, result.Entries.Count);

		// What is on the way when the step stops is all that the server gets rid of
		await server.DisposeAsync();
		Assert.InRange(sent, 0, 32 * 1024 * 1024);
	}

	[Theory]
	[InlineData(true, "x", "more than the step reads")]
	[InlineData(false, "total 1\r\n", "more than the step reads")]
	public async Task List_WhatNeverMakesAnEntry_IsNotReadForEver(bool described, string repeated, string reason)
	{
		await using FakeFtpsServer server = Tree(described);
		server.Listing = async (data, token) =>
		{
			byte[] filler = Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat(repeated, 64 * 1024 / repeated.Length)));
			while (true)
			{
				await data.WriteAsync(filler, token);
			}
		};
		using ServiceProvider provider = Services(server);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => ListAsync(provider, "/in"));

		Assert.Contains(reason, failure.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(true, "no facts here\r\n", "cannot be read")]
	[InlineData(false, "12-28-26  07:28PM  <DIR>  reports\r\n", "cannot be read")]
	[InlineData(false, "lrwxrwxrwx    1 ftp ftp 4 Mar 04 05:06 a -> b -> c\r\n", "cannot be read")]
	[InlineData(true, "type=file;size=1; cut", "ended inside a line")]
	[InlineData(true, "type=file;size=1; a/b\r\n", "slash")]
	public async Task Delete_WithAListingThatIsNotWhole_RemovesNothing(bool described, string listing, string reason)
	{
		await using FakeFtpsServer server = Tree(described);
		server.Listing = async (data, token) => await data.WriteAsync(Encoding.ASCII.GetBytes(listing), token);
		using ServiceProvider provider = Services(server);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => DeleteAsync(provider, "/in/sub"));

		Assert.Contains(reason, failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(server.Verbs, static verb => verb is "DELE" or "RMD");
	}

	// The limit on the control connection starts over with each command, and holds for the answer to each
	[Fact]
	public async Task AReplyWithoutEnd_ToACommand_IsNotReadToItsEnd()
	{
		await using FakeFtpsServer server = Tree(described: true);
		server.EndlessReplyTo = "CWD";
		using ServiceProvider provider = Services(server);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => ListAsync(provider, "/in"));

		Assert.Contains("more than the step reads", failure.Message, StringComparison.Ordinal);
	}

	// Each reply stays within the limit and all of them together do not
	[Fact]
	public async Task Delete_WithMoreRepliesThanOneMayHold_Succeeds()
	{
		await using FakeFtpsServer server = Tree(described: true);
		server.Padding = 600 * 1024;
		using ServiceProvider provider = Services(server);

		FtpDeleteResultV1 result = await DeleteAsync(provider, "/in/sub");

		Assert.True(result.Deleted);
		Assert.DoesNotContain("/in/sub/c.csv", server.Files.Keys);
	}

	// pure-ftpd stores such a name with an underscore, which can be the name of another entry
	[Theory]
	[InlineData("/in/new ")]
	[InlineData("/in/ new")]
	public async Task ANewNameWithASpaceAtAnEnd_IsRefused(string path)
	{
		await using FakeFtpsServer server = Tree(described: true);
		using ServiceProvider provider = Services(server);

		StepFailureException[] failures =
		[
			await Assert.ThrowsAsync<StepFailureException>(() => provider.Steps().CreateDirectoryV1Async(
				new FtpCreateDirectoryRequestV1(FtpStepsHost.NAME, path), cancellationToken: Token)),
			await Assert.ThrowsAsync<StepFailureException>(() => provider.Steps().CreateDirectoryV1Async(
				new FtpCreateDirectoryRequestV1(FtpStepsHost.NAME, path + "/below"), cancellationToken: Token)),
			await Assert.ThrowsAsync<StepFailureException>(() => provider.Steps().MoveV1Async(
				new FtpMoveRequestV1(FtpStepsHost.NAME, "/in/a.csv", path), cancellationToken: Token)),
			await Assert.ThrowsAsync<StepFailureException>(() => provider.Steps().UploadV1Async(
				new FtpUploadRequestV1(FtpStepsHost.NAME, path, InlineContentBase64: "MQ=="), cancellationToken: Token)),
		];

		Assert.All(failures, static failure => Assert.Contains("space", failure.Message, StringComparison.Ordinal));
		Assert.DoesNotContain(server.Verbs, static verb => verb is "MKD" or "RNTO" or "STOR");
	}

	[Theory]
	[InlineData("/in/a\r\nDELE /keep/d.csv")]
	[InlineData("/in/a\nb")]
	public async Task APathWithALineBreak_IsNotSent(string path)
	{
		await using FakeFtpsServer server = Tree(described: true);
		using ServiceProvider provider = Services(server);

		_ = await Assert.ThrowsAsync<StepFailureException>(() => DeleteAsync(provider, path));
		_ = await Assert.ThrowsAsync<StepFailureException>(() => ListAsync(provider, path));

		Assert.Empty(server.Commands);
	}

	private static FakeFtpsServer Tree(bool described)
	{
		FakeFtpsServer server = new() { KnowsMlst = described };
		server.Files["/in/a.csv"] = "12"u8.ToArray();
		server.Files["/in/ lead"] = "1"u8.ToArray();
		server.Files["/in/trail "] = "1"u8.ToArray();
		server.Files["/in/sub/c.csv"] = "1"u8.ToArray();
		server.Files["/keep/d.csv"] = "kept"u8.ToArray();
		server.Links["/in/shortcut"] = "/keep";
		return server;
	}

	private static ServiceProvider Services(FakeFtpsServer server, Action<FtpStepOptions>? options = null)
		=> FtpStepsHost.Services(server: null, options, FtpStepsHost.Connection(
			("Host", "127.0.0.1"),
			("Port", server.Port.ToString(CultureInfo.InvariantCulture)),
			("CertificateThumbprint", server.Thumbprint)));

	private static Task<FtpListResultV1> ListAsync(IServiceProvider provider, string path, bool recursive = false) => provider.Steps().ListV1Async(
		new FtpListRequestV1(FtpStepsHost.NAME, path, Recursive: recursive), cancellationToken: Token);

	private static Task<FtpDeleteResultV1> DeleteAsync(IServiceProvider provider, string path) => provider.Steps().DeleteV1Async(
		new FtpDeleteRequestV1(FtpStepsHost.NAME, path, Recursive: true), cancellationToken: Token);
}
