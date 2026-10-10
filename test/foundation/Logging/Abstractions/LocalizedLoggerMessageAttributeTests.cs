// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Reflection;

namespace GoldBull.Logging;

/// <summary>
/// Unit tests for <see cref="LocalizedLoggerMessageAttribute"/>: constructors, defaults, properties and attribute usage.
/// </summary>
/// <remarks>
/// <para>
/// Test categories:
/// <list type="bullet">
///   <item>Defaults of the parameterless constructor</item>
///   <item>What each of the other four constructors sets</item>
///   <item>The named properties</item>
///   <item>Attribute usage, sealing and reflection round trip</item>
/// </list>
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class LocalizedLoggerMessageAttributeTests
{
	#region Defaults

	/// <summary>
	/// Verifies that the parameterless constructor leaves every property at its documented default.
	/// </summary>
	[Fact]
	public void Constructor_WithoutArguments_UsesTheDocumentedDefaults()
	{
		// Act
		LocalizedLoggerMessageAttribute attribute = new();

		// Assert
		Assert.Equal(-1, attribute.EventId);
		Assert.Null(attribute.EventName);
		Assert.Equal(LogLevel.None, attribute.Level);
		Assert.Equal(string.Empty, attribute.Message);
		Assert.False(attribute.SkipEnabledCheck);
		Assert.Null(attribute.ResourceKey);
	}

	#endregion

	#region Constructors

	/// <summary>
	/// Verifies that the (event id, level, message) constructor sets those three properties and nothing else.
	/// </summary>
	[Fact]
	public void Constructor_WithEventIdLevelAndMessage_SetsExactlyThoseProperties()
	{
		// Act
		LocalizedLoggerMessageAttribute attribute = new(1001, LogLevel.Warning, "Pump {Name} failed.");

		// Assert
		Assert.Equal(1001, attribute.EventId);
		Assert.Equal(LogLevel.Warning, attribute.Level);
		Assert.Equal("Pump {Name} failed.", attribute.Message);
		Assert.Null(attribute.EventName);
		Assert.False(attribute.SkipEnabledCheck);
		Assert.Null(attribute.ResourceKey);
	}

	/// <summary>
	/// Verifies that the (level, message) constructor leaves the event id at -1 so the generator derives it.
	/// </summary>
	[Fact]
	public void Constructor_WithLevelAndMessage_SetsThemAndLeavesTheEventIdDerived()
	{
		// Act
		LocalizedLoggerMessageAttribute attribute = new(LogLevel.Error, "Disk {Disk} is full.");

		// Assert
		Assert.Equal(-1, attribute.EventId);
		Assert.Equal(LogLevel.Error, attribute.Level);
		Assert.Equal("Disk {Disk} is full.", attribute.Message);
		Assert.Null(attribute.EventName);
		Assert.False(attribute.SkipEnabledCheck);
		Assert.Null(attribute.ResourceKey);
	}

	/// <summary>
	/// Verifies that the (level) constructor sets the level and leaves the message empty.
	/// </summary>
	[Fact]
	public void Constructor_WithLevelOnly_SetsTheLevelAndLeavesTheMessageEmpty()
	{
		// Act
		LocalizedLoggerMessageAttribute attribute = new(LogLevel.Critical);

		// Assert
		Assert.Equal(LogLevel.Critical, attribute.Level);
		Assert.Equal(string.Empty, attribute.Message);
		Assert.Equal(-1, attribute.EventId);
		Assert.Null(attribute.EventName);
		Assert.False(attribute.SkipEnabledCheck);
		Assert.Null(attribute.ResourceKey);
	}

	/// <summary>
	/// Verifies that the (message) constructor sets the message and leaves the level at <see cref="LogLevel.None"/>, because the
	/// level then comes from a <see cref="LogLevel"/> parameter of the method.
	/// </summary>
	[Fact]
	public void Constructor_WithMessageOnly_SetsTheMessageAndLeavesTheLevelNone()
	{
		// Act
		LocalizedLoggerMessageAttribute attribute = new("Dynamic level for {Value}.");

		// Assert
		Assert.Equal("Dynamic level for {Value}.", attribute.Message);
		Assert.Equal(LogLevel.None, attribute.Level);
		Assert.Equal(-1, attribute.EventId);
		Assert.Null(attribute.EventName);
		Assert.False(attribute.SkipEnabledCheck);
		Assert.Null(attribute.ResourceKey);
	}

	#endregion

	#region Named properties

	/// <summary>
	/// Verifies that every property can be set after construction, the way <c>[LocalizedLoggerMessage(EventId = 7, ...)]</c> does.
	/// </summary>
	[Fact]
	public void Properties_WhenSetByName_ReturnTheAssignedValues()
	{
		// Act
		LocalizedLoggerMessageAttribute attribute = new()
		{
			EventId = 7,
			EventName = "PumpFetchFailed",
			Level = LogLevel.Debug,
			Message = "Pump failed.",
			SkipEnabledCheck = true,
			ResourceKey = "EngineLog.PumpFetchFailed"
		};

		// Assert
		Assert.Equal(7, attribute.EventId);
		Assert.Equal("PumpFetchFailed", attribute.EventName);
		Assert.Equal(LogLevel.Debug, attribute.Level);
		Assert.Equal("Pump failed.", attribute.Message);
		Assert.True(attribute.SkipEnabledCheck);
		Assert.Equal("EngineLog.PumpFetchFailed", attribute.ResourceKey);
	}

	/// <summary>
	/// Verifies that a named property overrides the value a constructor argument set.
	/// </summary>
	[Fact]
	public void Properties_SetAfterAConstructor_OverrideTheConstructorArguments()
	{
		// Act
		LocalizedLoggerMessageAttribute attribute = new(1, LogLevel.Information, "First.")
		{
			EventId = 2,
			Level = LogLevel.Error,
			Message = "Second."
		};

		// Assert
		Assert.Equal(2, attribute.EventId);
		Assert.Equal(LogLevel.Error, attribute.Level);
		Assert.Equal("Second.", attribute.Message);
	}

	#endregion

	#region Attribute usage

	/// <summary>
	/// Verifies that the attribute can be placed on methods only.
	/// </summary>
	[Fact]
	public void AttributeUsage_ValidOn_IsMethodOnly()
	{
		// Act
		AttributeUsageAttribute? usage = typeof(LocalizedLoggerMessageAttribute).GetCustomAttribute<AttributeUsageAttribute>();

		// Assert
		Assert.NotNull(usage);
		Assert.Equal(AttributeTargets.Method, usage.ValidOn);
	}

	/// <summary>
	/// Verifies that the attribute cannot be repeated on one method.
	/// </summary>
	[Fact]
	public void AttributeUsage_AllowMultiple_IsFalse()
	{
		// Act
		AttributeUsageAttribute? usage = typeof(LocalizedLoggerMessageAttribute).GetCustomAttribute<AttributeUsageAttribute>();

		// Assert
		Assert.NotNull(usage);
		Assert.False(usage.AllowMultiple);
	}

	/// <summary>
	/// Verifies that the attribute is not inherited by overriding methods.
	/// </summary>
	[Fact]
	public void AttributeUsage_Inherited_IsFalse()
	{
		// Act
		AttributeUsageAttribute? usage = typeof(LocalizedLoggerMessageAttribute).GetCustomAttribute<AttributeUsageAttribute>();

		// Assert
		Assert.NotNull(usage);
		Assert.False(usage.Inherited);
	}

	/// <summary>
	/// Verifies that the attribute type is sealed.
	/// </summary>
	[Fact]
	public void Type_IsSealed()
	{
		// Act
		bool isSealed = typeof(LocalizedLoggerMessageAttribute).IsSealed;

		// Assert
		Assert.True(isSealed);
	}

	/// <summary>
	/// Verifies that the attribute is not marked <see cref="ConditionalAttribute"/>, which would strip it from the compiled
	/// method and hide it from reflection-based checks such as <see cref="LogEventRangeValidator"/>.
	/// </summary>
	[Fact]
	public void Type_IsNotConditional()
	{
		// Act
		IEnumerable<ConditionalAttribute> conditionals = typeof(LocalizedLoggerMessageAttribute).GetCustomAttributes<ConditionalAttribute>(inherit: true);

		// Assert
		Assert.Empty(conditionals);
	}

	/// <summary>
	/// Verifies that the attribute written on a method with named arguments is retrievable by reflection with every value.
	/// </summary>
	[Fact]
	public void GetCustomAttribute_OnAMethodWithNamedArguments_ReturnsEveryValue()
	{
		// Arrange
		MethodInfo method = typeof(AttributeSampleLog).GetMethod(nameof(AttributeSampleLog.Named))!;

		// Act
		LocalizedLoggerMessageAttribute? attribute = method.GetCustomAttribute<LocalizedLoggerMessageAttribute>();

		// Assert
		Assert.NotNull(attribute);
		Assert.Equal(42, attribute.EventId);
		Assert.Equal("NamedSample", attribute.EventName);
		Assert.Equal(LogLevel.Warning, attribute.Level);
		Assert.Equal("Named {Value}.", attribute.Message);
		Assert.True(attribute.SkipEnabledCheck);
		Assert.Equal("Samples.Named", attribute.ResourceKey);
	}

	/// <summary>
	/// Verifies that a method that sets only a level and a message reads back the defaults for the properties it did not write.
	/// </summary>
	[Fact]
	public void GetCustomAttribute_OnAMethodWithoutNamedArguments_ReturnsTheDefaults()
	{
		// Arrange
		MethodInfo method = typeof(AttributeSampleLog).GetMethod(nameof(AttributeSampleLog.Plain))!;

		// Act
		LocalizedLoggerMessageAttribute? attribute = method.GetCustomAttribute<LocalizedLoggerMessageAttribute>();

		// Assert
		Assert.NotNull(attribute);
		Assert.Equal(-1, attribute.EventId);
		Assert.Null(attribute.EventName);
		Assert.Equal(LogLevel.Information, attribute.Level);
		Assert.Equal("Plain sample.", attribute.Message);
		Assert.False(attribute.SkipEnabledCheck);
		Assert.Null(attribute.ResourceKey);
	}

	#endregion
}
