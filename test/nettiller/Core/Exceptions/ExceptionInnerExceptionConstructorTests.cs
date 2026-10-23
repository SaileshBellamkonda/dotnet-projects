// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Exceptions;

/// <summary>
/// Tests of the constructor that wraps an underlying exception, on the exceptions that a transport or a session raises around a failure of another library: the message and the cause are kept, the data properties start
/// empty, and the classification is the one of the table of the library.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ExceptionInnerExceptionConstructorTests
{
	/// <summary>
	/// Verifies that a rejected configuration that wraps a cause keeps both, carries no line data, and reports that the state of the device is not known because no retained line count was established.
	/// </summary>
	[Fact]
	public void DeviceConfigException_WithMessageAndInnerException_KeepsBothAndCarriesNoLineData()
	{
		// Arrange
		InvalidOperationException inner = new("cause");

		// Act
		DeviceConfigException exception = new("configuration was rejected", inner);

		// Assert
		Assert.Equal("configuration was rejected", exception.Message);
		Assert.Same(inner, exception.InnerException);
		Assert.Null(exception.Command);
		Assert.Null(exception.MatchedError);
		Assert.Null(exception.Output);
		Assert.Null(exception.LineIndex);
		Assert.Null(exception.RetainedLineCount);
		Assert.Equal(NetTillerFailureKind.ConfigRejected, exception.FailureKind);
		Assert.False(exception.IsRetriable);
		Assert.Equal(DeviceStateImpact.Unknown, exception.DeviceStateImpact);
	}

	/// <summary>
	/// Verifies that a connect timeout that wraps a cause keeps both, is a connection failure, and is transient.
	/// </summary>
	[Fact]
	public void DeviceConnectTimeoutException_WithMessageAndInnerException_KeepsBothAndIsRetriable()
	{
		// Arrange
		TimeoutException inner = new("cause");

		// Act
		DeviceConnectTimeoutException exception = new("connect timed out", inner);

		// Assert
		Assert.Equal("connect timed out", exception.Message);
		Assert.Same(inner, exception.InnerException);
		Assert.IsAssignableFrom<DeviceConnectionException>(exception);
		Assert.Equal(NetTillerFailureKind.ConnectTimeout, exception.FailureKind);
		Assert.True(exception.IsRetriable);
		Assert.Equal(DeviceStateImpact.None, exception.DeviceStateImpact);
	}

	/// <summary>
	/// Verifies that a refused host key that wraps a cause keeps both, describes no key until one is set, and is not retriable.
	/// </summary>
	[Fact]
	public void DeviceHostKeyException_WithMessageAndInnerException_KeepsBothAndDescribesNoKey()
	{
		// Arrange
		InvalidOperationException inner = new("cause");

		// Act
		DeviceHostKeyException exception = new("host key was refused", inner);
		DeviceHostKeyException described = new("host key was refused", inner) { HostKeyName = "ssh-ed25519", PresentedFingerprintSha256 = "abc123" };

		// Assert
		Assert.Equal("host key was refused", exception.Message);
		Assert.Same(inner, exception.InnerException);
		Assert.IsAssignableFrom<DeviceConnectionException>(exception);
		Assert.Null(exception.HostKeyName);
		Assert.Null(exception.PresentedFingerprintSha256);
		Assert.Equal("ssh-ed25519", described.HostKeyName);
		Assert.Equal("abc123", described.PresentedFingerprintSha256);
		Assert.Equal(NetTillerFailureKind.HostKeyRejected, exception.FailureKind);
		Assert.False(exception.IsRetriable);
		Assert.Equal(DeviceStateImpact.None, exception.DeviceStateImpact);
	}

	/// <summary>
	/// Verifies that a missing prompt that wraps a cause keeps both and is transient, and that it is a failure of NetTiller but not of the connection.
	/// </summary>
	[Fact]
	public void DevicePromptNotFoundException_WithMessageAndInnerException_KeepsBothAndIsRetriable()
	{
		// Arrange
		InvalidOperationException inner = new("cause");

		// Act
		DevicePromptNotFoundException exception = new("no prompt", inner);

		// Assert
		Assert.Equal("no prompt", exception.Message);
		Assert.Same(inner, exception.InnerException);
		Assert.IsNotAssignableFrom<DeviceConnectionException>(exception);
		Assert.Equal(NetTillerFailureKind.PromptNotFound, exception.FailureKind);
		Assert.True(exception.IsRetriable);
		Assert.Equal(DeviceStateImpact.None, exception.DeviceStateImpact);
	}
}
