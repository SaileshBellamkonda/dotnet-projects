// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using DurableTask.Core.Middleware;

using LLL.DurableTask.EFCore;

using Microsoft.Extensions.Hosting;

namespace GoldBull.NetTiller.DTFx.Activities;

/// <summary>The owner constants and the host helpers that the tests of contributed activities and orchestrations share.</summary>
internal static class ContributedSamples
{
	/// <summary>The owner of the pack <c>Sample</c>.</summary>
	public const string SAMPLE_OWNER = "Acme.Sample.DTFx.Activities";

	/// <summary>The owner of the pack <c>lab</c>.</summary>
	public const string LAB_OWNER = "Acme.Lab.DTFx.Activities";

	/// <summary>Creates the collection of a host: logging, the in-process engine that the worker is built on, and the Core registration of each credential domain.</summary>
	/// <param name="keys">The service keys of the credential domains; <see langword="null"/> is the default domain.</param>
	/// <returns>The collection.</returns>
	public static ServiceCollection NewServices(params IReadOnlyList<string?> keys)
	{
		ServiceCollection services = new();
		services.AddLogging();
		_ = services.AddDurableTaskEFCoreStorage().UseInMemoryDatabase("contributed-" + Guid.NewGuid().ToString("N"));
		foreach (string? key in keys)
		{
			_ = services.AddNetTillerWithDefaultDrivers(configure: null, serviceKey: key);
		}

		return services;
	}

	/// <summary>Resolves the hosted services, which builds the worker from the creators of the whole collection and so refuses a name and version that was registered twice.</summary>
	/// <param name="services">The collection of the host.</param>
	/// <returns>The hosted services; the engine behind them is not started.</returns>
	public static List<IHostedService> ResolveHostedServices(IServiceCollection services)
	{
		ArgumentNullException.ThrowIfNull(services);

		using ServiceProvider provider = services.BuildServiceProvider();
		return [.. provider.GetServices<IHostedService>()];
	}

	/// <summary>Lists the activities that the collection holds creators for, with the name and version of each.</summary>
	/// <param name="services">The collection of the host.</param>
	/// <returns>The names and versions, sorted by ordinal comparison of the name and then of the version, as the engine compares them.</returns>
	public static (string Name, string Version)[] ActivityCreators(IServiceCollection services)
	{
		ArgumentNullException.ThrowIfNull(services);

		return
		[
			.. services
				.Where(static descriptor => descriptor.ServiceType == typeof(ObjectCreator<TaskActivity>))
				.Select(static descriptor => (ObjectCreator<TaskActivity>)descriptor.ImplementationInstance!)
				.Select(static creator => (creator.Name, creator.Version))
				.OrderBy(static creator => creator.Name, StringComparer.Ordinal)
				.ThenBy(static creator => creator.Version, StringComparer.Ordinal),
		];
	}

	/// <summary>Lists the orchestrations that the collection holds creators for, with the name and version of each.</summary>
	/// <param name="services">The collection of the host.</param>
	/// <returns>The names and versions, sorted by ordinal comparison of the name and then of the version, as the engine compares them.</returns>
	public static (string Name, string Version)[] OrchestrationCreators(IServiceCollection services)
	{
		ArgumentNullException.ThrowIfNull(services);

		return
		[
			.. services
				.Where(static descriptor => descriptor.ServiceType == typeof(ObjectCreator<TaskOrchestration>))
				.Select(static descriptor => (ObjectCreator<TaskOrchestration>)descriptor.ImplementationInstance!)
				.Select(static creator => (creator.Name, creator.Version))
				.OrderBy(static creator => creator.Name, StringComparer.Ordinal)
				.ThenBy(static creator => creator.Version, StringComparer.Ordinal),
		];
	}
}

/// <summary>Activities of the pack <c>Sample</c>: two names, two versions, one with a nested segment.</summary>
internal interface ISampleActivities
{
	/// <summary>Echoes its input.</summary>
	/// <param name="input">The input.</param>
	/// <returns>The input.</returns>
	[Activity(Name = "Sample/Echo", Version = "V1")]
	Task<string> EchoAsync(string input);

