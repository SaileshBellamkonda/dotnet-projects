// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using DurableTask.Core.Middleware;

using LLL.DurableTask.EFCore;

using Microsoft.Extensions.Hosting;

namespace GoldBull.NetTiller.Protocol.RestConf.DTFx.Activities;

/// <summary>
/// The host of the tests: the container that a host writes for a credential domain with the RESTCONF protocol, with the activities registered by the verb of the satellite and a fake client in place of the real one.
/// </summary>
/// <remarks>
/// <para>
/// The fake client is registered after <c>UseRestConfProtocol</c>, which registers the real one only where none is registered yet, so the requirement of the verb (the protocol of the domain) is met and the activities still reach the fake. The activities are created by the facade, with the
/// runner, the options and the secrets of the credential domain, exactly as in a host. The activities are resolved from the container the way the worker resolves them for each run.
/// </para>
/// </remarks>
internal static class RestConfActivityHost
{
	/// <summary>The host that the credential domain is configured with.</summary>
	internal const string HOST = "device.example.com";

	/// <summary>The service key of a keyed credential domain.</summary>
	internal const string KEY = "lab";

	/// <summary>The password that the credential domain is configured with; a literal that no output may carry.</summary>
	internal const string PASSWORD = "Sup3rS3cret!";

	/// <summary>Creates the collection of a host with the in-process engine that the worker is built on: logging and the in-memory storage of Durable Task, and nothing of NetTiller.</summary>
	/// <returns>The collection.</returns>
	internal static ServiceCollection NewServices()
	{
		ServiceCollection services = new();
		_ = services.AddLogging();
		_ = services.AddDurableTaskEFCoreStorage().UseInMemoryDatabase("restconf-" + Guid.NewGuid().ToString("N"));
		return services;
	}

	/// <summary>Resolves the hosted services, which builds the worker from the creators of the whole collection and so refuses a name and version that was registered twice.</summary>
	/// <param name="services">The collection of the host.</param>
	/// <returns>The hosted services; the engine behind them is not started.</returns>
	internal static List<IHostedService> BuildWorker(IServiceCollection services)
	{
		ArgumentNullException.ThrowIfNull(services);

		using ServiceProvider provider = services.BuildServiceProvider();
		return [.. provider.GetServices<IHostedService>()];
	}

	/// <summary>Lists the activities that the collection holds creators for, with the name and version of each.</summary>
	/// <param name="services">The collection of the host.</param>
	/// <returns>The names and versions, sorted by ordinal comparison of the name and then of the version, as the engine compares them.</returns>
	internal static (string Name, string Version)[] ActivityCreators(IServiceCollection services)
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

	/// <summary>Builds a container.</summary>
	/// <param name="client">The client that the activities call.</param>
	/// <param name="key">The service key of the credential domain, or <see langword="null"/> for the default domain.</param>
	/// <param name="configure">Changes the options of the credential domain after the host set them, or <see langword="null"/>.</param>
	/// <param name="time">The time provider of the host, or <see langword="null"/> for the real one.</param>
	/// <param name="services">Changes the collection, or <see langword="null"/>.</param>
	/// <param name="sshSession">Whether the credential domain also has the SSH protocol as its session protocol, as a domain that reaches a device both ways has.</param>
	/// <returns>The container.</returns>
	internal static ServiceProvider Build(FakeRestConfClient client, string? key = null, Action<NetTillerOptions>? configure = null, TimeProvider? time = null, Action<ServiceCollection>? services = null, bool sshSession = false)
	{
		ArgumentNullException.ThrowIfNull(client);

		ServiceCollection collection = new();
		if (time is not null)
		{
			_ = collection.AddSingleton(time);
		}

		INetTillerBuilder netTiller = collection.AddNetTiller(
			options =>
			{
				options.Host = HOST;
				options.Password = PASSWORD;
				configure?.Invoke(options);
			},
			key);
		if (sshSession)
		{
			_ = netTiller.UseSshProtocol();
		}

		_ = netTiller.UseRestConfProtocol();
		_ = collection.AddKeyedSingleton<IRestConfClient>(key, client);
		services?.Invoke(collection);
		_ = collection.AddDurableTaskWorker(worker => worker.AddNetTillerRestConfActivities(key));
		return collection.BuildServiceProvider();
	}

	/// <summary>Resolves the activities from the container, the way the worker resolves them for each run.</summary>
	/// <param name="provider">The container.</param>
	/// <param name="key">The service key of the credential domain, or <see langword="null"/> for the default domain.</param>
	/// <returns>The activities.</returns>
	internal static IRestConfActivities Activities(IServiceProvider provider, string? key = null)
	{
		ArgumentNullException.ThrowIfNull(provider);

		return key is null ? provider.GetRequiredService<IRestConfActivities>() : provider.GetRequiredKeyedService<IRestConfActivities>(key);
	}

	/// <summary>Returns the failure that an activity raised, after checking that it carries a recognised code.</summary>
	/// <param name="action">The call of the activity.</param>
	/// <returns>The failure, and the code from its reason.</returns>
	internal static async Task<(DurableTaskFailureException Failure, string Code)> FailureOfAsync(Func<Task> action)
	{
		ArgumentNullException.ThrowIfNull(action);

		DurableTaskFailureException failure = await Assert.ThrowsAsync<DurableTaskFailureException>(action).ConfigureAwait(true);
		Assert.True(NetTillerFailure.TryParseReason(failure.Message, out string? code), $"The reason has no code: {failure.Message}");
		return (failure, code);
	}
}
