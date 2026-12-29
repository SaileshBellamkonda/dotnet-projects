// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

using GoldBull.Workflow.Steps.Data.Internal;

using Microsoft.Data.Sqlite;

namespace GoldBull.Workflow.Steps.Data;

/// <summary>
/// The whole seconds that each Database step gives its commands for <see cref="DatabaseOptions.CommandTimeout"/>. ADO.NET reads 0 as no limit, so a positive
/// time must never become 0. The values are taken at the command hook, so no server is needed. The batch of a bulk insert, which the hook does not reach, is
/// covered with the other bulk insert tests.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DatabaseStepsCommandTimeoutTests : IDisposable
{
	private readonly string _connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
	private readonly WrappingProviderFactory _factory = new(SqliteFactory.Instance);
	private readonly ExportFolder _folder = new();
	private readonly SqliteConnection _keeper;

	// The database lives as long as one connection to it is open.
	public DatabaseStepsCommandTimeoutTests()
	{
		_keeper = new SqliteConnection(_connectionString);
		_keeper.Open();
		using SqliteCommand create = _keeper.CreateCommand();
		create.CommandText = "CREATE TABLE t (v)";
		create.ExecuteNonQuery();
	}

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	public void Dispose()
	{
		_keeper.Dispose();
		_factory.Dispose();
		_folder.Dispose();
	}

	// A positive time is rounded up. Zero and negative times are cut toward zero, so Timeout.InfiniteTimeSpan, which is -1 millisecond, is 0.
	[Theory]
	[InlineData(17_000, 17)]
	[InlineData(1_000, 1)]
	[InlineData(1, 1)]
	[InlineData(500, 1)]
	[InlineData(999, 1)]
	[InlineData(1_001, 2)]
	[InlineData(2_500, 3)]
	[InlineData(0, 0)]
	[InlineData(-1, 0)]
	[InlineData(-999, 0)]
	[InlineData(-5_000, -5)]
	public async Task EveryStep_GivesItsCommandsWholeSeconds(int milliseconds, int seconds)
	{
		List<int> given = [];
		DatabaseOptions options = new()
		{
			ProviderName = _factory.Name,
			ConnectionString = _connectionString,
			AllowedRoots = { _folder.Allowed },
			CommandTimeout = TimeSpan.FromMilliseconds(milliseconds),
			ConfigureDbCommand = command => given.Add(command.CommandTimeout),
		};
		DatabaseSteps steps = new(options, new RecordingLogger(), meterFactory: null);

		// A negative time is given to the command hook before a provider looks at it; SQLite takes any number.
		await steps.ExecuteQueryV2Async("SELECT 1", cancellationToken: Token).ConfigureAwait(true);
		await steps.ExecuteNonQueryV2Async("DELETE FROM t", cancellationToken: Token).ConfigureAwait(true);
		await steps.ExecuteScalarV2Async("SELECT 1", cancellationToken: Token).ConfigureAwait(true);
		await steps.ExecuteTransactionV1Async([new("DELETE FROM t")], cancellationToken: Token).ConfigureAwait(true);
		await steps.ExecuteBulkInsertV1Async("t", ["v"], [new JsonArray(1)], cancellationToken: Token).ConfigureAwait(true);
		await steps.ExecuteExportV1Async("SELECT 1 AS a", null, CommandType.Text, DatabaseExportFormat.Csv, _folder.File("a.csv"), cancellationToken: Token)
			.ConfigureAwait(true);

		Assert.Equal(Enumerable.Repeat(seconds, 6), given);
	}
}