	/// <summary>Writes an audit record.</summary>
	/// <param name="input">The record.</param>
	/// <returns>The record.</returns>
	[Activity(Name = "Sample/Audit/Write", Version = "V2")]
	Task<string> WriteAuditAsync(string input);
}

/// <summary>The implementation of <see cref="ISampleActivities"/> that keeps the context it was created with.</summary>
/// <param name="context">The context of the resolution.</param>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container through the delegate of the registration.")]
internal sealed class SampleActivities(DeviceActivityContext context) : ISampleActivities
{
	/// <summary>Gets the context the activities were created with.</summary>
	/// <value>The context.</value>
	public DeviceActivityContext Context { get; } = context;

	/// <inheritdoc/>
	public Task<string> EchoAsync(string input) => Task.FromResult(input);

	/// <inheritdoc/>
	public Task<string> WriteAuditAsync(string input) => Task.FromResult(input);
}

/// <summary>One activity name at two versions, which the engine registers twice and a runner must know once.</summary>
internal interface IEchoVersionsActivities
{
	/// <summary>Echoes its input.</summary>
	/// <param name="input">The input.</param>
	/// <returns>The input.</returns>
	[Activity(Name = "Sample/Echo", Version = "V1")]
	Task<string> EchoAsync(string input);

	/// <summary>Echoes its input with a suffix.</summary>
	/// <param name="input">The input.</param>
	/// <returns>The input and the suffix.</returns>
	[Activity(Name = "Sample/Echo", Version = "V2")]
	Task<string> EchoWithSuffixAsync(string input);
}

/// <summary>Three activities of the pack <c>Sample</c>, to tell a check of the first name from a check of all of them.</summary>
internal interface IWideSampleActivities
{
	/// <summary>The first activity.</summary>
	/// <param name="input">The input.</param>
	/// <returns>The input.</returns>
	[Activity(Name = "Sample/Wide/One", Version = "V1")]
	Task<string> OneAsync(string input);

	/// <summary>The second activity.</summary>
	/// <param name="input">The input.</param>
	/// <returns>The input.</returns>
	[Activity(Name = "Sample/Wide/Two", Version = "V1")]
	Task<string> TwoAsync(string input);

	/// <summary>The third activity.</summary>
	/// <param name="input">The input.</param>
	/// <returns>The input.</returns>
	[Activity(Name = "Sample/Wide/Three", Version = "V1")]
	Task<string> ThreeAsync(string input);
}

/// <summary>An interface that extends <see cref="ISampleActivities"/> with one activity of its own.</summary>
internal interface IDerivedSampleActivities : ISampleActivities
{
	/// <summary>The activity that the interface declares itself.</summary>
	/// <param name="input">The input.</param>
	/// <returns>The input.</returns>
	[Activity(Name = "Sample/Derived", Version = "V1")]
	Task<string> DerivedAsync(string input);
}

/// <summary>An interface that declares the name and version of an activity that it also inherits from <see cref="ISampleActivities"/>.</summary>
internal interface IClashingDerivedActivities : ISampleActivities
{
	/// <summary>The activity whose name and version are those of <see cref="ISampleActivities.EchoAsync"/>.</summary>
	/// <param name="input">The input.</param>
	/// <returns>The input.</returns>
	[Activity(Name = "Sample/Echo", Version = "V1")]
	Task<string> EchoAgainAsync(string input);
}

/// <summary>An interface of the pack <c>Sample</c> that inherits an activity of the pack <c>lab</c>.</summary>
internal interface IForeignDerivedActivities : ILabActivities
{
	/// <summary>The activity that the interface declares itself.</summary>
	/// <param name="input">The input.</param>
	/// <returns>The input.</returns>
	[Activity(Name = "Sample/Derived", Version = "V1")]
	Task<string> DerivedAsync(string input);
}

/// <summary>An activity without a name.</summary>
internal interface IUnnamedActivities
{
	/// <summary>Echoes its input.</summary>
	/// <param name="input">The input.</param>
	/// <returns>The input.</returns>
	[Activity(Version = "V1")]
	Task<string> EchoAsync(string input);
}

