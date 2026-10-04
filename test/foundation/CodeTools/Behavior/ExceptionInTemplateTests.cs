// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.CodeTools.Behavior;

/// <summary>
/// An exception, a level or a logger the message names is rendered in the text and keeps its role: the exception is still handed to the
/// logger as the exception, the level is still the level of the entry, and the entry still goes to the logger.
/// </summary>
[Collection(LogCultureCollectionDefinition.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ExceptionInTemplateTests
{
	/// <summary>
	/// The attribute's message renders the exception, and the exception still reaches the logger, so a sink that records exceptions
	/// does not lose it.
	/// </summary>
	[Fact]
	public void WithMessage_RendersTheExceptionAndStillPassesIt()
	{
		// Arrange
		using CultureScope scope = new(culture: "en-US", uiCulture: "en-US");
		CapturingLogger logger = new();
		InvalidOperationException exception = new("boom");

		// Act
		ExceptionInTemplateLog.WithMessage(logger, exception);

		// Assert
		Assert.Equal($"Failed with {exception}.", logger.OnlyEntry.Message);
		Assert.Same(exception, logger.OnlyEntry.Exception);
		Assert.Same(exception, logger.OnlyEntry.Property("Cause"));
	}

	/// <summary>
	/// A level the message names is rendered, and the entry is still logged at that level.
	/// </summary>
	[Fact]
	public void LevelInMessage_RendersTheLevelAndStillUsesIt()
	{
		// Arrange
		using CultureScope scope = new(culture: "en-US", uiCulture: "en-US");
		CapturingLogger logger = new();

		// Act
		ExceptionInTemplateLog.LevelInMessage(logger, LogLevel.Warning);

		// Assert
		Assert.Equal("Logged at Warning.", logger.OnlyEntry.Message);
		Assert.Equal(LogLevel.Warning, logger.OnlyEntry.Level);
	}

	/// <summary>
	/// A logger the message names is rendered, and the entry still goes to that logger.
	/// </summary>
	[Fact]
	public void LoggerInMessage_RendersTheLoggerAndStillUsesIt()
	{
		// Arrange
		using CultureScope scope = new(culture: "en-US", uiCulture: "en-US");
		CapturingLogger logger = new();

		// Act
		ExceptionInTemplateLog.LoggerInMessage(logger);

		// Assert
		Assert.Equal("Logged by " + typeof(CapturingLogger).FullName + ".", logger.OnlyEntry.Message);
		Assert.Same(logger, logger.OnlyEntry.Property("Logger"));
	}

	/// <summary>
	/// The neutral text of a resource file behaves the same as the attribute's message.
	/// </summary>
	[Fact]
	public void WithNeutralText_RendersTheExceptionAndStillPassesIt()
	{
		// Arrange
		using CultureScope scope = new(culture: "en-US", uiCulture: "en-US");
		CapturingLogger logger = new();
		InvalidOperationException exception = new("boom");

		// Act
		ExceptionInTemplateLog.WithNeutralText(logger, exception);

		// Assert
		Assert.Equal($"Failed with {exception}.", logger.OnlyEntry.Message);
		Assert.Same(exception, logger.OnlyEntry.Exception);
	}
}
