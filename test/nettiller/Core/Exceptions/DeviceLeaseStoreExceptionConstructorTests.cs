// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Exceptions;

/// <summary>
/// Tests of the constructors of <see cref="DeviceLeaseStoreException"/>: the message and the cause are kept as given, the parameterless form falls back to the message of the framework with no cause, and
/// every form reports the classification of the table of the library (a retriable failure of the lease store that left the device untouched).
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceLeaseStoreExceptionConstructorTests
{
	/// <summary>
	/// Verifies that the parameterless form carries the default message of the framework (which names the type) and no cause, and is classified as a retriable failure of the lease store that did not touch the device.
	/// </summary>
	[Fact]
	public void Constructor_WithNoArguments_UsesTheDefaultMessageWithNoCauseAndIsRetriable()
	{
		// Act
		DeviceLeaseStoreException exception = new();

		// Assert
		Assert.Contains(typeof(DeviceLeaseStoreException).FullName!, exception.Message, StringComparison.Ordinal);
		Assert.Null(exception.InnerException);
		Assert.Equal(NetTillerFailureKind.LeaseStoreUnavailable, exception.FailureKind);
		Assert.True(exception.IsRetriable);
		Assert.Equal(DeviceStateImpact.None, exception.DeviceStateImpact);
	}

	/// <summary>
	/// Verifies that the form with a message keeps the message, carries no cause, and is classified as a retriable failure of the lease store that did not touch the device.
	/// </summary>
	[Fact]
	public void Constructor_WithMessage_KeepsTheMessageWithNoCauseAndIsRetriable()
	{
		// Act
		DeviceLeaseStoreException exception = new("lease store is unavailable");

		// Assert
		Assert.Equal("lease store is unavailable", exception.Message);
		Assert.Null(exception.InnerException);
		Assert.Equal(NetTillerFailureKind.LeaseStoreUnavailable, exception.FailureKind);
		Assert.True(exception.IsRetriable);
		Assert.Equal(DeviceStateImpact.None, exception.DeviceStateImpact);
	}

	/// <summary>
	/// Verifies that the form that wraps a cause keeps both the message and the cause, and is classified as a retriable failure of the lease store that did not touch the device.
	/// </summary>
	[Fact]
	public void Constructor_WithMessageAndInnerException_KeepsBothAndIsRetriable()
	{
		// Arrange
		InvalidOperationException inner = new("cause");

		// Act
		DeviceLeaseStoreException exception = new("lease store is unavailable", inner);

		// Assert
		Assert.Equal("lease store is unavailable", exception.Message);
		Assert.Same(inner, exception.InnerException);
		Assert.Equal(NetTillerFailureKind.LeaseStoreUnavailable, exception.FailureKind);
		Assert.True(exception.IsRetriable);
		Assert.Equal(DeviceStateImpact.None, exception.DeviceStateImpact);
	}
}
