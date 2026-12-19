// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.DTFx.Activities.Internal;

namespace GoldBull.NetTiller.DTFx.Activities;

/// <summary>
/// Tests of <see cref="NetTillerFailureMapper"/> with a classifier of failures (<see cref="IFailureClassifier"/>): the chain tells the mapper what a foreign exception is, and the exceptions that the mapper knows keep
/// their mapping.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerFailureMapperClassifierTests
{
	/// <summary>
	/// Gets the exceptions that the mapper maps by type, with the code it maps them to.
	/// </summary>
	public static TheoryData<Exception, string> KnownExceptions =>
		new()
		{
			{ new DeviceAuthenticationException("x"), DeviceErrorCodes.AUTH_FAILED },
			{ new DeviceBusyException("x"), DeviceErrorCodes.DEVICE_BUSY },
			{ new DeviceReadTimeoutException("x"), DeviceErrorCodes.TIMEOUT },
			{ new DeviceConfigException("x"), DeviceErrorCodes.CONFIG_REJECTED },
			{ new TimeoutException("x"), DeviceErrorCodes.TIMEOUT },
			{ new OperationCanceledException("x"), DeviceErrorCodes.TIMEOUT },
		};

	/// <summary>
	/// Verifies that a foreign exception that a classifier knows gets the code of the category the classifier reports, for every category of the library.
	/// </summary>
	/// <param name="kind">The category.</param>
	/// <param name="code">The code of the contract that the category maps to.</param>
	[Theory]
	[InlineData(NetTillerFailureKind.Unknown, DeviceErrorCodes.UNKNOWN)]
	[InlineData(NetTillerFailureKind.ConnectFailed, DeviceErrorCodes.CONNECT_FAILED)]
	[InlineData(NetTillerFailureKind.ConnectTimeout, DeviceErrorCodes.TIMEOUT)]
	[InlineData(NetTillerFailureKind.AuthenticationFailed, DeviceErrorCodes.AUTH_FAILED)]
	[InlineData(NetTillerFailureKind.HostKeyRejected, DeviceErrorCodes.HOST_KEY_REJECTED)]
	[InlineData(NetTillerFailureKind.ReadFailed, DeviceErrorCodes.READ_FAILED)]
	[InlineData(NetTillerFailureKind.ReadTimeout, DeviceErrorCodes.TIMEOUT)]
	[InlineData(NetTillerFailureKind.OutputLimitExceeded, DeviceErrorCodes.OUTPUT_LIMIT_EXCEEDED)]
	[InlineData(NetTillerFailureKind.PromptNotFound, DeviceErrorCodes.PROMPT_NOT_FOUND)]
	[InlineData(NetTillerFailureKind.ModeChangeFailed, DeviceErrorCodes.CONFIG_REJECTED)]
	[InlineData(NetTillerFailureKind.ConfigRejected, DeviceErrorCodes.CONFIG_REJECTED)]
	[InlineData(NetTillerFailureKind.CommitOutcomeUnknown, DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN)]
	[InlineData(NetTillerFailureKind.DeviceBusy, DeviceErrorCodes.DEVICE_BUSY)]
	[InlineData(NetTillerFailureKind.Unsupported, DeviceErrorCodes.UNSUPPORTED)]
	[InlineData(NetTillerFailureKind.FileTransferFailed, DeviceErrorCodes.TRANSFER_FAILED)]
	[InlineData(NetTillerFailureKind.LeaseStoreUnavailable, DeviceErrorCodes.LEASE_STORE_UNAVAILABLE)]
	[InlineData(NetTillerFailureKind.LockoutGuard, DeviceErrorCodes.AUTH_FAILED)]
	[InlineData(NetTillerFailureKind.AuthorizationDenied, DeviceErrorCodes.AUTHORIZATION_DENIED)]
	[InlineData(NetTillerFailureKind.ProtocolError, DeviceErrorCodes.PROTOCOL_ERROR)]
	public void CodeFor_WithAClassifierThatKnowsAForeignException_MapsTheCategoryToItsCode(NetTillerFailureKind kind, string code)
	{
		// Arrange
		FixedClassifier classifier = new(new FailureClassification(kind, IsRetriable: true, DeviceStateImpact.None));

		// Act
		string mapped = NetTillerFailureMapper.CodeFor(new VendorException(), classifier);

		// Assert
		Assert.Equal(code, mapped);
	}

	/// <summary>
	/// Verifies that every category of the library has a code in the test above, so a category that the library adds fails here until the mapper maps it.
	/// </summary>
	[Fact]
	public void CodeFor_MapsEveryCategoryOfTheLibraryToAKnownCode()
	{
		foreach (NetTillerFailureKind kind in Enum.GetValues<NetTillerFailureKind>())
		{
			// Arrange
			FixedClassifier classifier = new(new FailureClassification(kind, IsRetriable: false, DeviceStateImpact.Unknown));

			// Act
			string code = NetTillerFailureMapper.CodeFor(new VendorException(), classifier);

			// Assert
			Assert.True(DeviceErrorCodes.IsKnown(code), $"The category {kind} maps to '{code}', which is not a code of the contract.");
			Assert.True(kind == NetTillerFailureKind.Unknown || code != DeviceErrorCodes.UNKNOWN, $"The category {kind} maps to the unknown code.");
		}
	}

	/// <summary>
	/// Verifies that without a classifier, with a classifier that defers and with one that throws, a foreign exception stays unknown.
	/// </summary>
	[Fact]
	public void CodeFor_WhenNoClassifierKnowsTheException_LeavesItUnknown()
	{
		// Arrange
		VendorException vendor = new();

		// Act
		string none = NetTillerFailureMapper.CodeFor(vendor);
		string defers = NetTillerFailureMapper.CodeFor(vendor, new FixedClassifier(null));
		string throws = NetTillerFailureMapper.CodeFor(vendor, new ThrowingClassifier());

		// Assert
		Assert.Equal(DeviceErrorCodes.UNKNOWN, none);
		Assert.Equal(DeviceErrorCodes.UNKNOWN, defers);
		Assert.Equal(DeviceErrorCodes.UNKNOWN, throws);
	}

	/// <summary>
	/// Verifies that a classifier that claims everything does not change the code of an exception that the mapper knows: the library classifies its own exceptions, and a cancellation or a timeout stays a timeout.
	/// </summary>
	/// <param name="exception">The exception.</param>
	/// <param name="code">The code the mapper gives it.</param>
	[Theory]
	[MemberData(nameof(KnownExceptions))]
	public void CodeFor_WithAClassifierThatClaimsEverything_LeavesAKnownExceptionAlone(Exception exception, string code)
	{
		// Arrange
		FixedClassifier claimsEverything = new(new FailureClassification(NetTillerFailureKind.HostKeyRejected, IsRetriable: false, DeviceStateImpact.Changed));

		// Act
		string mapped = NetTillerFailureMapper.CodeFor(exception, claimsEverything);

		// Assert
		Assert.Equal(code, mapped);
		Assert.Equal(0, claimsEverything.Calls);
	}

	/// <summary>
	/// Verifies that the failure data of a foreign exception that a classifier knows is the classification: the category of the contract, the retry flag and the impact on the device.
	/// </summary>
	[Fact]
	public void DataFor_WithAClassifierThatKnowsAForeignException_ReadsTheClassification()
	{
		// Arrange
		FixedClassifier classifier = new(new FailureClassification(NetTillerFailureKind.ConnectFailed, IsRetriable: true, DeviceStateImpact.None));
		VendorException vendor = new();

		// Act
		NetTillerFailureMapper.FailureData data = NetTillerFailureMapper.DataFor(vendor, DeviceErrorCodes.UNKNOWN, classifier);

		// Assert
		Assert.Equal(new NetTillerFailureMapper.FailureData(DeviceFailureKind.ConnectFailed, IsRetriable: true, DeviceStateImpact.None), data);
	}

	/// <summary>
	/// Verifies that without a classification the data of a foreign exception is what it always was: unknown, the retry class of the code, and an unknown impact.
	/// </summary>
	[Fact]
	public void DataFor_WhenNoClassifierKnowsTheException_KeepsTheTableOfTheMapper()
	{
		// Arrange
		VendorException vendor = new();

		// Act
		NetTillerFailureMapper.FailureData none = NetTillerFailureMapper.DataFor(vendor, DeviceErrorCodes.UNKNOWN);
		NetTillerFailureMapper.FailureData defers = NetTillerFailureMapper.DataFor(vendor, DeviceErrorCodes.UNKNOWN, new FixedClassifier(null));
		NetTillerFailureMapper.FailureData throws = NetTillerFailureMapper.DataFor(vendor, DeviceErrorCodes.UNKNOWN, new ThrowingClassifier());

		// Assert
		NetTillerFailureMapper.FailureData expected = new(DeviceFailureKind.Unknown, IsRetriable: true, DeviceStateImpact.Unknown);
		Assert.Equal(expected, none);
		Assert.Equal(expected, defers);
		Assert.Equal(expected, throws);
	}

	/// <summary>
	/// Verifies that a classifier that claims everything leaves the data of every exception of the library, and of a request that was refused, as the table of the library gives it.
	/// </summary>
	/// <param name="exception">The exception.</param>
	[Theory]
	[MemberData(nameof(NetTillerFailureDataTests.LibraryExceptions), MemberType = typeof(NetTillerFailureDataTests))]
	public void DataFor_WithAClassifierThatClaimsEverything_LeavesTheExceptionsOfTheLibraryAlone(NetTillerException exception)
	{
		// Arrange
		FixedClassifier claimsEverything = new(new FailureClassification(NetTillerFailureKind.ConnectFailed, IsRetriable: true, DeviceStateImpact.Changed));
		string code = NetTillerFailureMapper.CodeFor(exception);

		// Act
		NetTillerFailureMapper.FailureData without = NetTillerFailureMapper.DataFor(exception, code);
		NetTillerFailureMapper.FailureData with = NetTillerFailureMapper.DataFor(exception, code, claimsEverything);

		// Assert
		Assert.Equal(without, with);
		Assert.Equal(0, claimsEverything.Calls);
	}

	private sealed class VendorException : Exception
	{
		public VendorException()
		{
		}

		public VendorException(string message)
			: base(message)
		{
		}

		public VendorException(string message, Exception innerException)
			: base(message, innerException)
		{
		}
	}

	private sealed class FixedClassifier(FailureClassification? answer) : IFailureClassifier
	{
		public int Calls { get; private set; }

		public FailureClassification? Classify(Exception exception)
		{
			Calls++;
			return answer;
		}
	}

	private sealed class ThrowingClassifier : IFailureClassifier
	{
		public FailureClassification? Classify(Exception exception) => throw new InvalidOperationException("broken classifier");
	}
}
