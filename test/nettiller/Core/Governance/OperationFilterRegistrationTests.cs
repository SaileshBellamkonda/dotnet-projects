// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// Tests of <see cref="GovernanceBuilderExtensions.AddOperationFilter{T}"/> and <see cref="GovernanceBuilderExtensions.RemoveOperationFilter{T}"/>: filters are registered once, in order, and shared by every credential domain.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class OperationFilterRegistrationTests
{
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

	/// <summary>
	/// Verifies that filters are registered in the order they are added.
	/// </summary>
	[Fact]
	public void AddOperationFilter_RegistersTheFiltersInOrder()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureGovernance(static governance => governance.AddOperationFilter<FirstFilter>().AddOperationFilter<SecondFilter>());
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Collection(
			provider.GetServices<INetTillerOperationFilter>(),
			static filter => Assert.IsType<FirstFilter>(filter),
			static filter => Assert.IsType<SecondFilter>(filter));
	}

	/// <summary>
	/// Verifies that adding the same filter again, from the same or another credential domain, registers it once.
	/// </summary>
	[Fact]
	public void AddOperationFilter_CalledAgainForTheSameFilter_RegistersItOnce()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureGovernance(static governance => governance.AddOperationFilter<FirstFilter>().AddOperationFilter<FirstFilter>());
		_ = services.AddNetTiller(serviceKey: "lab").ConfigureGovernance(static governance => governance.AddOperationFilter<FirstFilter>());
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		_ = Assert.Single(provider.GetServices<INetTillerOperationFilter>());
	}

	/// <summary>
	/// Verifies that the filter is a singleton shared by all callers.
	/// </summary>
	[Fact]
	public void AddOperationFilter_RegistersASingleton()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureGovernance(static governance => governance.AddOperationFilter<FirstFilter>());
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		INetTillerOperationFilter first = provider.GetServices<INetTillerOperationFilter>().Single();
		INetTillerOperationFilter second = provider.GetServices<INetTillerOperationFilter>().Single();

		// Assert
		Assert.Same(first, second);
	}

	/// <summary>
	/// Verifies that a null builder is refused and that the builder is returned for chaining.
	/// </summary>
	[Fact]
	public void AddOperationFilter_RefusesNullAndReturnsTheBuilder()
	{
		// Arrange
		INetTillerBuilder builder = new ServiceCollection().AddNetTillerWithDefaultDrivers();

		// Act and Assert
		_ = Assert.Throws<ArgumentNullException>(static () => GovernanceBuilderExtensions.AddOperationFilter<FirstFilter>(null!));
		Assert.Same(builder, builder.ConfigureGovernance(static governance => governance.AddOperationFilter<FirstFilter>()));
	}
}
