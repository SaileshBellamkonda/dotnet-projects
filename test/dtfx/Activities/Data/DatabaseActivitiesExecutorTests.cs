// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.DTFx.Activities.Data.Internal;

namespace GoldBull.DTFx.Activities.Data;

/// <summary>
/// Tests of what the three database activities share: how they run a command, how a failure before the command is reported and which tags their instruments carry.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DatabaseActivitiesExecutorTests
{
	private static readonly string[] _instrumentNames =
	[
		"activity.db.execute.non_query.active",
		"activity.db.execute.non_query.duration",
		"activity.db.execute.query.active",
		"activity.db.execute.query.duration",
		"activity.db.execute.scalar.active",
		"activity.db.execute.scalar.duration",
	];

	/// <summary>
	/// Verifies that no activity prepares the command it runs once.
	/// </summary>
	[Fact]
	public async Task Execute_DoesNotPrepareTheCommand()
	{
		// Arrange
		using DatabaseTestHost host = new();

		// Act
		await host.Activities.ExecuteNonQueryV2Async("DELETE FROM t");
		await host.Activities.ExecuteQueryV2Async("SELECT 1");
		await host.Activities.ExecuteScalarV2Async("SELECT 1");

		// Assert
		Assert.Equal(3, host.Factory.Commands.Count);
		Assert.All(host.Factory.Commands, static command => Assert.Equal(0, command.PrepareCalls));
	}

	/// <summary>
	/// Verifies that a provider that is not registered fails each activity like any other failure: logged, and thrown as a task failure with the message.
	/// </summary>
	[Fact]
	public async Task Execute_WithAnUnknownProvider_LogsAndThrowsATaskFailure()
	{
		// Arrange
		CapturingLogger logger = new();
		DatabaseActivities activities = new(new DatabaseOptions { ConnectionString = "Fake", ProviderName = "no-such-provider" }, logger, meterFactory: null);
		Func<Task>[] calls =
		[
			() => activities.ExecuteNonQueryV2Async("DELETE FROM t"),
			() => activities.ExecuteQueryV2Async("SELECT 1"),
			() => activities.ExecuteScalarV2Async("SELECT 1"),
		];

		foreach (Func<Task> call in calls)
		{
			logger.Messages.Clear();

			// Act
			DurableTaskFailureException exception = await Assert.ThrowsAsync<DurableTaskFailureException>(call);

			// Assert
			Assert.Equal("Unable to get 'no-such-provider' DB provider factory.", exception.Message);
			Assert.Contains(logger.Messages, static message => message.Contains("no-such-provider", StringComparison.Ordinal));
		}
	}

	/// <summary>
	/// Verifies that every instrument carries the provider tag, on the shared product meter and on a meter of a factory alike, and that
	/// a second instance over the same provider publishes no further instruments: the activities are a transient service.
	/// </summary>
	/// <param name="useMeterFactory">Whether the activities get a meter factory.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void Constructor_TagsEveryInstrumentWithTheProviderName(bool useMeterFactory)
	{
		// Arrange
		using RecordingMeterFactory meterFactory = new();
		using DatabaseTestHost host = new(meterFactory: useMeterFactory ? meterFactory : null);
		if (!useMeterFactory)
		{
			_ = new DatabaseActivities(new DatabaseOptions { ConnectionString = "Fake", ProviderName = host.ProviderName }, new CapturingLogger(), meterFactory: null);
		}

		List<string> tagged = [];
		using MeterListener listener = new();
		listener.InstrumentPublished = (instrument, _) =>
		{
			if (instrument.Tags?.Any(tag => tag.Key == "db.provider" && Equals(tag.Value, host.ProviderName)) == true)
			{
				tagged.Add(instrument.Name);
			}
		};

		// Act
		listener.Start();

		// Assert
		Assert.Equal(_instrumentNames, tagged.Order(StringComparer.Ordinal));
	}

	private sealed class CapturingLogger : ILogger<DatabaseActivities>
	{
		public List<string> Messages { get; } = [];

		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull
			=> null;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
			=> Messages.Add(formatter(state, exception));
	}
}
