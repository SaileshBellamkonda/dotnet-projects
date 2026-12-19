// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the values of the experimental operation runner

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// Tests of the cardinality rules: every function that produces a tag value returns a member of a bounded set or a fixed fallback, whatever it is given.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class NetTillerTagValuesTests
{
	private static readonly Regex _deviceTypeShape = DeviceTypeShapePattern();

	[GeneratedRegex(@"^[a-z0-9_-]{1,32}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
	private static partial Regex DeviceTypeShapePattern();

	/// <summary>
	/// Verifies how device types of every shape are bounded.
	/// </summary>
	/// <param name="input">The device type as given.</param>
	/// <param name="expected">The tag value.</param>
	[Theory]
	[InlineData(null, "unknown")]
	[InlineData("", "unknown")]
	[InlineData("   ", "unknown")]
	[InlineData("cisco_ios", "cisco_ios")]
	[InlineData("cisco_xe", "cisco_xe")]
	[InlineData("nokia-srl", "nokia-srl")]
	[InlineData("Cisco_IOS", "cisco_ios")]
	[InlineData("LINUX", "linux")]
	[InlineData("sw01.example.com", "other")]
	[InlineData("10.0.0.1", "other")]
	[InlineData("two words", "other")]
	[InlineData(" padded", "other")]
	[InlineData("line\nbreak", "other")]
	[InlineData("tab\there", "other")]
	[InlineData("pass:w0rd", "other")]
	[InlineData("\u00fcn\u00ef", "other")]
	[InlineData("abcdefghijklmnopqrstuvwxyz012345", "abcdefghijklmnopqrstuvwxyz012345")]
	[InlineData("abcdefghijklmnopqrstuvwxyz0123456", "other")]
	public void DeviceType_IsBoundedByShapeAndLength(string? input, string expected)
	{
		// Arrange and Act
		string tag = NetTillerTagValues.DeviceType(input);

		// Assert
		Assert.Equal(expected, tag);
	}

	/// <summary>
	/// Verifies that the device type of a value that is already bounded is returned without a copy.
	/// </summary>
	[Fact]
	public void DeviceType_WhenTheValueIsAlreadyBounded_ReturnsTheSameInstance()
	{
		// Arrange
		string deviceType = new("cisco_ios".AsSpan());

		// Act
		string tag = NetTillerTagValues.DeviceType(deviceType);

		// Assert
		Assert.Same(deviceType, tag);
	}

	/// <summary>
	/// Verifies, over a seeded corpus of random strings (the seed is part of the failure message), that a device type tag is always <c>unknown</c>, <c>other</c> or a short token of the allowed alphabet, so no input can
	/// become an unbounded series.
	/// </summary>
	[Fact]
	[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "A seeded generator makes the corpus reproducible; nothing here is security sensitive.")]
	public void DeviceType_ForRandomInput_IsAlwaysAShortTokenOrAFallback()
	{
		// Arrange
		const int Seed = 20261016;
		Random random = new(Seed);
		const string Alphabet = "abcXYZ019_-. \t\n:/@\u00e9\u4e2d";

		// Act and Assert
		for (int run = 0; run < 5000; run++)
		{
			int length = random.Next(0, 48);
			string input = string.Create(length, random, static (span, rng) =>
			{
				for (int index = 0; index < span.Length; index++)
				{
					span[index] = Alphabet[rng.Next(Alphabet.Length)];
				}
			});

			string tag = NetTillerTagValues.DeviceType(input);

			bool bounded = tag is "unknown" or "other" || _deviceTypeShape.IsMatch(tag);
			Assert.True(bounded, $"seed {Seed}, run {run}: '{tag}' is not a bounded device type tag.");
		}
	}

	/// <summary>
	/// Verifies that an outcome that is not in the closed set falls back to <c>error</c> and a member passes unchanged.
	/// </summary>
	/// <param name="input">The outcome as given.</param>
	/// <param name="expected">The tag value.</param>
	[Theory]
	[InlineData("success", "success")]
	[InlineData("connect_timeout", "connect_timeout")]
	[InlineData("nettiller", "nettiller")]
	[InlineData(null, "error")]
	[InlineData("", "error")]
	[InlineData("SUCCESS", "error")]
	[InlineData("timeout", "error")]
	[InlineData("sw01.example.com", "error")]
	public void Outcome_IsAMemberOfTheClosedSetOrTheFallback(string? input, string expected) =>
		Assert.Equal(expected, NetTillerTagValues.Outcome(input));

	/// <summary>
	/// Verifies the mapping of every exception type to its outcome, which the dashboards of the instruments have always relied on.
	/// </summary>
	/// <param name="typeName">The simple name of the exception type.</param>
	/// <param name="expected">The outcome.</param>
	[Theory]
	[InlineData(nameof(DeviceAuthenticationException), "auth")]
	[InlineData(nameof(DeviceHostKeyException), "host_key")]
	[InlineData(nameof(DeviceConnectTimeoutException), "connect_timeout")]
	[InlineData(nameof(DeviceConnectionException), "connect")]
	[InlineData(nameof(DeviceBusyException), "busy")]
	[InlineData(nameof(DeviceReadTimeoutException), "read_timeout")]
	[InlineData(nameof(DevicePromptNotFoundException), "prompt")]
	[InlineData(nameof(DeviceConfigException), "config")]
	[InlineData(nameof(DeviceCommitOutcomeUnknownException), "commit_unknown")]
	[InlineData(nameof(DeviceModeException), "mode")]
	[InlineData(nameof(DeviceUnsupportedException), "unsupported")]
	[InlineData(nameof(DeviceFileTransferException), "transfer")]
	[InlineData(nameof(DeviceReadException), "nettiller")]
	[InlineData(nameof(DeviceOutputLimitExceededException), "nettiller")]
	[InlineData(nameof(NetTillerException), "nettiller")]
	[InlineData(nameof(InvalidOperationException), "error")]
	[InlineData(nameof(OperationCanceledException), "canceled")]
	[InlineData(nameof(TaskCanceledException), "canceled")]
	public void OutcomeOf_MapsEveryExceptionTypeToItsKeptOutcome(string typeName, string expected)
	{
		// Arrange
		Exception exception = typeName switch
		{
			nameof(DeviceAuthenticationException) => new DeviceAuthenticationException("auth"),
			nameof(DeviceHostKeyException) => new DeviceHostKeyException("host key"),
			nameof(DeviceConnectTimeoutException) => new DeviceConnectTimeoutException("connect timeout"),
			nameof(DeviceConnectionException) => new DeviceConnectionException("connection"),
			nameof(DeviceBusyException) => new DeviceBusyException("busy"),
			nameof(DeviceReadTimeoutException) => new DeviceReadTimeoutException("read timeout"),
			nameof(DevicePromptNotFoundException) => new DevicePromptNotFoundException("prompt"),
			nameof(DeviceConfigException) => new DeviceConfigException("config"),
			nameof(DeviceCommitOutcomeUnknownException) => new DeviceCommitOutcomeUnknownException("commit"),
			nameof(DeviceModeException) => new DeviceModeException("mode"),
			nameof(DeviceUnsupportedException) => new DeviceUnsupportedException("unsupported"),
			nameof(DeviceFileTransferException) => new DeviceFileTransferException("transfer"),
			nameof(DeviceReadException) => new DeviceReadException("read"),
			nameof(DeviceOutputLimitExceededException) => new DeviceOutputLimitExceededException("limit"),
			nameof(NetTillerException) => new NetTillerException("plain"),
			nameof(InvalidOperationException) => new InvalidOperationException("other"),
			nameof(OperationCanceledException) => new OperationCanceledException(),
			nameof(TaskCanceledException) => new TaskCanceledException(),
			_ => throw new ArgumentOutOfRangeException(nameof(typeName), typeName, "No factory for this type."),
		};

		// Act
		string outcome = NetTillerTagValues.OutcomeOf(exception);

		// Assert
		Assert.Equal(expected, outcome);
		Assert.Contains(outcome, NetTillerTelemetryNames.Outcomes);
	}

	/// <summary>
	/// Verifies that success has its own outcome.
	/// </summary>
	[Fact]
	public void OutcomeOf_WithoutAnException_IsSuccess() =>
		Assert.Equal("success", NetTillerTagValues.OutcomeOf(null));

	/// <summary>
	/// Verifies that the lockout guard has an <c>error.type</c> value of its own, in the closed set, so a refused attempt of the guard is told apart from a refusal by the device in a trace.
	/// </summary>
	[Fact]
	public void ErrorType_OfTheLockoutGuardKind_IsItsOwnValueInTheClosedSet()
	{
		// Act
		string value = NetTillerTagValues.ErrorType(NetTillerFailureKind.LockoutGuard);

		// Assert
		Assert.Equal("lockout_guard", value);
		Assert.NotEqual(NetTillerTagValues.ErrorType(NetTillerFailureKind.AuthenticationFailed), value);
		Assert.Contains(value, NetTillerTelemetryNames.ErrorTypes);
	}

	/// <summary>
	/// Verifies that an authorization refusal and a protocol error each have an <c>error.type</c> value of their own, in the closed set, told apart from the authentication failure.
	/// </summary>
	[Fact]
	public void ErrorType_OfTheAuthorizationAndProtocolKinds_AreTheirOwnValuesInTheClosedSet()
	{
		// Act
		string authorization = NetTillerTagValues.ErrorType(NetTillerFailureKind.AuthorizationDenied);
		string protocol = NetTillerTagValues.ErrorType(NetTillerFailureKind.ProtocolError);

		// Assert
		Assert.Equal("authorization_denied", authorization);
		Assert.Equal("protocol_error", protocol);
		Assert.Equal(NetTillerTelemetryNames.ERROR_TYPE_AUTHORIZATION_DENIED, authorization);
		Assert.Equal(NetTillerTelemetryNames.ERROR_TYPE_PROTOCOL_ERROR, protocol);
		Assert.NotEqual(NetTillerTagValues.ErrorType(NetTillerFailureKind.AuthenticationFailed), authorization);
		Assert.Contains(authorization, NetTillerTelemetryNames.ErrorTypes);
		Assert.Contains(protocol, NetTillerTelemetryNames.ErrorTypes);
	}

	/// <summary>
	/// Verifies that a lockout refusal, which is an authentication exception, stays in the <c>auth</c> outcome of the metric tag: the outcome follows the type, the <c>error.type</c> follows the kind.
	/// </summary>
	[Fact]
	public void OutcomeOf_ALockoutRefusal_StaysInTheAuthOutcome()
	{
		// Arrange
		DeviceAuthenticationException lockout = new("locked out") { FailureKind = NetTillerFailureKind.LockoutGuard };

		// Act
		string outcome = NetTillerTagValues.OutcomeOf(lockout);

		// Assert
		Assert.Equal("auth", outcome);
		Assert.Contains(outcome, NetTillerTelemetryNames.Outcomes);
	}

	/// <summary>
	/// Verifies that a failure kind this version does not know maps to the fallback and not to a made-up value.
	/// </summary>
	[Fact]
	public void ErrorType_ForAnUndefinedKind_IsTheFallback()
	{
		// Arrange
		NetTillerFailureKind undefined = (NetTillerFailureKind)999;

		// Act
		string value = NetTillerTagValues.ErrorType(undefined);

		// Assert
		Assert.Equal("_OTHER", value);
	}

	/// <summary>
	/// Verifies how a protocol name is bounded to the protocol attribute: a name of the grammar of a protocol key (1 to 32 lower-case ASCII letters, digits or hyphens, starting with a letter) is the value, whatever package it came from, and
	/// anything else, including a missing name, a name of 33 characters, capital letters, an underscore, white space, a character outside ASCII and a trailing line break, is the fallback. The expected values are fixed literals.
	/// </summary>
	/// <param name="name">The protocol name as given.</param>
	/// <param name="expected">The tag value.</param>
	[Theory]
	[InlineData("ssh", "ssh")]
	[InlineData("telnet", "telnet")]
	[InlineData("other", "other")]
	[InlineData("acme-link", "acme-link")]
	[InlineData("serial", "serial")]
	[InlineData("a", "a")]
	[InlineData("x9-y", "x9-y")]
	[InlineData("a0123456789", "a0123456789")]
	[InlineData("abcdefghijklmnopqrstuvwxyz012345", "abcdefghijklmnopqrstuvwxyz012345")]
	[InlineData(null, "other")]
	[InlineData("", "other")]
	[InlineData(" ", "other")]
	[InlineData("abcdefghijklmnopqrstuvwxyz0123456", "other")]
	[InlineData("SSH", "other")]
	[InlineData("Acme-link", "other")]
	[InlineData("acme-Link", "other")]
	[InlineData(" telnet", "other")]
	[InlineData("ssh\n", "other")]
	[InlineData("acme_link", "other")]
	[InlineData("9acme", "other")]
	[InlineData("-acme", "other")]
	[InlineData("acme.link", "other")]
	[InlineData("netconf over carrier pigeon", "other")]
	[InlineData("acm\u00e9", "other")]
	public void Protocol_ForAnyName_IsTheNameOfTheGrammarOrTheFallback(string? name, string expected)
	{
		// Act
		string value = NetTillerTagValues.Protocol(name);

		// Assert
		Assert.Equal(expected, value);
	}

	/// <summary>
	/// Verifies the values of the network transport and of the access of an operation, and that a value outside an enumeration reads as its fallback.
	/// </summary>
	[Fact]
	public void TransportAndAccess_MapToTheirClosedValues()
	{
		// Act and Assert
		Assert.Equal("tcp", NetTillerTagValues.Transport(EndpointNetworkTransport.Tcp));
		Assert.Equal("udp", NetTillerTagValues.Transport(EndpointNetworkTransport.Udp));
		Assert.Equal("tcp", NetTillerTagValues.Transport((EndpointNetworkTransport)99));
		Assert.Equal(
			["unspecified", "read", "write", "control", "subscribe"],
			Enum.GetValues<DeviceOperationAccess>().Select(NetTillerTagValues.Access));
		Assert.Equal("unspecified", NetTillerTagValues.Access((DeviceOperationAccess)99));
	}

	/// <summary>
	/// Verifies that the name of an operation is bounded by its grammar, and that any other string reads as the fallback.
	/// </summary>
	/// <param name="name">The name.</param>
	/// <param name="expected">The attribute value.</param>
	[Theory]
	[InlineData("echo.set", "echo.set")]
	[InlineData("loopback.get-config", "loopback.get-config")]
	[InlineData(null, "other")]
	[InlineData("", "other")]
	[InlineData("echo set /a", "other")]
	[InlineData("Echo.Set", "other")]
	public void OperationName_ForAnyName_IsTheNameOfTheGrammarOrTheFallback(string? name, string expected)
	{
		// Act
		string value = NetTillerTagValues.OperationName(name);

		// Assert
		Assert.Equal(expected, value);
	}
}
