// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;
using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Resilience;

/// <summary>
/// Tests of the connect retry policy at work in a client that the container builds over scripted devices: a plain client makes one attempt, the client with the policy of this package makes the attempts and waits that the options
/// describe, every repeat shows in the counter, on the connect span and in the log, the failure classifiers of the container extend what is transient, and a policy that is not the one of this package emits no retry telemetry.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConnectRetryClientTests : IDisposable
{
	private const string OWNER = "GoldBull.NetTiller.Resilience.Tests";

	private static readonly TimeSpan _step = TimeSpan.FromMilliseconds(100);

	private readonly ManualTimeProvider _time = new();

	private readonly MeterCapture _meters = new();

	private readonly EventLogger _logger = new();

	private readonly List<ServiceProvider> _providers = [];

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (ServiceProvider provider in _providers)
		{
			provider.Dispose();
		}

		_meters.Dispose();
	}

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static string NewHost() => $"retry-{Guid.NewGuid():N}.example.test";

	private static object? Tag(ActivityEvent activityEvent, string key) => activityEvent.Tags.Single(tag => tag.Key == key).Value;

	private static void Domain(NetTillerOptions options)
	{
		options.DeviceType = "linux";
		options.Username = "netops";
		options.Password = "retry-test-password";
		options.SessionAcquireTimeout = TimeSpan.Zero;
	}

	private static void ThreeAttempts(ConnectRetryOptions options)
	{
		options.MaxAttempts = 3;
		options.InitialDelay = TimeSpan.FromMilliseconds(100);
		options.MaxDelay = TimeSpan.FromSeconds(1);
		options.JitterPercent = 0;
	}

	private ScriptedTransportFactory Scripted() => new("ssh", _time) { ConfigureLinux = static shell => shell.Outputs["uname -r"] = ["6.8.0-generic"] };

	private ServiceProvider Build(ScriptedTransportFactory ssh, Func<INetTillerBuilder, INetTillerBuilder>? configure = null, Action<INetTillerBuilder>? configureLab = null)
	{
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(_time);
		_ = services.AddSingleton<IMeterFactory>(_meters);
		_ = services.AddSingleton(_logger);
		_ = services.AddSingleton(typeof(ILogger<>), typeof(TypedEventLogger<>));
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers(Domain).UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), ssh);
		_ = configure?.Invoke(builder);
		if (configureLab is not null)
		{
			configureLab(services.AddNetTiller(Domain, "lab").UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), ssh));
		}

		ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
		_providers.Add(provider);
		return provider;
	}

	/// <summary>
	/// Verifies, as the control of the tests below, that a client built with <c>AddNetTiller</c> alone makes exactly one attempt when the connect fails with a failure that the policy of this package would repeat: the failure is
	/// thrown as it is and no wait is armed.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WithoutTheVerb_MakesExactlyOneAttempt()
	{
		// Arrange
		ScriptedTransportFactory ssh = Scripted();
		ssh.FailNext(new DeviceConnectionException("refused"), times: 2);
		ServiceProvider provider = Build(ssh);

		// Act: the clock is advanced, so a client that repeated would wait out its delays and end the call, and the assertions below would fail instead of the call never ending.
		Task<CommandResult> call = provider.GetRequiredService<INetTillerClient>().SendCommandAsync(new DeviceTarget(NewHost()), "uname -r", cancellationToken: Ct);
		await _time.AdvanceUntilCompletedAsync(call, _step);
		DeviceConnectionException failure = await Assert.ThrowsAsync<DeviceConnectionException>(() => call);

		// Assert
		Assert.Equal("refused", failure.Message);
		Assert.Equal(1, ssh.Requests);
		Assert.Equal(0, _time.LiveTimerCount);
		Assert.Empty(_meters.Of(NetTillerTelemetryNames.METRIC_CONNECT_RETRIES));
	}

	/// <summary>
	/// Verifies that with the verb of this package a client makes three attempts when the first two connects fail, with the waits that the options describe: the second attempt 100 milliseconds after the first and the third 200
	/// milliseconds after the second, measured on the clock of the client, and that the call then succeeds.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WithThePackagePolicy_MakesThreeAttemptsWithTheConfiguredBackoff()
	{
		// Arrange
		ScriptedTransportFactory ssh = Scripted();
		ssh.FailNext(new DeviceConnectionException("refused"), times: 2);
		ServiceProvider provider = Build(ssh, static builder => builder.UseConnectRetryPolicy(ThreeAttempts));

		// Act
		Task<CommandResult> call = provider.GetRequiredService<INetTillerClient>().SendCommandAsync(new DeviceTarget(NewHost()), "uname -r", cancellationToken: Ct);
		await _time.AdvanceUntilCompletedAsync(call, _step);
		CommandResult result = await call;

		// Assert
		Assert.Equal("6.8.0-generic", result.Output);
		Assert.Equal(3, ssh.Requests);
		Assert.Equal([0, 100, 300], ssh.RequestTimes.Select(time => (int)(time - ssh.RequestTimes[0]).TotalMilliseconds));
	}

	/// <summary>
	/// Verifies that a timed-out connection is as transient as a refused one.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_AfterAConnectTimeout_ConnectsAgain()
	{
		// Arrange
		ScriptedTransportFactory ssh = Scripted();
		ssh.FailNext(new DeviceConnectTimeoutException("timed out"));
		ServiceProvider provider = Build(ssh, static builder => builder.UseConnectRetryPolicy(ThreeAttempts));

		// Act
		Task<CommandResult> call = provider.GetRequiredService<INetTillerClient>().SendCommandAsync(new DeviceTarget(NewHost()), "uname -r", cancellationToken: Ct);
		await _time.AdvanceUntilCompletedAsync(call, _step);
		_ = await call;

		// Assert
		Assert.Equal(2, ssh.Requests);
	}

	/// <summary>
	/// Verifies that a failure that is not transient is never repeated, whatever the number of attempts: a rejected login (it can lock the account), a rejected host key, and an unsupported request.
	/// </summary>
	/// <param name="failureType">The kind of failure.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("auth")]
	[InlineData("host-key")]
	[InlineData("unsupported")]
	public async Task SendCommandAsync_AfterAFailureThatIsNotTransient_DoesNotRepeat(string failureType)
	{
		// Arrange
		ScriptedTransportFactory ssh = Scripted();
		NetTillerException failure = failureType switch
		{
			"auth" => new DeviceAuthenticationException("denied"),
			"host-key" => new DeviceHostKeyException("changed"),
			_ => new DeviceUnsupportedException("not here"),
		};
		ssh.FailNext(failure, times: 3);
		ServiceProvider provider = Build(ssh, static builder => builder.UseConnectRetryPolicy(ThreeAttempts));

		// Act: the clock is advanced, so a policy that repeated would wait out its delays and end the call, and the assertions below would fail instead of the call never ending.
		Task<CommandResult> call = provider.GetRequiredService<INetTillerClient>().SendCommandAsync(new DeviceTarget(NewHost()), "uname -r", cancellationToken: Ct);
		await _time.AdvanceUntilCompletedAsync(call, _step);
		NetTillerException thrown = await Assert.ThrowsAnyAsync<NetTillerException>(() => call);

		// Assert
		Assert.Same(failure, thrown);
		Assert.Equal(1, ssh.Requests);
		Assert.Empty(_meters.Of(NetTillerTelemetryNames.METRIC_CONNECT_RETRIES));
	}

	/// <summary>
	/// Verifies that when every attempt fails the failure of the last one is thrown as it is, after the two repeats were counted, and that the call counts as one failed connect.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WhenEveryAttemptFails_ThrowsTheLastFailure_AfterCountingTheRepeats()
	{
		// Arrange
		ScriptedTransportFactory ssh = Scripted();
		DeviceConnectionException failure = new("refused");
		ssh.FailNext(failure, times: 3);
		ServiceProvider provider = Build(ssh, static builder => builder.UseConnectRetryPolicy(ThreeAttempts));

		// Act
		Task<CommandResult> call = provider.GetRequiredService<INetTillerClient>().SendCommandAsync(new DeviceTarget(NewHost()), "uname -r", cancellationToken: Ct);
		await _time.AdvanceUntilCompletedAsync(call, _step);
		DeviceConnectionException thrown = await Assert.ThrowsAsync<DeviceConnectionException>(() => call);

		// Assert
		Assert.Same(failure, thrown);
		Assert.Equal(3, ssh.Requests);
		Assert.Equal(2, _meters.Of(NetTillerTelemetryNames.METRIC_CONNECT_RETRIES).Count);
		Assert.Single(_meters.Of(NetTillerTelemetryNames.METRIC_CONNECT_ATTEMPTS));
		Assert.Single(_meters.Of(NetTillerTelemetryNames.METRIC_CONNECT_FAILURES));
	}

	/// <summary>
	/// Verifies that each repeat is counted once with the device type and the outcome of the failed attempt as the only tags (no host, port, user or session), is an event of the connect span with the category of the failed attempt, its
	/// number and the wait, and is logged once at Debug under the id and the name of the package, through the logger of the client.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_RecordsEachRepeatInTheCounterOnTheConnectSpanAndInTheLog()
	{
		// Arrange
		string host = NewHost();
		using SpanCapture spans = SpanCapture.ForHost(host);
		ScriptedTransportFactory ssh = Scripted();
		ssh.FailNext(new DeviceConnectionException("refused by 10.9.8.7"), times: 2);
		ServiceProvider provider = Build(ssh, static builder => builder.UseConnectRetryPolicy(ThreeAttempts));

		// Act
		Task<CommandResult> call = provider.GetRequiredService<INetTillerClient>().SendCommandAsync(new DeviceTarget(host), "uname -r", cancellationToken: Ct);
		await _time.AdvanceUntilCompletedAsync(call, _step);
		_ = await call;

		// Assert
		IReadOnlyList<ObservedMeasurement> retries = _meters.Of(NetTillerTelemetryNames.METRIC_CONNECT_RETRIES);
		Assert.Equal(2, retries.Count);
		Assert.All(retries, static measurement => Assert.Equal(1, measurement.Value));
		Assert.All(retries, static measurement => Assert.Equal(["device.type", "outcome"], measurement.Tags.Keys.Order(StringComparer.Ordinal)));
		Assert.All(retries, static measurement => Assert.Equal("linux", measurement.Tags["device.type"]));
		Assert.All(retries, static measurement => Assert.Equal("connect", measurement.Tags["outcome"]));
		Assert.Empty(_meters.Of(NetTillerTelemetryNames.METRIC_CONNECT_FAILURES));

		Activity connect = Assert.Single(spans.Spans, static span => span.OperationName == NetTillerTelemetryNames.SPAN_CONNECT);
		ActivityEvent[] events = [.. connect.Events.Where(static e => e.Name == "nettiller.connect.retry")];
		Assert.Equal(2, events.Length);
		Assert.Equal([1, 2], events.Select(static e => Convert.ToInt32(Tag(e, "goldbull.nettiller.retry.attempt"), CultureInfo.InvariantCulture)));
		Assert.Equal([100d, 200d], events.Select(static e => Convert.ToDouble(Tag(e, "goldbull.nettiller.retry.delay_ms"), CultureInfo.InvariantCulture)));
		Assert.All(events, static e => Assert.Equal("connect_failed", Tag(e, "error.type")));
		Assert.All(events, static e => Assert.Equal(3, e.Tags.Count()));
		Assert.DoesNotContain("10.9.8.7", string.Join(';', events.SelectMany(static e => e.Tags.Select(static tag => tag.Value))), StringComparison.Ordinal);
		Assert.Equal(NetTillerTelemetryNames.OUTCOME_SUCCESS, connect.GetTagItem(NetTillerTelemetryNames.ATTRIBUTE_OUTCOME));

		LoggedEvent[] lines = [.. _logger.Events.Where(static e => e.EventId == 14000)];
		Assert.Equal(2, lines.Length);
		Assert.All(lines, static line => Assert.Equal(LogLevel.Debug, line.Level));
		Assert.All(lines, static line => Assert.Equal("ConnectRetrying", line.EventName));
		Assert.Equal([1, 2], lines.Select(static line => (int)line.State["Attempt"]!));
		Assert.Equal([100d, 200d], lines.Select(static line => (double)line.State["DelayMs"]!));
		Assert.All(lines, static line => Assert.Equal(3, line.State["MaxAttempts"]));
		Assert.All(lines, static line => Assert.Equal("linux", line.State["DeviceType"]));
		Assert.DoesNotContain("10.9.8.7", _logger.AllText, StringComparison.Ordinal);
		Assert.Equal(["GoldBull.NetTiller.Core.NetTillerClient"], _logger.Categories);
	}

	/// <summary>
	/// Verifies that a probe repeats its connect too, and that the repeat is an event of the span of the probe and is counted.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TestConnectionAsync_AfterATransientConnectFailure_ConnectsAgain_AndRecordsTheRepeatOnItsSpan()
	{
		// Arrange
		string host = NewHost();
		using SpanCapture spans = SpanCapture.ForHost(host);
		ScriptedTransportFactory ssh = Scripted();
		ssh.FailNext(new DeviceConnectionException("refused"));
		ServiceProvider provider = Build(ssh, static builder => builder.UseConnectRetryPolicy(static options => options.MaxAttempts = 2));

		// Act
		Task<DeviceProbeResult> probe = provider.GetRequiredService<INetTillerClient>().TestConnectionAsync(new DeviceTarget(host), Ct);
		await _time.AdvanceUntilCompletedAsync(probe, _step);
		DeviceProbeResult result = await probe;

		// Assert
		Assert.True(result.Connected);
		Assert.Equal(2, ssh.Requests);
		Activity connect = Assert.Single(spans.Spans, static span => span.OperationName == NetTillerTelemetryNames.SPAN_CONNECT);
		_ = Assert.Single(connect.Events, static e => e.Name == "nettiller.connect.retry");
		_ = Assert.Single(_meters.Of(NetTillerTelemetryNames.METRIC_CONNECT_RETRIES));
	}

	/// <summary>
	/// Verifies that the policy of one credential domain is the policy of that domain only: a keyed domain with the verb repeats a failed connect, and the default domain of the same container, which never called it, does not.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_InAKeyedDomainWithThePolicy_RepeatsOnlyForThatDomain()
	{
		// Arrange
		ScriptedTransportFactory ssh = Scripted();
		ServiceProvider provider = Build(ssh, configureLab: static lab => lab.UseConnectRetryPolicy(ThreeAttempts));
		ssh.FailNext(new DeviceConnectionException("refused"));

		// Act: the clock is advanced for the call of the default domain too, so a default domain that repeated would end the call and fail the assertions below instead of the call never ending.
		Task<CommandResult> unkeyedCall = provider.GetRequiredService<INetTillerClient>().SendCommandAsync(new DeviceTarget(NewHost()), "uname -r", cancellationToken: Ct);
		await _time.AdvanceUntilCompletedAsync(unkeyedCall, _step);
		DeviceConnectionException unkeyed = await Assert.ThrowsAsync<DeviceConnectionException>(() => unkeyedCall);
		int afterUnkeyed = ssh.Requests;
		ssh.FailNext(new DeviceConnectionException("refused"));
		Task<CommandResult> call = provider.GetRequiredKeyedService<INetTillerClient>("lab").SendCommandAsync(new DeviceTarget(NewHost()), "uname -r", cancellationToken: Ct);
		await _time.AdvanceUntilCompletedAsync(call, _step);
		_ = await call;

		// Assert
		Assert.Equal("refused", unkeyed.Message);
		Assert.Equal(1, afterUnkeyed);
		Assert.Equal(3, ssh.Requests);
	}

	/// <summary>
	/// Verifies that a classifier of the container that knows a failure of a library under NetTiller makes the policy repeat it, which it does not without the classifier: the failure is not an exception of NetTiller, so it is not
	/// transient by itself.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AddFailureClassifier_ForAForeignConnectFailure_MakesTheClientRepeatTheConnect()
	{
		// Arrange
		ScriptedTransportFactory ssh = Scripted();
		ssh.FailNext(new VendorException());
		ServiceProvider provider = Build(ssh, static builder => builder.UseConnectRetryPolicy(ThreeAttempts).AddFailureClassifier<VendorConnectClassifier>());

		// Act
		Task<CommandResult> call = provider.GetRequiredService<INetTillerClient>().SendCommandAsync(new DeviceTarget(NewHost()), "uname -r", cancellationToken: Ct);
		await _time.AdvanceUntilCompletedAsync(call, _step);
		CommandResult result = await call;

		// Assert
		Assert.Equal("6.8.0-generic", result.Output);
		Assert.Equal(2, ssh.Requests);
	}

	/// <summary>
	/// Verifies, as the control of the test above, that without a classifier the same failure is thrown after one attempt: the table of the library is the final fallback and it does not know the failure.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WithoutAClassifier_DoesNotRepeatAForeignConnectFailure()
	{
		// Arrange
		ScriptedTransportFactory ssh = Scripted();
		ssh.FailNext(new VendorException());
		ServiceProvider provider = Build(ssh, static builder => builder.UseConnectRetryPolicy(ThreeAttempts));

		// Act: the clock is advanced, so a policy that repeated would wait out its delays and end the call, and the assertions below would fail instead of the call never ending.
		Task<CommandResult> call = provider.GetRequiredService<INetTillerClient>().SendCommandAsync(new DeviceTarget(NewHost()), "uname -r", cancellationToken: Ct);
		await _time.AdvanceUntilCompletedAsync(call, _step);
		_ = await Assert.ThrowsAsync<VendorException>(() => call);

		// Assert
		Assert.Equal(1, ssh.Requests);
	}

	/// <summary>
	/// Verifies that a classifier that claims everything does not make the policy repeat a failure of the library that must never be repeated, such as a rejected login: the exceptions of NetTiller classify themselves.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AddFailureClassifier_ThatClaimsEverything_DoesNotMakeTheClientRepeatARejectedLogin()
	{
		// Arrange
		ScriptedTransportFactory ssh = Scripted();
		ssh.FailNext(new DeviceAuthenticationException("denied"));
		ServiceProvider provider = Build(ssh, static builder => builder.UseConnectRetryPolicy(ThreeAttempts).AddFailureClassifier<VendorConnectClassifier>());

		// Act: the clock is advanced, so a policy that repeated would wait out its delays and end the call, and the assertions below would fail instead of the call never ending.
		Task<CommandResult> call = provider.GetRequiredService<INetTillerClient>().SendCommandAsync(new DeviceTarget(NewHost()), "uname -r", cancellationToken: Ct);
		await _time.AdvanceUntilCompletedAsync(call, _step);
		_ = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => call);

		// Assert
		Assert.Equal(1, ssh.Requests);
	}

	/// <summary>
	/// Verifies that a classifier that claims everything does not make the policy repeat a rejected login that a foreign exception wraps: the first failure of NetTiller in the tree classifies itself, whatever a classifier says
	/// about the wrapper around it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AddFailureClassifier_ThatClaimsEverything_DoesNotMakeTheClientRepeatAWrappedRejectedLogin()
	{
		// Arrange
		ScriptedTransportFactory ssh = Scripted();
		ssh.FailNext(new VendorException("wrapper", new DeviceAuthenticationException("denied")));
		ServiceProvider provider = Build(ssh, static builder => builder.UseConnectRetryPolicy(ThreeAttempts).AddFailureClassifier<VendorConnectClassifier>());

		// Act: the clock is advanced, so a policy that repeated would wait out its delays and end the call, and the assertions below would fail instead of the call never ending.
		Task<CommandResult> call = provider.GetRequiredService<INetTillerClient>().SendCommandAsync(new DeviceTarget(NewHost()), "uname -r", cancellationToken: Ct);
		await _time.AdvanceUntilCompletedAsync(call, _step);
		_ = await Assert.ThrowsAsync<VendorException>(() => call);

		// Assert
		Assert.Equal(1, ssh.Requests);
	}

	/// <summary>
	/// Verifies that a classifier still decides for a foreign exception that wraps another foreign exception: the descent into the tree goes on until a classifier knows an exception of it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AddFailureClassifier_ForAWrappedForeignConnectFailure_MakesTheClientRepeatTheConnect()
	{
		// Arrange
		ScriptedTransportFactory ssh = Scripted();
		ssh.FailNext(new InvalidOperationException("wrapper", new VendorException()));
		ServiceProvider provider = Build(ssh, static builder => builder.UseConnectRetryPolicy(ThreeAttempts).AddFailureClassifier<DecidesConnectFailure>());

		// Act
		Task<CommandResult> call = provider.GetRequiredService<INetTillerClient>().SendCommandAsync(new DeviceTarget(NewHost()), "uname -r", cancellationToken: Ct);
		await _time.AdvanceUntilCompletedAsync(call, _step);
		CommandResult result = await call;

		// Assert
		Assert.Equal("6.8.0-generic", result.Output);
		Assert.Equal(2, ssh.Requests);
	}

	/// <summary>
	/// Verifies that a policy that is not the one of this package, selected with the generic verb, is asked as any policy is and repeats the connect as it decides, and that no retry metric, span event or log line is emitted for it: the
	/// telemetry belongs to the policy of this package, and a policy that does not create an observer records nothing.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WithAPolicyOfTheHost_RepeatsAsItDecides_AndEmitsNoRetryTelemetry()
	{
		// Arrange
		string host = NewHost();
		using SpanCapture spans = SpanCapture.ForHost(host);
		ScriptedTransportFactory ssh = Scripted();
		ssh.FailNext(new DeviceConnectionException("refused"));
		ServiceProvider provider = Build(ssh, static builder => builder.UseConnectRetryPolicy<HostPolicy>());

		// Act
		CommandResult result = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(new DeviceTarget(host), "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Equal("6.8.0-generic", result.Output);
		Assert.Equal(2, ssh.Requests);
		Assert.Empty(_meters.Of(NetTillerTelemetryNames.METRIC_CONNECT_RETRIES));
		Assert.DoesNotContain(_logger.Events, static e => e.EventId == 14000);
		Assert.DoesNotContain(Assert.Single(spans.Spans, static span => span.OperationName == NetTillerTelemetryNames.SPAN_CONNECT).Events, static e => e.Name == "nettiller.connect.retry");
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class HostPolicy : IConnectRetryPolicy
	{
		public int MaxAttempts => 2;

		public bool IsTransient(Exception exception) => exception is DeviceConnectionException;

		public TimeSpan DelayAfter(int attempt, Exception failure) => TimeSpan.Zero;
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

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class VendorConnectClassifier : IFailureClassifier
	{
		public FailureClassification? Classify(Exception exception) => new FailureClassification(NetTillerFailureKind.ConnectFailed, IsRetriable: true, DeviceStateImpact.None);
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class DecidesConnectFailure : IFailureClassifier
	{
		public FailureClassification? Classify(Exception exception) => exception is VendorException ? new FailureClassification(NetTillerFailureKind.ConnectFailed, IsRetriable: true, DeviceStateImpact.None) : null;
	}
}
