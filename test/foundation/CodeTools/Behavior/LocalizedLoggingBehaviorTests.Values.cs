// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.CodeTools.Behavior;

public sealed partial class LocalizedLoggingBehaviorTests
{
	#region Values, levels, ids and exceptions

	/// <summary>
	/// Missing values render as <c>(null)</c>, as the framework's own formatter does, and collections render in brackets.
	/// </summary>
	[Fact]
	public void Nullables_WithNullValues_RendersNullText()
	{
		// Arrange
		using CultureScope scope = new(culture: "en-US", uiCulture: "en-US");
		CapturingLogger logger = new();

		// Act
		BehaviorLog.Nullables(logger, null, null, null);

		// Assert
		Assert.Equal("Nullable (null) (null) (null).", logger.OnlyEntry.Message);
		Assert.Null(logger.OnlyEntry.Property("Name"));
	}

	/// <summary>
	/// Values and collection items render with the captured culture.
	/// </summary>
	[Fact]
	public void Nullables_WithValues_RendersTheValuesAndTheCollection()
	{
		// Arrange
		using CultureScope scope = new(culture: "de-DE", uiCulture: "ja-JP");
		CapturingLogger logger = new();

		// Act
		BehaviorLog.Nullables(logger, "x", 1234567, [1, 22, 333]);

		// Assert
		Assert.Equal(Text("de-DE", $"Nullable x {1234567} [1, 22, 333]."), logger.OnlyEntry.Message);
		Assert.Equal(1234567, logger.OnlyEntry.Property("Count"));
	}

	/// <summary>
	/// A <see cref="LogLevel"/> parameter supplies the level when the attribute does not.
	/// </summary>
	[Theory]
	[InlineData(LogLevel.Debug)]
	[InlineData(LogLevel.Critical)]
	public void Dynamic_UsesTheLevelParameter(LogLevel level)
	{
		// Arrange
		CapturingLogger logger = new();

		// Act
		BehaviorLog.Dynamic(logger, level, 5);

		// Assert
		Assert.Equal(level, logger.OnlyEntry.Level);
	}

	/// <summary>
	/// A level the logger does not enable produces no entry.
	/// </summary>
	[Fact]
	public void OrderPlaced_BelowTheMinimumLevel_LogsNothing()
	{
		// Arrange
		CapturingLogger logger = new(LogLevel.Error);

		// Act
		BehaviorLog.OrderPlaced(logger, 7, 1234.5m, _date);

		// Assert
		Assert.Empty(logger.Entries);
		Assert.Equal(1, logger.IsEnabledCalls);
	}

	/// <summary>
	/// <see cref="LocalizedLoggerMessageAttribute.SkipEnabledCheck"/> leaves the enabled check to the logger.
	/// </summary>
	[Fact]
	public void SkipsEnabledCheck_DoesNotAskTheLogger()
	{
		// Arrange
		CapturingLogger logger = new(LogLevel.Error);

		// Act
		BehaviorLog.SkipsEnabledCheck(logger, 1);

		// Assert
		Assert.Equal(0, logger.IsEnabledCalls);
		Assert.Single(logger.Entries);
	}

	/// <summary>
	/// The event id, event name, level and exception of the attribute reach the logger.
	/// </summary>
	[Fact]
	public void OperationFailed_PassesTheEventIdTheLevelAndTheException()
	{
		// Arrange
		CapturingLogger logger = new();
		InvalidOperationException exception = new("boom");

		// Act
		BehaviorLog.OperationFailed(logger, "sync", exception);

		// Assert
		CapturedLog entry = logger.OnlyEntry;
		Assert.Equal(3, entry.EventId.Id);
		Assert.Equal(nameof(BehaviorLog.OperationFailed), entry.EventId.Name);
		Assert.Equal(LogLevel.Error, entry.Level);
		Assert.Same(exception, entry.Exception);
	}

	/// <summary>
	/// A <c>ref</c> and a <c>ref readonly</c> parameter are read when the method is called and stored by value: the message and the
	/// property hold the values of that moment.
	/// </summary>
	[Fact]
	public void RefValues_RenderAndStoreTheValuesAtTheTimeOfTheCall()
	{
		// Arrange
		CapturingLogger logger = new();
		int count = 5;
		string name = "disk";

		// Act
		BehaviorLog.RefValues(logger, ref count, ref name);

		// Assert
		CapturedLog entry = logger.OnlyEntry;
		Assert.Equal("Counter is 5 and disk.", entry.Message);
		Assert.Equal(5, entry.Property("Count"));
		Assert.Equal("disk", entry.Property("Name"));
	}

	/// <summary>
	/// An explicit event name replaces the method name in the event id.
	/// </summary>
	[Fact]
	public void OrderPlaced_UsesTheExplicitEventNameAndId()
	{
		// Arrange
		CapturingLogger logger = new();

		// Act
		BehaviorLog.OrderPlaced(logger, 7, 1234.5m, _date);

		// Assert
		Assert.Equal(new EventId(1, "OrderPlaced"), logger.OnlyEntry.EventId);
	}

	/// <summary>
	/// A method with no explicit id gets the same id the framework's generator derives from the method name, so converting a method keeps its id.
	/// </summary>
	[Fact]
	public void Greeting_DerivesTheSameEventIdAsTheFrameworkGenerator()
	{
		// Arrange
		CapturingLogger ours = new();
		CapturingLogger theirs = new();

		// Act
		BehaviorLog.Greeting(ours, "x");
		FrameworkTwinLog.Greeting(theirs, "x");

		// Assert
		Assert.Equal(theirs.OnlyEntry.EventId, ours.OnlyEntry.EventId);
		Assert.NotEqual(0, ours.OnlyEntry.EventId.Id);
	}

	/// <summary>
	/// The derived id is the same for a method without parameters.
	/// </summary>
	[Fact]
	public void Plain_DerivesTheSameEventIdAsTheFrameworkGenerator()
	{
		// Arrange
		CapturingLogger ours = new();
		CapturingLogger theirs = new();

		// Act
		BehaviorLog.Plain(ours);
		FrameworkTwinLog.Plain(theirs);

		// Assert
		Assert.Equal(theirs.OnlyEntry.EventId, ours.OnlyEntry.EventId);
	}

	#endregion
}
