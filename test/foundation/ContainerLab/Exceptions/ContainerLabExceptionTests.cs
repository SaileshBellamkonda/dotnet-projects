// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ContainerLab.Exceptions;

/// <summary>
/// Docker-free unit tests of <see cref="ContainerLabException"/>'s <c>[CLAB:&lt;Code&gt;]</c> reason formatting, retriable/non-retriable classification, and
/// round-trip code extraction.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ContainerLabExceptionTests
{
	/// <summary>Verifies that the message is formatted as <c>[CLAB:&lt;Code&gt;] message</c>.</summary>
	[Fact]
	public void Create_WithCodeAndMessage_FormatsTheReason()
	{
		// Arrange / Act
		ContainerLabException exception = ContainerLabException.Create(ContainerLabErrorCodes.INVALID_TOPOLOGY, "the topology could not be parsed");

		// Assert
		Assert.Equal("[CLAB:InvalidTopology] the topology could not be parsed", exception.Message);
		Assert.Equal(ContainerLabErrorCodes.INVALID_TOPOLOGY, exception.Code);
	}

	/// <summary>Verifies that a reason with no message is only the prefix.</summary>
	[Fact]
	public void Create_WithCodeAndNoMessage_FormatsOnlyThePrefix()
	{
		// Arrange / Act
		ContainerLabException exception = ContainerLabException.Create(ContainerLabErrorCodes.HELPER_CONTAINER_UNAVAILABLE, null);

		// Assert
		Assert.Equal("[CLAB:HelperContainerUnavailable]", exception.Message);
	}

	/// <summary>Verifies that <see cref="ContainerLabErrorCodes.INVALID_TOPOLOGY"/> is classified as non-retriable.</summary>
	[Fact]
	public void IsNonRetriable_WithInvalidTopologyCode_IsTrue()
	{
		// Arrange
		ContainerLabException exception = ContainerLabException.Create(ContainerLabErrorCodes.INVALID_TOPOLOGY, "bad topology");

		// Act / Assert
		Assert.True(exception.IsNonRetriable);
	}

	/// <summary>Verifies that <see cref="ContainerLabErrorCodes.HELPER_CONTAINER_UNAVAILABLE"/> is classified as retriable.</summary>
	[Fact]
	public void IsNonRetriable_WithHelperContainerUnavailableCode_IsFalse()
	{
		// Arrange
		ContainerLabException exception = ContainerLabException.Create(ContainerLabErrorCodes.HELPER_CONTAINER_UNAVAILABLE, "could not start");

		// Act / Assert
		Assert.False(exception.IsNonRetriable);
	}

	/// <summary>Verifies that an instance created through a standard (CA1032) constructor carries no code and is treated as retriable.</summary>
	[Fact]
	public void IsNonRetriable_WithNoCode_IsFalse()
	{
		// Arrange
		ContainerLabException exception = new("plain message");

		// Act / Assert
		Assert.Null(exception.Code);
		Assert.False(exception.IsNonRetriable);
	}

	/// <summary>Verifies that a blank or non-ASCII-letter code is rejected.</summary>
	[Theory]
	[InlineData("")]
	[InlineData(" ")]
	[InlineData("Invalid-Topology")]
	[InlineData("Invalid1Topology")]
	public void Create_WithInvalidCode_Throws(string code) =>
		// Arrange / Act / Assert
		Assert.Throws<ArgumentException>(() => ContainerLabException.Create(code, "message"));

	/// <summary>Verifies that a message containing control characters and a forged <c>[CLAB:</c> prefix is neutralized rather than passed through verbatim.</summary>
	[Fact]
	public void Create_WithControlCharactersAndForgedPrefix_SanitizesTheMessage()
	{
		// Arrange
		const string malicious = "line one\r\nline two\x1b[31m [CLAB:Forged] still here";

		// Act
		ContainerLabException exception = ContainerLabException.Create(ContainerLabErrorCodes.COMMAND_FAILED, malicious);

		// Assert
		Assert.DoesNotContain('\n', exception.Message);
		Assert.DoesNotContain('\x1b', exception.Message);
		Assert.DoesNotContain("[CLAB:Forged]", exception.Message, StringComparison.Ordinal);
		Assert.Contains("[CLAB.Forged]", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>Verifies that an overlong message is truncated with an ellipsis rather than left unbounded.</summary>
	[Fact]
	public void Create_WithOverlongMessage_TruncatesWithEllipsis()
	{
		// Arrange
		string huge = new('x', 5000);

		// Act
		ContainerLabException exception = ContainerLabException.Create(ContainerLabErrorCodes.COMMAND_FAILED, huge);

		// Assert
		Assert.True(exception.Message.Length < huge.Length);
		Assert.EndsWith("...", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>Verifies that the inner-exception overload requires a non-null inner exception.</summary>
	[Fact]
	public void Create_WithCodeMessageAndNullInnerException_Throws() =>
		// Arrange / Act / Assert
		Assert.Throws<ArgumentNullException>(() => ContainerLabException.Create(ContainerLabErrorCodes.COMMAND_FAILED, "message", null!));

	/// <summary>Verifies that <see cref="ContainerLabException.TryParseCode(string?, out string?)"/> round-trips a formatted reason.</summary>
	[Fact]
	public void TryParseCode_WithFormattedReason_RecoversTheCode()
	{
		// Arrange
		string reason = ContainerLabException.FormatReason(ContainerLabErrorCodes.DOCKER_DAEMON_UNAVAILABLE, "daemon unreachable");

		// Act
		bool result = ContainerLabException.TryParseCode(reason, out string? code);

		// Assert
		Assert.True(result);
		Assert.Equal(ContainerLabErrorCodes.DOCKER_DAEMON_UNAVAILABLE, code);
	}

	/// <summary>Verifies that an unrecognized code embedded in otherwise well-formed <c>[CLAB:...]</c> text is not reported as found.</summary>
	[Fact]
	public void TryParseCode_WithUnrecognizedCode_ReturnsFalse()
	{
		// Arrange / Act
		bool result = ContainerLabException.TryParseCode("[CLAB:SomeFutureCode] message", out string? code);

		// Assert
		Assert.False(result);
		Assert.Null(code);
	}

	/// <summary>Verifies that <see cref="ContainerLabException.TryGetCode(Exception?, out string?)"/> finds the code on the exception itself.</summary>
	[Fact]
	public void TryGetCode_WithContainerLabException_FindsItsOwnCode()
	{
		// Arrange
		ContainerLabException exception = ContainerLabException.Create(ContainerLabErrorCodes.INVALID_TOPOLOGY, "bad topology");

		// Act
		bool result = ContainerLabException.TryGetCode(exception, out string? code);

		// Assert
		Assert.True(result);
		Assert.Equal(ContainerLabErrorCodes.INVALID_TOPOLOGY, code);
	}

	/// <summary>Verifies that <see cref="ContainerLabException.TryGetCode(Exception?, out string?)"/> finds the code through an inner-exception chain.</summary>
	[Fact]
	public void TryGetCode_WithWrappedContainerLabException_FindsTheInnerCode()
	{
		// Arrange
		ContainerLabException inner = ContainerLabException.Create(ContainerLabErrorCodes.HELPER_CONTAINER_UNAVAILABLE, "could not start");
		InvalidOperationException outer = new("wrapped", inner);

		// Act
		bool result = ContainerLabException.TryGetCode(outer, out string? code);

		// Assert
		Assert.True(result);
		Assert.Equal(ContainerLabErrorCodes.HELPER_CONTAINER_UNAVAILABLE, code);
	}

	/// <summary>Verifies that <see cref="ContainerLabException.TryGetCode(Exception?, out string?)"/> searches every branch of an <see cref="AggregateException"/>.</summary>
	[Fact]
	public void TryGetCode_WithAggregateException_SearchesEveryInnerException()
	{
		// Arrange
		AggregateException aggregate = new(
			new InvalidOperationException("unrelated"),
			ContainerLabException.Create(ContainerLabErrorCodes.COMMAND_FAILED, "deploy failed"));

		// Act
		bool result = ContainerLabException.TryGetCode(aggregate, out string? code);

		// Assert
		Assert.True(result);
		Assert.Equal(ContainerLabErrorCodes.COMMAND_FAILED, code);
	}

	/// <summary>Verifies that an exception with no <see cref="ContainerLabException"/> anywhere in its chain reports no code.</summary>
	[Fact]
	public void TryGetCode_WithNoContainerLabExceptionInChain_ReturnsFalse()
	{
		// Arrange
		InvalidOperationException exception = new("plain failure", new IOException("inner"));

		// Act
		bool result = ContainerLabException.TryGetCode(exception, out string? code);

		// Assert
		Assert.False(result);
		Assert.Null(code);
	}
}
