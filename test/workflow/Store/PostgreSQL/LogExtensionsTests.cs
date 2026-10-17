// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Proves the PostgreSQL workflow store log methods write the documented level and message.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class LogExtensionsTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void LogWorkflowStoreListenConnectionLost_WritesAWarningWithTheWorkItemKind()
	{
		// Arrange
		RecordingLogger logger = new();

		// Act
		logger.LogWorkflowStoreListenConnectionLost("Workflow", new InvalidOperationException("lost"));

		// Assert
		(LogLevel level, string message) = Assert.Single(logger.Entries);
		Assert.Equal(LogLevel.Warning, level);
		Assert.Equal("Workflow store LISTEN connection for work-item kind Workflow was lost; reconnecting.", message);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void LogWorkflowStoreChangeFeedConnectionLost_WritesAWarning()
	{
		// Arrange
		RecordingLogger logger = new();

		// Act
		logger.LogWorkflowStoreChangeFeedConnectionLost(new InvalidOperationException("lost"));

		// Assert
		(LogLevel level, string message) = Assert.Single(logger.Entries);
		Assert.Equal(LogLevel.Warning, level);
		Assert.Equal("Workflow store change feed LISTEN connection was lost; reconnecting.", message);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void LogWorkflowStorePartitionMaintenanceFailed_WritesAnErrorWithThePartitionSuffix()
	{
		// Arrange
		RecordingLogger logger = new();

		// Act
		logger.LogWorkflowStorePartitionMaintenanceFailed("2026_01", new InvalidOperationException("locked"));

		// Assert
		(LogLevel level, string message) = Assert.Single(logger.Entries);
		Assert.Equal(LogLevel.Error, level);
		Assert.Equal("Workflow store partition maintenance failed to detach/drop partition suffix 2026_01.", message);
	}

	/// <summary>
	/// Records the level and the rendered message of every log call.
	/// </summary>
	private sealed class RecordingLogger : ILogger
	{
		public List<(LogLevel Level, string Message)> Entries { get; } = [];

		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull => null;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
			=> Entries.Add((logLevel, formatter(state, exception)));
	}
}