/// <summary>An activity without a version.</summary>
internal interface IUnversionedActivities
{
	/// <summary>Echoes its input.</summary>
	/// <param name="input">The input.</param>
	/// <returns>The input.</returns>
	[Activity(Name = "Sample/Unversioned")]
	Task<string> EchoAsync(string input);
}

/// <summary>Three activities of the pack <c>Command</c> whose second name derives the operation of a built-in activity.</summary>
internal interface ICommandSecondActivities
{
	/// <summary>The first activity.</summary>
	/// <param name="input">The input.</param>
	/// <returns>The output.</returns>
	[Activity(Name = "Command/Echo", Version = "V1")]
	Task<string> EchoAsync(string input);

	/// <summary>The second activity, which derives <c>command.send</c>.</summary>
	/// <param name="input">The input.</param>
	/// <returns>The output.</returns>
	[Activity(Name = "Command/Send", Version = "V1")]
	Task<string> SendAsync(string input);

	/// <summary>The third activity.</summary>
	/// <param name="input">The input.</param>
	/// <returns>The output.</returns>
	[Activity(Name = "Command/Other", Version = "V1")]
	Task<string> OtherAsync(string input);
}

/// <summary>Three activities of the pack <c>Command</c> whose last name derives the operation of a built-in activity.</summary>
internal interface ICommandLastActivities
{
	/// <summary>The first activity.</summary>
	/// <param name="input">The input.</param>
	/// <returns>The output.</returns>
	[Activity(Name = "Command/Echo", Version = "V1")]
	Task<string> EchoAsync(string input);

	/// <summary>The second activity.</summary>
	/// <param name="input">The input.</param>
	/// <returns>The output.</returns>
	[Activity(Name = "Command/Other", Version = "V1")]
	Task<string> OtherAsync(string input);

	/// <summary>The last activity, which derives <c>command.send</c>.</summary>
	/// <param name="input">The input.</param>
	/// <returns>The output.</returns>
	[Activity(Name = "Command/Send", Version = "V1")]
	Task<string> SendAsync(string input);
}

/// <summary>An activity of the pack <c>lab</c> whose name equals the name of <see cref="ISampleActivities.EchoAsync"/> under the service key <c>lab</c>.</summary>
internal interface ILabActivities
{
	/// <summary>Echoes its input.</summary>
	/// <param name="input">The input.</param>
	/// <returns>The input.</returns>
	[Activity(Name = "lab/Sample/Echo", Version = "V1")]
	Task<string> EchoAsync(string input);
}

/// <summary>An activity whose name derives the operation of a built-in activity.</summary>
internal interface ICommandSendActivities
{
	/// <summary>Sends a command.</summary>
	/// <param name="input">The command.</param>
	/// <returns>The output.</returns>
	[Activity(Name = "Command/Send", Version = "V1")]
	Task<string> SendAsync(string input);
}

/// <summary>An activity whose name derives the operation of a built-in activity that changes the device, in the case of the pack that differs from the built-in name.</summary>
internal interface IConfigSaveActivities
{
	/// <summary>Saves the configuration.</summary>
	/// <param name="input">The request.</param>
	/// <returns>The result.</returns>
	[Activity(Name = "config/SAVE", Version = "V1")]
	Task<string> SaveAsync(string input);
}

/// <summary>An activity of the pack <c>Sample</c> that starts with a reserved first segment.</summary>
internal interface IReservedNameActivities
{
	/// <summary>Echoes its input.</summary>
	/// <param name="input">The input.</param>
	/// <returns>The input.</returns>
	[Activity(Name = "ITSM/Echo", Version = "V1")]
	Task<string> EchoAsync(string input);
}

/// <summary>An interface that declares no activity.</summary>
internal interface INoActivities
{
	/// <summary>A method without an attribute.</summary>
	/// <returns>Nothing.</returns>
	Task NothingAsync();
}

/// <summary>The implementation of <see cref="IDerivedSampleActivities"/>.</summary>
/// <param name="context">The context of the resolution.</param>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container through the delegate of the registration.")]
internal sealed class DerivedSampleActivities(DeviceActivityContext context) : IDerivedSampleActivities
{
	/// <summary>Gets the context the activities were created with.</summary>
	/// <value>The context.</value>
	public DeviceActivityContext Context { get; } = context;

