// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// Tests that pin the order of the filter chain of a client: the telemetry filter, the audit filter, the approval filter, then the registered filters in registration order, whatever order the verbs were called in. Operations
/// apply positionally, in the order of the calls; there is no numeric priority for filters, policies or hooks.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FilterChainOrderTests : IDisposable
{
	private const string HOST = "order-device.example.test";

	private readonly ManualTimeProvider _time = new();

	private readonly ScriptedDeviceFarm _farm;

	private readonly List<ServiceProvider> _providers = [];

	/// <summary>Initializes a new instance of the <see cref="FilterChainOrderTests"/> class.</summary>
	public FilterChainOrderTests()
	{
		_farm = new ScriptedDeviceFarm(_time) { ConfigureLinux = static shell => shell.Outputs["uname -r"] = ["6.8.0-generic"] };
	}

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (ServiceProvider provider in _providers)
		{
			provider.Dispose();
		}
	}

	private ServiceCollection NewServices()
	{
		ServiceCollection services = new();
		services.AddSingleton<TimeProvider>(_time);
		services.AddSingleton<IDeviceSessionFactory>(_farm.Factory);
		return services;
	}

	private ServiceProvider Build(IServiceCollection services)
	{
		ServiceProvider provider = services.BuildServiceProvider();
		_providers.Add(provider);
		return provider;
	}

	private static void Domain(NetTillerOptions options)
	{
		options.DeviceType = "linux";
		options.Username = "netops";
		options.Password = TestSessions.PASSWORD;
		options.Port = 22;
		options.SessionAcquireTimeout = TimeSpan.Zero;
	}

	/// <summary>
	/// Verifies the composition of the filters that the container hands the client: the audit filter, the approval filter, then the registered filters in registration order, however the verbs were called. The telemetry
	/// filter is the client's own and is put in front of them.
	/// </summary>
	[Fact]
	public void ComposeFilters_PutsTheAuditFilterFirstThenTheApprovalFilterThenTheRegisteredFiltersInRegistrationOrder()
	{
		// Arrange
		EventLog log = new();
		ServiceCollection services = NewServices();
		services.AddSingleton(log);

		// The filters are registered first and the hook and the sink after them: the position of the audit and the approval filters does not follow the order of the calls.
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseSshLikeProtocol().ConfigureGovernance(static governance => governance.AddOperationFilter<FirstFilter>().AddOperationFilter<SecondFilter>().AddApprovalHook(new RecordingApprovalHook()).AddAuditSink(new RecordingAuditSink()));
		ServiceProvider provider = Build(services);

		// Act
		IReadOnlyList<INetTillerOperationFilter> filters = GovernanceServices.ComposeFilters(provider, new NetTillerOptions(), _time, logger: null);

		// Assert
		Assert.Collection(
			filters,
			static filter => Assert.IsType<AuditOperationFilter>(filter),
			static filter => Assert.IsType<ApprovalOperationFilter>(filter),
			static filter => Assert.IsType<FirstFilter>(filter),
			static filter => Assert.IsType<SecondFilter>(filter));
	}

	/// <summary>
	/// Verifies the order the filters run in through the real client: the span of the telemetry filter is current while the approval hook and the audit sink run, the hook is asked before the registered filters, the registered filters
	/// run in registration order with the first outermost, and the audit event is written last.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_RunsTelemetryAuditApprovalAndTheRegisteredFiltersInThatOrder()
	{
		// Arrange
		EventLog log = new();
		RecordingApprovalHook hook = new() { Log = log, Name = "approval" };
		RecordingAuditSink sink = new() { Log = log, Name = "audit" };
		using SpanCapture spans = SpanCapture.ForHost(HOST);
		ServiceCollection services = NewServices();
		services.AddSingleton(log);
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseSshLikeProtocol().ConfigureGovernance(governance => governance.AddOperationFilter<FirstFilter>().AddOperationFilter<SecondFilter>().AddApprovalHook(hook).AddAuditSink(sink));
		ServiceProvider provider = Build(services);

		// Act
		_ = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(new DeviceTarget(HOST), "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Equal(["approval", "first:before", "second:before", "second:after", "first:after", "audit"], log.Events);
		Assert.Equal(NetTillerTelemetryNames.SPAN_COMMAND, Assert.Single(hook.Activities));
		Assert.Equal(NetTillerTelemetryNames.SPAN_COMMAND, Assert.Single(sink.Activities));
		Assert.Contains(spans.Spans, static span => span.OperationName == NetTillerTelemetryNames.SPAN_COMMAND);
		AuditEvent auditEvent = Assert.Single(sink.Events);
		Assert.Equal(AuditOutcome.Succeeded, auditEvent.Outcome);
	}

	/// <summary>
	/// Verifies that the other registration order of the filters gives the other run order, so the order follows the calls and nothing else.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WithTheFiltersRegisteredInTheOtherOrder_RunsThemInTheOtherOrder()
	{
		// Arrange
		EventLog log = new();
		ServiceCollection services = NewServices();
		services.AddSingleton(log);
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseSshLikeProtocol().ConfigureGovernance(static governance => governance.AddOperationFilter<SecondFilter>().AddOperationFilter<FirstFilter>());
		ServiceProvider provider = Build(services);

		// Act
		_ = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(new DeviceTarget(HOST), "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Equal(["second:before", "first:before", "first:after", "second:after"], log.Events);
	}

	/// <summary>
	/// Verifies that a denial of the approval hook is audited, because the audit filter is outside the approval filter, and that the registered filters never run.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WhenTheHookDenies_IsAuditedAndNoRegisteredFilterRuns()
	{
		// Arrange
		EventLog log = new();
		RecordingApprovalHook hook = new() { Log = log, Name = "approval", Decision = ApprovalDecision.Deny("ticket.missing") };
		RecordingAuditSink sink = new() { Log = log, Name = "audit" };
		ServiceCollection services = NewServices();
		services.AddSingleton(log);
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseSshLikeProtocol().ConfigureGovernance(governance => governance.AddOperationFilter<FirstFilter>().AddAuditSink(sink).AddApprovalHook(hook));
		ServiceProvider provider = Build(services);

		// Act
		_ = await Assert.ThrowsAnyAsync<NetTillerException>(() => provider.GetRequiredService<INetTillerClient>().SendCommandAsync(new DeviceTarget(HOST), "uname -r", cancellationToken: Ct));

		// Assert
		Assert.Equal(["approval", "audit"], log.Events);
		Assert.Equal(AuditOutcome.Denied, Assert.Single(sink.Events).Outcome);
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class FirstFilter(EventLog log) : INetTillerOperationFilter
	{
		public async ValueTask<T> InvokeAsync<T>(DeviceOperationContext context, DeviceOperationContinuation<T> continuation, CancellationToken cancellationToken)
		{
			log.Add("first:before");
			try
			{
				return await continuation(cancellationToken).ConfigureAwait(false);
			}
			finally
			{
				log.Add("first:after");
			}
		}
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class SecondFilter(EventLog log) : INetTillerOperationFilter
	{
		public async ValueTask<T> InvokeAsync<T>(DeviceOperationContext context, DeviceOperationContinuation<T> continuation, CancellationToken cancellationToken)
		{
			log.Add("second:before");
			try
			{
				return await continuation(cancellationToken).ConfigureAwait(false);
			}
			finally
			{
				log.Add("second:after");
			}
		}
	}
}
