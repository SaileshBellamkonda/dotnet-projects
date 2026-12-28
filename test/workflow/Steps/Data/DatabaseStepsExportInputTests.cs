// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Steps.Data.Internal;

namespace GoldBull.Workflow.Steps.Data;

/// <summary>
/// What the <c>Database/Export</c> step refuses before it reaches a database, which needs no server. The connection string cannot be used, so a test that got as far
/// as the connection would fail with another message.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DatabaseStepsExportInputTests : IDisposable
{
	private const string UNUSABLE = "Host=127.0.0.1;Password=first-9c1d;second-4b7e=1";

	private readonly ExportFolder _folder = new();
	private readonly RecordingLogger _logger = new();

	static DatabaseStepsExportInputTests()
		=> DbProviderFactories.RegisterFactory("Npgsql", NpgsqlFactory.Instance);

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	public void Dispose() => _folder.Dispose();

	[Fact]
	public async Task Export_WithoutAnAllowedRoot_IsRefused()
	{
		DatabaseSteps steps = CreateSteps(static options => options.AllowedRoots.Clear());
		DatabaseSteps blank = CreateSteps(static options =>
		{
			options.AllowedRoots.Clear();
			options.AllowedRoots.Add("  ");
		});

		foreach (DatabaseSteps refusing in new[] { steps, blank })
		{
			StepFailureException thrown = await RefusedAsync(refusing, _folder.File("a.csv")).ConfigureAwait(true);

			Assert.Equal("Database/Export may not use the local path (NoRoots).", thrown.Message);
		}

		Assert.Empty(_folder.Written());
	}

	[Theory]
	[InlineData("a.csv", "NotAbsolute")]
	[InlineData("{allowed}/../outside/a.csv", "OutsideRoots")]
	[InlineData("{outside}/a.csv", "OutsideRoots")]
	[InlineData("{allowed}-other/a.csv", "OutsideRoots")]
	public async Task Export_ToAPathOutsideTheRoots_IsRefused(string path, string reason)
	{
		ArgumentNullException.ThrowIfNull(path);

		StepFailureException thrown = await RefusedAsync(CreateSteps(), Expand(path)).ConfigureAwait(true);

		Assert.Equal($"Database/Export may not use the local path ({reason}).", thrown.Message);
		Assert.Empty(Directory.EnumerateFileSystemEntries(_folder.Outside));
	}

	[Theory]
	[InlineData("{allowed}")]
	[InlineData("{allowed}/")]
	[InlineData("{allowed}/folder")]
	[InlineData("{allowed}/new/")]
	public async Task Export_ToARootOrAFolder_IsRefused(string path)
	{
		ArgumentNullException.ThrowIfNull(path);
		Directory.CreateDirectory(_folder.File("folder"));

		StepFailureException thrown = await RefusedAsync(CreateSteps(), Expand(path), overwrite: true).ConfigureAwait(true);

		Assert.Equal("Database/Export writes no file to a folder or a configured root.", thrown.Message);
		Assert.Equal(["folder"], _folder.Written());
	}

	// The root below the other one: its parent is allowed, and still it is not replaced.
	[Fact]
	public async Task Export_ToARootInsideAnotherRoot_IsRefused()
	{
		string inner = _folder.File("inner");
		DatabaseSteps steps = CreateSteps(options => options.AllowedRoots.Add(inner));

		StepFailureException thrown = await RefusedAsync(steps, inner, overwrite: true).ConfigureAwait(true);

		Assert.Equal("Database/Export writes no file to a folder or a configured root.", thrown.Message);
		Assert.Empty(_folder.Written());
	}

	[Fact]
	public async Task Export_IntoAFolderThatDoesNotExist_IsRefused()
	{
		StepFailureException thrown = await RefusedAsync(CreateSteps(), _folder.File("missing/a.csv")).ConfigureAwait(true);

		Assert.Equal("Database/Export found no folder for the local path.", thrown.Message);
		Assert.Empty(_folder.Written());
	}

	[Fact]
	public async Task Export_OntoAFileWithoutOverwrite_IsRefusedAndLeavesIt()
	{
		await File.WriteAllTextAsync(_folder.File("a.csv"), "kept", Token).ConfigureAwait(true);

		StepFailureException thrown = await RefusedAsync(CreateSteps(), _folder.File("a.csv")).ConfigureAwait(true);

		Assert.Equal("Database/Export found a file at the local path, which it may not replace.", thrown.Message);
		Assert.Equal("kept", await File.ReadAllTextAsync(_folder.File("a.csv"), Token).ConfigureAwait(true));
	}

	[Fact]
	public async Task Export_ThroughALinkThatLeadsOutside_IsRefused()
	{
		Directory.CreateSymbolicLink(_folder.File("way"), _folder.Outside);

		StepFailureException thrown = await RefusedAsync(CreateSteps(), _folder.File("way/a.csv")).ConfigureAwait(true);

		Assert.Equal("Database/Export may not use the local path (OutsideRoots).", thrown.Message);
		Assert.Empty(Directory.EnumerateFileSystemEntries(_folder.Outside));
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("  ")]
	[InlineData("/tmp/a\0b")]
	public async Task Export_WithAPathThatIsNone_IsRefused(string? path)
	{
		StepFailureException thrown = await RefusedAsync(CreateSteps(), path!).ConfigureAwait(true);

		Assert.Equal("Database/Export needs a local path.", thrown.Message);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("  ")]
	public async Task Export_WithoutACommand_IsRefused(string? command)
	{
		StepFailureException thrown = await Assert.ThrowsAsync<StepFailureException>(() => CreateSteps().ExecuteExportV1Async(
			command!, null, CommandType.Text, DatabaseExportFormat.Csv, _folder.File("a.csv"), cancellationToken: Token)).ConfigureAwait(true);

		Assert.Equal("Database/Export needs a command.", thrown.Message);
	}

	[Fact]
	public async Task Export_WithAFormatThatIsNone_IsRefused()
	{
		StepFailureException thrown = await Assert.ThrowsAsync<StepFailureException>(() => CreateSteps().ExecuteExportV1Async(
			"SELECT 1", null, CommandType.Text, (DatabaseExportFormat)7, _folder.File("a.csv"), cancellationToken: Token)).ConfigureAwait(true);

		Assert.Equal("Database/Export writes Csv or JsonLines.", thrown.Message);
	}

	// An unquoted semicolon in a password makes its rest a keyword, which Npgsql quotes in its error message.
	[Fact]
	public async Task Export_WithAConnectionStringTheProviderRefuses_FailsWithoutItsTextAndWritesNothing()
	{
		StepFailureException thrown = await RefusedAsync(CreateSteps(), _folder.File("a.csv")).ConfigureAwait(true);

		Assert.Equal("The database connection could not be opened (ArgumentException).", thrown.Message);
		Assert.Null(thrown.InnerException);
		Assert.DoesNotContain("4b7e", Assert.Single(_logger.Entries), StringComparison.OrdinalIgnoreCase);
		Assert.Empty(_folder.Written());
	}

	[Fact]
	public async Task Export_WithAnAlreadyCanceledToken_ThrowsOperationCanceledNotStepFailure()
	{
		DatabaseSteps steps = CreateSteps(static options => options.ConnectionString = "Host=127.0.0.1;Port=1;Username=u;Password=p");
		using CancellationTokenSource canceled = new();
		await canceled.CancelAsync().ConfigureAwait(true);

		OperationCanceledException thrown = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => steps.ExecuteExportV1Async(
			"SELECT 1", null, CommandType.Text, DatabaseExportFormat.Csv, _folder.File("a.csv"), cancellationToken: canceled.Token)).ConfigureAwait(true);

		Assert.IsNotType<StepFailureException>(thrown);
		Assert.Empty(_folder.Written());
	}

	[Theory]
	[InlineData(0L)]
	[InlineData(-1L)]
	public void Steps_WithAnExportLimitBelowOne_AreNotCreated(long limit)
		=> Assert.Throws<ArgumentOutOfRangeException>(() => CreateSteps(options => options.MaxExportBytes = limit));

	[Fact]
	public void Options_ByDefault_AllowNoFolderAndOneGibibyte()
	{
		DatabaseOptions options = new();

		Assert.Empty(options.AllowedRoots);
		Assert.Equal(1_073_741_824, options.MaxExportBytes);
	}

	private string Expand(string path)
		=> path.Replace("{allowed}", _folder.Allowed, StringComparison.Ordinal).Replace("{outside}", _folder.Outside, StringComparison.Ordinal);

	private static Task<StepFailureException> RefusedAsync(DatabaseSteps steps, string path, bool overwrite = false)
		=> Assert.ThrowsAsync<StepFailureException>(() => steps.ExecuteExportV1Async(
			"SELECT 1", null, CommandType.Text, DatabaseExportFormat.Csv, path, overwrite, Token));

	private DatabaseSteps CreateSteps(Action<DatabaseOptions>? configure = null)
	{
		DatabaseOptions options = new() { ProviderName = "Npgsql", ConnectionString = UNUSABLE, AllowedRoots = { _folder.Allowed } };
		configure?.Invoke(options);
		return new DatabaseSteps(options, _logger, meterFactory: null);
	}
}
