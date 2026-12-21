// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf.DTFx.Activities;

/// <summary>
/// The host of the tests: the container that a host writes for a credential domain with the RESTCONF protocol, with the activities registered through the facade of <c>NetTiller.DTFx.Activities</c> and a fake client in place of the real one.
/// </summary>
/// <remarks>
/// <para>
/// The fake client is registered after <c>UseRestConfProtocol</c>, which registers the real one only where none is registered yet, so the protocol of the domain is in place and the activities still reach the fake. The activities are created by the facade, with the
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
		_ = collection.AddDurableTaskWorker(worker => Register(worker, key));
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

	// The registration through the facade, as the verb of the satellite does it; the verb itself is the subject of the tests of the registration.
	private static void Register(IDurableTaskWorkerBuilder worker, string? key)
		=> worker.AddContributedActivities<IRestConfActivities>(RestConfActivitiesNames.PACK, RestConfActivitiesNames.OWNER, key, static context => new RestConfActivities(context, ClientOf(context)));

	private static IRestConfClient ClientOf(DeviceActivityContext context)
		=> context.ServiceKey is null ? context.Services.GetRequiredService<IRestConfClient>() : context.Services.GetRequiredKeyedService<IRestConfClient>(context.ServiceKey);
}
