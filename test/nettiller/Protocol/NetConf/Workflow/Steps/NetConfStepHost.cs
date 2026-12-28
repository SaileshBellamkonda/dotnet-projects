// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf.Workflow.Steps;

/// <summary>
/// A host that registers the steps the way an application does, with the fake client in place of the client of the package.
/// </summary>
internal static class NetConfStepHost
{
	internal const string HOST = "device.example.com";

	internal const string PASSWORD = "Sup3rS3cret!";

	internal static ServiceProvider Build(NetConfFakeClient client, string? key = null, Action<NetTillerOptions>? configure = null, TimeProvider? time = null)
	{
		ArgumentNullException.ThrowIfNull(client);

		ServiceCollection services = new();
		if (time is not null)
		{
			_ = services.AddSingleton(time);
		}

		_ = services.AddNetTiller(
			options =>
			{
				options.Host = HOST;
				options.Password = PASSWORD;
				configure?.Invoke(options);
			},
			key).UseNetConfProtocol();
		_ = services.AddKeyedSingleton<INetConfClient>(key, client);
		_ = services.AddWorkflowWorker(worker => worker.AddNetTillerNetConfSteps(key));
		return services.BuildServiceProvider();
	}

	internal static INetConfSteps Steps(IServiceProvider provider, string? key = null)
		=> key is null ? provider.GetRequiredService<INetConfSteps>() : provider.GetRequiredKeyedService<INetConfSteps>(key);

	internal static async Task<(StepFailureException Failure, string Code)> FailureOfAsync(Func<Task> action)
	{
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(action);
		Assert.True(NetTillerFailure.TryParseReason(failure.Message, out string? code), $"The reason has no code: {failure.Message}");
		return (failure, code);
	}
}
