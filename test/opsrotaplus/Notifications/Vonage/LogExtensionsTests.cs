// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Proves the Vonage delivery-failure log methods write the documented level and message.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class LogExtensionsTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void LogPhoneCallFailed_WritesAnErrorWithTheNumberAndStatus()
	{
		// Arrange
		RecordingLogger logger = new();

		// Act
		logger.LogPhoneCallFailed("********1234", "busy");

		// Assert
		(LogLevel level, string message) = Assert.Single(logger.Entries);
		Assert.Equal(LogLevel.Error, level);
		Assert.Equal("Phone call to ********1234 failed to initiate. Status: busy.", message);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void LogSmsFailed_WritesAnErrorWithTheNumberAndStatus()
	{
		// Arrange
		RecordingLogger logger = new();

		// Act
		logger.LogSmsFailed("********1234", "undelivered");

		// Assert
		(LogLevel level, string message) = Assert.Single(logger.Entries);
		Assert.Equal(LogLevel.Error, level);
		Assert.Equal("SMS to ********1234 failed to send. Status: undelivered.", message);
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
