// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// Tests of <see cref="NetTillerBuilderExtensions.UseActorProvider{T}"/> and its instance overload: the provider is registered as the only one, the client asks it, it is shared by every credential domain, the selection is
/// exclusive and shows in the feature log under the owner of NetTiller.Core, and the feature-verb contract holds for both verbs.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class UseActorProviderTests : IDisposable
{
	private const string OWNER = "GoldBull.NetTiller.Core.Tests";

	private const string CORE_OWNER = "GoldBull.NetTiller.Core";

	private static readonly DeviceTarget _target = new("device.example.com");

	private readonly ManualTimeProvider _time = new();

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
		options.Password = TestSessions.PASSWORD;
		options.SessionAcquireTimeout = TimeSpan.Zero;
	}

	private ScriptedTransportFactory Scripted() => new("ssh", _time)
	{
		ConfigureLinux = static shell => shell.Outputs["uname -r"] = ["6.8.0-generic"],
	};

	private ServiceCollection NewServices()
	{
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(_time);
		return services;
	}

	private ServiceProvider Build(IServiceCollection services)
	{
		ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
		_providers.Add(provider);
		return provider;
	}

	/// <summary>
	/// Verifies that the generic overload registers the type as the only provider, that the container creates it as a singleton, and that the client asks it: the policy sees the actor the provider gave.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task UseActorProvider_OfAType_RegistersTheTypeAsTheOnlyProvider_AndTheClientAsksIt()
	{
		// Arrange
		RecordingCommandPolicy policy = new();
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), Scripted()).UseActorProvider<ConstantProvider>().ConfigureGovernance(governance => governance.AddCommandPolicy(policy));
		using ServiceProvider provider = Build(services);

		// Act
		_ = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(_target, "uname -r", cancellationToken: Ct);

		// Assert
		ServiceDescriptor descriptor = Assert.Single(services, static candidate => candidate.ServiceType == typeof(IActorProvider));
		Assert.Equal(typeof(ConstantProvider), descriptor.ImplementationType);
		Assert.Equal(ServiceLifetime.Singleton, descriptor.Lifetime);
		Assert.Same(provider.GetRequiredService<IActorProvider>(), provider.GetRequiredService<IActorProvider>());
		Assert.Equal("service-account", Assert.Single(policy.Contexts).Actor?.Id);
	}

	/// <summary>
	/// Verifies that the instance overload hands the container that instance, and that the client asks it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task UseActorProvider_OfAnInstance_RegistersThatInstance_AndTheClientAsksIt()
	{
		// Arrange
		ConstantProvider instance = new();
		RecordingCommandPolicy policy = new();
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), Scripted()).UseActorProvider(instance).ConfigureGovernance(governance => governance.AddCommandPolicy(policy));
		using ServiceProvider provider = Build(services);

		// Act
		_ = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(_target, "uname -r", cancellationToken: Ct);

		// Assert
		ServiceDescriptor descriptor = Assert.Single(services, static candidate => candidate.ServiceType == typeof(IActorProvider));
		Assert.Same(instance, descriptor.ImplementationInstance);
		Assert.Equal(1, instance.Calls);
		Assert.Equal("service-account", Assert.Single(policy.Contexts).Actor?.Id);
	}

	/// <summary>
	/// Verifies that a client with no provider selected runs as it always did, with no actor.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AddNetTiller_WithoutAProvider_HasNoActorProvider_AndTheCallIsAnonymous()
	{
		// Arrange
		RecordingCommandPolicy policy = new();
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), Scripted()).ConfigureGovernance(governance => governance.AddCommandPolicy(policy));
		using ServiceProvider provider = Build(services);

		// Act
		_ = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(_target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Null(provider.GetService<IActorProvider>());
		Assert.Null(Assert.Single(policy.Contexts).Actor);
	}

	/// <summary>
	/// Verifies that a second selection replaces the first: one registration is left, it is the second, and the feature log records it as a replacement under the owner of NetTiller.Core, for the whole container.
	/// </summary>
	[Fact]
	public void UseActorProvider_Twice_ReplacesTheEarlierProvider_AndTheFeatureLogRecordsIt()
	{
		// Arrange
		ServiceCollection services = NewServices();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseActorProvider<ConstantProvider>().UseActorProvider<OtherProvider>();
		using ServiceProvider provider = Build(services);

		// Assert
		ServiceDescriptor descriptor = Assert.Single(services, static candidate => candidate.ServiceType == typeof(IActorProvider));
		Assert.Equal(typeof(OtherProvider), descriptor.ImplementationType);
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		FeatureRecord effective = Assert.Single(catalog.Effective, static record => record.Seam == FeatureSeams.ACTOR_PROVIDER);
		Assert.Equal(nameof(OtherProvider), effective.Key);
		Assert.Equal(FeatureScope.Container, effective.Scope);
		Assert.Equal(CORE_OWNER, effective.Owner);
		Assert.Contains(catalog.History, static record => record.Seam == FeatureSeams.ACTOR_PROVIDER && record.Key == nameof(ConstantProvider));
		Assert.DoesNotContain(catalog.Findings, static finding => finding.Seam == FeatureSeams.ACTOR_PROVIDER && finding.Severity == FeatureSeverity.Problem);
	}

	/// <summary>
	/// Verifies that the provider belongs to the whole container: a selection from the builder of a credential domain is the provider of every domain, and the client of another domain asks it too.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task UseActorProvider_FromAKeyedBuilder_ServesEveryCredentialDomain()
	{
		// Arrange
		RecordingCommandPolicy policy = new();
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), Scripted()).ConfigureGovernance(governance => governance.AddCommandPolicy(policy));
		_ = services.AddNetTiller(Domain, serviceKey: "lab").UseActorProvider<ConstantProvider>();
		using ServiceProvider provider = Build(services);

		// Act
		_ = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(_target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Equal("service-account", Assert.Single(policy.Contexts).Actor?.Id);
		FeatureRecord effective = Assert.Single(provider.GetRequiredService<FeatureCatalog>().Effective, static record => record.Seam == FeatureSeams.ACTOR_PROVIDER);
		Assert.Equal(FeatureScope.Container, effective.Scope);
	}

	/// <summary>
	/// Verifies that a selection from two builders is reported as a problem by the feature log, as for the other exclusive seams of the whole container.
	/// </summary>
	[Fact]
	public void UseActorProvider_FromTwoBuilders_RecordsAProblem()
	{
		// Arrange
		ServiceCollection services = NewServices();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseActorProvider<ConstantProvider>();
		_ = services.AddNetTiller(Domain, serviceKey: "lab").UseActorProvider<OtherProvider>();
		using ServiceProvider provider = Build(services);

		// Assert
		Assert.Contains(provider.GetRequiredService<FeatureCatalog>().Findings, static finding => finding.Seam == FeatureSeams.ACTOR_PROVIDER && finding.Severity == FeatureSeverity.Problem);
	}

	/// <summary>
	/// Verifies that the arguments of the verbs are checked.
	/// </summary>
	[Fact]
	public void Arguments_AreChecked()
	{
		// Arrange
		INetTillerBuilder builder = NewServices().AddNetTillerWithDefaultDrivers(Domain);

		// Act and Assert
		_ = Assert.Throws<ArgumentNullException>(static () => NetTillerBuilderExtensions.UseActorProvider<ConstantProvider>(null!));
		_ = Assert.Throws<ArgumentNullException>(static () => NetTillerBuilderExtensions.UseActorProvider(null!, new ConstantProvider()));
		_ = Assert.Throws<ArgumentNullException>(() => builder.UseActorProvider(null!));
	}

	/// <summary>
	/// Verifies that the feature-verb contract for exclusive seams holds for both verbs: a second selection replaces what the first owned, with the registrations it owned, each verb being the replacing one in one of the runs.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task UseActorProvider_OfATypeAndOfAnInstance_EachReplacesWhatThePreviousSelectionOwned() =>
		FeatureVerbContractScenarios.Find("Use_OnAnExclusiveSeam_ReplacesWhatThePreviousSelectionOwned").RunAsync(new ActorProviderHarness(nameof(ConstantProvider), nameof(OtherProvider)), Ct);

	/// <summary>
	/// Verifies the same contract with the instance overload as the first selection.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task UseActorProvider_OfAnInstanceThenAType_EachReplacesWhatThePreviousSelectionOwned() =>
		FeatureVerbContractScenarios.Find("Use_OnAnExclusiveSeam_ReplacesWhatThePreviousSelectionOwned").RunAsync(new ActorProviderHarness(nameof(InstanceProvider), nameof(ConstantProvider)), Ct);

	private sealed class ActorProviderHarness(params IReadOnlyList<string> keys) : IFeatureVerbContractHarness
	{
		public IReadOnlyList<FeatureVerbSet> VerbSets { get; } =
		[
			new()
			{
				Seam = FeatureSeams.ACTOR_PROVIDER,
				Scope = FeatureScope.Container,
				Keys = keys,
				Use = static (builder, key) => _ = key switch
				{
					nameof(ConstantProvider) => builder.UseActorProvider<ConstantProvider>(),
					nameof(OtherProvider) => builder.UseActorProvider<OtherProvider>(),
					nameof(InstanceProvider) => builder.UseActorProvider(new InstanceProvider()),
					_ => throw new ArgumentOutOfRangeException(nameof(key), key, "Unknown provider."),
				},
				Owns = static (services, key, _) => services.Any(descriptor => descriptor.ServiceType == typeof(IActorProvider) && !descriptor.IsKeyedService && string.Equals((descriptor.ImplementationType ?? descriptor.ImplementationInstance?.GetType())?.Name, key, StringComparison.Ordinal)),
			},
		];

		public INetTillerBuilder CreateBuilder(IServiceCollection services, string? domain) => services.AddNetTiller(serviceKey: domain);

		public FeatureCatalog ReadCatalog(IServiceCollection services)
		{
			using ServiceProvider provider = services.BuildServiceProvider();
			return provider.GetRequiredService<FeatureCatalog>();
		}
	}

	private sealed class ConstantProvider : IActorProvider
	{
		private int _calls;

		public int Calls => Volatile.Read(ref _calls);

		public OperationActor? GetActor()
		{
			_ = Interlocked.Increment(ref _calls);
			return new OperationActor("service-account");
		}
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class OtherProvider : IActorProvider
	{
		public OperationActor? GetActor() => new("other-account");
	}

	private sealed class InstanceProvider : IActorProvider
	{
		public OperationActor? GetActor() => new("instance-account");
	}
}
