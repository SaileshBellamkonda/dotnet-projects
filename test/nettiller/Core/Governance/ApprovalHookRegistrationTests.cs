// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// Tests of the registration of approval hooks (<see cref="GovernanceBuilderExtensions.AddApprovalHook{T}"/> and its instance overload) and of the order of the filters that the container builds from the registrations: the audit
/// filter, then the approval filter, then the filters of plugins in registration order, and no approval filter at all for a container without a hook.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ApprovalHookRegistrationTests : IDisposable
{
	private readonly List<ServiceProvider> _providers = [];

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (ServiceProvider provider in _providers)
		{
			provider.Dispose();
		}
	}

	private ServiceProvider Build(IServiceCollection services)
	{
		ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
		_providers.Add(provider);
		return provider;
	}

	/// <summary>
	/// Verifies that a missing builder or hook is refused by both overloads.
	/// </summary>
	[Fact]
	public void AddApprovalHook_RefusesNullArguments()
	{
		// Arrange
		INetTillerBuilder builder = new ServiceCollection().AddNetTillerWithDefaultDrivers();

		// Act and Assert
		_ = Assert.Throws<ArgumentNullException>(static () => GovernanceBuilderExtensions.AddApprovalHook<RecordingApprovalHook>(null!));
		_ = Assert.Throws<ArgumentNullException>(static () => GovernanceBuilderExtensions.AddApprovalHook(null!, new RecordingApprovalHook()));
		_ = Assert.Throws<ArgumentNullException>(() => builder.ConfigureGovernance(static governance => governance.AddApprovalHook(null!)));
	}

	/// <summary>
	/// Verifies that both overloads return the builder, for chaining.
	/// </summary>
	[Fact]
	public void AddApprovalHook_ReturnsTheBuilder()
	{
		// Arrange
		INetTillerBuilder builder = new ServiceCollection().AddNetTillerWithDefaultDrivers();

		// Act and Assert
		Assert.Same(builder, builder.ConfigureGovernance(static governance => governance.AddApprovalHook<RecordingApprovalHook>()));
		Assert.Same(builder, builder.ConfigureGovernance(static governance => governance.AddApprovalHook(new SecondHook())));
	}

	/// <summary>
	/// Verifies that a hook is shared by every credential domain: a keyed builder registers it without a key, so the default domain finds it, and the hooks come in registration order, the generic and the instance overload alike.
	/// </summary>
	[Fact]
	public void AddApprovalHook_RegistersForEveryDomain_InOrder()
	{
		// Arrange
		ServiceCollection services = new();
		SecondHook second = new();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers(serviceKey: "lab").ConfigureGovernance(static governance => governance.AddApprovalHook<RecordingApprovalHook>());
		_ = services.AddNetTiller().ConfigureGovernance(governance => governance.AddApprovalHook(second));
		ServiceProvider provider = Build(services);

		// Assert
		IApprovalHook[] hooks = [.. provider.GetServices<IApprovalHook>()];
		Assert.IsType<RecordingApprovalHook>(hooks[0]);
		Assert.Same(second, hooks[1]);
		Assert.Empty(provider.GetKeyedServices<IApprovalHook>("lab"));
	}

	/// <summary>
	/// Verifies that the hooks are kept once by type, however often and through whichever builder and overload they are added, so a plugin that is configured once for each credential domain is not asked twice.
	/// </summary>
	[Fact]
	public void AddApprovalHook_KeepsOneHookOfEachType()
	{
		// Arrange
		ServiceCollection services = new();
		SecondHook second = new();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureGovernance(static governance => governance.AddApprovalHook<RecordingApprovalHook>().AddApprovalHook<RecordingApprovalHook>().AddApprovalHook(new RecordingApprovalHook()));
		_ = services.AddNetTiller(serviceKey: "lab").ConfigureGovernance(governance => governance.AddApprovalHook<RecordingApprovalHook>().AddApprovalHook(second).AddApprovalHook(second).AddApprovalHook(new SecondHook()).AddApprovalHook<SecondHook>());
		ServiceProvider provider = Build(services);

		// Assert
		IApprovalHook[] hooks = [.. provider.GetServices<IApprovalHook>()];
		Assert.Equal(2, hooks.Length);
		Assert.IsType<RecordingApprovalHook>(hooks[0]);
		Assert.Same(second, hooks[1]);
	}

	/// <summary>
	/// Verifies that a registration whose type cannot be told (a factory) does not keep a hook of that type from being added.
	/// </summary>
	[Fact]
	public void AddApprovalHook_AfterAFactoryRegistration_StillRegistersTheHook()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddSingleton<IApprovalHook>(static _ => new RecordingApprovalHook());

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureGovernance(static governance => governance.AddApprovalHook<RecordingApprovalHook>());
		ServiceProvider provider = Build(services);

		// Assert
		Assert.Equal(2, provider.GetServices<IApprovalHook>().Count());
	}

	/// <summary>
	/// Verifies that a hook added by type is a singleton.
	/// </summary>
	[Fact]
	public void AddApprovalHook_Generic_RegistersASingleton()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureGovernance(static governance => governance.AddApprovalHook<RecordingApprovalHook>());
		ServiceProvider provider = Build(services);

		// Act and Assert
		Assert.Same(provider.GetServices<IApprovalHook>().Single(), provider.GetServices<IApprovalHook>().Single());
	}

	/// <summary>
	/// Verifies that registering a hook adds no <see cref="INetTillerOperationFilter"/> service: the approval filter is built by the client from the hooks of the container, so that its position does not depend on the order of the
	/// registrations.
	/// </summary>
	[Fact]
	public void AddApprovalHook_RegistersNoOperationFilterService()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureGovernance(static governance => governance.AddApprovalHook<RecordingApprovalHook>());

		// Assert
		Assert.DoesNotContain(services, static descriptor => descriptor.ServiceType == typeof(INetTillerOperationFilter));
	}

	/// <summary>
	/// Verifies that a container without a hook gets no approval filter, so nothing is added to the pipeline of a client that did not ask for it, and that one with a hook gets the filter.
	/// </summary>
	[Fact]
	public void CreateApprovalFilter_ExistsOnlyWithAHook()
	{
		// Arrange
		ServiceCollection none = new();
		_ = none.AddNetTillerWithDefaultDrivers();
		ServiceCollection one = new();
		_ = one.AddNetTillerWithDefaultDrivers().ConfigureGovernance(static governance => governance.AddApprovalHook<RecordingApprovalHook>());
		NetTillerOptions options = new();

		// Act
		ApprovalOperationFilter? without = GovernanceServices.CreateApprovalFilter(Build(none), options, TimeProvider.System);
		ApprovalOperationFilter? with = GovernanceServices.CreateApprovalFilter(Build(one), options, TimeProvider.System);

		// Assert
		Assert.Null(without);
		Assert.NotNull(with);
	}

	/// <summary>
	/// Verifies that the arguments of the factory of the approval filter are checked.
	/// </summary>
	[Fact]
	public void CreateApprovalFilter_RefusesNullArguments()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers();
		ServiceProvider provider = Build(services);

		// Act and Assert
		_ = Assert.Throws<ArgumentNullException>(() => GovernanceServices.CreateApprovalFilter(null!, new NetTillerOptions(), TimeProvider.System));
		_ = Assert.Throws<ArgumentNullException>(() => GovernanceServices.CreateApprovalFilter(provider, null!, TimeProvider.System));
		_ = Assert.Throws<ArgumentNullException>(() => GovernanceServices.CreateApprovalFilter(provider, new NetTillerOptions(), null!));
	}

	/// <summary>
	/// Verifies that the filters of a container with no governance registrations are the registered filters, in registration order, with nothing added.
	/// </summary>
	[Fact]
	public void ComposeFilters_WithNoAuditSinkAndNoHook_ReturnsTheRegisteredFilters()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureGovernance(static governance => governance.AddOperationFilter<FirstFilter>().AddOperationFilter<SecondFilter>());
		ServiceProvider provider = Build(services);

		// Act
		IReadOnlyList<INetTillerOperationFilter> filters = GovernanceServices.ComposeFilters(provider, new NetTillerOptions(), TimeProvider.System, logger: null);

		// Assert
		Assert.Equal([typeof(FirstFilter), typeof(SecondFilter)], filters.Select(static filter => filter.GetType()));
	}

	/// <summary>
	/// Verifies that the approval filter comes first among the registered filters, whichever was registered first, when there is no audit sink.
	/// </summary>
	[Fact]
	public void ComposeFilters_WithAHook_PutsTheApprovalFilterBeforeTheRegisteredFilters()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureGovernance(static governance => governance.AddOperationFilter<FirstFilter>().AddApprovalHook<RecordingApprovalHook>().AddOperationFilter<SecondFilter>());
		ServiceProvider provider = Build(services);

		// Act
		IReadOnlyList<INetTillerOperationFilter> filters = GovernanceServices.ComposeFilters(provider, new NetTillerOptions(), TimeProvider.System, logger: null);

		// Assert
		Assert.Equal([typeof(ApprovalOperationFilter), typeof(FirstFilter), typeof(SecondFilter)], filters.Select(static filter => filter.GetType()));
	}

	/// <summary>
	/// Verifies that the audit filter comes before the approval filter, and both before the registered filters, so that a refusal by the approval filter is audited and a denied operation never reaches the filters of plugins.
	/// </summary>
	[Fact]
	public void ComposeFilters_WithAnAuditSinkAndAHook_PutsAuditThenApprovalThenTheRegisteredFilters()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureGovernance(static governance => governance.AddOperationFilter<FirstFilter>().AddApprovalHook<RecordingApprovalHook>().AddAuditSink<RecordingAuditSink>().AddOperationFilter<SecondFilter>());
		ServiceProvider provider = Build(services);

		// Act
		IReadOnlyList<INetTillerOperationFilter> filters = GovernanceServices.ComposeFilters(provider, new NetTillerOptions(), TimeProvider.System, logger: null);

		// Assert
		Assert.Equal([typeof(AuditOperationFilter), typeof(ApprovalOperationFilter), typeof(FirstFilter), typeof(SecondFilter)], filters.Select(static filter => filter.GetType()));
	}

	/// <summary>
	/// Verifies that an audit sink alone puts the audit filter before the registered filters, as it always did.
	/// </summary>
	[Fact]
	public void ComposeFilters_WithAnAuditSinkOnly_PutsAuditBeforeTheRegisteredFilters()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureGovernance(static governance => governance.AddOperationFilter<FirstFilter>().AddAuditSink<RecordingAuditSink>());
		ServiceProvider provider = Build(services);

		// Act
		IReadOnlyList<INetTillerOperationFilter> filters = GovernanceServices.ComposeFilters(provider, new NetTillerOptions(), TimeProvider.System, logger: null);

		// Assert
		Assert.Equal([typeof(AuditOperationFilter), typeof(FirstFilter)], filters.Select(static filter => filter.GetType()));
	}

	/// <summary>
	/// Verifies that the arguments of the composition of the filters are checked.
	/// </summary>
	[Fact]
	public void ComposeFilters_RefusesNullArguments()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers();
		ServiceProvider provider = Build(services);

		// Act and Assert
		_ = Assert.Throws<ArgumentNullException>(() => GovernanceServices.ComposeFilters(null!, new NetTillerOptions(), TimeProvider.System, logger: null));
		_ = Assert.Throws<ArgumentNullException>(() => GovernanceServices.ComposeFilters(provider, null!, TimeProvider.System, logger: null));
		_ = Assert.Throws<ArgumentNullException>(() => GovernanceServices.ComposeFilters(provider, new NetTillerOptions(), null!, logger: null));
	}

	private sealed class SecondHook : RecordingApprovalHook;

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container.")]
	private sealed class FirstFilter : INetTillerOperationFilter
	{
		public ValueTask<T> InvokeAsync<T>(DeviceOperationContext context, DeviceOperationContinuation<T> continuation, CancellationToken cancellationToken) => continuation(cancellationToken);
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container.")]
	private sealed class SecondFilter : INetTillerOperationFilter
	{
		public ValueTask<T> InvokeAsync<T>(DeviceOperationContext context, DeviceOperationContinuation<T> continuation, CancellationToken cancellationToken) => continuation(cancellationToken);
	}
}
