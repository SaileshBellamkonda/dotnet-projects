// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// Tests of <see cref="DeviceExceptionSanitizer"/>: over a corpus of exceptions that carry hostile text in every place an exception can carry text, no text that a device or a peer could have supplied reaches the
/// diagnostic, the stand-in or a logger, and the classification of NetTiller failures survives.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceExceptionSanitizerTests
{
	private const string HOSTILE = "HOSTILE-DEVICE-TEXT-7f3a";

	/// <summary>An exception of the tests' assembly that derives from the NetTiller base: its message is not fixed text the sanitizer can vouch for.</summary>
	[SuppressMessage("Design", "CA1064:Exceptions should be public", Justification = "A test double.")]
	[SuppressMessage("Design", "CA1032:Implement standard exception constructors", Justification = "A test double.")]
	[SuppressMessage("Roslynator", "RCS1194:Implement exception constructors", Justification = "A test double.")]
	private sealed class ForeignNetTillerException(string message) : NetTillerException(message)
	{
	}

	/// <summary>An exception whose stack trace cannot be read.</summary>
	[SuppressMessage("Design", "CA1064:Exceptions should be public", Justification = "A test double.")]
	[SuppressMessage("Design", "CA1032:Implement standard exception constructors", Justification = "A test double.")]
	[SuppressMessage("Roslynator", "RCS1194:Implement exception constructors", Justification = "A test double.")]
	private sealed class UnreadableStackException(string message) : Exception(message)
	{
		public override string? StackTrace => throw new InvalidOperationException(HOSTILE);
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The helper only gives an exception the stack trace that a throw gives it.")]
	private static Exception Thrown(Exception exception)
	{
		try
		{
			throw exception;
		}
		catch (Exception caught)
		{
			return caught;
		}
	}

	private static List<Exception> HostileCorpus() =>
	[
		new InvalidOperationException(HOSTILE),
		new InvalidOperationException("outer", new IOException(HOSTILE)),
		new IOException(HOSTILE, new InvalidOperationException(HOSTILE)),
		new AggregateException(new IOException(HOSTILE), new TimeoutException(HOSTILE)),
		new AggregateException("aggregate " + HOSTILE, new AggregateException(new FormatException(HOSTILE))),
		new DeviceConnectionException("Connecting failed.", new IOException(HOSTILE)),
		new DeviceReadException("Reading failed.", new AggregateException(new InvalidOperationException(HOSTILE))),
		new ForeignNetTillerException(HOSTILE),
		new SocketException((int)SocketError.ConnectionReset),
		new TaskCanceledException(HOSTILE),
		new OperationCanceledException(HOSTILE),
		new ArgumentException(HOSTILE, HOSTILE),
		new KeyNotFoundException(HOSTILE),
		Thrown(new InvalidOperationException(HOSTILE, new IOException(HOSTILE))),
		new UnreadableStackException(HOSTILE),
	];

	private static Exception WithData(Exception exception)
	{
		exception.Data["peer"] = HOSTILE;
		return exception;
	}

	/// <summary>
	/// Verifies that the message of a fixed-text NetTiller failure is reported together with its classification.
	/// </summary>
	[Fact]
	public void Describe_ForANetTillerFailureOfThisAssembly_ReportsTheClassificationAndTheFixedMessage()
	{
		// Arrange
		DeviceConnectionException failure = new("Connecting to the device failed.");

		// Act
		DeviceFailureDiagnostic diagnostic = DeviceExceptionSanitizer.Describe(failure);

		// Assert
		Assert.Equal("DeviceConnectionException", diagnostic.ExceptionType);
		Assert.True(diagnostic.IsClassified);
		Assert.Equal(NetTillerFailureKind.ConnectFailed, diagnostic.FailureKind);
		Assert.True(diagnostic.IsRetriable);
		Assert.Equal(DeviceStateImpact.Unknown, diagnostic.StateImpact);
		Assert.Equal("Connecting to the device failed.", diagnostic.Message);
		Assert.False(diagnostic.IsCanceled);
		Assert.False(diagnostic.IsChainTruncated);
		Assert.Equal(["DeviceConnectionException"], diagnostic.ChainTypes);
	}

	/// <summary>
	/// Verifies that a failure that is not a NetTiller failure is reported by its type alone, with the fail-closed classification.
	/// </summary>
	[Fact]
	public void Describe_ForAnExceptionThatIsNotANetTillerFailure_ReportsTheTypeAndNoMessage()
	{
		// Arrange
		InvalidOperationException failure = new(HOSTILE);

		// Act
		DeviceFailureDiagnostic diagnostic = DeviceExceptionSanitizer.Describe(failure);

		// Assert
		Assert.Equal("InvalidOperationException", diagnostic.ExceptionType);
		Assert.False(diagnostic.IsClassified);
		Assert.Equal(NetTillerFailureKind.Unknown, diagnostic.FailureKind);
		Assert.False(diagnostic.IsRetriable);
		Assert.Equal(DeviceStateImpact.Unknown, diagnostic.StateImpact);
		Assert.Null(diagnostic.Message);
		Assert.DoesNotContain(HOSTILE, diagnostic.ToString(), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies, for every exception of the hostile corpus (with hostile text also in <see cref="Exception.Data"/>), that neither the diagnostic nor the stand-in nor a logger that prints the stand-in shows the text.
	/// </summary>
	[Fact]
	public void HostileCorpus_NeverLeaksIntoTheDiagnosticTheStandInOrALogger()
	{
		// Arrange
		List<Exception> corpus = [.. HostileCorpus().Select(WithData)];
		CapturingLogger logger = new();

		// Act
		foreach (Exception failure in corpus)
		{
			DeviceFailureDiagnostic diagnostic = DeviceExceptionSanitizer.Describe(failure);
			Exception forLog = DeviceExceptionSanitizer.ForLog(failure);
			logger.Log(LogLevel.Error, default, "Operation failed. " + diagnostic, forLog, static (state, _) => state);
			logger.Log(LogLevel.Error, default, "Operation failed.", forLog, static (state, _) => state);

			// Assert
			Assert.DoesNotContain(HOSTILE, diagnostic.ToString(), StringComparison.Ordinal);
			Assert.DoesNotContain(HOSTILE, string.Join('|', diagnostic.ChainTypes), StringComparison.Ordinal);
			Assert.DoesNotContain(HOSTILE, forLog.Message, StringComparison.Ordinal);
		}

		Assert.Equal(corpus.Count * 2, logger.Entries.Count);
		Assert.DoesNotContain(HOSTILE, logger.AllText, StringComparison.Ordinal);
		Assert.All(logger.Entries, static entry => Assert.DoesNotContain(HOSTILE, entry.Exception?.ToString() ?? string.Empty, StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that the fixed message of a NetTiller failure of this assembly is kept when the hostile text is only in its inner exception, which is dropped.
	/// </summary>
	[Fact]
	public void Describe_ForAFixedMessageWithAHostileInnerException_KeepsTheMessageAndDropsTheInner()
	{
		// Arrange
		DeviceConnectionException failure = new("Connecting to the device failed.", new IOException(HOSTILE));

		// Act
		DeviceFailureDiagnostic diagnostic = DeviceExceptionSanitizer.Describe(failure);
		Exception forLog = DeviceExceptionSanitizer.ForLog(failure);

		// Assert
		Assert.Equal("Connecting to the device failed.", diagnostic.Message);
		Assert.Equal(["DeviceConnectionException", "IOException"], diagnostic.ChainTypes);
		Assert.NotSame(failure, forLog);
		Assert.Null(forLog.InnerException);
		Assert.Contains("Connecting to the device failed.", forLog.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(HOSTILE, forLog.ToString(), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a NetTiller failure defined outside this assembly (a plugin, an application) is classified through its base type but its message is withheld.
	/// </summary>
	[Fact]
	public void Describe_ForAFailureTypeOfAnotherAssembly_WithholdsTheMessage()
	{
		// Arrange
		ForeignNetTillerException failure = new(HOSTILE);

		// Act
		DeviceFailureDiagnostic diagnostic = DeviceExceptionSanitizer.Describe(failure);

		// Assert
		Assert.True(diagnostic.IsClassified);
		Assert.Equal(NetTillerFailureKind.Unknown, diagnostic.FailureKind);
		Assert.Null(diagnostic.Message);
		Assert.Equal("ForeignNetTillerException", diagnostic.ExceptionType);
	}

	/// <summary>
	/// Verifies that the classification comes from the first NetTiller failure in an aggregate, wherever it is, and that a wrapper around it adds nothing.
	/// </summary>
	[Fact]
	public void Describe_ForAnAggregateHoldingANetTillerFailure_TakesTheClassificationFromIt()
	{
		// Arrange
		AggregateException failure = new(new IOException(HOSTILE), new DeviceBusyException("The device is busy."));

		// Act
		DeviceFailureDiagnostic diagnostic = DeviceExceptionSanitizer.Describe(failure);

		// Assert
		Assert.Equal("AggregateException", diagnostic.ExceptionType);
		Assert.Equal(NetTillerFailureKind.DeviceBusy, diagnostic.FailureKind);
		Assert.True(diagnostic.IsRetriable);
		Assert.Equal(DeviceStateImpact.None, diagnostic.StateImpact);
		Assert.Equal("The device is busy.", diagnostic.Message);
		Assert.Equal(["AggregateException", "IOException", "DeviceBusyException"], diagnostic.ChainTypes);
	}

	/// <summary>
	/// Verifies that the data an exception received after construction (the retained line count of a configuration failure) is part of the classification.
	/// </summary>
	[Fact]
	public void Describe_ForAConfigFailureThatRetainedLines_ReportsTheChangedImpact()
	{
		// Arrange
		DeviceConfigException failure = new("The device rejected a configuration line.");
		failure.RecordRetainedLineCount(3);

		// Act
		DeviceFailureDiagnostic diagnostic = DeviceExceptionSanitizer.Describe(failure);

		// Assert
		Assert.Equal(NetTillerFailureKind.ConfigRejected, diagnostic.FailureKind);
		Assert.Equal(DeviceStateImpact.Changed, diagnostic.StateImpact);
		Assert.False(diagnostic.IsRetriable);
	}

	/// <summary>
	/// Verifies that a socket failure is named by its error code, an enumeration, and not by its text.
	/// </summary>
	[Fact]
	public void Describe_ForASocketFailure_NamesTheErrorCode()
	{
		// Arrange
		SocketException failure = new((int)SocketError.ConnectionRefused);

		// Act
		DeviceFailureDiagnostic diagnostic = DeviceExceptionSanitizer.Describe(failure);

		// Assert
		Assert.Equal("SocketException(ConnectionRefused)", diagnostic.ExceptionType);
		Assert.Null(diagnostic.Message);
	}

	/// <summary>
	/// Verifies that a cancellation is flagged, is not a NetTiller failure, and shows no message.
	/// </summary>
	/// <param name="typeName">The cancellation type.</param>
	[Theory]
	[InlineData(nameof(OperationCanceledException))]
	[InlineData(nameof(TaskCanceledException))]
	public void Describe_ForACancellation_IsFlaggedAsCanceled(string typeName)
	{
		// Arrange
		OperationCanceledException failure = typeName == nameof(TaskCanceledException) ? new TaskCanceledException(HOSTILE) : new OperationCanceledException(HOSTILE);

		// Act
		DeviceFailureDiagnostic diagnostic = DeviceExceptionSanitizer.Describe(failure);

		// Assert
		Assert.True(diagnostic.IsCanceled);
		Assert.False(diagnostic.IsClassified);
		Assert.Null(diagnostic.Message);
		Assert.Contains("[canceled]", diagnostic.ToString(), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a chain far longer than the inspection limit is cut off, reported as truncated, lists only sixteen type names, and does not overflow the stack.
	/// </summary>
	[Fact]
	public void Describe_ForAVeryDeepChain_IsBoundedAndMarkedTruncated()
	{
		// Arrange
		Exception failure = new InvalidOperationException(HOSTILE);
		for (int depth = 0; depth < 5000; depth++)
		{
			failure = new InvalidOperationException(HOSTILE + depth, failure);
		}

		// Act
		DeviceFailureDiagnostic diagnostic = DeviceExceptionSanitizer.Describe(failure);
		Exception forLog = DeviceExceptionSanitizer.ForLog(failure);

		// Assert
		Assert.Equal(16, diagnostic.ChainTypes.Count);
		Assert.True(diagnostic.IsChainTruncated);
		Assert.EndsWith("> ...", diagnostic.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain(HOSTILE, forLog.ToString(), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a wide aggregate is bounded the same way.
	/// </summary>
	[Fact]
	public void Describe_ForAWideAggregate_IsBounded()
	{
		// Arrange
		AggregateException failure = new(Enumerable.Range(0, 1000).Select(static index => new IOException(HOSTILE + index)));

		// Act
		DeviceFailureDiagnostic diagnostic = DeviceExceptionSanitizer.Describe(failure);

		// Assert
		Assert.Equal(16, diagnostic.ChainTypes.Count);
		Assert.True(diagnostic.IsChainTruncated);
	}

	/// <summary>
	/// Verifies that the message of a NetTiller failure of this assembly is cut to one line of bounded length with no control characters, so it cannot forge a log line or flood a log entry.
	/// </summary>
	[Fact]
	public void Describe_ForAHugeMessageWithControlCharacters_ReturnsOneBoundedLine()
	{
		// Arrange
		string message = "first line\r\n[FORGED] second line\u001b[31m red\u0085\u2028end " + new string('x', 5000);
		DeviceConfigException failure = new(message);

		// Act
		DeviceFailureDiagnostic diagnostic = DeviceExceptionSanitizer.Describe(failure);

		// Assert
		Assert.NotNull(diagnostic.Message);
		Assert.True(diagnostic.Message.Length <= 256);
		Assert.EndsWith("...", diagnostic.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(diagnostic.Message, static c => char.IsControl(c) || c is '\u2028' or '\u2029');
		Assert.StartsWith("first line [FORGED] second line", diagnostic.Message, StringComparison.Ordinal);
		Assert.DoesNotContain('\n', diagnostic.ToString());
	}

	/// <summary>
	/// Verifies that a message that is blank after cleaning is reported as no message.
	/// </summary>
	[Fact]
	public void Describe_ForABlankMessage_ReportsNoMessage()
	{
		// Arrange
		DeviceBusyException failure = new(" \t\r\n ");

		// Act
		DeviceFailureDiagnostic diagnostic = DeviceExceptionSanitizer.Describe(failure);

		// Assert
		Assert.Null(diagnostic.Message);
	}

	/// <summary>
	/// Verifies that a chain made only of NetTiller failures of this assembly is returned as it is by <see cref="DeviceExceptionSanitizer.ForLog"/>, with its stack trace.
	/// </summary>
	[Fact]
	public void ForLog_ForAChainOfOwnFailures_ReturnsTheOriginal()
	{
		// Arrange
		Exception failure = Thrown(new DeviceConnectionException("Connecting failed.", new DeviceHostKeyException("The host key was rejected.")));

		// Act
		Exception forLog = DeviceExceptionSanitizer.ForLog(failure);

		// Assert
		Assert.Same(failure, forLog);
	}

	/// <summary>
	/// Verifies that the stand-in keeps the stack trace of the original, so a defect can still be located, and that it names the type.
	/// </summary>
	[Fact]
	public void ForLog_ForAnExceptionThatIsReplaced_KeepsTheStackTraceOfTheOriginal()
	{
		// Arrange
		Exception failure = Thrown(new IOException(HOSTILE));

		// Act
		Exception forLog = DeviceExceptionSanitizer.ForLog(failure);

		// Assert
		Assert.NotNull(failure.StackTrace);
		Assert.Equal(failure.StackTrace, forLog.StackTrace);
		Assert.Contains("IOException", forLog.Message, StringComparison.Ordinal);
		Assert.Contains(nameof(Thrown), forLog.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain(HOSTILE, forLog.ToString(), StringComparison.Ordinal);
		Assert.Empty(forLog.Data);
		Assert.Null(forLog.InnerException);
	}

	/// <summary>
	/// Verifies that an exception whose stack trace cannot be read does not make the sanitizer throw.
	/// </summary>
	[Fact]
	public void ForLog_ForAnExceptionWhoseStackTraceThrows_DoesNotThrow()
	{
		// Arrange
		UnreadableStackException failure = new(HOSTILE);

		// Act
		Exception forLog = DeviceExceptionSanitizer.ForLog(failure);

		// Assert
		Assert.Null(forLog.StackTrace);
		Assert.DoesNotContain(HOSTILE, forLog.ToString(), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the argument checks.
	/// </summary>
	[Fact]
	public void Describe_AndForLog_RejectANullException()
	{
		// Arrange, Act and Assert
		Assert.Throws<ArgumentNullException>(() => DeviceExceptionSanitizer.Describe(null!));
		Assert.Throws<ArgumentNullException>(() => DeviceExceptionSanitizer.ForLog(null!));
	}

	/// <summary>
	/// Verifies that the one-line form of a diagnostic names the type, the classification, the message and the chain.
	/// </summary>
	[Fact]
	public void ToString_OfADiagnostic_IsOneReadableLine()
	{
		// Arrange
		DeviceFailureDiagnostic diagnostic = DeviceExceptionSanitizer.Describe(new DeviceReadTimeoutException("The device did not answer in time.", new TimeoutException(HOSTILE)));

		// Act
		string text = diagnostic.ToString();

		// Assert
		Assert.Equal("DeviceReadTimeoutException [ReadTimeout, retriable=True, impact=Unknown]: The device did not answer in time.; chain: DeviceReadTimeoutException > TimeoutException", text);
	}
}
