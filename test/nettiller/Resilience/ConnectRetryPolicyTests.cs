// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Resilience;

/// <summary>
/// Tests of <see cref="ConnectRetryPolicy"/>: which failures are transient, how long it waits and how the jitter shortens a wait, how the attempts are held between one and the limit, how the failure classifiers extend what is
/// transient, and the observer it creates for each call. The loop that uses the answers belongs to the client, and is tested through a client.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConnectRetryPolicyTests : IDisposable
{
	private readonly ConnectRetryPolicy _default = new(new ConnectRetryOptions());

	private readonly DeviceConnectionException _failure = new("down");

	private readonly TelemetryRig _rig = new();

	/// <inheritdoc/>
	public void Dispose() => _rig.Dispose();

	private static ConnectRetryPolicy Policy(int attempts, int jitterPercent = 0, double random = 0, int initialMilliseconds = 100, int maxMilliseconds = 1000) =>
		new(
			new ConnectRetryOptions
			{
				MaxAttempts = attempts,
				InitialDelay = TimeSpan.FromMilliseconds(initialMilliseconds),
				MaxDelay = TimeSpan.FromMilliseconds(maxMilliseconds),
				JitterPercent = jitterPercent,
			},
			random: () => random);

	/// <summary>
	/// Verifies that the failures of a connection are the ones that are repeated, whatever the type.
	/// </summary>
	/// <param name="kind">The kind of the failure.</param>
	[Theory]
	[InlineData(NetTillerFailureKind.ConnectFailed)]
	[InlineData(NetTillerFailureKind.ConnectTimeout)]
	public void IsTransient_WithARetriableFailureOfTheConnection_IsTrue(NetTillerFailureKind kind)
	{
		// Arrange
		NetTillerException failure = new("down") { FailureKind = kind, IsRetriable = true };

		// Act
		bool transient = _default.IsTransient(failure);

		// Assert
		Assert.True(transient);
	}

	/// <summary>
	/// Verifies that the standard failures of a connection are repeated, which is the table of the failure data at work.
	/// </summary>
	[Fact]
	public void IsTransient_WithTheConnectionExceptionsOfTheCore_IsTrue()
	{
		// Arrange
		Exception[] failures = [new DeviceConnectionException("down"), new DeviceConnectTimeoutException("slow")];

		// Act
		bool[] transient = [.. failures.Select(_default.IsTransient)];

		// Assert
		Assert.All(transient, Assert.True);
	}

	/// <summary>
	/// Verifies that a failure the data calls not retriable is not repeated, whatever its type.
	/// </summary>
	[Fact]
	public void IsTransient_WhenTheFailureDataSaysNotRetriable_IsFalse()
	{
		// Arrange
		DeviceConnectionException failure = new("down") { IsRetriable = false };

		// Act
		bool transient = _default.IsTransient(failure);

		// Assert
		Assert.False(transient);
	}

	/// <summary>
	/// Verifies that a retriable failure that is not a failure of the connection is not repeated: a login or a read after it would be repeated with it.
	/// </summary>
	/// <param name="kind">The kind of the failure.</param>
	[Theory]
	[InlineData(NetTillerFailureKind.ReadTimeout)]
	[InlineData(NetTillerFailureKind.ReadFailed)]
	[InlineData(NetTillerFailureKind.PromptNotFound)]
	[InlineData(NetTillerFailureKind.DeviceBusy)]
	[InlineData(NetTillerFailureKind.FileTransferFailed)]
	public void IsTransient_WithARetriableFailureOfAnotherKind_IsFalse(NetTillerFailureKind kind)
	{
		// Arrange
		NetTillerException failure = new("not a connection") { FailureKind = kind, IsRetriable = true };

		// Act
		bool transient = _default.IsTransient(failure);

		// Assert
		Assert.False(transient);
	}

	/// <summary>
	/// Verifies that a rejected login, a rejected host key, an unsupported request, an output limit, a failure that is not a NetTiller failure and a cancellation are never repeated.
	/// </summary>
	[Fact]
	public void IsTransient_WithTheFailuresThatMustNeverBeRepeated_IsFalse()
	{
		// Arrange
		Exception[] failures =
		[
			new DeviceAuthenticationException("rejected"),
			new DeviceHostKeyException("key"),
			new DeviceUnsupportedException("no"),
			new DeviceOutputLimitExceededException("limit"),
			new DeviceReadTimeoutException("slow"),
			new DevicePromptNotFoundException("no prompt"),
			new InvalidOperationException("bug"),
			new IOException("reset"),
			new OperationCanceledException(),
			new TaskCanceledException(),
		];

		// Act
		bool[] transient = [.. failures.Select(_default.IsTransient)];

		// Assert
		Assert.All(transient, Assert.False);
	}

	/// <summary>
	/// Verifies that a failure of the connection inside an aggregate is judged by the NetTiller failure in it.
	/// </summary>
	[Fact]
	public void IsTransient_WithAConnectionFailureInsideAnAggregate_IsTrue()
	{
		// Arrange
		AggregateException failure = new(new DeviceConnectionException("down"));

		// Act
		bool transient = _default.IsTransient(failure);

		// Assert
		Assert.True(transient);
	}

	/// <summary>
	/// Verifies that the wait doubles with each attempt and stops at the maximum.
	/// </summary>
	[Fact]
	public void DelayAfter_DoublesUpToTheMaximum()
	{
		// Arrange
		ConnectRetryPolicy policy = Policy(attempts: 8, initialMilliseconds: 100, maxMilliseconds: 500);

		// Act
		TimeSpan[] delays = [.. Enumerable.Range(1, 6).Select(attempt => policy.DelayAfter(attempt, _failure))];

		// Assert
		Assert.Equal([100, 200, 400, 500, 500, 500], delays.Select(static delay => (int)delay.TotalMilliseconds));
	}

	/// <summary>
	/// Verifies that the jitter shortens a wait by the share it draws, and never lengthens it.
	/// </summary>
	/// <param name="random">What the random source returns.</param>
	/// <param name="expectedMilliseconds">The wait that results with a jitter of one half after a delay of 400 milliseconds.</param>
	[Theory]
	[InlineData(0.0, 400)]
	[InlineData(0.5, 300)]
	[InlineData(0.999999, 200)]
	[InlineData(7.0, 200)]
	public void DelayAfter_WithJitter_ShortensTheWaitByTheShareDrawn(double random, int expectedMilliseconds)
	{
		// Arrange
		ConnectRetryPolicy policy = Policy(attempts: 4, jitterPercent: 50, random: random, initialMilliseconds: 200, maxMilliseconds: 5000);

		// Act
		TimeSpan delay = policy.DelayAfter(2, _failure);

		// Assert
		Assert.Equal(expectedMilliseconds, (int)delay.TotalMilliseconds);
	}

	/// <summary>
	/// Verifies that the random source of the policy is used for the jitter when none is given: the waits stay inside the bounds and are not all the same, so the jitter is drawn anew for each wait.
	/// </summary>
	[Fact]
	public void DelayAfter_WithTheDefaultRandomSource_StaysBetweenTheJitterAndTheDelay()
	{
		// Arrange
		ConnectRetryPolicy policy = new(new ConnectRetryOptions { MaxAttempts = 4, InitialDelay = TimeSpan.FromSeconds(1), MaxDelay = TimeSpan.FromSeconds(8), JitterPercent = 50 });

		// Act
		TimeSpan[] delays = [.. Enumerable.Range(0, 50).Select(_ => policy.DelayAfter(3, _failure))];

		// Assert
		Assert.All(delays, static delay => Assert.InRange(delay, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4)));
		Assert.True(delays.Distinct().Count() > 1, "Fifty waits drawn with a jitter of one half were all the same.");
	}

	/// <summary>
	/// Verifies that the attempts the policy makes are the ones of the options, held between one and the limit.
	/// </summary>
	/// <param name="configured">The attempts of the options.</param>
	/// <param name="expected">The attempts of the policy.</param>
	[Theory]
	[InlineData(0, 1)]
	[InlineData(1, 1)]
	[InlineData(5, 5)]
	[InlineData(99, 8)]
	public void MaxAttempts_IsHeldBetweenOneAndTheLimit(int configured, int expected)
	{
		// Arrange
		ConnectRetryPolicy policy = Policy(attempts: configured);

		// Act
		int attempts = policy.MaxAttempts;

		// Assert
		Assert.Equal(expected, attempts);
	}

	/// <summary>
	/// Verifies that a failure of a library under NetTiller is transient when a classifier of the chain says it is a retriable failure of the connection, and that it is not without the classifier.
	/// </summary>
	[Fact]
	public void IsTransient_WithAClassifierThatKnowsAForeignFailure_IsTrue()
	{
		// Arrange
		ConnectRetryPolicy withClassifier = new(new ConnectRetryOptions { MaxAttempts = 3 }, new FailureClassifierChain([new VendorClassifier(NetTillerFailureKind.ConnectFailed, retriable: true)]));
		VendorException failure = new();

		// Act
		bool classified = withClassifier.IsTransient(failure);
		bool unclassified = _default.IsTransient(failure);

		// Assert
		Assert.True(classified);
		Assert.False(unclassified);
	}

	/// <summary>
	/// Verifies that a classifier decides on the kind and the retry flag together: a failure that is not retriable, or a failure after the login, is not transient however the classifier calls it otherwise.
	/// </summary>
	/// <param name="kind">The category the classifier reports.</param>
	/// <param name="retriable">Whether the classifier calls it retriable.</param>
	[Theory]
	[InlineData(NetTillerFailureKind.ConnectFailed, false)]
	[InlineData(NetTillerFailureKind.ReadTimeout, true)]
	[InlineData(NetTillerFailureKind.AuthenticationFailed, true)]
	public void IsTransient_WithAClassifierThatReportsSomethingElse_IsFalse(NetTillerFailureKind kind, bool retriable)
	{
		// Arrange
		ConnectRetryPolicy policy = new(new ConnectRetryOptions { MaxAttempts = 3 }, new FailureClassifierChain([new VendorClassifier(kind, retriable)]));

		// Act
		bool transient = policy.IsTransient(new VendorException());

		// Assert
		Assert.False(transient);
	}

	/// <summary>
	/// Verifies that a classifier does not change what a failure of NetTiller is, and does not turn a cancellation into a transient failure.
	/// </summary>
	[Fact]
	public void IsTransient_WithAClassifierThatClaimsEverything_LeavesTheLibraryAndCancellationsAlone()
	{
		// Arrange
		ConnectRetryPolicy policy = new(new ConnectRetryOptions { MaxAttempts = 3 }, new FailureClassifierChain([new VendorClassifier(NetTillerFailureKind.ConnectFailed, retriable: true)]));

		// Act
		bool login = policy.IsTransient(new DeviceAuthenticationException("denied"));
		bool canceled = policy.IsTransient(new OperationCanceledException());

		// Assert
		Assert.False(login);
		Assert.False(canceled);
	}

	/// <summary>
	/// Verifies that a wait does not overflow for an attempt far beyond the limit: the doubling is capped, so the wait stays at the maximum.
	/// </summary>
	[Fact]
	public void DelayAfter_WithAHugeAttempt_StaysAtTheMaximum()
	{
		// Arrange
		ConnectRetryPolicy policy = Policy(attempts: 8, initialMilliseconds: 1, maxMilliseconds: 10_000);

		// Act
		TimeSpan delay = policy.DelayAfter(500, _failure);

		// Assert
		Assert.Equal(TimeSpan.FromSeconds(10), delay);
	}

	/// <summary>
	/// Verifies that the doubling is capped for an attempt far beyond the limit even when the initial delay is zero: an uncapped power overflows to infinity, and zero times infinity is not a number, which no wait can be.
	/// </summary>
	[Fact]
	public void DelayAfter_WithNoInitialDelayAndAHugeAttempt_StaysZero()
	{
		// Arrange
		ConnectRetryPolicy policy = Policy(attempts: 8, initialMilliseconds: 0, maxMilliseconds: 10_000);

		// Act
		TimeSpan delay = policy.DelayAfter(2000, _failure);

		// Assert
		Assert.Equal(TimeSpan.Zero, delay);
	}

	/// <summary>
	/// Verifies that the jitter is held between none and the whole wait, whatever the option says: a jitter above 100 percent never makes a wait negative and one below zero never lengthens it.
	/// </summary>
	[Fact]
	public void DelayAfter_WithAJitterPercentOutOfRange_IsHeldBetweenNoneAndAll()
	{
		// Arrange
		ConnectRetryPolicy tooMuch = Policy(attempts: 4, jitterPercent: 200, random: 0.999999, initialMilliseconds: 400, maxMilliseconds: 400);
		ConnectRetryPolicy negative = Policy(attempts: 4, jitterPercent: -50, random: 0.5, initialMilliseconds: 400, maxMilliseconds: 400);

		// Act
		TimeSpan cut = tooMuch.DelayAfter(1, _failure);
		TimeSpan whole = negative.DelayAfter(1, _failure);

		// Assert
		Assert.InRange(cut, TimeSpan.Zero, TimeSpan.FromMilliseconds(1));
		Assert.Equal(TimeSpan.FromMilliseconds(400), whole);
	}

	/// <summary>
	/// Verifies that the wait refuses an attempt number below one.
	/// </summary>
	[Fact]
	public void DelayAfter_WithAnAttemptBelowOne_Throws()
	{
		// Act
		ArgumentOutOfRangeException error = Assert.Throws<ArgumentOutOfRangeException>(() => _default.DelayAfter(0, _failure));

		// Assert
		Assert.Equal("attempt", error.ParamName);
	}

	/// <summary>
	/// Verifies that the policy refuses a missing failure and missing options.
	/// </summary>
	[Fact]
	public void Members_WithMissingArguments_Throw()
	{
		// Act
		ArgumentNullException failure = Assert.Throws<ArgumentNullException>(() => _default.IsTransient(null!));
		ArgumentNullException options = Assert.Throws<ArgumentNullException>(() => new ConnectRetryPolicy(null!));

		// Assert
		Assert.Equal("exception", failure.ParamName);
		Assert.Equal("options", options.ParamName);
	}

	/// <summary>
	/// Verifies that the policy creates an observer for a call: the observer of the retry telemetry, which records a repeat as a counter, a span event and a log line, and that the observer works with the arguments the policy was given.
	/// </summary>
	[Fact]
	public void CreateObserver_ReturnsTheRetryTelemetryOverTheArgumentsItWasGiven()
	{
		// Arrange
		EventLogger logger = new();

		// Act
		IConnectRetryObserver? observer = _default.CreateObserver(_rig.Telemetry, "Linux", span: null, logger);
		observer?.Retrying(new ConnectRetry(1, 3, TimeSpan.FromMilliseconds(100), _failure));

		// Assert
		_ = Assert.IsType<ConnectRetryTelemetry>(observer);
		Assert.Equal("linux", Assert.Single(_rig.Meters.Of(NetTillerTelemetryNames.METRIC_CONNECT_RETRIES)).Tags["device.type"]);
		Assert.Equal("linux", Assert.Single(logger.Events).State["DeviceType"]);
	}

	/// <summary>
	/// Verifies that creating an observer refuses missing telemetry and a missing device type.
	/// </summary>
	[Fact]
	public void CreateObserver_WithMissingArguments_Throws()
	{
		// Act
		ArgumentNullException telemetry = Assert.Throws<ArgumentNullException>(() => _default.CreateObserver(null!, "linux", span: null, logger: null));
		ArgumentNullException deviceType = Assert.Throws<ArgumentNullException>(() => _default.CreateObserver(_rig.Telemetry, null!, span: null, logger: null));

		// Assert
		Assert.Equal("telemetry", telemetry.ParamName);
		Assert.Equal("deviceType", deviceType.ParamName);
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

	private sealed class VendorClassifier(NetTillerFailureKind kind, bool retriable) : IFailureClassifier
	{
		public FailureClassification? Classify(Exception exception) => new FailureClassification(kind, retriable, DeviceStateImpact.None);
	}
}
