// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf.Workflow.Steps;

/// <summary>
/// The host of the tests: the container that a host writes for a credential domain with the RESTCONF protocol, with the steps registered through the public call of the facade of <c>NetTiller.Workflow.Steps</c> and a fake client behind them.
/// </summary>
/// <remarks>
/// <para>
/// The steps are not registered with the verb of the satellite here: the tests of this file group are about what a step does, and the registration is proven in its own tests. The registration call is the one that the verb makes, with the pack and the owner
/// of the satellite, so the steps are created by the facade, with the runner, the options and the secrets of the credential domain, exactly as in a host.
/// </para>
/// </remarks>
internal static class RestConfStepHost
{
	/// <summary>The host that the credential domain is configured with.</summary>
	internal const string HOST = "device.example.com";

	/// <summary>The service key of a keyed credential domain.</summary>
	internal const string KEY = "lab";

	/// <summary>The password that the credential domain is configured with; a literal that no output may carry.</summary>
	internal const string PASSWORD = "Sup3rS3cret!";

	/// <summary>Builds a container.</summary>
	/// <param name="client">The client that the steps call.</param>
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
		services?.Invoke(collection);
		_ = collection.AddWorkflowWorker(worker => worker.AddContributedSteps<IRestConfSteps>(
			RestConfStepsNames.PACK,
			RestConfStepsNames.OWNER,
			key,
			context => new RestConfSteps(context, client)));
		return collection.BuildServiceProvider();
	}

	/// <summary>Resolves the steps from the container, the way the worker resolves them for each run.</summary>
	/// <param name="provider">The container.</param>
	/// <param name="key">The service key of the credential domain, or <see langword="null"/> for the default domain.</param>
	/// <returns>The steps.</returns>
	internal static IRestConfSteps Steps(IServiceProvider provider, string? key = null)
	{
		ArgumentNullException.ThrowIfNull(provider);

		return key is null ? provider.GetRequiredService<IRestConfSteps>() : provider.GetRequiredKeyedService<IRestConfSteps>(key);
	}

	/// <summary>Returns the failure that a step raised, after checking that it carries a recognised code.</summary>
	/// <param name="action">The call of the step.</param>
	/// <returns>The failure, and the code from its reason.</returns>
	internal static async Task<(StepFailureException Failure, string Code)> FailureOfAsync(Func<Task> action)
	{
		ArgumentNullException.ThrowIfNull(action);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(action).ConfigureAwait(true);
		Assert.True(NetTillerFailure.TryParseReason(failure.Message, out string? code), $"The reason has no code: {failure.Message}");
		return (failure, code);
	}
}
