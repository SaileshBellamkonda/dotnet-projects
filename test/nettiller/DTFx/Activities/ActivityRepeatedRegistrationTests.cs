// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using DurableTask.Core;

using LLL.DurableTask.EFCore;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace GoldBull.NetTiller.DTFx.Activities;

/// <summary>
/// Tests that registering the built-in activities more than once for one service key registers them once with the worker: the engine keeps neither the first nor the last registration of a name and version, it
/// piles them up and refuses the pile when the worker is built, which happens when the hosted services are resolved, so these tests resolve them.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ActivityRepeatedRegistrationTests
{
	private static int ActivityCreators(IServiceCollection services)
		=> services.Count(static descriptor => descriptor.ServiceType == typeof(ObjectCreator<TaskActivity>));

	// The collection of a host: logging and the in-process engine that the worker is built on.
	private static ServiceCollection NewServices()
	{
		ServiceCollection services = new();
		services.AddLogging();
		_ = services.AddDurableTaskEFCoreStorage().UseInMemoryDatabase("repeated-" + Guid.NewGuid().ToString("N"));
		return services;
	}

	// The worker is built from the creators of the whole collection when its hosted service is first resolved, which is where the engine refuses a name and version that was registered twice.
	private static List<IHostedService> ResolveHostedServices(IServiceCollection services)
	{
		using ServiceProvider provider = services.BuildServiceProvider();
		return [.. provider.GetServices<IHostedService>()];
	}

	/// <summary>
	/// Verifies that a second registration for one key adds no activity to the worker, and that the worker can be built afterwards.
	/// </summary>
	/// <param name="serviceKey">The service key of both calls.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("lab")]
	public void AddNetTillerActivities_CalledTwiceForOneKey_RegistersTheActivitiesOnce(string? serviceKey)
	{
		// Arrange
		ServiceCollection services = NewServices();
		services.AddDurableTaskWorker(builder => builder.AddNetTillerActivities(serviceKey));
		int afterFirst = ActivityCreators(services);

		// Act
		services.AddDurableTaskWorker(builder => builder.AddNetTillerActivities(serviceKey));
		List<IHostedService> hosted = ResolveHostedServices(services);

		// Assert
		Assert.Equal(11, afterFirst);
		Assert.Equal(11, ActivityCreators(services));
		Assert.NotEmpty(hosted);
	}

	/// <summary>
	/// Verifies that a blank key and no key are one key for the marker, as they are one credential domain.
	/// </summary>
	[Fact]
	public void AddNetTillerActivities_CalledWithABlankKeyAndThenWithoutOne_RegistersTheActivitiesOnce()
	{
		// Arrange
		ServiceCollection services = NewServices();
		services.AddDurableTaskWorker(builder => builder.AddNetTillerActivities(" "));

		// Act
		services.AddDurableTaskWorker(builder => builder.AddNetTillerActivities());
		List<IHostedService> hosted = ResolveHostedServices(services);

		// Assert
		Assert.Equal(11, ActivityCreators(services));
		Assert.NotEmpty(hosted);
	}

	/// <summary>
	/// Verifies that two keys are two registrations: each registers its eleven activities under its own prefix, and the worker can be built with both.
	/// </summary>
	[Fact]
	public void AddNetTillerActivities_ForTwoKeys_RegistersTheActivitiesOfEachKeyOnce()
	{
		// Arrange
		ServiceCollection services = NewServices();

		// Act
		services.AddDurableTaskWorker(builder => builder.AddNetTillerActivities("lab").AddNetTillerActivities("prod").AddNetTillerActivities("lab").AddNetTillerActivities());
		List<IHostedService> hosted = ResolveHostedServices(services);

		// Assert
		Assert.Equal(33, ActivityCreators(services));
		Assert.NotEmpty(hosted);
	}

	/// <summary>
	/// Verifies that two keys that differ only in case are two registrations, as the engine compares the names by ordinal comparison: each registers its eleven activities under its own prefix, and the worker can be built with both.
	/// </summary>
	[Fact]
	public void AddNetTillerActivities_ForKeysThatDifferInCase_RegistersTheActivitiesOfEachKey()
	{
		// Arrange
		ServiceCollection services = NewServices();

		// Act
		services.AddDurableTaskWorker(builder => builder.AddNetTillerActivities("Lab").AddNetTillerActivities("lab"));
		List<IHostedService> hosted = ResolveHostedServices(services);

		// Assert
		Assert.Equal(22, ActivityCreators(services));
		Assert.NotEmpty(hosted);
	}

	/// <summary>
	/// Verifies that a registration that the engine fails before it registered anything leaves the key free, so a later call for the key registers the activities once.
	/// </summary>
	[Fact]
	public void AddNetTillerActivities_WhenTheEngineFailsBeforeRegisteringAnything_LeavesTheKeyFree()
	{
		// Arrange
		ServiceCollection services = NewServices();
		InvalidOperationException? refused = null;
		services.AddDurableTaskWorker(builder => refused = Assert.Throws<InvalidOperationException>(() => new FailingWorkerBuilder(builder, failOnActivity: 1).AddNetTillerActivities("lab")));
		int afterRefusal = ActivityCreators(services);

		// Act
		services.AddDurableTaskWorker(builder => builder.AddNetTillerActivities("lab"));
		List<IHostedService> hosted = ResolveHostedServices(services);

		// Assert
		Assert.Equal("The engine refused the registration.", refused?.Message);
		Assert.Equal(0, afterRefusal);
		Assert.Equal(11, ActivityCreators(services));
		Assert.NotEmpty(hosted);
	}

	/// <summary>
	/// Verifies that the overload that binds a configuration section shares the marker of the overload that binds nothing.
	/// </summary>
	[Fact]
	public void AddNetTillerActivities_WithASectionAfterTheOverloadWithout_RegistersTheActivitiesOnce()
	{
		// Arrange
		ServiceCollection services = NewServices();
		services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
		services.AddDurableTaskWorker(builder => builder.AddNetTillerActivities("lab"));

		// Act
		services.AddDurableTaskWorker(builder => builder.AddNetTillerActivities("NetTiller", "lab"));
		List<IHostedService> hosted = ResolveHostedServices(services);

		// Assert
		Assert.Equal(11, ActivityCreators(services));
		Assert.NotEmpty(hosted);
	}

	/// <summary>
	/// Verifies that a registration whose Core step refuses the key registers nothing and leaves no claim behind, so a corrected call registers the activities.
	/// </summary>
	[Fact]
	public void AddNetTillerActivities_WithAKeyThatHoldsASlash_RegistersNothingAndClaimsNothing()
	{
		// Arrange
		ServiceCollection services = NewServices();

		// Act
		ArgumentException refused = Assert.Throws<ArgumentException>(() => services.AddDurableTaskWorker(builder => builder.AddNetTillerActivities("a/b")));
		int afterRefusal = ActivityCreators(services);
		services.AddDurableTaskWorker(builder => builder.AddNetTillerActivities("ab"));

		// Assert
		Assert.Equal("serviceKey", refused.ParamName);
		Assert.Equal(0, afterRefusal);
		Assert.Equal(11, ActivityCreators(services));
	}
}
