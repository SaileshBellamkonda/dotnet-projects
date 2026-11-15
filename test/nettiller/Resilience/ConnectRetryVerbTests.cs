// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Hosting;

namespace GoldBull.NetTiller.Resilience;

/// <summary>
/// Tests of <see cref="ConnectRetryBuilderExtensions"/>: the verbs that select the connect retry policy of a credential domain and tune its options, what the container serves afterwards, what the feature log records and under which
/// owner, and what an invalid option does.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConnectRetryVerbTests : IDisposable
{
	private const string PACKAGE = "GoldBull.NetTiller.Resilience";

	private const string NOT_SELECTED = "There was no selected policy of this package to update, so no update was recorded; the options of the credential domain were changed nevertheless.";

	private readonly List<ServiceProvider> _providers = [];

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (ServiceProvider provider in _providers)
		{
			provider.Dispose();
		}
	}

	private static void Domain(NetTillerOptions options)
	{
		options.DeviceType = "linux";
		options.Username = "netops";
		options.Password = "retry-test-password";
	}

	private ServiceProvider Build(IServiceCollection services)
	{
		ServiceProvider provider = services.BuildServiceProvider();
		_providers.Add(provider);
		return provider;
	}

	private static FeatureRecord[] RetryRecords(IEnumerable<FeatureRecord> records) => [.. records.Where(static record => record.Seam == FeatureSeams.CONNECT_RETRY_POLICY)];

	/// <summary>
	/// Verifies that the verb is defined in the assembly of the package, whose name is the owner that it records.
	/// </summary>
	[Fact]
	public void ConnectRetryBuilderExtensions_IsDefinedInTheAssemblyOfThePackage()
	{
		// Act
		string? assembly = typeof(ConnectRetryBuilderExtensions).Assembly.GetName().Name;

		// Assert
		Assert.Equal(PACKAGE, assembly);
	}

	/// <summary>
	/// Verifies that the verb registers the policy of the package over the options of the domain: the attempts, and a wait that doubles from the initial delay up to the maximum without jitter, and that the policy repeats the failures of the
	/// connection and no others.
	/// </summary>
	[Fact]
	public void UseConnectRetryPolicy_RegistersThePackagePolicyOverTheOptionsOfTheDomain()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseConnectRetryPolicy(static options =>
		{
			options.MaxAttempts = 5;
			options.InitialDelay = TimeSpan.FromMilliseconds(100);
			options.MaxDelay = TimeSpan.FromSeconds(1);
			options.JitterPercent = 0;
		});
		ServiceProvider provider = Build(services);

		// Act
		IConnectRetryPolicy policy = provider.GetRequiredService<IConnectRetryPolicy>();

		// Assert
		_ = Assert.IsType<ConnectRetryPolicy>(policy);
		Assert.Equal(5, policy.MaxAttempts);
		Assert.Equal(TimeSpan.FromMilliseconds(100), policy.DelayAfter(1, new DeviceConnectionException("refused")));
		Assert.Equal(TimeSpan.FromMilliseconds(400), policy.DelayAfter(3, new DeviceConnectionException("refused")));
		Assert.True(policy.IsTransient(new DeviceConnectionException("refused")));
		Assert.False(policy.IsTransient(new DeviceAuthenticationException("denied")));
	}

	/// <summary>
	/// Verifies that the verb without a callback registers the policy with the default options, which make one attempt, and that the call replaces the registration of the core.
	/// </summary>
	[Fact]
	public void UseConnectRetryPolicy_WithoutACallback_UsesTheDefaultOptions_AndReplacesTheRegistrationOfTheCore()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseConnectRetryPolicy();
		ServiceProvider provider = Build(services);

		// Act
		IConnectRetryPolicy policy = provider.GetRequiredService<IConnectRetryPolicy>();

		// Assert
		_ = Assert.IsType<ConnectRetryPolicy>(policy);
		Assert.Equal(1, policy.MaxAttempts);
		_ = Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(IConnectRetryPolicy) && !descriptor.IsKeyedService);
	}

	/// <summary>
	/// Verifies that a keyed builder selects the policy of its credential domain only, over the options of that domain, and that every other domain keeps the policy of the core.
	/// </summary>
	[Fact]
	public void UseConnectRetryPolicy_OnAKeyedBuilder_SelectsForThatDomainOnly()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers(Domain);
		_ = services.AddNetTiller(Domain, "lab").UseConnectRetryPolicy(static options => options.MaxAttempts = 4);
		_ = services.AddNetTiller(Domain, "other").UseConnectRetryPolicy(static options => options.MaxAttempts = 3);
		_ = services.AddNetTiller(Domain, "plain");
		ServiceProvider provider = Build(services);

		// Act
		IConnectRetryPolicy unkeyed = provider.GetRequiredService<IConnectRetryPolicy>();
		IConnectRetryPolicy lab = provider.GetRequiredKeyedService<IConnectRetryPolicy>("lab");
		IConnectRetryPolicy other = provider.GetRequiredKeyedService<IConnectRetryPolicy>("other");
		IConnectRetryPolicy plain = provider.GetRequiredKeyedService<IConnectRetryPolicy>("plain");

		// Assert
		Assert.IsNotType<ConnectRetryPolicy>(unkeyed);
		Assert.Equal(1, unkeyed.MaxAttempts);
		Assert.Equal(4, lab.MaxAttempts);
		Assert.Equal(3, other.MaxAttempts);
		Assert.IsNotType<ConnectRetryPolicy>(plain);
		Assert.Equal(1, plain.MaxAttempts);
		string[] domains = ["lab", "other", "plain"];
		foreach (string domain in domains)
		{
			_ = Assert.Single(services, descriptor => descriptor.ServiceType == typeof(IConnectRetryPolicy) && Equals(descriptor.ServiceKey, domain));
		}
	}

	/// <summary>
	/// Verifies that the selection is recorded for the credential domain under the owner of the package, with the name of the policy as the key, for the default domain and for a keyed one, and that nothing is a problem.
	/// </summary>
	[Fact]
	public void UseConnectRetryPolicy_RecordsTheSelectionUnderTheOwnerOfThePackage()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseConnectRetryPolicy();
		_ = services.AddNetTiller(Domain, "lab").UseConnectRetryPolicy();
		ServiceProvider provider = Build(services);

		// Act
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Assert
		Assert.Equal(
			[
				new FeatureRecord(FeatureSeams.CONNECT_RETRY_POLICY, "ConnectRetryPolicy", FeatureAction.Selected, FeatureScope.Domain, null, PACKAGE),
				new FeatureRecord(FeatureSeams.CONNECT_RETRY_POLICY, "ConnectRetryPolicy", FeatureAction.Selected, FeatureScope.Domain, "lab", PACKAGE),
			],
			RetryRecords(catalog.Effective));
		Assert.Empty(catalog.Findings);
	}

	/// <summary>
	/// Verifies that a second selection from the same builder replaces the first and is information, whichever of the two verbs made it.
	/// </summary>
	[Fact]
	public void UseConnectRetryPolicy_AfterAnotherSelection_ReplacesItAsInformation()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseConnectRetryPolicy().UseConnectRetryPolicy<HostPolicy>();
		ServiceProvider provider = Build(services);

		// Act
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		FeatureRecord inForce = Assert.Single(RetryRecords(catalog.Effective));
		FeatureFinding finding = Assert.Single(catalog.Findings);

		// Assert
		Assert.Equal(new FeatureRecord(FeatureSeams.CONNECT_RETRY_POLICY, "HostPolicy", FeatureAction.Replaced, FeatureScope.Domain, null, PACKAGE), inForce);
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
		_ = Assert.IsType<HostPolicy>(provider.GetRequiredService<IConnectRetryPolicy>());
	}

	/// <summary>
	/// Verifies that the generic verb registers the policy of the host, in place of the one the domain had, for the default domain and for a keyed one, records its type name under the owner of the package, and that the keyed
	/// domain's selection leaves the other domain's alone.
	/// </summary>
	[Fact]
	public void UseConnectRetryPolicy_WithAType_RegistersItForTheDomainAndRecordsItsName()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseConnectRetryPolicy<HostPolicy>();
		_ = services.AddNetTiller(Domain, "lab").UseConnectRetryPolicy<OtherHostPolicy>();
		ServiceProvider provider = Build(services);

		// Act
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Assert
		_ = Assert.IsType<HostPolicy>(provider.GetRequiredService<IConnectRetryPolicy>());
		_ = Assert.IsType<OtherHostPolicy>(provider.GetRequiredKeyedService<IConnectRetryPolicy>("lab"));
		_ = Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(IConnectRetryPolicy) && !descriptor.IsKeyedService);
		_ = Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(IConnectRetryPolicy) && Equals(descriptor.ServiceKey, "lab"));
		Assert.Equal(
			[
				new FeatureRecord(FeatureSeams.CONNECT_RETRY_POLICY, "HostPolicy", FeatureAction.Selected, FeatureScope.Domain, null, PACKAGE),
				new FeatureRecord(FeatureSeams.CONNECT_RETRY_POLICY, "OtherHostPolicy", FeatureAction.Selected, FeatureScope.Domain, "lab", PACKAGE),
			],
			RetryRecords(catalog.Effective));
	}

	/// <summary>
	/// Verifies that an update after the selection changes the options the policy is built over, is recorded as an update of the policy of the package under its owner, and is not a problem.
	/// </summary>
	[Fact]
	public void UpdateConnectRetry_AfterTheSelection_ChangesTheOptionsAndRecordsTheUpdate()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseConnectRetryPolicy().UpdateConnectRetry(static options => options.MaxAttempts = 3);
		ServiceProvider provider = Build(services);

		// Act
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		IConnectRetryPolicy policy = provider.GetRequiredService<IConnectRetryPolicy>();

		// Assert
		Assert.Equal(3, policy.MaxAttempts);
		Assert.Empty(catalog.Findings);
		Assert.Equal(
			[
				new FeatureRecord(FeatureSeams.CONNECT_RETRY_POLICY, "ConnectRetryPolicy", FeatureAction.Selected, FeatureScope.Domain, null, PACKAGE),
				new FeatureRecord(FeatureSeams.CONNECT_RETRY_POLICY, "ConnectRetryPolicy", FeatureAction.Updated, FeatureScope.Domain, null, PACKAGE),
			],
			RetryRecords(catalog.History));
	}

	/// <summary>
	/// Verifies that an update from a keyed builder changes the options of that credential domain only.
	/// </summary>
	[Fact]
	public void UpdateConnectRetry_OnAKeyedBuilder_ChangesThatDomainOnly()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseConnectRetryPolicy();
		_ = services.AddNetTiller(Domain, "lab").UseConnectRetryPolicy().UpdateConnectRetry(static options => options.MaxAttempts = 5);
		ServiceProvider provider = Build(services);

		// Act
		IOptionsMonitor<ConnectRetryOptions> options = provider.GetRequiredService<IOptionsMonitor<ConnectRetryOptions>>();

		// Assert
		Assert.Equal(5, options.Get("lab").MaxAttempts);
		Assert.Equal(1, options.CurrentValue.MaxAttempts);
		Assert.Equal(5, provider.GetRequiredKeyedService<IConnectRetryPolicy>("lab").MaxAttempts);
		Assert.Equal(1, provider.GetRequiredService<IConnectRetryPolicy>().MaxAttempts);
		FeatureRecord update = Assert.Single(RetryRecords(provider.GetRequiredService<FeatureCatalog>().History), static record => record.Action == FeatureAction.Updated);
		Assert.Equal("lab", update.Domain);
	}

	/// <summary>
	/// Verifies that an update of a domain that has not selected the policy of the package is a problem of the feature log, because nothing would read the options, and that the options are still changed for a later selection. The finding says
	/// that they were changed, and no update is recorded.
	/// </summary>
	[Fact]
	public void UpdateConnectRetry_WithoutTheSelection_RecordsAProblem()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UpdateConnectRetry(static options => options.MaxAttempts = 3);
		ServiceProvider provider = Build(services);

		// Act
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		FeatureFinding finding = Assert.Single(catalog.Findings);

		// Assert
		Assert.Equal(FeatureSeverity.Problem, finding.Severity);
		Assert.Equal(NOT_SELECTED, finding.Text);
		Assert.Equal(FeatureSeams.CONNECT_RETRY_POLICY, finding.Seam);
		Assert.Equal("ConnectRetryPolicy", finding.Key);
		Assert.Equal(PACKAGE, finding.Owner);
		Assert.DoesNotContain(RetryRecords(catalog.History), static record => record.Action == FeatureAction.Updated);
		Assert.Equal(3, provider.GetRequiredService<IOptionsMonitor<ConnectRetryOptions>>().CurrentValue.MaxAttempts);
		Assert.IsNotType<ConnectRetryPolicy>(provider.GetRequiredService<IConnectRetryPolicy>());
	}

	/// <summary>
	/// Verifies that the selection of one credential domain does not serve another: an update from a keyed builder whose domain selected nothing is a problem of that domain, while the options of that domain alone are changed.
	/// </summary>
	[Fact]
	public void UpdateConnectRetry_OnAKeyedBuilderWithoutItsOwnSelection_RecordsAProblemOfThatDomain()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseConnectRetryPolicy();
		_ = services.AddNetTiller(Domain, "lab").UpdateConnectRetry(static options => options.MaxAttempts = 5);
		ServiceProvider provider = Build(services);

		// Act
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		FeatureFinding finding = Assert.Single(catalog.Findings);
		IOptionsMonitor<ConnectRetryOptions> options = provider.GetRequiredService<IOptionsMonitor<ConnectRetryOptions>>();

		// Assert
		Assert.Equal(NOT_SELECTED, finding.Text);
		Assert.Equal("lab", finding.Domain);
		Assert.DoesNotContain(RetryRecords(catalog.History), static record => record.Action == FeatureAction.Updated);
		Assert.Equal(5, options.Get("lab").MaxAttempts);
		Assert.Equal(1, options.CurrentValue.MaxAttempts);
	}

	/// <summary>
	/// Verifies that an update after a host policy replaced the policy of the package is the same problem: the selection that is in force counts, not one that was made before it.
	/// </summary>
	[Fact]
	public void UpdateConnectRetry_AfterAHostPolicyReplacedThePackagePolicy_RecordsAProblem()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseConnectRetryPolicy().UseConnectRetryPolicy<HostPolicy>().UpdateConnectRetry(static options => options.MaxAttempts = 3);
		ServiceProvider provider = Build(services);

		// Act
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		FeatureFinding problem = Assert.Single(catalog.Findings, static finding => finding.Severity == FeatureSeverity.Problem);

		// Assert
		Assert.Equal(NOT_SELECTED, problem.Text);
		Assert.DoesNotContain(RetryRecords(catalog.History), static record => record.Action == FeatureAction.Updated);
		_ = Assert.IsType<HostPolicy>(provider.GetRequiredService<IConnectRetryPolicy>());
	}

	/// <summary>
	/// Verifies that updates apply in call order after the callback of the selection, and that an invalid value fails the validation of the options at the first resolution of the policy, with a message that names the option.
	/// </summary>
	[Fact]
	public void UpdateConnectRetry_WithAnInvalidValue_FailsTheValidationOfTheOptions()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers(Domain)
			.UseConnectRetryPolicy(static options => options.MaxAttempts = 2)
			.UpdateConnectRetry(static options => options.MaxAttempts = 3)
			.UpdateConnectRetry(static options => options.MaxAttempts = 99);
		ServiceProvider provider = Build(services);

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IConnectRetryPolicy>());

		// Assert
		Assert.Equal("MaxAttempts must be from 1 to 8.", Assert.Single(failure.Failures));
	}

	/// <summary>
	/// Verifies that an invalid value of a keyed credential domain is reported with the domain.
	/// </summary>
	[Fact]
	public void UseConnectRetryPolicy_WithAnInvalidValueInAKeyedDomain_ReportsTheDomain()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers(Domain, "lab").UseConnectRetryPolicy(static options => options.JitterPercent = 101);
		ServiceProvider provider = Build(services);

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredKeyedService<IConnectRetryPolicy>("lab"));

		// Assert
		Assert.Equal("[lab] JitterPercent must be from 0 to 100.", Assert.Single(failure.Failures));
	}

	/// <summary>
	/// Verifies that calling the verb again, from the same or another builder, adds the validator once.
	/// </summary>
	[Fact]
	public void UseConnectRetryPolicy_CalledTwice_RegistersTheValidatorOnce()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseConnectRetryPolicy().UseConnectRetryPolicy();
		_ = services.AddNetTiller(Domain, "lab").UseConnectRetryPolicy();

		// Act
		int validators = services.Count(static descriptor => descriptor.ServiceType == typeof(IValidateOptions<ConnectRetryOptions>));

		// Assert
		Assert.Equal(1, validators);
	}

	/// <summary>
	/// Verifies that an invalid value fails the start of the host when the verb is asked to validate on start, and that the failure names the option.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task UseConnectRetryPolicy_WithValidateOptionsOnStart_AnInvalidValue_FailsTheStartOfTheHost()
	{
		// Arrange
		using IHost host = Host.CreateDefaultBuilder()
			.ConfigureServices(static (context, services) => services.AddNetTillerWithDefaultDrivers(Domain).UseConnectRetryPolicy(static options => options.MaxAttempts = 99, validateOptionsOnStart: true))
			.Build();

		// Act
		OptionsValidationException failure = await Assert.ThrowsAsync<OptionsValidationException>(async () => await host.StartAsync(Ct));

		// Assert
		Assert.Equal("MaxAttempts must be from 1 to 8.", Assert.Single(failure.Failures));
	}

	/// <summary>
	/// Verifies that the validation at start of a keyed credential domain covers the options of that domain, and reports the domain.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task UseConnectRetryPolicy_WithValidateOptionsOnStart_AnInvalidValueInAKeyedDomain_FailsTheStartOfTheHost()
	{
		// Arrange
		using IHost host = Host.CreateDefaultBuilder()
			.ConfigureServices(static (context, services) =>
			{
				_ = services.AddNetTillerWithDefaultDrivers(Domain);
				_ = services.AddNetTiller(Domain, "lab").UseConnectRetryPolicy(static options => options.JitterPercent = 101, validateOptionsOnStart: true);
			})
			.Build();

		// Act
		OptionsValidationException failure = await Assert.ThrowsAsync<OptionsValidationException>(async () => await host.StartAsync(Ct));

		// Assert
		Assert.Equal("[lab] JitterPercent must be from 0 to 100.", Assert.Single(failure.Failures));
	}

	/// <summary>
	/// Verifies that valid options let the host start when the verb is asked to validate on start.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task UseConnectRetryPolicy_WithValidateOptionsOnStart_ValidValues_StartTheHost()
	{
		// Arrange
		using IHost host = Host.CreateDefaultBuilder()
			.ConfigureServices(static (context, services) => services.AddNetTillerWithDefaultDrivers(Domain).UseConnectRetryPolicy(static options => options.MaxAttempts = 3, validateOptionsOnStart: true))
			.Build();

		// Act
		Exception? thrown = await Record.ExceptionAsync(async () => await host.StartAsync(Ct));
		await host.StopAsync(Ct);

		// Assert
		Assert.Null(thrown);
	}

	/// <summary>
	/// Verifies that without the flag an invalid value does not fail the start of the host (it fails when the policy is first resolved), which is the default of the verb.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task UseConnectRetryPolicy_WithoutValidateOptionsOnStart_AnInvalidValue_StartsTheHost()
	{
		// Arrange
		using IHost host = Host.CreateDefaultBuilder()
			.ConfigureServices(static (context, services) => services.AddNetTillerWithDefaultDrivers(Domain).UseConnectRetryPolicy(static options => options.MaxAttempts = 99))
			.Build();

		// Act
		Exception? atStart = await Record.ExceptionAsync(async () => await host.StartAsync(Ct));
		OptionsValidationException onUse = Assert.Throws<OptionsValidationException>(() => host.Services.GetRequiredService<IConnectRetryPolicy>());
		await host.StopAsync(Ct);

		// Assert
		Assert.Null(atStart);
		Assert.Equal("MaxAttempts must be from 1 to 8.", Assert.Single(onUse.Failures));
	}

	/// <summary>
	/// Verifies that the generic verb, asked to validate on start, validates the options of this package for a policy of the host that reads them: an invalid value fails the start of the host.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task UseConnectRetryPolicy_WithATypeAndValidateOptionsOnStart_AnInvalidValue_FailsTheStartOfTheHost()
	{
		// Arrange
		using IHost host = Host.CreateDefaultBuilder()
			.ConfigureServices(static (context, services) =>
			{
				_ = services.Configure<ConnectRetryOptions>(static options => options.MaxAttempts = 99);
				_ = services.AddNetTillerWithDefaultDrivers(Domain).UseConnectRetryPolicy<HostPolicy>(validateOptionsOnStart: true);
			})
			.Build();

		// Act
		OptionsValidationException failure = await Assert.ThrowsAsync<OptionsValidationException>(async () => await host.StartAsync(Ct));

		// Assert
		Assert.Equal("MaxAttempts must be from 1 to 8.", Assert.Single(failure.Failures));
	}

	/// <summary>
	/// Verifies that the generic verb validates the options of a keyed credential domain at start, and reports the domain.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task UseConnectRetryPolicy_WithATypeAndValidateOptionsOnStart_AnInvalidValueInAKeyedDomain_FailsTheStartOfTheHost()
	{
		// Arrange
		using IHost host = Host.CreateDefaultBuilder()
			.ConfigureServices(static (context, services) =>
			{
				_ = services.Configure<ConnectRetryOptions>("lab", static options => options.JitterPercent = 101);
				_ = services.AddNetTillerWithDefaultDrivers(Domain);
				_ = services.AddNetTiller(Domain, "lab").UseConnectRetryPolicy<HostPolicy>(validateOptionsOnStart: true);
			})
			.Build();

		// Act
		OptionsValidationException failure = await Assert.ThrowsAsync<OptionsValidationException>(async () => await host.StartAsync(Ct));

		// Assert
		Assert.Equal("[lab] JitterPercent must be from 0 to 100.", Assert.Single(failure.Failures));
	}

	/// <summary>
	/// Verifies that the generic verb without the flag validates nothing at start: a host with an invalid value in the options of this package starts, and the policy of the host is the one in force.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task UseConnectRetryPolicy_WithATypeAndWithoutValidateOptionsOnStart_AnInvalidValue_StartsTheHost()
	{
		// Arrange
		using IHost host = Host.CreateDefaultBuilder()
			.ConfigureServices(static (context, services) =>
			{
				_ = services.Configure<ConnectRetryOptions>(static options => options.MaxAttempts = 99);
				_ = services.AddNetTillerWithDefaultDrivers(Domain).UseConnectRetryPolicy<HostPolicy>();
			})
			.Build();

		// Act
		Exception? atStart = await Record.ExceptionAsync(async () => await host.StartAsync(Ct));
		IConnectRetryPolicy policy = host.Services.GetRequiredService<IConnectRetryPolicy>();
		await host.StopAsync(Ct);

		// Assert
		Assert.Null(atStart);
		_ = Assert.IsType<HostPolicy>(policy);
	}

	/// <summary>
	/// Verifies that an update before the selection is a problem of the feature log, because nothing selected the policy yet to read the options, even when the selection follows; the options still carry the update.
	/// </summary>
	[Fact]
	public void UpdateConnectRetry_BeforeTheSelection_RecordsAProblem_EvenWhenTheSelectionFollows()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UpdateConnectRetry(static options => options.MaxAttempts = 3).UseConnectRetryPolicy();
		ServiceProvider provider = Build(services);

		// Act
		FeatureFinding finding = Assert.Single(provider.GetRequiredService<FeatureCatalog>().Findings);
		IConnectRetryPolicy policy = provider.GetRequiredService<IConnectRetryPolicy>();

		// Assert
		Assert.Equal(FeatureSeverity.Problem, finding.Severity);
		Assert.Equal(NOT_SELECTED, finding.Text);
		Assert.Equal(PACKAGE, finding.Owner);
		_ = Assert.IsType<ConnectRetryPolicy>(policy);
		Assert.Equal(3, policy.MaxAttempts);
	}

	/// <summary>
	/// Verifies that the verbs refuse a missing builder and a missing callback.
	/// </summary>
	[Fact]
	public void Verbs_WithMissingArguments_Throw()
	{
		// Arrange
		INetTillerBuilder missing = null!;
		INetTillerBuilder builder = new ServiceCollection().AddNetTillerWithDefaultDrivers(Domain);

		// Act
		ArgumentNullException use = Assert.Throws<ArgumentNullException>(() => missing.UseConnectRetryPolicy());
		ArgumentNullException useOfType = Assert.Throws<ArgumentNullException>(() => missing.UseConnectRetryPolicy<HostPolicy>());
		ArgumentNullException updateBuilder = Assert.Throws<ArgumentNullException>(() => missing.UpdateConnectRetry(static _ => { }));
		ArgumentNullException updateDelegate = Assert.Throws<ArgumentNullException>(() => builder.UpdateConnectRetry(null!));

		// Assert
		Assert.Equal("builder", use.ParamName);
		Assert.Equal("builder", useOfType.ParamName);
		Assert.Equal("builder", updateBuilder.ParamName);
		Assert.Equal("configure", updateDelegate.ParamName);
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class HostPolicy : IConnectRetryPolicy
	{
		public int MaxAttempts => 2;

		public bool IsTransient(Exception exception) => exception is DeviceConnectionException;

		public TimeSpan DelayAfter(int attempt, Exception failure) => TimeSpan.Zero;
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class OtherHostPolicy : IConnectRetryPolicy
	{
		public int MaxAttempts => 3;

		public bool IsTransient(Exception exception) => false;

		public TimeSpan DelayAfter(int attempt, Exception failure) => TimeSpan.Zero;
	}
}
