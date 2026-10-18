// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Steps.Data.Internal;

using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Steps.Data;

/// <summary>
/// Proves <see cref="DatabaseSteps"/> never prepares its commands: each command runs once, so preparing it only costs a
/// round trip.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DatabaseStepsPrepareTests
{
	private const string PROVIDER = "GoldBull.Workflow.Steps.Data.Tests.CountingSqlite";

	/// <summary>Verifies that none of the three database steps prepares its command.</summary>
	[Fact]
	public async Task EveryStep_RunsWithoutPreparing()
	{
		CountingFactory factory = new();
		DbProviderFactories.RegisterFactory(PROVIDER, factory);
		DatabaseSteps steps = new(
			new DatabaseOptions { ProviderName = PROVIDER, ConnectionString = "Data Source=:memory:" },
			NullLogger<DatabaseSteps>.Instance,
			meterFactory: null);
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;

		await steps.ExecuteNonQueryV2Async("CREATE TABLE T (Id INTEGER)", cancellationToken: cancellationToken).ConfigureAwait(true);
		await steps.ExecuteQueryV2Async("SELECT 1 AS Value", cancellationToken: cancellationToken).ConfigureAwait(true);
		await steps.ExecuteScalarV2Async("SELECT 1", cancellationToken: cancellationToken).ConfigureAwait(true);

		Assert.Equal(3, factory.Commands);
		Assert.Equal(0, factory.Prepares);
	}

	private sealed class CountingFactory : DbProviderFactory
	{
		public int Commands { get; set; }

		public int Prepares { get; set; }

		public override DbConnection CreateConnection() => new CountingConnection(this);
	}

	private sealed class CountingConnection(CountingFactory factory) : SqliteConnection
	{
		public override SqliteCommand CreateCommand()
		{
			factory.Commands++;
			return new CountingCommand(factory) { Connection = this };
		}
	}

	private sealed class CountingCommand(CountingFactory factory) : SqliteCommand
	{
		public override void Prepare() => factory.Prepares++;

		public override Task PrepareAsync(CancellationToken cancellationToken = default)
		{
			factory.Prepares++;
			return Task.CompletedTask;
		}
	}
}