	/// <inheritdoc/>
	public Task<string> EchoAsync(string input) => Task.FromResult(input);

	/// <inheritdoc/>
	public Task<string> WriteAuditAsync(string input) => Task.FromResult(input);

	/// <inheritdoc/>
	public Task<string> DerivedAsync(string input) => Task.FromResult(input);
}

/// <summary>The implementation of <see cref="IEchoVersionsActivities"/> that keeps the context it was created with.</summary>
/// <param name="context">The context of the resolution.</param>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container through the delegate of the registration.")]
internal sealed class EchoVersionsActivities(DeviceActivityContext context) : IEchoVersionsActivities
{
	/// <summary>Gets the context the activities were created with.</summary>
	/// <value>The context.</value>
	public DeviceActivityContext Context { get; } = context;

	/// <inheritdoc/>
	public Task<string> EchoAsync(string input) => Task.FromResult(input);

	/// <inheritdoc/>
	public Task<string> EchoWithSuffixAsync(string input) => Task.FromResult(input + "!");
}

/// <summary>The implementation of <see cref="IWideSampleActivities"/>.</summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container through the delegate of the registration.")]
internal sealed class WideSampleActivities : IWideSampleActivities
{
	/// <inheritdoc/>
	public Task<string> OneAsync(string input) => Task.FromResult(input);

	/// <inheritdoc/>
	public Task<string> TwoAsync(string input) => Task.FromResult(input);

	/// <inheritdoc/>
	public Task<string> ThreeAsync(string input) => Task.FromResult(input);
}

/// <summary>An activity that the host registers with the engine directly.</summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the engine through the factory of the registration.")]
internal sealed class HostActivity : TaskActivity<string, string>
{
	/// <inheritdoc/>
	protected override string Execute(TaskContext context, string input) => input;
}

/// <summary>An orchestration that the host registers with the engine directly.</summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the engine through the factory of the registration.")]
internal sealed class HostOrchestration : TaskOrchestration<string, string>
{
	/// <inheritdoc/>
	public override Task<string> RunTask(OrchestrationContext context, string input) => Task.FromResult(input);
}

/// <summary>An orchestration of the pack <c>Sample</c>.</summary>
[Orchestration(Name = "Sample/Run", Version = "V1")]
internal class SampleOrchestration : TaskOrchestration<string, string>
{
	/// <inheritdoc/>
	public override Task<string> RunTask(OrchestrationContext context, string input) => Task.FromResult(input);
}

/// <summary>A second orchestration of the pack <c>Sample</c>.</summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Only its type is read, by the registration.")]
[Orchestration(Name = "Sample/Audit/Run", Version = "V2")]
internal sealed class SampleAuditOrchestration : TaskOrchestration<string, string>
{
	/// <inheritdoc/>
	public override Task<string> RunTask(OrchestrationContext context, string input) => Task.FromResult(input);
}

/// <summary>An orchestration that claims the name and version of <see cref="SampleOrchestration"/>.</summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Only its type is read, by the registration.")]
[Orchestration(Name = "Sample/Run", Version = "V1")]
internal sealed class SampleOrchestrationTwin : TaskOrchestration<string, string>
{
	/// <inheritdoc/>
	public override Task<string> RunTask(OrchestrationContext context, string input) => Task.FromResult(input);
}

/// <summary>An orchestration whose attribute holds a name and no version.</summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Only its type is read, by the registration.")]
[Orchestration(Name = "Sample/NameOnly")]
internal sealed class NameOnlySampleOrchestration : TaskOrchestration<string, string>
{
	/// <inheritdoc/>
	public override Task<string> RunTask(OrchestrationContext context, string input) => Task.FromResult(input);
}

/// <summary>An orchestration whose attribute holds a version and no name.</summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Only its type is read, by the registration.")]
[Orchestration(Version = "V1")]
internal sealed class VersionOnlySampleOrchestration : TaskOrchestration<string, string>
{
	/// <inheritdoc/>
	public override Task<string> RunTask(OrchestrationContext context, string input) => Task.FromResult(input);
}

