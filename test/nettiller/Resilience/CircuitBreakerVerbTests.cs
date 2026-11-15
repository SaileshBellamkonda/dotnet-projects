// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace GoldBull.NetTiller.Resilience;

/// <summary>
/// Tests of the verb that adds the circuit breaker to the connection guards of a container: what it records in the feature log (one record, its own), what it registers (the validator, the validation of the options when the host starts and the guard, each as a descriptor
/// of its own, and no binding of a configuration section), the options it reads (the defaults, what a host configures with the options pattern or with the update verb, an invalid value that fails the start), the position of the guard among the others and the clock it
/// reads, and what a second call, a call from a keyed builder and a key that another package holds do.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CircuitBreakerVerbTests
{
	private const string PACKAGE = "GoldBull.NetTiller.Resilience";

	private const string KEY = "circuit-breaker";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static FeatureCatalog CatalogOf(IServiceCollection services)
	{
		using ServiceProvider provider = services.BuildServiceProvider();
		return provider.GetRequiredService<FeatureCatalog>();
	}

	// No configuration is registered: the breaker binds no section, so the container needs none.
	private static ServiceCollection Fresh(out INetTillerBuilder nettiller)
	{
		ServiceCollection services = new();
		nettiller = services.AddNetTiller();
		return services;
	}

	private static IHost HostWith(Action<CircuitBreakerOptions>? configure = null, string? domain = null) =>
		Host.CreateDefaultBuilder()
			.ConfigureServices((context, services) => services.AddNetTiller(serviceKey: domain).ConfigureGovernance(governance =>
			{
				_ = governance.AddCircuitBreaker();
				if (configure is not null)
				{
					_ = governance.UpdateCircuitBreaker(configure);
				}
			}))
			.Build();

	private static string NameOf(Type type) => type.IsGenericType ? type.Name[..type.Name.IndexOf('`', StringComparison.Ordinal)] + "<" + string.Join(',', type.GetGenericArguments().Select(NameOf)) + ">" : type.Name;

	private static CircuitBreakerOptions OptionsOf(IServiceCollection services)
	{
		using ServiceProvider provider = services.BuildServiceProvider();
		return provider.GetRequiredService<IOptions<CircuitBreakerOptions>>().Value;
	}

	/// <summary>
	/// Verifies that the verb returns the scope it was called on, so a verb can follow it in a chain.
	/// </summary>
	[Fact]
	public void AddCircuitBreaker_ReturnsTheScopeItWasCalledOn()
	{
		// Arrange
		_ = Fresh(out INetTillerBuilder nettiller);
		IGovernanceBuilder? scope = null;
		IGovernanceBuilder? returned = null;

		// Act
		_ = nettiller.ConfigureGovernance(governance =>
		{
			scope = governance;
			returned = governance.AddCircuitBreaker();
		});

		// Assert
		Assert.NotNull(scope);
		Assert.Same(scope, returned);
	}

	/// <summary>
	/// Verifies that the verb refuses a missing scope.
	/// </summary>
	[Fact]
	public void AddCircuitBreaker_WithoutABuilder_Throws()
	{
		// Arrange
		IGovernanceBuilder? builder = null;

		// Act
		ArgumentNullException failure = Assert.Throws<ArgumentNullException>(() => builder!.AddCircuitBreaker());

		// Assert
		Assert.Equal("builder", failure.ParamName);
	}

	/// <summary>
	/// Verifies that the owner of the verbs is the full name of the assembly of the package, as a fixed literal.
	/// </summary>
	[Fact]
	public void TheOwner_IsTheFullNameOfTheAssembly()
	{
		// Arrange and Act
		string assembly = typeof(CircuitBreakerBuilderExtensions).Assembly.GetName().Name!;

		// Assert
		Assert.Equal("GoldBull.NetTiller.Resilience", CircuitBreakerBuilderExtensions.OWNER);
		Assert.Equal(CircuitBreakerBuilderExtensions.OWNER, assembly);
		Assert.Equal("circuit-breaker", CircuitBreakerBuilderExtensions.CIRCUIT_BREAKER_KEY);
	}

	/// <summary>
	/// Verifies that the verb records one addition on the governance seam, for the whole container, under the full name of the assembly of the package as owner, and no finding and no open problem of any key.
	/// </summary>
	[Fact]
	public void AddCircuitBreaker_RecordsOneAdditionOnTheGovernanceSeamForTheWholeContainerWithoutAFinding()
	{
		// Arrange
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		_ = nettiller.ConfigureGovernance(static governance => governance.AddCircuitBreaker());

		// Act
		FeatureCatalog catalog = CatalogOf(services);
		FeatureRecord record = Assert.Single(catalog.History, static record => record.Key == KEY);

		// Assert
		Assert.Equal("governance", record.Seam);
		Assert.Equal(FeatureAction.Added, record.Action);
		Assert.Equal(FeatureScope.Container, record.Scope);
		Assert.Equal(PACKAGE, record.Owner);
		Assert.Empty(catalog.Findings);
		Assert.Empty(catalog.OpenProblems);
	}

	/// <summary>
	/// Verifies what the verb registers: the guard as a factory of the contract of a connection guard, the validator of the options, and the record that the verb keeps of them, each as a descriptor of its own, and at most one registration besides these, the one that
	/// validates the options when the host starts (the framework's own); no descriptor holds an instance but the record, and none binds a configuration section (no configuration of the options is registered at all).
	/// </summary>
	[Fact]
	public void AddCircuitBreaker_RegistersTheGuardTheValidatorAndTheRecordAndBindsNoSection()
	{
		// Arrange
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		HashSet<ServiceDescriptor> before = [.. services];

		// Act
		_ = nettiller.ConfigureGovernance(static governance => governance.AddCircuitBreaker());
		ServiceDescriptor[] descriptors = [.. services.Where(descriptor => !before.Contains(descriptor))];
		string[] own = [.. descriptors.Select(static descriptor => NameOf(descriptor.ServiceType)).Where(static name => name is "CircuitBreakerRegistrations" or "IConnectionGuard" or "IValidateOptions<CircuitBreakerOptions>").Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(["CircuitBreakerRegistrations", "IConnectionGuard", "IValidateOptions<CircuitBreakerOptions>"], own);
		Assert.InRange(descriptors.Length - own.Length, 0, 1);
		ServiceDescriptor guard = Assert.Single(descriptors, static descriptor => descriptor.ServiceType == typeof(IConnectionGuard));
		Assert.Equal(ServiceLifetime.Singleton, guard.Lifetime);
		Assert.NotNull(guard.ImplementationFactory);
		ServiceDescriptor marker = Assert.Single(descriptors, static descriptor => descriptor.ImplementationInstance is not null);
		Assert.IsType<CircuitBreakerRegistrations>(marker.ImplementationInstance);
		Assert.Equal([typeof(CircuitBreakerOptionsValidator)], descriptors.Select(static descriptor => descriptor.ImplementationType).OfType<Type>());
		Assert.DoesNotContain(descriptors, static descriptor => descriptor.ServiceType == typeof(IConfigureOptions<CircuitBreakerOptions>));
		Assert.DoesNotContain(descriptors, static descriptor => descriptor.ServiceType == typeof(IOptionsChangeTokenSource<CircuitBreakerOptions>));
	}

	/// <summary>
	/// Verifies that a second call changes nothing and says nothing: the same registrations, one record, and neither a finding nor an open problem.
	/// </summary>
	[Fact]
	public void AddCircuitBreaker_Twice_ChangesNothingTheSecondTimeAndSaysNothing()
	{
		// Arrange
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		_ = nettiller.ConfigureGovernance(static governance => governance.AddCircuitBreaker());
		ServiceDescriptor[] first = [.. services];

		// Act
		_ = nettiller.ConfigureGovernance(static governance => governance.AddCircuitBreaker());
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		Assert.True(first.SequenceEqual(services, ReferenceEqualityComparer.Instance));
		Assert.Single(catalog.History, static record => record.Key == KEY);
		Assert.Empty(catalog.Findings);
		Assert.Empty(catalog.OpenProblems);
	}

	/// <summary>
	/// Verifies that the calls from a keyed builder (the addition and the update) are information that the breaker applies to every credential domain, one finding for each call and none a problem, and that the options they set are the ones without a name.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AddCircuitBreaker_FromAKeyedBuilder_SaysItAppliesToEveryDomainAndHoldsTheOptionsWithoutAName()
	{
		// Arrange
		using IHost host = HostWith(static options => options.FailureThreshold = 9, domain: "lab");

		// Act
		await host.StartAsync(Ct);
		FeatureCatalog catalog = host.Services.GetRequiredService<FeatureCatalog>();
		FeatureFinding[] findings = [.. catalog.Findings];
		int threshold = host.Services.GetRequiredService<IOptions<CircuitBreakerOptions>>().Value.FailureThreshold;
		await host.StopAsync(Ct);

		// Assert
		Assert.Equal(2, findings.Length);
		Assert.All(findings, static finding =>
		{
			Assert.Equal(KEY, finding.Key);
			Assert.Equal(FeatureSeverity.Information, finding.Severity);
			Assert.Equal(PACKAGE, finding.Owner);
			Assert.Contains("applies to every credential domain", finding.Text, StringComparison.Ordinal);
		});
		Assert.Empty(catalog.OpenProblems);
		Assert.Equal(9, threshold);
	}

	/// <summary>
	/// Verifies that when another package already holds the key of the breaker, the call is a problem of the feature log that names this package, and it adds no service at all.
	/// </summary>
	[Fact]
	public void AddCircuitBreaker_WhenAnotherPackageHoldsTheKey_RecordsAProblemAndAddsNoService()
	{
		// Arrange
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		_ = nettiller.ConfigureGovernance(static governance => governance.RecordFeature(FeatureSeams.GOVERNANCE, KEY, FeatureAction.Added, FeatureScope.Container, "Contoso.Other"));
		HashSet<ServiceDescriptor> before = [.. services];
		_ = nettiller.ConfigureGovernance(static governance => governance.AddCircuitBreaker());

		// Act
		FeatureCatalog catalog = CatalogOf(services);
		FeatureFinding problem = Assert.Single(catalog.OpenProblems);

		// Assert
		Assert.Equal(KEY, problem.Key);
		Assert.Equal(PACKAGE, problem.Owner);
		Assert.Equal(FeatureSeverity.Problem, problem.Severity);
		Assert.Equal(problem, Assert.Single(catalog.Findings));
		Assert.Equal("Contoso.Other", Assert.Single(catalog.History, static record => record.Key == KEY).Owner);
		Assert.DoesNotContain(services, descriptor => !before.Contains(descriptor));
	}

	/// <summary>
	/// Verifies the options that apply when nothing is configured, as literals: five failures, thirty seconds and 16384 devices.
	/// </summary>
	[Fact]
	public void AddCircuitBreaker_WithNothingConfigured_UsesTheDefaults()
	{
		// Arrange
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		_ = nettiller.ConfigureGovernance(static governance => governance.AddCircuitBreaker());

		// Act
		CircuitBreakerOptions options = OptionsOf(services);

		// Assert
		Assert.Equal(5, options.FailureThreshold);
		Assert.Equal(TimeSpan.FromSeconds(30), options.Cooldown);
		Assert.Equal(16384, options.MaxTrackedDevices);
	}

	/// <summary>
	/// Verifies that the breaker binds no section of the configuration: a container whose configuration holds keys in the places a section would be looked for keeps the defaults, so the section is not a contract of the package.
	/// </summary>
	[Fact]
	public void AddCircuitBreaker_ReadsNoSectionOfTheConfiguration()
	{
		// Arrange
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		_ = services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
		{
			["NetTiller:Resilience:CircuitBreaker:FailureThreshold"] = "7",
			["NetTiller:Resilience:CircuitBreakerOptions:FailureThreshold"] = "7",
			["NetTiller:Resilience:FailureThreshold"] = "7",
			["CircuitBreaker:FailureThreshold"] = "7",
			["FailureThreshold"] = "7",
		}).Build());
		_ = nettiller.ConfigureGovernance(static governance => governance.AddCircuitBreaker());

		// Act
		CircuitBreakerOptions options = OptionsOf(services);

		// Assert
		Assert.Equal(5, options.FailureThreshold);
	}

	/// <summary>
	/// Verifies that a host configures the options with the options pattern as it does any others, and that an update of the verb is applied after it: the host sets a threshold of seven and a cooldown of two minutes, an update sets the threshold to nine, and the options read nine and two minutes.
	/// </summary>
	[Fact]
	public void AddCircuitBreaker_ReadsWhatAHostConfiguresWithTheOptionsPattern_AndTheUpdateWinsOverIt()
	{
		// Arrange
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		_ = services.Configure<CircuitBreakerOptions>(static options =>
		{
			options.FailureThreshold = 7;
			options.Cooldown = TimeSpan.FromMinutes(2);
		});
		_ = nettiller.ConfigureGovernance(static governance => governance.AddCircuitBreaker().UpdateCircuitBreaker(static options => options.FailureThreshold = 9));

		// Act
		CircuitBreakerOptions options = OptionsOf(services);

		// Assert
		Assert.Equal(9, options.FailureThreshold);
		Assert.Equal(TimeSpan.FromMinutes(2), options.Cooldown);
		Assert.Equal(16384, options.MaxTrackedDevices);
	}

	/// <summary>
	/// Verifies that an invalid value set with the update verb fails the start of the host, with the message of the validator and nothing else, whatever the value.
	/// </summary>
	/// <param name="option">The name of the option.</param>
	/// <param name="value">The text of the value.</param>
	/// <param name="message">The one failure that the validation reports.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("FailureThreshold", "0", "FailureThreshold must be from 1 to 100.")]
	[InlineData("FailureThreshold", "2147483647", "FailureThreshold must be from 1 to 100.")]
	[InlineData("Cooldown", "00:00:00", "Cooldown must be greater than zero and at most one hour.")]
	[InlineData("Cooldown", "1.00:00:00", "Cooldown must be greater than zero and at most one hour.")]
	[InlineData("MaxTrackedDevices", "0", "MaxTrackedDevices must be from 1 to 100000.")]
	[InlineData("MaxTrackedDevices", "100001", "MaxTrackedDevices must be from 1 to 100000.")]
	public async Task AddCircuitBreaker_WithAnInvalidValue_FailsTheStartOfTheHost(string option, string value, string message)
	{
		// Arrange
		using IHost host = HostWith(options =>
		{
			switch (option)
			{
				case "FailureThreshold":
					options.FailureThreshold = int.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
					break;
				case "Cooldown":
					options.Cooldown = TimeSpan.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
					break;
				default:
					options.MaxTrackedDevices = int.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
					break;
			}
		});

		// Act
		OptionsValidationException failure = await Assert.ThrowsAsync<OptionsValidationException>(async () => await host.StartAsync(Ct));

		// Assert
		Assert.Equal(message, Assert.Single(failure.Failures));
	}

	/// <summary>
	/// Verifies that a host with nothing configured starts: the defaults validate.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AddCircuitBreaker_WithNothingConfigured_StartsTheHost()
	{
		// Arrange
		using IHost host = HostWith();

		// Act
		Exception? thrown = await Record.ExceptionAsync(async () => await host.StartAsync(Ct));
		await host.StopAsync(Ct);

		// Assert
		Assert.Null(thrown);
	}

	/// <summary>
	/// Verifies that the registration helper is idempotent on its own: called twice on one collection, as it is when the feature log was changed without the verb, it registers one set of services and not two.
	/// </summary>
	[Fact]
	public void RegisterBreaker_CalledTwice_RegistersOneSetOfServices()
	{
		// Arrange
		ServiceCollection services = new();
		CircuitBreakerBuilderExtensions.RegisterBreaker(services);
		int once = services.Count;

		// Act
		CircuitBreakerBuilderExtensions.RegisterBreaker(services);

		// Assert
		Assert.Equal(once, services.Count);
		Assert.Equal(1, services.Count(static descriptor => descriptor.ServiceType == typeof(IConnectionGuard)));
		Assert.Equal(1, services.Count(static descriptor => descriptor.ServiceType == typeof(CircuitBreakerRegistrations)));
	}

	/// <summary>
	/// Verifies that the guard is a connection guard of the container, in the position of the call among the guards: the guards added before it come first and those added after it last, and it is one instance for every resolution.
	/// </summary>
	[Fact]
	public void AddCircuitBreaker_RegistersTheGuardAtThePositionOfTheCall()
	{
		// Arrange
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		_ = nettiller.ConfigureGovernance(static governance => governance.AddConnectionGuard<EarlierGuard>().AddCircuitBreaker().AddConnectionGuard<LaterGuard>());
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		IConnectionGuard[] guards = [.. provider.GetServices<IConnectionGuard>()];
		IConnectionGuard[] again = [.. provider.GetServices<IConnectionGuard>()];

		// Assert
		Assert.Equal(["EarlierGuard", "CircuitBreakerGuard", "LaterGuard"], guards.Select(static guard => guard.GetType().Name));
		Assert.Same(guards[1], again[1]);
	}

	/// <summary>
	/// Verifies that the guard reads the clock of the container: with the clock of a test registered, a circuit opens at once (a threshold of one) and lets the probe through only when that clock has advanced by the cooldown.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TheGuard_ReadsTheClockOfTheContainer()
	{
		// Arrange
		ManualTimeProvider time = new();
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		_ = services.AddSingleton<TimeProvider>(time);
		_ = nettiller.ConfigureGovernance(static governance => governance.AddCircuitBreaker().UpdateCircuitBreaker(static options => options.FailureThreshold = 1));
		using ServiceProvider provider = services.BuildServiceProvider();
		IConnectionGuard guard = provider.GetServices<IConnectionGuard>().Single();
		await guard.ObserveAsync(CircuitBreakerFixtures.Attempt(), CircuitBreakerFixtures.ConnectFailed());

		// Act
		ConnectionGuardDecision before = await guard.EvaluateAsync(CircuitBreakerFixtures.Attempt(), Ct);
		time.Advance(TimeSpan.FromSeconds(30));
		ConnectionGuardDecision after = await guard.EvaluateAsync(CircuitBreakerFixtures.Attempt(), Ct);

		// Assert
		Assert.False(before.Allowed);
		Assert.True(after.Allowed);
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class EarlierGuard : IConnectionGuard
	{
		public ValueTask<ConnectionGuardDecision> EvaluateAsync(ConnectionAttempt attempt, CancellationToken cancellationToken) => ValueTask.FromResult(ConnectionGuardDecision.Allow());

		public ValueTask ObserveAsync(ConnectionAttempt attempt, ConnectionAttemptOutcome outcome) => ValueTask.CompletedTask;
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class LaterGuard : IConnectionGuard
	{
		public ValueTask<ConnectionGuardDecision> EvaluateAsync(ConnectionAttempt attempt, CancellationToken cancellationToken) => ValueTask.FromResult(ConnectionGuardDecision.Allow());

		public ValueTask ObserveAsync(ConnectionAttempt attempt, ConnectionAttemptOutcome outcome) => ValueTask.CompletedTask;
	}
}
