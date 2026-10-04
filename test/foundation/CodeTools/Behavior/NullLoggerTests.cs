// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.CodeTools.Behavior;

/// <summary>
/// Tests that generated log methods accept a <see langword="null"/> logger and then do nothing.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NullLoggerTests
{
	/// <summary>
	/// A static method with a nullable logger parameter ignores a null logger.
	/// </summary>
	[Fact]
	public void Plain_WithANullLogger_DoesNothing()
	{
		// Act
		Exception? thrown = Record.Exception(() => BehaviorLog.Plain(null));

		// Assert
		Assert.Null(thrown);
	}

	/// <summary>
	/// An extension method called on a null receiver ignores it.
	/// </summary>
	[Fact]
	public void Greeting_OnANullReceiver_DoesNothing()
	{
		// Arrange
		ILogger? logger = null;

		// Act
		Exception? thrown = Record.Exception(() => logger.Greeting("x"));

		// Assert
		Assert.Null(thrown);
	}

	/// <summary>
	/// An instance method whose logger field is null ignores it.
	/// </summary>
	[Fact]
	public void FieldLogger_WithANullField_DoesNothing()
	{
		// Act
		Exception? thrown = Record.Exception(() => new FieldLogger(null).Write(1));

		// Assert
		Assert.Null(thrown);
	}

	/// <summary>
	/// An instance method whose primary-constructor logger is null ignores it.
	/// </summary>
	[Fact]
	public void PrimaryConstructorLogger_WithANullParameter_DoesNothing()
	{
		// Act
		Exception? thrown = Record.Exception(() => new PrimaryConstructorLogger(null).Write(1));

		// Assert
		Assert.Null(thrown);
	}

	/// <summary>
	/// A null logger never reaches the arguments: <c>LogException</c> from <c>Logging.Abstractions</c> ignores it too.
	/// </summary>
	[Fact]
	public void LogException_WithANullLogger_DoesNothing()
	{
		// Arrange
		ILogger? logger = null;

		// Act
		Exception? thrown = Record.Exception(() => logger.LogException("message", new InvalidOperationException()));

		// Assert
		Assert.Null(thrown);
	}
}
