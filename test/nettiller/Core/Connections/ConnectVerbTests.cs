// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// Tests of <see cref="ConnectBuilderExtensions"/>: the verbs that select the session factory of a credential domain and tune the session pool, what a client built from the container does with them, and what the feature log
/// records. The connect retry policy has no verb in the core: its tests select a policy through a verb over the public seam (<see cref="TestConnectRetryVerbs"/>), as a package that brings a policy does.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConnectVerbTests : IDisposable
{
	private readonly ManualTimeProvider _time = new();

	private readonly ScriptedDeviceFarm _farm;

	private readonly List<ServiceProvider> _providers = [];

	/// <summary>Initializes a new instance of the <see cref="ConnectVerbTests"/> class.</summary>
	public ConnectVerbTests()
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

	private static void Domain(NetTillerOptions options)
	{
		options.DeviceType = "linux";
		options.Username = "netops";
		options.Password = TestSessions.PASSWORD;
		options.Port = 22;
	}

	private ServiceCollection NewServices(IDeviceSessionFactory? sessions = null)
	{
		ServiceCollection services = new();
		services.AddSingleton<TimeProvider>(_time);
		services.AddSingleton(sessions ?? _farm.Factory);
		return services;
	}

	private ServiceProvider Build(IServiceCollection services)
	{
		ServiceProvider provider = services.BuildServiceProvider();
		_providers.Add(provider);
		return provider;
	}

	#region The connect retry policy

	/// <summary>
	/// Verifies that a client built from the container repeats a failed connect when the selected policy says the failure is transient: the policy is registered in place of the one of the core, which allows one attempt.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WithASelectedPolicy_TheClientRepeatsTheConnectAsThePolicyDecides()
	{
		// Arrange
		FlakyFactory sessions = new(_farm.Factory, failures: 1, new InvalidOperationException("foreign"));
		ServiceCollection services = NewServices(sessions);
		_ = services.AddNetTillerWithoutDefaultRecords(Domain).UseSshLikeProtocol().ConfigureDrivers(static drivers => drivers.AddLinuxDriver()).UseTestConnectRetryPolicy<TwoAttemptsPolicy>();
		ServiceProvider provider = Build(services);

		// Act
		CommandResult result = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(ClientRig.Target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Equal("6.8.0-generic", result.Output);
		Assert.Equal(2, sessions.Attempts);
		_ = Assert.IsType<TwoAttemptsPolicy>(provider.GetRequiredService<IConnectRetryPolicy>());
		_ = Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(IConnectRetryPolicy) && !descriptor.IsKeyedService);
	}

	/// <summary>
	/// Verifies, as the control of the test above, that without a selection the same failure is not repeated: the policy of the core allows one attempt.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WithoutASelection_DoesNotRepeatAFailureThatIsNotANetTillerFailure()
	{
		// Arrange
		FlakyFactory sessions = new(_farm.Factory, failures: 1, new InvalidOperationException("foreign"));
		ServiceCollection services = NewServices(sessions);
		_ = services.AddNetTillerWithoutDefaultRecords(Domain).UseSshLikeProtocol().ConfigureDrivers(static drivers => drivers.AddLinuxDriver());
		ServiceProvider provider = Build(services);

		// Act
		InvalidOperationException failure = await Assert.ThrowsAsync<InvalidOperationException>(() => provider.GetRequiredService<INetTillerClient>().SendCommandAsync(ClientRig.Target, "uname -r", cancellationToken: Ct));

		// Assert
		Assert.Equal("foreign", failure.Message);
		Assert.Equal(1, sessions.Attempts);
	}

	/// <summary>
	/// Verifies that a keyed builder selects the policy of its credential domain only, and that every other domain keeps the policy of the core.
	/// </summary>
	[Fact]
	public void SelectingAPolicy_OnAKeyedBuilder_SelectsForThatDomainOnly()
	{
		// Arrange
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithoutDefaultRecords(Domain).UseSshLikeProtocol();
		_ = services.AddNetTillerWithoutDefaultRecords(Domain, "lab").UseSshLikeProtocol().UseTestConnectRetryPolicy<TwoAttemptsPolicy>();
		_ = services.AddNetTillerWithoutDefaultRecords(Domain, "other").UseSshLikeProtocol();
		ServiceProvider provider = Build(services);

		// Act
		IConnectRetryPolicy unkeyed = provider.GetRequiredService<IConnectRetryPolicy>();
		IConnectRetryPolicy lab = provider.GetRequiredKeyedService<IConnectRetryPolicy>("lab");
		IConnectRetryPolicy other = provider.GetRequiredKeyedService<IConnectRetryPolicy>("other");

		// Assert
		Assert.Equal(1, unkeyed.MaxAttempts);
		_ = Assert.IsType<TwoAttemptsPolicy>(lab);
		Assert.Equal(1, other.MaxAttempts);
		Assert.IsNotType<TwoAttemptsPolicy>(unkeyed);
		Assert.IsNotType<TwoAttemptsPolicy>(other);
	}

	/// <summary>
	/// Verifies that every credential domain has the policy of the core, which allows one attempt, and that the core records no selection for it.
	/// </summary>
	[Fact]
	public void AddNetTiller_RegistersASingleAttemptPolicyForEveryDomain_AndRecordsNoSelection()
	{
		// Arrange
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithoutDefaultRecords(Domain).UseSshLikeProtocol();
		_ = services.AddNetTillerWithoutDefaultRecords(Domain, "lab").UseSshLikeProtocol();
		ServiceProvider provider = Build(services);

		// Act
		IConnectRetryPolicy unkeyed = provider.GetRequiredService<IConnectRetryPolicy>();
		IConnectRetryPolicy lab = provider.GetRequiredKeyedService<IConnectRetryPolicy>("lab");

		// Assert
		_ = Assert.IsType<SingleAttemptConnectRetryPolicy>(unkeyed);
		_ = Assert.IsType<SingleAttemptConnectRetryPolicy>(lab);
		Assert.DoesNotContain(provider.GetRequiredService<FeatureCatalog>().History, static record => record.Seam == FeatureSeams.CONNECT_RETRY_POLICY);
	}

	/// <summary>
	/// Verifies that a selection made through the public seam is recorded for the credential domain under the owner of the caller, and that a second selection from the same builder is information.
	/// </summary>
	[Fact]
	public void SelectingAPolicy_RecordsTheSelectionAndReplacesItAsInformation()
	{
		// Arrange
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithoutDefaultRecords(Domain).UseSshLikeProtocol().UseTestConnectRetryPolicy<TwoAttemptsPolicy>().UseTestConnectRetryPolicy<ThreeAttemptsPolicy>();
		ServiceProvider provider = Build(services);

		// Act
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		FeatureRecord inForce = Assert.Single(catalog.Effective, static record => record.Seam == FeatureSeams.CONNECT_RETRY_POLICY);
		FeatureFinding finding = Assert.Single(catalog.Findings);

		// Assert
		Assert.Equal(new FeatureRecord(FeatureSeams.CONNECT_RETRY_POLICY, "ThreeAttemptsPolicy", FeatureAction.Replaced, FeatureScope.Domain, null, TestConnectRetryVerbs.OWNER), inForce);
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
		_ = Assert.IsType<ThreeAttemptsPolicy>(provider.GetRequiredService<IConnectRetryPolicy>());
	}

	#endregion

	#region UpdateSessionPool

	/// <summary>
	/// Verifies that the update changes the pool options of the credential domain, that the client of the domain keeps a pool, and that the verb writes nothing to the feature log: the pool is not a seam.
	/// </summary>
	[Fact]
	public void UpdateSessionPool_ChangesThePoolOptionsAndTheClientKeepsAPool()
	{
		// Arrange
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithoutDefaultRecords(Domain).UseSshLikeProtocol().UpdateSessionPool(static o =>
		{
			o.SessionPoolEnabled = true;
			o.SessionPoolMaxIdleSessions = 3;
		});
		_ = services.AddNetTillerWithoutDefaultRecords(Domain, "lab").UseSshLikeProtocol();
		ServiceProvider provider = Build(services);

		// Act
		NetTillerOptions options = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;
		NetTillerClient client = Assert.IsType<NetTillerClient>(provider.GetRequiredService<INetTillerClient>());
		NetTillerClient lab = Assert.IsType<NetTillerClient>(provider.GetRequiredKeyedService<INetTillerClient>("lab"));

		// Assert
		Assert.True(options.SessionPoolEnabled);
		Assert.Equal(3, options.SessionPoolMaxIdleSessions);
		Assert.True(client.HasPool);
		Assert.False(lab.HasPool);
		Assert.Empty(provider.GetRequiredService<FeatureCatalog>().History);
	}

	/// <summary>
	/// Verifies that an update from a keyed builder reaches the options of that credential domain only, and that an invalid value fails their validation.
	/// </summary>
	[Fact]
	public void UpdateSessionPool_OnAKeyedBuilder_ChangesThatDomainOnly()
	{
		// Arrange
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithoutDefaultRecords(Domain).UseSshLikeProtocol();
		_ = services.AddNetTillerWithoutDefaultRecords(Domain, "lab").UseSshLikeProtocol().UpdateSessionPool(static o => o.SessionPoolEnabled = true);
		_ = services.AddNetTillerWithoutDefaultRecords(Domain, "bad").UseSshLikeProtocol().UpdateSessionPool(static o => o.SessionPoolMaxIdleSessions = 0);
		ServiceProvider provider = Build(services);

		// Act
		IOptionsMonitor<NetTillerOptions> options = provider.GetRequiredService<IOptionsMonitor<NetTillerOptions>>();

		// Assert
		Assert.True(options.Get("lab").SessionPoolEnabled);
		Assert.False(provider.GetRequiredService<IOptions<NetTillerOptions>>().Value.SessionPoolEnabled);
		Assert.Throws<OptionsValidationException>(() => options.Get("bad"));
	}

	#endregion

	#region The session factory

	/// <summary>
	/// Verifies that a factory selected with the verb replaces the built-in one, is created by the container, and is the one a client built from the container opens its sessions through.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task UseSessionFactory_WithAType_TheClientOpensItsSessionsThroughIt()
	{
		// Arrange
		ServiceCollection services = new();
		services.AddSingleton<TimeProvider>(_time);
		_ = services.AddNetTillerWithoutDefaultRecords(Domain).UseSshLikeProtocol().ConfigureDrivers(static drivers => drivers.AddLinuxDriver()).UseSessionFactory<ScriptedFactory>();
		ServiceProvider provider = Build(services);

		// Act
		CommandResult result = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(ClientRig.Target, "uname -r", cancellationToken: Ct);

		// Assert
		ScriptedFactory factory = Assert.IsType<ScriptedFactory>(provider.GetRequiredService<IDeviceSessionFactory>());
		Assert.Equal("6.8.0-generic", result.Output);
		Assert.Equal(1, factory.Connects);
		_ = Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(IDeviceSessionFactory) && !descriptor.IsKeyedService);
	}

	/// <summary>
	/// Verifies that a factory selected from the default builder also serves a keyed domain that selected none, the way a factory the application registered does.
	/// </summary>
	[Fact]
	public void UseSessionFactory_OnTheDefaultBuilder_ServesTheKeyedDomainsThatSelectedNone()
	{
		// Arrange
		ServiceCollection services = new();
		services.AddSingleton<TimeProvider>(_time);
		_ = services.AddNetTillerWithoutDefaultRecords(Domain).UseSshLikeProtocol().UseSessionFactory<ScriptedFactory>();
		_ = services.AddNetTillerWithoutDefaultRecords(Domain, "lab").UseSshLikeProtocol();
		ServiceProvider provider = Build(services);

		// Act
		IDeviceSessionFactory shared = provider.GetRequiredService<IDeviceSessionFactory>();
		IDeviceSessionFactory lab = provider.GetRequiredKeyedService<IDeviceSessionFactory>("lab");

		// Assert
		Assert.Same(shared, lab);
		_ = Assert.IsType<ScriptedFactory>(lab);
	}

	/// <summary>
	/// Verifies that a factory that the application registered without a service key, after the registration of NetTiller, serves the keyed domains too.
	/// </summary>
	[Fact]
	public void AddNetTiller_WithAFactoryTheApplicationRegisteredAfterwards_ServesTheKeyedDomains()
	{
		// Arrange
		ServiceCollection services = new();
		services.AddSingleton<TimeProvider>(_time);
		_ = services.AddNetTillerWithoutDefaultRecords(Domain).UseSshLikeProtocol();
		_ = services.AddNetTillerWithoutDefaultRecords(Domain, "lab").UseSshLikeProtocol();
		services.AddSingleton<IDeviceSessionFactory>(_farm.Factory);
		ServiceProvider provider = Build(services);

		// Act
		IDeviceSessionFactory lab = provider.GetRequiredKeyedService<IDeviceSessionFactory>("lab");

		// Assert
		Assert.Same(_farm.Factory, lab);
	}

	/// <summary>
	/// Verifies the other side of the flag: while the factory of the default domain is the built-in one, a keyed domain builds the built-in factory over its own transport factories, a different instance.
	/// </summary>
	[Fact]
	public void AddNetTiller_WithTheBuiltInFactory_GivesAKeyedDomainItsOwn()
	{
		// Arrange
		ServiceCollection services = new();
		services.AddSingleton<TimeProvider>(_time);
		_ = services.AddNetTillerWithoutDefaultRecords(Domain).UseSshLikeProtocol();
		_ = services.AddNetTillerWithoutDefaultRecords(Domain, "lab").UseSshLikeProtocol();
		ServiceProvider provider = Build(services);

		// Act
		IDeviceSessionFactory shared = provider.GetRequiredService<IDeviceSessionFactory>();
		IDeviceSessionFactory lab = provider.GetRequiredKeyedService<IDeviceSessionFactory>("lab");

		// Assert
		_ = Assert.IsType<DeviceSessionFactory>(shared);
		_ = Assert.IsType<DeviceSessionFactory>(lab);
		Assert.NotSame(shared, lab);
	}

	/// <summary>
	/// Verifies that a keyed builder selects the factory of its credential domain only.
	/// </summary>
	[Fact]
	public void UseSessionFactory_OnAKeyedBuilder_SelectsForThatDomainOnly()
	{
		// Arrange
		ServiceCollection services = new();
		services.AddSingleton<TimeProvider>(_time);
		_ = services.AddNetTillerWithoutDefaultRecords(Domain).UseSshLikeProtocol();
		_ = services.AddNetTillerWithoutDefaultRecords(Domain, "lab").UseSshLikeProtocol().UseSessionFactory<ScriptedFactory>();
		ServiceProvider provider = Build(services);

		// Act
		IDeviceSessionFactory shared = provider.GetRequiredService<IDeviceSessionFactory>();
		IDeviceSessionFactory lab = provider.GetRequiredKeyedService<IDeviceSessionFactory>("lab");

		// Assert
		_ = Assert.IsType<DeviceSessionFactory>(shared);
		_ = Assert.IsType<ScriptedFactory>(lab);
		_ = Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(IDeviceSessionFactory) && descriptor.IsKeyedService);
	}

	/// <summary>
	/// Verifies that the selection is recorded for the credential domain under the owner of the core, and that a second selection from the same builder is information.
	/// </summary>
	[Fact]
	public void UseSessionFactory_RecordsTheSelectionAndReplacesItAsInformation()
	{
		// Arrange
		ServiceCollection services = new();
		services.AddSingleton<TimeProvider>(_time);
		_ = services.AddNetTillerWithoutDefaultRecords(Domain).UseSshLikeProtocol().UseSessionFactory<ScriptedFactory>().UseSessionFactory<OtherFactory>();
		ServiceProvider provider = Build(services);

		// Act
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		FeatureRecord inForce = Assert.Single(catalog.Effective, static record => record.Seam == FeatureSeams.SESSION_FACTORY);
		FeatureFinding finding = Assert.Single(catalog.Findings);

		// Assert
		Assert.Equal(new FeatureRecord(FeatureSeams.SESSION_FACTORY, "OtherFactory", FeatureAction.Replaced, FeatureScope.Domain, null, FeatureOwners.CORE), inForce);
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
	}

	#endregion

	#region Arguments

	/// <summary>
	/// Verifies that the verbs refuse a missing builder and a missing delegate.
	/// </summary>
	[Fact]
	public void Verbs_WithMissingArguments_Throw()
	{
		// Arrange
		INetTillerBuilder missing = null!;
		INetTillerBuilder builder = new ServiceCollection().AddNetTillerWithoutDefaultRecords().UseSshLikeProtocol();

		// Act
		ArgumentNullException factory = Assert.Throws<ArgumentNullException>(() => missing.UseSessionFactory<ScriptedFactory>());
		ArgumentNullException poolBuilder = Assert.Throws<ArgumentNullException>(() => missing.UpdateSessionPool(static _ => { }));
		ArgumentNullException poolDelegate = Assert.Throws<ArgumentNullException>(() => builder.UpdateSessionPool(null!));

		// Assert
		Assert.Equal("builder", factory.ParamName);
		Assert.Equal("builder", poolBuilder.ParamName);
		Assert.Equal("configure", poolDelegate.ParamName);
	}

	#endregion

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class TwoAttemptsPolicy : IConnectRetryPolicy
	{
		public int MaxAttempts => 2;

		public bool IsTransient(Exception exception) => exception is InvalidOperationException;

		public TimeSpan DelayAfter(int attempt, Exception failure) => TimeSpan.Zero;
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class ThreeAttemptsPolicy : IConnectRetryPolicy
	{
		public int MaxAttempts => 3;

		public bool IsTransient(Exception exception) => exception is InvalidOperationException;

		public TimeSpan DelayAfter(int attempt, Exception failure) => TimeSpan.Zero;
	}

	private sealed class FlakyFactory(IDeviceSessionFactory inner, int failures, Exception failure) : IDeviceSessionFactory
	{
		private int _remaining = failures;

		public int Attempts { get; private set; }

		public Task<DeviceSession> ConnectAsync(DeviceConnectionOptions options, CancellationToken cancellationToken = default)
		{
			Attempts++;
			if (_remaining > 0)
			{
				_remaining--;
				throw failure;
			}

			return inner.ConnectAsync(options, cancellationToken);
		}
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class ScriptedFactory(TimeProvider time) : IDeviceSessionFactory
	{
		private readonly ScriptedDeviceFarm _farm = new((ManualTimeProvider)time) { ConfigureLinux = static shell => shell.Outputs["uname -r"] = ["6.8.0-generic"] };

		public int Connects => _farm.Factory.Connections.Count;

		public Task<DeviceSession> ConnectAsync(DeviceConnectionOptions options, CancellationToken cancellationToken = default) => _farm.Factory.ConnectAsync(options, cancellationToken);
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class OtherFactory : IDeviceSessionFactory
	{
		public Task<DeviceSession> ConnectAsync(DeviceConnectionOptions options, CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}
}

/// <summary>
/// A verb over the public seam of the core, as a package that brings a connect retry policy writes it: it registers the policy for the credential domain of the builder and records the selection under an owner of its own.
/// </summary>
internal static class TestConnectRetryVerbs
{
	/// <summary>The owner the verb records: the full name of the test assembly.</summary>
	internal const string OWNER = "GoldBull.NetTiller.Core.Tests";

	/// <summary>Uses <typeparamref name="T"/> as the connect retry policy of the credential domain of the builder, in place of the policy the domain had.</summary>
	/// <typeparam name="T">The policy implementation.</typeparam>
	/// <param name="builder">The NetTiller builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	internal static INetTillerBuilder UseTestConnectRetryPolicy<T>(this INetTillerBuilder builder)
		where T : class, IConnectRetryPolicy
	{
		ArgumentNullException.ThrowIfNull(builder);

		if (builder.Name is null)
		{
			builder.Services.RemoveAll<IConnectRetryPolicy>();
			builder.Services.AddSingleton<IConnectRetryPolicy, T>();
		}
		else
		{
			builder.Services.RemoveAllKeyed<IConnectRetryPolicy>(builder.Name);
			builder.Services.AddKeyedSingleton<IConnectRetryPolicy, T>(builder.Name);
		}

		FeatureOperations.Select(builder, OWNER, FeatureSeams.CONNECT_RETRY_POLICY, FeatureNames.OfType(typeof(T)), FeatureScope.Domain);
		return builder;
	}
}
