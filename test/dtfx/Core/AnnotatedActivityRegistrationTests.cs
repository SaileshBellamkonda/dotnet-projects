// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using LLL.DurableTask.Worker.Attributes;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.DTFx.Core;

/// <summary>
/// Tests of <see cref="DTFxCoreDurableTaskWorkerBuilderExtensions.AddAnnotatedActivitiesFromInterface(LLL.DurableTask.Worker.Builder.IDurableTaskWorkerBuilder, Type, string?)"/>:
/// the name each annotated method is registered under and the service the activity runs on, with and without a service key.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AnnotatedActivityRegistrationTests
{
	private const string SERVICE_KEY = "tenant-a";

	private static readonly TypelessJsonDataConverter _converter = new();

	/// <summary>
	/// Verifies the registered names and versions, and that a blank service key counts as none.
	/// </summary>
	/// <param name="serviceKey">The service key of the registration.</param>
	/// <param name="expectedName">The name the activity is registered under.</param>
	[Theory]
	[InlineData(null, "Greeting/Greet")]
	[InlineData("   ", "Greeting/Greet")]
	[InlineData(SERVICE_KEY, "tenant-a/Greeting/Greet")]
	public void AddAnnotatedActivitiesFromInterface_RegistersTheAnnotatedMethodUnderItsName(string? serviceKey, string expectedName)
	{
		// Arrange
		RecordingWorkerBuilder builder = new(new ServiceCollection());

		// Act
		builder.AddAnnotatedActivitiesFromInterface<IGreetingActivities>(serviceKey);

		// Assert
		RecordingWorkerBuilder.RegisteredActivity registered = Assert.Single(builder.Activities);
		Assert.Equal(expectedName, registered.Name);
		Assert.Equal("V1", registered.Version);
	}

	/// <summary>
	/// Verifies that the activity runs on the service of its own registration: the unkeyed one without a service key, the keyed one with it.
	/// </summary>
	/// <param name="serviceKey">The service key of the registration.</param>
	/// <param name="expectedGreeting">The greeting of the implementation that has to run.</param>
	[Theory]
	[InlineData(null, "unkeyed")]
	[InlineData(SERVICE_KEY, "keyed")]
	public async Task RegisteredActivity_RunsOnTheServiceOfItsRegistration(string? serviceKey, string expectedGreeting)
	{
		// Arrange
		ServiceCollection services = [];
		services.AddSingleton<IGreetingActivities>(new Greeter("unkeyed"));
		services.AddKeyedSingleton<IGreetingActivities>(SERVICE_KEY, new Greeter("keyed"));
		RecordingWorkerBuilder builder = new(services);
		builder.AddAnnotatedActivitiesFromInterface<IGreetingActivities>(serviceKey);
		await using ServiceProvider provider = services.BuildServiceProvider();
		TaskContext context = new(new OrchestrationInstance { InstanceId = "instance-1", ExecutionId = "execution-1" });

		// Act
		string output = await Assert.Single(builder.Activities).Factory(provider).RunAsync(context, "[]");

		// Assert
		Assert.Equal(expectedGreeting, _converter.Deserialize<string>(output));
	}

	/// <summary>
	/// Verifies that the annotated methods of every interface that the given one extends, at any depth, are registered with its own.
	/// </summary>
	/// <param name="serviceKey">The service key of the registration.</param>
	/// <param name="prefix">What the names start with.</param>
	[Theory]
	[InlineData(null, "")]
	[InlineData(SERVICE_KEY, "tenant-a/")]
	public void AddAnnotatedActivitiesFromInterface_RegistersTheMethodsOfInheritedInterfaces(string? serviceKey, string prefix)
	{
		// Arrange
		RecordingWorkerBuilder builder = new(new ServiceCollection());

		// Act
		builder.AddAnnotatedActivitiesFromInterface<IHostActivities>(serviceKey);

		// Assert
		Assert.Equal(
			[$"{prefix}Greeting/Farewell", $"{prefix}Greeting/Greet", $"{prefix}Greeting/Host"],
			builder.Activities.Select(static activity => activity.Name).Order(StringComparer.Ordinal));
	}

	/// <summary>
	/// Verifies that an inherited activity runs on the service registered for the derived interface.
	/// </summary>
	[Fact]
	public async Task RegisteredInheritedActivity_RunsOnTheServiceOfTheDerivedInterface()
	{
		// Arrange
		ServiceCollection services = [];
		services.AddSingleton<IHostActivities>(new Host());
		RecordingWorkerBuilder builder = new(services);
		builder.AddAnnotatedActivitiesFromInterface<IHostActivities>();
		await using ServiceProvider provider = services.BuildServiceProvider();
		TaskContext context = new(new OrchestrationInstance { InstanceId = "instance-1", ExecutionId = "execution-1" });
		RecordingWorkerBuilder.RegisteredActivity inherited = Assert.Single(builder.Activities, static activity => activity.Name == "Greeting/Greet");

		// Act
		string output = await inherited.Factory(provider).RunAsync(context, "[]");

		// Assert
		Assert.Equal("greeted by the host", _converter.Deserialize<string>(output));
	}

	private interface IFarewellActivities : IGreetingActivities
	{
		[Activity(Name = "Greeting/Farewell", Version = "V1")]
		Task<string> FarewellAsync();
	}

	private interface IHostActivities : IFarewellActivities
	{
		[Activity(Name = "Greeting/Host", Version = "V1")]
		Task<string> HostAsync();
	}

	private sealed class Host : IHostActivities
	{
		public Task<string> GreetAsync() => Task.FromResult("greeted by the host");

		public Task<string> FarewellAsync() => Task.FromResult("farewell");

		public Task<string> HostAsync() => Task.FromResult("host");
	}

	private interface IGreetingActivities
	{
		[Activity(Name = "Greeting/Greet", Version = "V1")]
		Task<string> GreetAsync();
	}

	private sealed class Greeter(string greeting) : IGreetingActivities
	{
		public Task<string> GreetAsync() => Task.FromResult(greeting);
	}
}
