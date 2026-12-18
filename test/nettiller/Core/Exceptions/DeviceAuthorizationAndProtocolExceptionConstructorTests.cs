// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Exceptions;

/// <summary>
/// Tests of the constructors of <see cref="DeviceAuthorizationException"/> and <see cref="DeviceProtocolException"/>: the message and the cause are kept as given, the parameterless form falls back to the
/// message of the framework with no cause, and every form reports the classification of the table of the library.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceAuthorizationAndProtocolExceptionConstructorTests
{
	/// <summary>
	/// Verifies that the parameterless form of <see cref="DeviceAuthorizationException"/> carries the default message of the framework and no cause, and is classified as a denied request that left the device untouched.
	/// </summary>
	[Fact]
	public void Authorization_WithNoArguments_UsesTheDefaultMessageWithNoCause()
	{
		// Act
		DeviceAuthorizationException exception = new();

		// Assert
		Assert.Contains(typeof(DeviceAuthorizationException).FullName!, exception.Message, StringComparison.Ordinal);
		Assert.Null(exception.InnerException);
		AssertAuthorizationClassification(exception);
	}

	/// <summary>
	/// Verifies that the form of <see cref="DeviceAuthorizationException"/> with a message keeps the message and carries no cause.
	/// </summary>
	[Fact]
	public void Authorization_WithMessage_KeepsTheMessageWithNoCause()
	{
		// Act
		DeviceAuthorizationException exception = new("request is not permitted");

		// Assert
		Assert.Equal("request is not permitted", exception.Message);
		Assert.Null(exception.InnerException);
		AssertAuthorizationClassification(exception);
	}

	/// <summary>
	/// Verifies that the form of <see cref="DeviceAuthorizationException"/> that wraps a cause keeps both the message and the cause.
	/// </summary>
	[Fact]
	public void Authorization_WithMessageAndInnerException_KeepsBoth()
	{
		// Arrange
		InvalidOperationException inner = new("cause");

		// Act
		DeviceAuthorizationException exception = new("request is not permitted", inner);

		// Assert
		Assert.Equal("request is not permitted", exception.Message);
		Assert.Same(inner, exception.InnerException);
		AssertAuthorizationClassification(exception);
	}

	/// <summary>
	/// Verifies that the parameterless form of <see cref="DeviceProtocolException"/> carries the default message of the framework and no cause, and is classified as a protocol error of unknown impact.
	/// </summary>
	[Fact]
	public void Protocol_WithNoArguments_UsesTheDefaultMessageWithNoCause()
	{
		// Act
		DeviceProtocolException exception = new();

		// Assert
		Assert.Contains(typeof(DeviceProtocolException).FullName!, exception.Message, StringComparison.Ordinal);
		Assert.Null(exception.InnerException);
		AssertProtocolClassification(exception);
	}

	/// <summary>
	/// Verifies that the form of <see cref="DeviceProtocolException"/> with a message keeps the message and carries no cause.
	/// </summary>
	[Fact]
	public void Protocol_WithMessage_KeepsTheMessageWithNoCause()
	{
		// Act
		DeviceProtocolException exception = new("malformed frame");

		// Assert
		Assert.Equal("malformed frame", exception.Message);
		Assert.Null(exception.InnerException);
		AssertProtocolClassification(exception);
	}

	/// <summary>
	/// Verifies that the form of <see cref="DeviceProtocolException"/> that wraps a cause keeps both the message and the cause.
	/// </summary>
	[Fact]
	public void Protocol_WithMessageAndInnerException_KeepsBoth()
	{
		// Arrange
		InvalidOperationException inner = new("cause");

		// Act
		DeviceProtocolException exception = new("malformed frame", inner);

		// Assert
		Assert.Equal("malformed frame", exception.Message);
		Assert.Same(inner, exception.InnerException);
		AssertProtocolClassification(exception);
	}

	/// <summary>Asserts the classification of the table for a denied request.</summary>
	/// <param name="exception">The exception to check.</param>
	private static void AssertAuthorizationClassification(DeviceAuthorizationException exception)
	{
		Assert.Equal(NetTillerFailureKind.AuthorizationDenied, exception.FailureKind);
		Assert.False(exception.IsRetriable);
		Assert.Equal(DeviceStateImpact.None, exception.DeviceStateImpact);
	}

	/// <summary>Asserts the classification of the table for a protocol error.</summary>
	/// <param name="exception">The exception to check.</param>
	private static void AssertProtocolClassification(DeviceProtocolException exception)
	{
		Assert.Equal(NetTillerFailureKind.ProtocolError, exception.FailureKind);
		Assert.False(exception.IsRetriable);
		Assert.Equal(DeviceStateImpact.Unknown, exception.DeviceStateImpact);
	}
}
