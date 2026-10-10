// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Logging;

/// <summary>
/// Unit tests for <see cref="LogExtensions"/>: the null-tolerant <c>LogException</c> overloads and <c>AuditScope</c>.
/// </summary>
/// <remarks>
/// <para>
/// The class belongs to <see cref="LogCultureCollectionDefinition"/> because the generated <c>LogException</c> reads
/// <see cref="LogCulture.Current"/> at every call, and other tests change it.
/// </para>
/// <para>
/// Test categories:
/// <list type="bullet">
///   <item><c>LogException(message, exception)</c>: level, text, structured properties, exception and event id</item>
///   <item><c>LogException(exception)</c>: message from the exception type and argument validation</item>
///   <item>Null loggers and disabled levels</item>
///   <item><c>AuditScope</c>: the audit property, merged properties and disposal</item>
/// </list>
/// </para>
/// </remarks>
[Collection(LogCultureCollectionDefinition.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class LogExtensionsTests
{
	#region LogException(message, exception)

	/// <summary>
	/// Verifies that the entry is written at <see cref="LogLevel.Error"/>.
	/// </summary>
	[Fact]
	public void LogException_WithAMessage_LogsAtErrorLevel()
	{
		// Arrange
		CapturingLogger logger = new();

		// Act
		logger.LogException("Database connection failed", new InvalidOperationException("boom"));

		// Assert
		Assert.Equal(LogLevel.Error, logger.OnlyEntry.Level);
	}

	/// <summary>
	/// Verifies that the rendered text is exactly <c>Exception : </c> followed by the message.
	/// </summary>
	[Fact]
	public void LogException_WithAMessage_WritesTheDocumentedText()
	{
		// Arrange
		CapturingLogger logger = new();

		// Act
		logger.LogException("Database connection failed", new InvalidOperationException("boom"));

		// Assert
		Assert.Equal("Exception : Database connection failed", logger.OnlyEntry.Message);
	}

	/// <summary>
	/// Verifies that an empty message still produces the prefix.
	/// </summary>
	[Fact]
	public void LogException_WithAnEmptyMessage_WritesThePrefixOnly()
	{
		// Arrange
		CapturingLogger logger = new();

		// Act
		logger.LogException(string.Empty, new InvalidOperationException("boom"));

		// Assert
		Assert.Equal("Exception : ", logger.OnlyEntry.Message);
	}

	/// <summary>
	/// Verifies that the message is carried as the structured property <c>message</c>, not only inside the text.
	/// </summary>
	[Fact]
	public void LogException_WithAMessage_CarriesTheMessageAsAStructuredProperty()
	{
		// Arrange
		CapturingLogger logger = new();

		// Act
		logger.LogException("Database connection failed", new InvalidOperationException("boom"));

		// Assert
		Assert.Equal("Database connection failed", logger.OnlyEntry.Property("message"));
	}

	/// <summary>
	/// Verifies that the original format is the template with the placeholder, so structured sinks can group the entries.
	/// </summary>
	[Fact]
	public void LogException_WithAMessage_RecordsTheTemplateAsTheOriginalFormat()
	{
		// Arrange
		CapturingLogger logger = new();

		// Act
		logger.LogException("Database connection failed", new InvalidOperationException("boom"));

		// Assert
		Assert.Equal("Exception : {message}", logger.OnlyEntry.OriginalFormat);
	}

	/// <summary>
	/// Verifies that the exception object itself is attached to the entry.
	/// </summary>
	[Fact]
	public void LogException_WithAMessage_AttachesTheExceptionObject()
	{
		// Arrange
		CapturingLogger logger = new();
		InvalidOperationException exception = new("boom");

		// Act
		logger.LogException("Database connection failed", exception);

		// Assert
		Assert.Same(exception, logger.OnlyEntry.Exception);
	}

	/// <summary>
	/// Verifies that the event name is the method name.
	/// </summary>
	[Fact]
	public void LogException_WithAMessage_UsesTheMethodNameAsTheEventName()
	{
		// Arrange
		CapturingLogger logger = new();

		// Act
		logger.LogException("Database connection failed", new InvalidOperationException("boom"));

		// Assert
		Assert.Equal("LogException", logger.OnlyEntry.EventId.Name);
	}

	/// <summary>
	/// Verifies that the event id equals the one the framework's <c>[LoggerMessage]</c> generator derives for a method of the same
	/// name, so converting the method did not change the id that dashboards and alerts key on.
	/// </summary>
	[Fact]
	public void LogException_WithAMessage_UsesTheEventIdTheFrameworkGeneratorDerives()
	{
		// Arrange
		CapturingLogger logger = new();
		CapturingLogger twinLogger = new();

		// Act
		logger.LogException("Database connection failed", new InvalidOperationException("boom"));
		FrameworkTwin.LogException(twinLogger);

		// Assert
		Assert.Equal(twinLogger.OnlyEntry.EventId.Id, logger.OnlyEntry.EventId.Id);
		Assert.Equal(twinLogger.OnlyEntry.EventId.Name, logger.OnlyEntry.EventId.Name);
	}

	/// <summary>
	/// Verifies that a logger that disables the error level receives nothing.
	/// </summary>
	[Fact]
	public void LogException_WithErrorDisabled_LogsNothing()
	{
		// Arrange
		CapturingLogger logger = new(LogLevel.Critical);

		// Act
		logger.LogException("Database connection failed", new InvalidOperationException("boom"));

		// Assert
		Assert.Empty(logger.Entries);
	}

	/// <summary>
	/// Verifies that a null logger is ignored by the message overload, called through the extension syntax on a null receiver.
	/// </summary>
	[Fact]
	public void LogException_WithAMessageAndANullLogger_DoesNothing()
	{
		// Arrange
		ILogger? logger = null;

		// Act
		Exception? thrown = Record.Exception(() => logger.LogException("Database connection failed", new InvalidOperationException("boom")));

		// Assert
		Assert.Null(thrown);
	}

	#endregion

	#region LogException(exception)

	/// <summary>
	/// Verifies that the overload without a message names the exception type and leaves the exception's message to the attached
	/// exception, so a sink does not write it twice.
	/// </summary>
	[Fact]
	public void LogException_WithOnlyAnException_NamesTheExceptionType()
	{
		// Arrange
		CapturingLogger logger = new();

		// Act
		logger.LogException(new InvalidOperationException("boom"));

		// Assert
		Assert.Equal("Exception : InvalidOperationException", logger.OnlyEntry.Message);
		Assert.Equal("InvalidOperationException", logger.OnlyEntry.Property("message"));
	}

	/// <summary>
	/// Verifies that the overload without a message logs at the error level with the exception attached and the same event.
	/// </summary>
	[Fact]
	public void LogException_WithOnlyAnException_LogsTheSameEventAtErrorLevel()
	{
		// Arrange
		CapturingLogger logger = new();
		InvalidOperationException exception = new("boom");

		// Act
		logger.LogException(exception);

		// Assert
		Assert.Equal(LogLevel.Error, logger.OnlyEntry.Level);
		Assert.Same(exception, logger.OnlyEntry.Exception);
		Assert.Equal("LogException", logger.OnlyEntry.EventId.Name);
	}

	/// <summary>
	/// Verifies that a null exception throws <see cref="ArgumentNullException"/>.
	/// </summary>
	[Fact]
	public void LogException_WithANullException_ThrowsArgumentNullException()
	{
		// Arrange
		CapturingLogger logger = new();

		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => logger.LogException(null!));

		// Assert
		Assert.Equal("exception", exception.ParamName);
		Assert.Empty(logger.Entries);
	}

	/// <summary>
	/// Verifies that a null exception is rejected even when the logger is also null: the argument is checked before the logger.
	/// </summary>
	[Fact]
	public void LogException_WithANullExceptionAndANullLogger_StillThrowsArgumentNullException()
	{
		// Arrange
		ILogger? logger = null;

		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => logger.LogException(null!));

		// Assert
		Assert.Equal("exception", exception.ParamName);
	}

	/// <summary>
	/// Verifies that a null logger is ignored by the overload without a message.
	/// </summary>
	[Fact]
	public void LogException_WithOnlyAnExceptionAndANullLogger_DoesNothing()
	{
		// Arrange
		ILogger? logger = null;

		// Act
		Exception? thrown = Record.Exception(() => logger.LogException(new InvalidOperationException("boom")));

		// Assert
		Assert.Null(thrown);
	}

	/// <summary>
	/// Verifies that a logger that disables the error level receives nothing from the overload without a message either.
	/// </summary>
	[Fact]
	public void LogException_WithOnlyAnExceptionAndErrorDisabled_LogsNothing()
	{
		// Arrange
		CapturingLogger logger = new(LogLevel.Critical);

		// Act
		logger.LogException(new InvalidOperationException("boom"));

		// Assert
		Assert.Empty(logger.Entries);
	}

	#endregion

	#region AuditScope

	/// <summary>
	/// Verifies that a null logger gets no scope back.
	/// </summary>
	[Fact]
	public void AuditScope_WithANullLogger_ReturnsNull()
	{
		// Arrange
		ILogger? logger = null;

		// Act
		IDisposable? scope = logger.AuditScope();

		// Assert
		Assert.Null(scope);
	}

	/// <summary>
	/// Verifies that a null logger gets no scope back even when properties are supplied.
	/// </summary>
	[Fact]
	public void AuditScope_WithANullLoggerAndProperties_ReturnsNull()
	{
		// Arrange
		ILogger? logger = null;
		Dictionary<string, object> properties = new() { ["UserId"] = "u-1" };

		// Act
		IDisposable? scope = logger.AuditScope(properties);

		// Assert
		Assert.Null(scope);
	}

	/// <summary>
	/// Verifies that the scope state is an enumerable of key/value pairs that contains <c>Audit</c> set to <see langword="true"/>.
	/// </summary>
	[Fact]
	public void AuditScope_WithoutProperties_BeginsAScopeCarryingTheAuditFlag()
	{
		// Arrange
		CapturingLogger logger = new();

		// Act
		using IDisposable? scope = logger.AuditScope();

		// Assert
		Assert.NotNull(scope);
		object state = Assert.Single(logger.Scopes);
		IEnumerable<KeyValuePair<string, object>> pairs = Assert.IsAssignableFrom<IEnumerable<KeyValuePair<string, object>>>(state);
		KeyValuePair<string, object> audit = Assert.Single(pairs);
		Assert.Equal("Audit", audit.Key);
		Assert.Equal(true, audit.Value);
	}

	/// <summary>
	/// Verifies that the extra properties appear in the scope state next to the audit flag.
	/// </summary>
	[Fact]
	public void AuditScope_WithProperties_MergesThemWithTheAuditFlag()
	{
		// Arrange
		CapturingLogger logger = new();
		Dictionary<string, object> properties = new() { ["UserId"] = "u-1", ["Attempt"] = 3 };

		// Act
		using IDisposable? scope = logger.AuditScope(properties);

		// Assert
		Assert.NotNull(scope);
		object state = Assert.Single(logger.Scopes);
		Dictionary<string, object> merged = Assert.IsAssignableFrom<IEnumerable<KeyValuePair<string, object>>>(state).ToDictionary(pair => pair.Key, pair => pair.Value);
		Assert.Equal(3, merged.Count);
		Assert.Equal("u-1", merged["UserId"]);
		Assert.Equal(3, merged["Attempt"]);
		Assert.Equal(true, merged["Audit"]);
	}

	/// <summary>
	/// Verifies that an empty property dictionary yields the same state as no properties.
	/// </summary>
	[Fact]
	public void AuditScope_WithEmptyProperties_CarriesOnlyTheAuditFlag()
	{
		// Arrange
		CapturingLogger logger = new();

		// Act
		using IDisposable? scope = logger.AuditScope(new Dictionary<string, object>());

		// Assert
		Assert.NotNull(scope);
		IEnumerable<KeyValuePair<string, object>> pairs = Assert.IsAssignableFrom<IEnumerable<KeyValuePair<string, object>>>(Assert.Single(logger.Scopes));
		KeyValuePair<string, object> audit = Assert.Single(pairs);
		Assert.Equal("Audit", audit.Key);
	}

	/// <summary>
	/// Verifies the current behavior when the caller supplies its own <c>Audit</c> property: both entries are enumerated, the
	/// caller's first and the library's flag last, so a consumer that folds the pairs into a dictionary ends up with
	/// <see langword="true"/>.
	/// </summary>
	[Fact]
	public void AuditScope_WithAConflictingAuditProperty_ListsBothEntriesAndTheFlagLast()
	{
		// Arrange
		CapturingLogger logger = new();
		Dictionary<string, object> properties = new() { ["Audit"] = false };

		// Act
		using IDisposable? scope = logger.AuditScope(properties);

		// Assert
		Assert.NotNull(scope);
		List<KeyValuePair<string, object>> pairs = [.. Assert.IsAssignableFrom<IEnumerable<KeyValuePair<string, object>>>(Assert.Single(logger.Scopes))];
		Assert.Equal(2, pairs.Count);
		Assert.Equal(false, pairs[0].Value);
		Assert.Equal(true, pairs[1].Value);
	}

	/// <summary>
	/// Verifies that disposing the returned object ends the scope on the logger.
	/// </summary>
	[Fact]
	public void AuditScope_WhenDisposed_EndsTheScope()
	{
		// Arrange
		CapturingLogger logger = new();
		IDisposable? scope = logger.AuditScope();
		Assert.NotNull(scope);
		Assert.Equal(0, logger.EndedScopes);

		// Act
		scope.Dispose();

		// Assert
		Assert.Equal(1, logger.EndedScopes);
	}

	/// <summary>
	/// Verifies that two scopes begun on one logger are independent entries.
	/// </summary>
	[Fact]
	public void AuditScope_CalledTwice_BeginsTwoScopes()
	{
		// Arrange
		CapturingLogger logger = new();

		// Act
		using IDisposable? first = logger.AuditScope();
		using IDisposable? second = logger.AuditScope(new Dictionary<string, object> { ["UserId"] = "u-1" });

		// Assert
		Assert.NotNull(first);
		Assert.NotNull(second);
		Assert.Equal(2, logger.Scopes.Count);
	}

	#endregion
}
