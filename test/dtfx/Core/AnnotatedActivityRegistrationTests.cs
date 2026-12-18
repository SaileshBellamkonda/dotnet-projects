// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using LLL.DurableTask.Worker.Attributes;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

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
	/// Verifies what token an activity receives: none that can be cancelled by default or without a host lifetime, and the stopping token of the host when the registration asks for it, through the generic path too.
	/// </summary>
	/// <param name="cancelOnHostStopping">The option of the registration.</param>
	/// <param name="hasLifetime">Whether the container holds an <see cref="IHostApplicationLifetime"/>, whose host is stopping.</param>
	/// <param name="expected">Whether the token can be cancelled, and whether it is.</param>
	[Theory]
	[InlineData(false, true, "False:False")]
	[InlineData(true, false, "False:False")]
	[InlineData(true, true, "True:True")]
	public async Task RegisteredActivity_GetsTheStoppingTokenOfTheHost_OnlyWhenAskedFor(bool cancelOnHostStopping, bool hasLifetime, string expected)
	{
		// Arrange
		ServiceCollection services = [];
		services.AddSingleton<ITokenActivities>(new TokenActivities());
		using StoppingLifetime lifetime = new();
		if (hasLifetime)
		{
			services.AddSingleton<IHostApplicationLifetime>(lifetime);
		}

		RecordingWorkerBuilder builder = new(services);
		builder.AddAnnotatedActivitiesFromInterface<ITokenActivities>(cancelOnHostStopping: cancelOnHostStopping);
		await using ServiceProvider provider = services.BuildServiceProvider();
		TaskContext context = new(new OrchestrationInstance { InstanceId = "instance-1", ExecutionId = "execution-1" });
		string typeName = $"{typeof(string).FullName}, {typeof(string).Assembly.GetName().Name}";

		// Act
		string plain = await builder.Activities.Single(static activity => activity.Name == "Token/Plain").Factory(provider).RunAsync(context, "[]");
		string generic = await builder.Activities.Single(static activity => activity.Name == "Token/Generic").Factory(provider).RunAsync(context, $"[[\"{typeName}\"],[\"x\"]]");

		// Assert
		Assert.Equal(expected, _converter.Deserialize<string>(plain));
		Assert.Equal(expected, _converter.Deserialize<string>(generic));
	}

	/// <summary>Activities that report on the token they are given.</summary>
	internal interface ITokenActivities
	{
		[Activity(Name = "Token/Plain", Version = "V1")]
		string Plain(CancellationToken cancellationToken);

		[Activity(Name = "Token/Generic", Version = "V1")]
		string Generic<T>(T value, CancellationToken cancellationToken);
	}

	private sealed class TokenActivities : ITokenActivities
	{
		public string Plain(CancellationToken cancellationToken) => Describe(cancellationToken);

		public string Generic<T>(T value, CancellationToken cancellationToken) => Describe(cancellationToken);

		private static string Describe(CancellationToken token) => $"{token.CanBeCanceled}:{token.IsCancellationRequested}";
	}

	/// <summary>The lifetime of a host that is stopping.</summary>
	private sealed class StoppingLifetime : IHostApplicationLifetime, IDisposable
	{
		private readonly CancellationTokenSource _stopping = new();

		public StoppingLifetime() => _stopping.Cancel();

		public CancellationToken ApplicationStarted => CancellationToken.None;

		public CancellationToken ApplicationStopping => _stopping.Token;

		public CancellationToken ApplicationStopped => CancellationToken.None;

		public void StopApplication()
		{
		}

		public void Dispose() => _stopping.Dispose();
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
