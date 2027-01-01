// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;

using GoldBull.NetTiller.DTFx.Activities.Internal;

using GoldBull.Ssh.Models;

namespace GoldBull.NetTiller.DTFx.Activities;

/// <summary>
/// Tests of <see cref="ActivityLogExceptionSanitizer"/>: the stand-in that keeps text a device sent out of the
/// <see cref="Exception.ToString"/> that <see cref="NetTillerActivityLog.UnclassifiedFailure"/> logs.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ActivityLogExceptionSanitizerTests
{
	// What the results and failures of a step or an activity show in place of a secret.
	private const string REPLACEMENT = "***";

	private const string MARKER = "DEVICE-SENT-TEXT-4d21";

	/// <summary>Verifies that a plain exception with no SSH stack or socket exception anywhere in its chain is returned unchanged.</summary>
	[Fact]
	public void ForLog_WithAPlainException_ReturnsItUnchanged()
	{
		// Arrange
		InvalidOperationException exception = new("a plain failure, no device text");

		// Act
		Exception result = ActivityLogExceptionSanitizer.ForLog(exception);

		// Assert
		Assert.Same(exception, result);
	}

	/// <summary>Verifies that an exception that is itself SSH-shaped (a <see cref="SshException"/> of the SSH library, detected by its namespace) is replaced, and its marker text does not survive.</summary>
	[Fact]
	public void ForLog_WithAnSshException_KeepsNoMarkerText()
	{
		// Arrange
		SshException exception = new($"the device said: {MARKER}");

		// Act
		Exception result = ActivityLogExceptionSanitizer.ForLog(exception);

		// Assert
		Assert.NotSame(exception, result);
		Assert.DoesNotContain(MARKER, result.ToString(), StringComparison.Ordinal);
		Assert.Null(result.InnerException);
	}

	/// <summary>Verifies that an exception of an SSH library that a transport of an application's own uses is replaced too, detected by its namespace.</summary>
	[Fact]
	public void ForLog_WithAnExceptionOfAnotherSshLibrary_KeepsNoMarkerText()
	{
		// Arrange
		Exception exception = ForeignTransportFailure.Create("Renci.SshNet.Common.SshException", $"the device said: {MARKER}");

		// Act
		Exception result = ActivityLogExceptionSanitizer.ForLog(exception);

		// Assert
		Assert.NotSame(exception, result);
		Assert.DoesNotContain(MARKER, result.ToString(), StringComparison.Ordinal);
		Assert.Null(result.InnerException);
	}

	/// <summary>Verifies that a plain exception whose inner exception is a <see cref="SocketException"/> is replaced, and the marker text of both is withheld.</summary>
	[Fact]
	public void ForLog_WithASocketExceptionInnerException_KeepsNoMarkerText()
	{
		// Arrange
		Exception inner = new SocketException((int)SocketError.HostUnreachable);
		InvalidOperationException exception = new($"connect failed: {MARKER}", inner);

		// Act
		Exception result = ActivityLogExceptionSanitizer.ForLog(exception);

		// Assert
		Assert.NotSame(exception, result);
		Assert.DoesNotContain(MARKER, result.ToString(), StringComparison.Ordinal);
		Assert.Contains(nameof(InvalidOperationException), result.Message, StringComparison.Ordinal);
		Assert.Contains(nameof(SocketException), result.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an exception whose text (message, inner exceptions, or stack trace) holds a secret of the credential domain is replaced by a stand-in with the type and the scrubbed
	/// message of the exception itself, and that the secret survives nowhere in it.
	/// </summary>
	[Fact]
	public void ForLog_WithASecretInTheTextOfTheChain_ReplacesItWithAScrubbedStandIn()
	{
		// Arrange
		const string secret = "Sup3r-Secret-Passw0rd";
		SecretMasker scrubber = SecretMasker.ForCredentialDomain(new NetTillerOptions(), [new FixedSecretsContributor(secret)]);
		InvalidOperationException exception = new($"defect near {secret}", new FormatException($"inner {secret}"));

		// Act
		Exception result = ActivityLogExceptionSanitizer.ForLog(exception, scrubber);

		// Assert
		Assert.NotSame(exception, result);
		Assert.DoesNotContain(secret, result.ToString(), StringComparison.Ordinal);
		Assert.Contains(nameof(InvalidOperationException), result.Message, StringComparison.Ordinal);
		Assert.Contains("defect near " + REPLACEMENT, result.Message, StringComparison.Ordinal);
		Assert.Null(result.InnerException);
	}

	/// <summary>
	/// Verifies that a secret only in an inner exception also replaces the exception, because the whole chain is what the logger prints.
	/// </summary>
	[Fact]
	public void ForLog_WithASecretOnlyInAnInnerException_ReplacesTheException()
	{
		// Arrange
		const string secret = "Sup3r-Secret-Passw0rd";
		InvalidOperationException exception = new("defect", new FormatException($"inner {secret}"));

		// Act
		Exception result = ActivityLogExceptionSanitizer.ForLog(exception, SecretMasker.ForCredentialDomain(new NetTillerOptions(), [new FixedSecretsContributor(secret)]));

		// Assert
		Assert.NotSame(exception, result);
		Assert.DoesNotContain(secret, result.ToString(), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an exception without a secret, and a scrubber that holds none, leave the exception itself in place (its stack trace is worth keeping).
	/// </summary>
	[Fact]
	public void ForLog_WithAScrubberThatFindsNothing_ReturnsTheExceptionItself()
	{
		// Arrange
		InvalidOperationException exception = new("a plain failure");

		// Act and Assert
		Assert.Same(exception, ActivityLogExceptionSanitizer.ForLog(exception, SecretMasker.ForCredentialDomain(new NetTillerOptions(), [new FixedSecretsContributor("Sup3r-Secret-Passw0rd")])));
		Assert.Same(exception, ActivityLogExceptionSanitizer.ForLog(exception, SecretMasker.ForCredentialDomain(new NetTillerOptions())));
	}

	/// <summary>Verifies that an exception of a protocol package, whose type lies below the protocol namespace, is replaced by a stand-in without its text.</summary>
	[Fact]
	public void ForLog_WithAProtocolPackageException_KeepsNoMarkerText()
	{
		// Arrange
		Exception exception = new InvalidOperationException("the read failed", new Protocol.Acme.AcmeTransportException(MARKER));

		// Act
		Exception logged = ActivityLogExceptionSanitizer.ForLog(exception);

		// Assert
		Assert.NotSame(exception, logged);
		Assert.Null(logged.InnerException);
		Assert.Contains("AcmeTransportException", logged.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(MARKER, logged.ToString(), StringComparison.Ordinal);
	}

	/// <summary>Verifies that a stream failure, which a stream transport raises and may build from what the peer sent, is replaced by a stand-in without its text.</summary>
	[Fact]
	public void ForLog_WithAStreamFailure_KeepsNoMarkerText()
	{
		// Arrange
		Exception[] exceptions = [new IOException(MARKER), new EndOfStreamException(MARKER), new AggregateException(new IOException(MARKER))];

		// Act
		Exception[] logged = [.. exceptions.Select(static exception => ActivityLogExceptionSanitizer.ForLog(exception))];

		// Assert
		Assert.All(logged, static stand => Assert.DoesNotContain(MARKER, stand.ToString(), StringComparison.Ordinal));
	}

	/// <summary>Verifies that ordinary defects, the file system failures that derive from <see cref="IOException"/> included, are logged whole.</summary>
	[Fact]
	public void ForLog_WithAnOrdinaryDefect_ReturnsItUnchanged()
	{
		// Arrange
		Exception[] defects = [new ArgumentException("a defect"), new FileNotFoundException("an assembly is missing"), new DirectoryNotFoundException("no directory"), new FileLoadException("not loaded"), new PathTooLongException("too long")];

		// Act & Assert
		Assert.All(defects, static defect => Assert.Same(defect, ActivityLogExceptionSanitizer.ForLog(defect)));
	}

	/// <summary>Verifies that a <see langword="null"/> exception is rejected.</summary>
	[Fact]
	public void ForLog_WithNull_Throws()
	{
		// Arrange & Act
		ArgumentNullException ex = Assert.Throws<ArgumentNullException>(() => ActivityLogExceptionSanitizer.ForLog(null!));

		// Assert
		Assert.Equal("exception", ex.ParamName);
	}
}
