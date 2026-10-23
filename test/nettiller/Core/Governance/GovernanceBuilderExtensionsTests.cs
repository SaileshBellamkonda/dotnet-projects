// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// Tests of <see cref="GovernanceBuilderExtensions"/> and of the audit filter that the container puts in front of the filters of a client: what each overload registers, that the sinks are shared by every credential domain
/// and kept once by type, and that no filter exists for a container without an audit sink.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class GovernanceBuilderExtensionsTests : IDisposable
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
	/// Verifies that a missing builder or sink is refused by both overloads.
	/// </summary>
	[Fact]
	public void AddAuditSink_RefusesNullArguments()
	{
		// Arrange
		INetTillerBuilder builder = new ServiceCollection().AddNetTillerWithDefaultDrivers();

		// Act and Assert
		Assert.Throws<ArgumentNullException>(static () => GovernanceBuilderExtensions.AddAuditSink<RecordingAuditSink>(null!));
		Assert.Throws<ArgumentNullException>(static () => GovernanceBuilderExtensions.AddAuditSink(null!, new RecordingAuditSink()));
		Assert.Throws<ArgumentNullException>(() => builder.ConfigureGovernance(static governance => governance.AddAuditSink(null!)));
	}

	/// <summary>
	/// Verifies that both overloads return the builder, for chaining.
	/// </summary>
	[Fact]
	public void AddAuditSink_ReturnsTheBuilder()
	{
		// Arrange
		INetTillerBuilder builder = new ServiceCollection().AddNetTillerWithDefaultDrivers();

		// Act and Assert
		Assert.Same(builder, builder.ConfigureGovernance(static governance => governance.AddAuditSink<RecordingAuditSink>()));
		Assert.Same(builder, builder.ConfigureGovernance(static governance => governance.AddAuditSink(new SecondSink())));
	}

	/// <summary>
	/// Verifies that a sink is shared by every credential domain: a keyed builder registers it without a key, so the default domain finds it, and the sinks come in registration order, the generic and the instance overload alike.
	/// </summary>
	[Fact]
	public void AddAuditSink_RegistersForEveryDomain_InOrder()
	{
		// Arrange
		ServiceCollection services = new();
		SecondSink second = new();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers(serviceKey: "lab").ConfigureGovernance(static governance => governance.AddAuditSink<RecordingAuditSink>());
		_ = services.AddNetTiller().ConfigureGovernance(governance => governance.AddAuditSink(second));
		ServiceProvider provider = Build(services);

		// Assert
		IAuditSink[] sinks = [.. provider.GetServices<IAuditSink>()];
		Assert.IsType<RecordingAuditSink>(sinks[0]);
		Assert.Same(second, sinks[1]);
		Assert.Empty(provider.GetKeyedServices<IAuditSink>("lab"));
	}

	/// <summary>
	/// Verifies that the audit sinks are kept once by type, however often and through whichever builder and overload they are added, so a plugin that is configured once for each credential domain does not write an event twice.
	/// </summary>
	[Fact]
	public void AddAuditSink_KeepsOneSinkOfEachType()
	{
		// Arrange
		ServiceCollection services = new();
		SecondSink second = new();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureGovernance(static governance => governance.AddAuditSink<RecordingAuditSink>().AddAuditSink<RecordingAuditSink>().AddAuditSink(new RecordingAuditSink()));
		_ = services.AddNetTiller(serviceKey: "lab").ConfigureGovernance(governance => governance.AddAuditSink<RecordingAuditSink>().AddAuditSink(second).AddAuditSink(second).AddAuditSink(new SecondSink()).AddAuditSink<SecondSink>());
		ServiceProvider provider = Build(services);

		// Assert
		IAuditSink[] sinks = [.. provider.GetServices<IAuditSink>()];
		Assert.Equal(2, sinks.Length);
		Assert.IsType<RecordingAuditSink>(sinks[0]);
		Assert.Same(second, sinks[1]);
	}

	/// <summary>
	/// Verifies that a registration whose type cannot be told (a factory) does not keep a sink of that type from being added.
	/// </summary>
	[Fact]
	public void AddAuditSink_AfterAFactoryRegistration_StillRegistersTheSink()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddSingleton<IAuditSink>(static _ => new RecordingAuditSink());

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureGovernance(static governance => governance.AddAuditSink<RecordingAuditSink>());
		ServiceProvider provider = Build(services);

		// Assert
		Assert.Equal(2, provider.GetServices<IAuditSink>().Count());
	}

	/// <summary>
	/// Verifies that a sink is a singleton.
	/// </summary>
	[Fact]
	public void AddAuditSink_Generic_RegistersASingleton()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureGovernance(static governance => governance.AddAuditSink<RecordingAuditSink>());
		ServiceProvider provider = Build(services);

		// Act and Assert
		Assert.Same(provider.GetServices<IAuditSink>().Single(), provider.GetServices<IAuditSink>().Single());
	}

	/// <summary>
	/// Verifies that a container without an audit sink gets no audit filter, so nothing is added to the pipeline of a client that did not ask for it, and that one with a sink gets the filter.
	/// </summary>
	[Fact]
	public void CreateAuditFilter_ExistsOnlyWithAnAuditSink()
	{
		// Arrange
		ServiceCollection none = new();
		_ = none.AddNetTillerWithDefaultDrivers();
		ServiceCollection one = new();
		_ = one.AddNetTillerWithDefaultDrivers().ConfigureGovernance(static governance => governance.AddAuditSink<RecordingAuditSink>());
		NetTillerOptions options = new();

		// Act
		AuditOperationFilter? without = GovernanceServices.CreateAuditFilter(Build(none), options, TimeProvider.System, logger: null);
		AuditOperationFilter? with = GovernanceServices.CreateAuditFilter(Build(one), options, TimeProvider.System, logger: null);

		// Assert
		Assert.Null(without);
		Assert.NotNull(with);
	}

	private sealed class SecondSink : RecordingAuditSink;
}
