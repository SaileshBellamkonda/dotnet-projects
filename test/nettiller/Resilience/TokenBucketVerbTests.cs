// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.TestDoubles;
using Microsoft.Extensions.Hosting;
using static GoldBull.NetTiller.Resilience.TokenBucketFixtures;

namespace GoldBull.NetTiller.Resilience;

/// <summary>
/// Tests of the verbs of the token bucket: what each records in the feature log, what the first call registers (the options, their validation at the start of the host, the validator and the guard) and nothing besides, what a second call, a call from a keyed
/// builder and a key that another package holds do, that the removal takes out exactly what was added and the changes of the options, that the bucket can be added again, and that the options are read by the guard and validated at start.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class TokenBucketVerbTests
{
	private const string PACKAGE = "GoldBull.NetTiller.Resilience";

	private const string KEY = "token-bucket";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static FeatureCatalog CatalogOf(IServiceCollection services)
	{
		using ServiceProvider provider = services.BuildServiceProvider();
		return provider.GetRequiredService<FeatureCatalog>();
	}

	private static int CountOf<T>(IServiceCollection services) => services.Count(static descriptor => descriptor.ServiceType == typeof(T));

	private static INetTillerBuilder NetTillerOver(ServiceCollection services, ManualTimeProvider? clock = null)
	{
		if (clock is not null)
		{
			_ = services.AddSingleton<TimeProvider>(clock);
		}

		return services.AddNetTiller();
	}

	private static TokenBucketGuard GuardOf(IServiceCollection services)
	{
		ServiceProvider provider = services.BuildServiceProvider();
		return Assert.Single(provider.GetServices<IConnectionGuard>().OfType<TokenBucketGuard>());
	}

	/// <summary>
	/// Verifies that the verbs refuse a missing scope and a missing change, naming the argument.
	/// </summary>
	[Fact]
	public void Verbs_WithoutTheirArguments_Throw()
	{
		// Arrange
		IGovernanceBuilder? missing = null;
		ServiceCollection services = new();
		IGovernanceBuilder? scope = null;
		_ = NetTillerOver(services).ConfigureGovernance(governance => scope = governance);

		// Act
		ArgumentNullException add = Assert.Throws<ArgumentNullException>(() => missing!.AddTokenBucket());
		ArgumentNullException remove = Assert.Throws<ArgumentNullException>(() => missing!.RemoveTokenBucket());
		ArgumentNullException updateScope = Assert.Throws<ArgumentNullException>(() => missing!.UpdateTokenBucket(static _ => { }));
		ArgumentNullException updateChange = Assert.Throws<ArgumentNullException>(() => scope!.UpdateTokenBucket(null!));

		// Assert
		Assert.Equal<string?>(["builder", "builder", "builder", "configure"], [add.ParamName, remove.ParamName, updateScope.ParamName, updateChange.ParamName]);
	}

	/// <summary>
	/// Verifies that the verb records one addition on the governance seam, for the whole container, under the full name of the assembly of the package as owner, and no finding.
	/// </summary>
	[Fact]
	public void AddTokenBucket_RecordsOneAdditionOnTheGovernanceSeamForTheWholeContainerWithoutAFinding()
	{
		// Arrange
		ServiceCollection services = new();
		_ = NetTillerOver(services).ConfigureGovernance(static governance => governance.AddTokenBucket());

		// Act
		FeatureCatalog catalog = CatalogOf(services);
		FeatureRecord record = Assert.Single(catalog.History, static record => record.Key == KEY);

		// Assert
		Assert.Equal("governance", record.Seam);
		Assert.Equal(FeatureAction.Added, record.Action);
		Assert.Equal(FeatureScope.Container, record.Scope);
		Assert.Equal("GoldBull.NetTiller.Resilience", record.Owner);
		Assert.Equal(typeof(TokenBucketOptions).Assembly.GetName().Name, record.Owner);
		Assert.Empty(catalog.Findings);
		Assert.Empty(catalog.OpenProblems);
	}

	/// <summary>
	/// Verifies that the verb registers the validator of the options once and one connection guard, a singleton made by a factory, and that of the governance services of NetTiller.Core it registers the guard and nothing else (no policy, gate, hook, sink or filter).
	/// </summary>
	[Fact]
	public void AddTokenBucket_RegistersTheValidatorAndOneConnectionGuard_AndNoOtherGovernanceService()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder nettiller = NetTillerOver(services);
		HashSet<ServiceDescriptor> before = [.. services];

		// Act
		_ = nettiller.ConfigureGovernance(static governance => governance.AddTokenBucket());
		ServiceDescriptor[] added = [.. services.Where(descriptor => !before.Contains(descriptor))];
		Type[] governance = [.. added.Select(static descriptor => descriptor.ServiceType).Where(static type => string.Equals(type.Namespace, "GoldBull.NetTiller.Core.Governance", StringComparison.Ordinal))];

		// Assert
		Assert.Equal(1, CountOf<IValidateOptions<TokenBucketOptions>>(services));
		Assert.Equal([typeof(IConnectionGuard)], governance);
		ServiceDescriptor guard = Assert.Single(added, static descriptor => descriptor.ServiceType == typeof(IConnectionGuard));
		Assert.Equal(ServiceLifetime.Singleton, guard.Lifetime);
		Assert.NotNull(guard.ImplementationFactory);
	}

	/// <summary>
	/// Verifies that a validator of the options that another package registered before the verb is left where it is and that the verb adds its own beside it, the foreign one first.
	/// </summary>
	[Fact]
	public void AddTokenBucket_AfterAForeignValidatorOfTheOptions_AddsItsOwnValidatorBesideIt()
	{
		// Arrange
		ServiceCollection services = new();
		ForeignValidator foreign = new();
		_ = services.AddSingleton<IValidateOptions<TokenBucketOptions>>(foreign);
		INetTillerBuilder nettiller = NetTillerOver(services);

		// Act
		_ = nettiller.ConfigureGovernance(static governance => governance.AddTokenBucket());
		ServiceDescriptor[] validators = [.. services.Where(static descriptor => descriptor.ServiceType == typeof(IValidateOptions<TokenBucketOptions>))];

		// Assert
		Assert.Equal(2, validators.Length);
		Assert.Same(foreign, validators[0].ImplementationInstance);
		Assert.Equal(typeof(TokenBucketOptionsValidator), validators[1].ImplementationType);
	}

	/// <summary>
	/// Verifies that a second call from the same builder changes nothing: one record, no finding, and the service collection as it was.
	/// </summary>
	[Fact]
	public void AddTokenBucket_CalledTwice_ChangesNothingTheSecondTime()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder nettiller = NetTillerOver(services);
		_ = nettiller.ConfigureGovernance(static governance => governance.AddTokenBucket());
		ServiceDescriptor[] afterTheFirst = [.. services];

		// Act
		_ = nettiller.ConfigureGovernance(static governance => governance.AddTokenBucket());
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		Assert.Single(catalog.History, static record => record.Key == KEY);
		Assert.Empty(catalog.Findings);
		Assert.Empty(catalog.OpenProblems);
		Assert.Equal(afterTheFirst, services);
	}

	/// <summary>
	/// Verifies that a call from a keyed builder is information that the bucket applies to every credential domain, not a problem, and that the options are the ones without a name.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AddTokenBucket_FromAKeyedBuilder_SaysItAppliesToEveryDomainAndUsesTheOptionsWithoutAName()
	{
		// Arrange
		using IHost host = Host.CreateDefaultBuilder()
			.ConfigureServices(static (_, services) => services
				.Configure<TokenBucketOptions>(static options => options.Burst = 7)
				.AddNetTiller(serviceKey: "lab").ConfigureGovernance(static governance => governance.AddTokenBucket()))
			.Build();

		// Act
		await host.StartAsync(Ct);
		FeatureCatalog catalog = host.Services.GetRequiredService<FeatureCatalog>();
		FeatureFinding finding = Assert.Single(catalog.Findings, static finding => finding.Key == KEY);
		int burst = host.Services.GetRequiredService<IOptions<TokenBucketOptions>>().Value.Burst;
		await host.StopAsync(Ct);

		// Assert
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
		Assert.Equal(PACKAGE, finding.Owner);
		Assert.Contains("applies to every credential domain", finding.Text, StringComparison.Ordinal);
		Assert.Equal(7, burst);
		Assert.Empty(catalog.OpenProblems);
	}

	/// <summary>
	/// Verifies that when another package already holds the key of the bucket, the call is a problem of the feature log that names this package, and it registers nothing.
	/// </summary>
	[Fact]
	public void AddTokenBucket_WhenAnotherPackageHoldsTheKey_RecordsAProblemAndRegistersNothing()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = NetTillerOver(services);
		_ = builder.ConfigureGovernance(static governance => governance.RecordFeature(FeatureSeams.GOVERNANCE, KEY, FeatureAction.Added, FeatureScope.Container, "Contoso.Other"));
		HashSet<ServiceDescriptor> before = [.. services];
		_ = builder.ConfigureGovernance(static governance => governance.AddTokenBucket());

		// Act
		FeatureCatalog catalog = CatalogOf(services);
		FeatureFinding problem = Assert.Single(catalog.OpenProblems);

		// Assert
		Assert.Equal(KEY, problem.Key);
		Assert.Equal(PACKAGE, problem.Owner);
		Assert.Equal(FeatureSeverity.Problem, problem.Severity);
		Assert.Equal(problem, Assert.Single(catalog.Findings));
		Assert.Equal("Contoso.Other", Assert.Single(catalog.History, static record => record.Key == KEY).Owner);
		Assert.Equal(0, CountOf<IValidateOptions<TokenBucketOptions>>(services));
		Assert.DoesNotContain(services, descriptor => !before.Contains(descriptor));
	}

	/// <summary>
	/// Verifies that a bucket that was removed can be added again: it is recorded as added twice, registers its set once, and the changes that the earlier bucket had are gone, so the new bucket has the defaults.
	/// </summary>
	[Fact]
	public void AddTokenBucket_AfterTheRemoval_RegistersTheBucketAgainWithTheDefaultOptions()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder nettiller = NetTillerOver(services, new ManualTimeProvider());
		_ = nettiller.ConfigureGovernance(static governance => governance.AddTokenBucket().UpdateTokenBucket(static options => options.Burst = 2).RemoveTokenBucket());

		// Act
		_ = nettiller.ConfigureGovernance(static governance => governance.AddTokenBucket());
		FeatureCatalog catalog = CatalogOf(services);
		IOptions<TokenBucketOptions> options = services.BuildServiceProvider().GetRequiredService<IOptions<TokenBucketOptions>>();

		// Assert
		Assert.Equal(2, catalog.History.Count(static record => record.Key == KEY && record.Action == FeatureAction.Added));
		Assert.Equal(1, CountOf<IValidateOptions<TokenBucketOptions>>(services));
		Assert.Equal(1, CountOf<IConnectionGuard>(services));
		Assert.Equal(5, options.Value.Burst);
		Assert.Empty(catalog.Findings);
		Assert.Empty(catalog.OpenProblems);
	}

	/// <summary>
	/// Verifies that adding the bucket again after the feature log dropped it (and the registrations stayed) registers its set once, not twice: the registrations are one set however often the bucket is added.
	/// </summary>
	[Fact]
	public void AddTokenBucket_AfterTheRecordWasRemoved_RegistersTheBucketOnlyOnce()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder nettiller = NetTillerOver(services);
		_ = nettiller.ConfigureGovernance(static governance => governance.AddTokenBucket());
		_ = nettiller.ConfigureGovernance(static governance => _ = FeatureOperations.Remove(governance, PACKAGE, FeatureSeams.GOVERNANCE, KEY, FeatureScope.Container));

		// Act
		_ = nettiller.ConfigureGovernance(static governance => governance.AddTokenBucket());
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		Assert.Equal(2, catalog.History.Count(static record => record.Key == KEY && record.Action == FeatureAction.Added));
		Assert.Equal(1, CountOf<IValidateOptions<TokenBucketOptions>>(services));
		Assert.Equal(1, CountOf<IConnectionGuard>(services));
		Assert.Equal(1, CountOf<BucketRegistrations>(services));
		Assert.Empty(catalog.Findings);
		Assert.Empty(catalog.OpenProblems);
	}

	/// <summary>
	/// Verifies that a container with no clock of its own still gets a working guard: it reads the system clock, so the burst is allowed and, with a refill interval of an hour, the next attempt is refused. (The telemetry of NetTiller needs the clock, so a container without one has none either.)
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AddTokenBucket_WhenTheContainerHasNoClock_ReadsTheSystemClock()
	{
		// Arrange
		ServiceCollection services = new();
		_ = NetTillerOver(services).ConfigureGovernance(static governance => governance.AddTokenBucket().UpdateTokenBucket(static options =>
		{
			options.Burst = 2;
			options.RefillInterval = TimeSpan.FromHours(1);
		}));
		_ = services.RemoveAll<TimeProvider>();
		_ = services.RemoveAll<NetTillerTelemetry>();
		TokenBucketGuard guard = GuardOf(services);

		// Act
		int allowed = await AllowedInARowAsync(guard, Attempt());

		// Assert
		Assert.Equal(2, allowed);
	}

	/// <summary>
	/// Verifies that a container without the telemetry of NetTiller still gets a working guard, which refuses with the reason code of an empty bucket and counts nothing.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AddTokenBucket_WhenTheContainerHasNoTelemetry_StillRefuses()
	{
		// Arrange
		ServiceCollection services = new();
		_ = NetTillerOver(services, new ManualTimeProvider()).ConfigureGovernance(static governance => governance.AddTokenBucket().UpdateTokenBucket(static options => options.Burst = 1));
		_ = services.RemoveAll<NetTillerTelemetry>();
		TokenBucketGuard guard = GuardOf(services);
		Assert.True((await AskAsync(guard, Attempt())).Allowed);

		// Act
		ConnectionGuardDecision refusal = await AskAsync(guard, Attempt());

		// Assert
		Assert.False(refusal.Allowed);
		Assert.Equal("ratelimit.exhausted", refusal.ReasonCode);
	}

	/// <summary>
	/// Verifies that the guard reads the clock of the container: a clock that the test advances brings the allowance back, with no waiting.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AddTokenBucket_GivesTheGuardTheClockOfTheContainer()
	{
		// Arrange
		ManualTimeProvider clock = new();
		ServiceCollection services = new();
		_ = NetTillerOver(services, clock).ConfigureGovernance(static governance => governance.AddTokenBucket().UpdateTokenBucket(static options =>
		{
			options.Burst = 1;
			options.RefillInterval = TimeSpan.FromSeconds(30);
		}));
		TokenBucketGuard guard = GuardOf(services);
		Assert.True((await AskAsync(guard, Attempt())).Allowed);

		// Act
		bool beforeTheInterval = (await AskAsync(guard, Attempt())).Allowed;
		clock.Advance(TimeSpan.FromSeconds(30));
		bool afterTheInterval = (await AskAsync(guard, Attempt())).Allowed;

		// Assert
		Assert.False(beforeTheInterval);
		Assert.True(afterTheInterval);
	}

	/// <summary>
	/// Verifies that the guard counts its refusals on the meter of NetTiller with the instrument that is named for them, a counter of attempts with no tag, when the container has the telemetry of NetTiller.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AddTokenBucket_CountsRefusalsOnTheMeterOfNetTiller()
	{
		// Arrange
		using MeterCapture meters = new();
		ServiceCollection services = new();
		_ = services.AddSingleton<IMeterFactory>(meters);
		_ = NetTillerOver(services, new ManualTimeProvider()).ConfigureGovernance(static governance => governance.AddTokenBucket().UpdateTokenBucket(static options => options.Burst = 1));
		List<(string Meter, string Name, string? Unit, string Kind, long Value, int Tags)> seen = [];
		using MeterListener listener = new();
		listener.InstrumentPublished = (instrument, subscribed) =>
		{
			if (ReferenceEquals(instrument.Meter.Scope, meters))
			{
				subscribed.EnableMeasurementEvents(instrument);
			}
		};
		listener.SetMeasurementEventCallback<long>((instrument, value, tags, _) => seen.Add((instrument.Meter.Name, instrument.Name, instrument.Unit, instrument.GetType().Name, value, tags.Length)));
		listener.Start();
		TokenBucketGuard guard = GuardOf(services);

		// Act
		_ = await guard.EvaluateAsync(Attempt(), Ct);
		int afterTheAllowance = seen.Count;
		_ = await guard.EvaluateAsync(Attempt(), Ct);

		// Assert
		Assert.Equal(0, afterTheAllowance);
		Assert.Equal(("GoldBull.NetTiller", "nettiller.ratelimit.rejected", "{attempt}", "Counter`1", 1L, 0), Assert.Single(seen));
		Assert.Equal(1, Assert.Single(meters.Of("nettiller.ratelimit.rejected")).Value);
	}

	/// <summary>
	/// Verifies that an invalid value that a change sets fails the start of the host, with the message of the validator and nothing else, and that the defaults start the host.
	/// </summary>
	/// <param name="burst">The burst the change sets.</param>
	/// <param name="expected">The one message that the failure carries, or <see langword="null"/> when the host must start.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(5, null)]
	[InlineData(0, "Burst must be from 1 to 1000.")]
	[InlineData(1001, "Burst must be from 1 to 1000.")]
	public async Task AddTokenBucket_ValidatesTheOptionsWhenTheHostStarts(int burst, string? expected)
	{
		// Arrange
		using IHost host = Host.CreateDefaultBuilder()
			.ConfigureServices((_, services) => services.AddNetTiller().ConfigureGovernance(governance => governance.AddTokenBucket().UpdateTokenBucket(options => options.Burst = burst)))
			.Build();

		// Act
		Exception? failure = await Record.ExceptionAsync(async () => await host.StartAsync(Ct));
		if (failure is null)
		{
			await host.StopAsync(Ct);
		}

		// Assert
		if (expected is null)
		{
			Assert.Null(failure);
		}
		else
		{
			OptionsValidationException invalid = Assert.IsType<OptionsValidationException>(failure);
			Assert.Equal(expected, Assert.Single(invalid.Failures));
		}
	}

	// A validator of the options of the bucket that belongs to another package: it accepts every value.
	private sealed class ForeignValidator : IValidateOptions<TokenBucketOptions>
	{
		public ValidateOptionsResult Validate(string? name, TokenBucketOptions options) => ValidateOptionsResult.Success;
	}

	// A connection guard that belongs to the host: it allows everything.
	private sealed class HostGuard : IConnectionGuard
	{
		public ValueTask<ConnectionGuardDecision> EvaluateAsync(ConnectionAttempt attempt, CancellationToken cancellationToken) => ValueTask.FromResult(ConnectionGuardDecision.Allow());

		public ValueTask ObserveAsync(ConnectionAttempt attempt, ConnectionAttemptOutcome outcome) => ValueTask.CompletedTask;
	}
}
