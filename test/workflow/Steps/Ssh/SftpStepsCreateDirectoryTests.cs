// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ssh;

/// <summary>Tests of <c>Sftp/CreateDirectory</c> against a fake server with links.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SftpStepsCreateDirectoryTests : IDisposable
{
	private readonly FakeSftpTree _server = new();
	private readonly SshOptions _options = SftpStepsHost.Options();

	public SftpStepsCreateDirectoryTests()
		=> _server
			.File("/srv/in/a.csv")
			.Link("/srv/in/linked", "../outside")
			.Link("/srv/in/broken", "../outside/nothing")
			.Folder("/srv/outside");

	[Theory]
	[InlineData("in/new", "/srv/in/new")]
	[InlineData("in/new/", "/srv/in/new")]
	[InlineData("/srv/in/2026/03/04", "/srv/in/2026/03/04")]
	[InlineData("top", "/srv/top")]
	[InlineData("in/linked/new", "/srv/outside/new")]
	public async Task CreateDirectoryV1Async_CreatesWhatIsMissing_AndSaysSoTheSecondTime(string path, string created)
	{
		SftpCreateDirectoryResultV1 first = await CreateAsync(path).ConfigureAwait(true);
		SftpCreateDirectoryResultV1 second = await CreateAsync(path).ConfigureAwait(true);

		Assert.True(first.Created);
		Assert.False(second.Created);
		Assert.True(_server.Has(created));
	}

	[Theory]
	[InlineData("in")]
	[InlineData("in/linked")]
	public async Task CreateDirectoryV1Async_FolderThatIsThere_IsLeftAsItIs(string path)
	{
		SftpCreateDirectoryResultV1 result = await CreateAsync(path).ConfigureAwait(true);

		Assert.False(result.Created);
		Assert.Empty(_server.Changes);
	}

	// A folder made through a link that leads nowhere would appear where the link leads, which the request does not name
	[Theory]
	[InlineData("in/a.csv", "is not a folder")]
	[InlineData("in/a.csv/new", "is not a folder")]
	[InlineData("in/broken", "a link that leads to no folder")]
	[InlineData("in/broken/new", "a link that leads to no folder")]
	public async Task CreateDirectoryV1Async_SomethingInTheWay_Fails(string path, string reason)
	{
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => CreateAsync(path)).ConfigureAwait(true);

		Assert.Contains(reason, failure.Message, StringComparison.Ordinal);
		Assert.Empty(_server.Changes);
		Assert.False(_server.Has("/srv/outside/nothing"));
	}

	[Fact]
	public async Task CreateDirectoryV1Async_CreatedByAnotherMeanwhile_Succeeds()
	{
		_server.Before = (operation, path) =>
		{
			if (operation == "mkdir" && path == "/srv/in/new")
			{
				_ = _server.Folder("/srv/in/new");
			}
		};

		SftpCreateDirectoryResultV1 result = await CreateAsync("in/new/below").ConfigureAwait(true);

		Assert.True(result.Created);
		Assert.True(_server.Has("/srv/in/new/below"));
	}

	[Theory]
	[InlineData("/")]
	[InlineData(".")]
	[InlineData("in/../new")]
	[InlineData("in/a\0")]
	public async Task CreateDirectoryV1Async_PathThatCouldReachElsewhere_FailsBeforeConnecting(string path)
		=> _ = await Assert
			.ThrowsAsync<StepFailureException>(() => SftpStepsHost.NeverConnects(_options)
				.CreateDirectoryV1Async(new SftpCreateDirectoryRequestV1(path), TestContext.Current.CancellationToken))
			.ConfigureAwait(true);

	public void Dispose() => _server.Dispose();

	private Task<SftpCreateDirectoryResultV1> CreateAsync(string path)
		=> SftpStepsHost.Over(_options, _server).CreateDirectoryV1Async(new SftpCreateDirectoryRequestV1(path), TestContext.Current.CancellationToken);
}