/// <summary>A third orchestration of the pack <c>Sample</c>.</summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Only its type is read, by the registration.")]
[Orchestration(Name = "Sample/Report/Run", Version = "V1")]
internal sealed class SampleReportOrchestration : TaskOrchestration<string, string>
{
	/// <inheritdoc/>
	public override Task<string> RunTask(OrchestrationContext context, string input) => Task.FromResult(input);
}

/// <summary>A class derived from <see cref="SampleOrchestration"/> that carries no attribute of its own.</summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Only its type is read, by the registration.")]
internal sealed class DerivedSampleOrchestration : SampleOrchestration;

/// <summary>An abstract orchestration with an attribute.</summary>
[Orchestration(Name = "Sample/Abstract", Version = "V1")]
internal abstract class AbstractSampleOrchestration : TaskOrchestration<string, string>;

/// <summary>A class with an orchestration attribute that is not an orchestration.</summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Only its type is read, by the registration.")]
[Orchestration(Name = "Sample/NotOne", Version = "V1")]
internal sealed class NotAnOrchestration;

/// <summary>An orchestration whose attribute holds no name and no version.</summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Only its type is read, by the registration.")]
[Orchestration]
internal sealed class UnnamedSampleOrchestration : TaskOrchestration<string, string>
{
	/// <inheritdoc/>
	public override Task<string> RunTask(OrchestrationContext context, string input) => Task.FromResult(input);
}

/// <summary>An orchestration of the pack <c>Sample</c> that starts with a reserved first segment.</summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Only its type is read, by the registration.")]
[Orchestration(Name = "ITSM/Run", Version = "V1")]
internal sealed class ReservedNameOrchestration : TaskOrchestration<string, string>
{
	/// <inheritdoc/>
	public override Task<string> RunTask(OrchestrationContext context, string input) => Task.FromResult(input);
}

/// <summary>
/// A worker builder over a real one that throws from the registration of the activity or the orchestration at a given position, to show what a registration leaves behind when the engine fails part of the way: the registrations before the position are made, the others are not.
/// </summary>
/// <param name="inner">The builder that registers what does not fail.</param>
/// <param name="failOnActivity">The position, counted from one, of the activity registration that throws; zero for none.</param>
/// <param name="failOnOrchestration">The position, counted from one, of the orchestration registration that throws; zero for none.</param>
internal sealed class FailingWorkerBuilder(IDurableTaskWorkerBuilder inner, int failOnActivity = 0, int failOnOrchestration = 0) : IDurableTaskWorkerBuilder
{
	/// <summary>The message of the exception that the double throws.</summary>
	public const string FAILURE = "The engine refused the registration.";

	private int _activities;

	private int _orchestrations;

	/// <inheritdoc/>
	public IServiceCollection Services => inner.Services;

	/// <inheritdoc/>
	public bool HasAllOrchestrations
	{
		get => inner.HasAllOrchestrations;
		set => inner.HasAllOrchestrations = value;
	}

	/// <inheritdoc/>
	public bool HasAllActivities
	{
		get => inner.HasAllActivities;
		set => inner.HasAllActivities = value;
	}

	/// <inheritdoc/>
	public DurableTaskWorkerBuilder AddActivity(Func<IServiceProvider, TaskActivity> factory, string name, string version)
		=> ++_activities == failOnActivity ? throw new InvalidOperationException(FAILURE) : inner.AddActivity(factory, name, version);

	/// <inheritdoc/>
	public DurableTaskWorkerBuilder AddOrchestration(Func<IServiceProvider, TaskOrchestration> factory, string name, string version)
		=> ++_orchestrations == failOnOrchestration ? throw new InvalidOperationException(FAILURE) : inner.AddOrchestration(factory, name, version);

	/// <inheritdoc/>
	public DurableTaskWorkerBuilder AddOrchestrationDispatcherMiddleware(Func<IServiceProvider, Func<DispatchMiddlewareContext, Func<Task>, Task>> middleware)
		=> inner.AddOrchestrationDispatcherMiddleware(middleware);

	/// <inheritdoc/>
	public DurableTaskWorkerBuilder AddActivityDispatcherMiddleware(Func<IServiceProvider, Func<DispatchMiddlewareContext, Func<Task>, Task>> middleware)
		=> inner.AddActivityDispatcherMiddleware(middleware);
}
