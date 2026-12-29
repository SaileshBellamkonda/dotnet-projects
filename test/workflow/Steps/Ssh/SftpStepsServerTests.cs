// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Steps.Ssh.Internal;

namespace GoldBull.Workflow.Steps.Ssh;

/// <summary>
/// <c>Sftp/List</c> and <c>Sftp/Exists</c> against a real OpenSSH server: what only a server shows, which is how links look in a
/// listing, what a path through a link is canonicalized to, and the host key and password checks of a real connection.
/// </summary>
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SftpStepsServerTests(SftpServerFixture server) : IClassFixture<SftpServerFixture>
{
	[Fact]
	public async Task ListV1Async_SaysWhatEachEntryIs()
	{
		SftpListResultV1 result = await ListAsync(new SftpListRequestV1("tree/data")).ConfigureAwait(true);

		Assert.Equal(
			[
				("a.csv", false, false, 3L),
				("dangling", false, true, 0L),
				("sub", true, false, 0L),
				("to-file", false, true, 0L),
				("to-outside", false, true, 0L),
			],
			result.Entries.OrderBy(static entry => entry.Name, StringComparer.Ordinal)
				.Select(static entry => (entry.Name, entry.IsDirectory, entry.IsLink, entry.Size)));
		Assert.False(result.Truncated);
		Assert.All(result.Entries, static entry => Assert.True(entry.ModifiedAt > DateTimeOffset.UnixEpoch));
	}

	// The links lead out of the folder and back into it: neither is followed
	[Theory]
	[InlineData("tree/data")]
	[InlineData("tree/data/")]
	public async Task ListV1Async_Recursive_ListsEveryFolderAndFollowsNoLink(string folder)
	{
		SftpListResultV1 result = await ListAsync(new SftpListRequestV1(folder, Recursive: true)).ConfigureAwait(true);

		Assert.Equal(
			[
				"tree/data/a.csv",
				"tree/data/dangling",
				"tree/data/sub",
				"tree/data/sub/b.txt",
				"tree/data/sub/deeper",
				"tree/data/sub/deeper/c.csv",
				"tree/data/sub/loop",
				"tree/data/to-file",
				"tree/data/to-outside",
			],
			result.Entries.Select(static entry => entry.FullPath).Order(StringComparer.Ordinal));
		Assert.False(result.Truncated);
	}

	[Fact]
	public async Task ListV1Async_PatternAndRecursive_MatchesNamesInSubFolders()
	{
		SftpListResultV1 result = await ListAsync(new SftpListRequestV1("tree/data", "*.csv", Recursive: true)).ConfigureAwait(true);

		Assert.Equal(["a.csv", "c.csv"], result.Entries.Select(static entry => entry.Name));
	}

	[Fact]
	public async Task ListV1Async_LinksThatLeadOutOrNowhere_AreListedAsLinksAndNotFollowed()
	{
		SftpListResultV1 result = await ListAsync(new SftpListRequestV1("tree/links", Recursive: true)).ConfigureAwait(true);

		Assert.Equal(
			[("broken", true, 0L), ("circle", true, 0L), ("file", true, 0L), ("folder", true, 0L)],
			result.Entries.OrderBy(static entry => entry.Name, StringComparer.Ordinal).Select(static entry => (entry.Name, entry.IsLink, entry.Size)));
		Assert.False(result.Truncated);
	}

	[Theory]
	[InlineData("tree/links/broken")]
	[InlineData("tree/links/circle")]
	public async Task ListV1Async_LinkThatLeadsNowhere_Fails(string path)
	{
		StepFailureException failure = await Assert
			.ThrowsAsync<StepFailureException>(() => ListAsync(new SftpListRequestV1(path)))
			.ConfigureAwait(true);

		Assert.Contains("does not exist", failure.Message, StringComparison.Ordinal);
	}

	// Asked for by name, a link to a folder is listed, and its entries are named below the path of the request
	[Fact]
	public async Task ListV1Async_LinkToAFolder_ListsIt()
	{
		SftpListResultV1 result = await ListAsync(new SftpListRequestV1("tree/data/to-outside")).ConfigureAwait(true);

		Assert.Equal("tree/data/to-outside/secret.txt", Assert.Single(result.Entries).FullPath);
	}

	[Fact]
	public async Task ListV1Async_MoreThanTheLimit_IsTruncated()
	{
		SshOptions options = server.RequireOptions();
		options.MaxListEntries = 5;

		SftpListResultV1 result = await new SftpSteps(options, logger: null, meterFactory: null)
			.ListV1Async(new SftpListRequestV1("tree/many"), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(5, result.Entries.Count);
		Assert.True(result.Truncated);
	}

	// 300 files and the two dot entries: the server sends them in several answers
	[Fact]
	public async Task ListV1Async_LargeFolder_IsReadToTheEnd()
	{
		SftpListResultV1 result = await ListAsync(new SftpListRequestV1("tree/many")).ConfigureAwait(true);

		Assert.Equal(300, result.Entries.Count);
		Assert.False(result.Truncated);
	}

	[Theory]
	[InlineData("tree/missing", "does not exist")]
	[InlineData("tree/data/a.csv", "is not a folder")]
	public async Task ListV1Async_NoFolder_Fails(string path, string reason)
	{
		StepFailureException failure = await Assert
			.ThrowsAsync<StepFailureException>(() => ListAsync(new SftpListRequestV1(path)))
			.ConfigureAwait(true);

		Assert.Contains(reason, failure.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("tree/data/a.csv", true, false, 3)]
	[InlineData("tree/data", true, true, 0)]
	[InlineData("tree/data/to-file", true, false, 3)]
	[InlineData("tree/data/to-outside", true, true, 0)]
	[InlineData("tree/data/dangling", false, false, 0)]
	[InlineData("tree/data/missing", false, false, 0)]
	[InlineData("tree/missing/missing", false, false, 0)]
	[InlineData("tree/data/a.csv/below", false, false, 0)]
	[InlineData("tree/links/file", true, false, 6)]
	[InlineData("tree/links/folder", true, true, 0)]
	[InlineData("tree/links/broken", false, false, 0)]
	[InlineData("tree/links/circle", false, false, 0)]
	public async Task ExistsV1Async_SaysWhatThePathLeadsTo(string path, bool exists, bool isDirectory, long size)
	{
		SftpExistsResultV1 result = await new SftpSteps(server.RequireOptions(), logger: null, meterFactory: null)
			.ExistsV1Async(new SftpExistsRequestV1(path), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal((exists, isDirectory, size), (result.Exists, result.IsDirectory, result.Size));
		Assert.Equal(exists, result.ModifiedAt is not null);
	}

	// The listing tells a sub folder that became a link by this: the server resolves a link before it names the entries
	[Fact]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The browser owns the client and disposes it.")]
	public async Task Connection_LinkToAFolder_NamesEntriesBelowItsTarget()
	{
		using SshConnectionContext context = SshConnectionFactory.Create(server.RequireOptions(), overrides: null, logger: null);
		SftpClient client = new(context.ConnectionInfo);
		client.HostKeyReceived += context.OnHostKeyReceived;
		using SftpClientConnection connection = new(client);
		await client.ConnectAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

		List<SftpRemoteEntry> entries = [];
		await foreach (SftpRemoteEntry entry in connection.ListAsync("tree/data/to-outside", TestContext.Current.CancellationToken).ConfigureAwait(true))
		{
			entries.Add(entry);
		}

		Assert.Equal("/config/tree/outside/secret.txt", Assert.Single(entries, static entry => entry.Name == "secret.txt").FullName);
	}

	[Fact]
	public async Task ExistsV1Async_OtherHostKey_IsRefused()
	{
		SshOptions options = server.RequireOptions();
		options.HostKeyFingerprints[options.Host!] = "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA";

		StepFailureException failure = await Assert
			.ThrowsAsync<StepFailureException>(() => new SftpSteps(options, logger: null, meterFactory: null)
				.ExistsV1Async(new SftpExistsRequestV1("tree"), TestContext.Current.CancellationToken))
			.ConfigureAwait(true);

		Assert.Contains("host key verification failed", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task ListV1Async_WrongPassword_FailsWithoutNamingIt()
	{
		SshOptions options = server.RequireOptions();
		options.Password = "zq9-wrong-password";

		StepFailureException failure = await Assert
			.ThrowsAsync<StepFailureException>(() => new SftpSteps(options, logger: null, meterFactory: null)
				.ListV1Async(new SftpListRequestV1("tree"), TestContext.Current.CancellationToken))
			.ConfigureAwait(true);

		Assert.DoesNotContain(options.Password, failure.ToString(), StringComparison.Ordinal);
	}

	private Task<SftpListResultV1> ListAsync(SftpListRequestV1 request)
		=> new SftpSteps(server.RequireOptions(), logger: null, meterFactory: null).ListV1Async(request, TestContext.Current.CancellationToken);
}
