// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using DurableTask.Core;

using LLL.DurableTask.EFCore;

using Microsoft.Extensions.Hosting;

namespace GoldBull.NetTiller.DTFx;

/// <summary>
/// Tests that registering the built-in orchestrations more than once registers them once with the worker: the engine keeps neither the first nor the last registration of a name and version, it piles them up and refuses the
/// pile when the worker is built, which happens when the hosted services are resolved, so the test resolves them.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class OrchestrationRepeatedRegistrationTests
{
	private static int OrchestrationCreators(IServiceCollection services)
		=> services.Count(static descriptor => descriptor.ServiceType == typeof(ObjectCreator<TaskOrchestration>));

	/// <summary>
	/// Verifies that a second registration adds no orchestration to the worker, and that the worker can be built afterwards.
	/// </summary>
	[Fact]
	public void AddNetTillerOrchestrations_CalledTwice_RegistersTheOrchestrationsOnceAndTheWorkerCanBeBuilt()
	{
		// Arrange
		ServiceCollection services = new();
		services.AddLogging();
		_ = services.AddDurableTaskEFCoreStorage().UseInMemoryDatabase("repeated-" + Guid.NewGuid().ToString("N"));
		services.AddDurableTaskWorker(builder => builder.AddNetTillerOrchestrations());
		int afterFirst = OrchestrationCreators(services);

		// Act
		services.AddDurableTaskWorker(builder => builder.AddNetTillerOrchestrations());
		using ServiceProvider provider = services.BuildServiceProvider();
		List<IHostedService> hosted = [.. provider.GetServices<IHostedService>()];

		// Assert
		Assert.Equal(9, afterFirst);
		Assert.Equal(9, OrchestrationCreators(services));
		Assert.NotEmpty(hosted);
	}
}
