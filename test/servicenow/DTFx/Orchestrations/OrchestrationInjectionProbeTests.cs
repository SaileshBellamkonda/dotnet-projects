// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.ServiceNow.DTFx.Harness;

namespace GoldBull.ServiceNow.DTFx.Orchestrations;

/// <summary>
/// The service an injected orchestration takes in its constructor.
/// </summary>
/// <param name="Text">The text the orchestration returns.</param>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "The type is a constructor argument of an orchestration the DTFx runtime creates.")]
public sealed record ProbeGreeting(string Text);

/// <summary>
/// The input of <see cref="InjectedConstructorProbeOrchestration"/>.
/// </summary>
/// <param name="Name">The name to greet.</param>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "The type crosses the DTFx serialization boundary, which needs it to be public.")]
public sealed record ProbeInputV1(string Name) : BaseInput;

/// <summary>
/// The result of <see cref="InjectedConstructorProbeOrchestration"/>.
/// </summary>
/// <param name="Text">The greeting.</param>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "The type crosses the DTFx serialization boundary, which needs it to be public.")]
public sealed record ProbeResultV1(string Text) : BaseResult;

/// <summary>
/// An orchestration that takes a service in its constructor, registered by scanning like the ticket-dedup orchestrations.
/// </summary>
/// <param name="greeting">The injected service.</param>
[Orchestration(Name = NAME, Version = "V1")]
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "This class is instantiated by the DTFx runtime, so it is not actually unused.")]
internal sealed class InjectedConstructorProbeOrchestration(ProbeGreeting greeting) : OrchestrationBase<ProbeInputV1, ProbeResultV1>
{
	public const string NAME = "Test/Probe/InjectedConstructor";

	protected override Task<ProbeResultV1> ExecuteAsync(EOrchestrationContext context, ProbeInputV1 input)
		=> Task.FromResult(new ProbeResultV1($"{greeting.Text} {input.Name}"));
}

/// <summary>
/// Probes whether the worker builds an orchestration through the container, so that a constructor argument is injected.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class OrchestrationInjectionProbeTests
{
	private static HarnessOptions Options(Action<IServiceCollection>? services, TimeSpan timeout)
		=> new()
		{
			ConfigureServices = services,
			ConfigureWorker = static builder => builder.AddAnnotatedOrchestrationsFrom(typeof(InjectedConstructorProbeOrchestration)),
			ReplayAfterRun = false,
			RunTimeout = timeout,
		};

	/// <summary>
	/// Verifies that an orchestration registered by scanning receives a constructor argument registered in the container.
	/// </summary>
	[Fact]
	public async Task Orchestration_WithAConstructorArgument_ReceivesTheRegisteredService()
	{
		// Arrange
		await using TicketDedupOrchestrationHarness harness = await TicketDedupOrchestrationHarness.StartAsync(Options(static services => services.AddSingleton(new ProbeGreeting("hello")), TimeSpan.FromSeconds(20)));

		// Act
		HarnessRun<ProbeResultV1> run = await harness.RunAsync<ProbeResultV1>(InjectedConstructorProbeOrchestration.NAME, "V1", new ProbeInputV1("world"), TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(OrchestrationStatus.Completed, run.State.OrchestrationStatus);
		Assert.Equal("hello world", run.Result.Text);
	}

	/// <summary>
	/// Verifies that the argument comes from the container: without the registration the instance never completes, because the worker cannot build the orchestration.
	/// </summary>
	[Fact]
	public async Task Orchestration_WithAConstructorArgument_DoesNotCompleteWhenTheServiceIsNotRegistered()
	{
		// Arrange
		await using TicketDedupOrchestrationHarness harness = await TicketDedupOrchestrationHarness.StartAsync(Options(services: null, TimeSpan.FromSeconds(3)));

		// Act & Assert
		_ = await Assert.ThrowsAsync<TimeoutException>(() => harness.RunAsync<ProbeResultV1>(InjectedConstructorProbeOrchestration.NAME, "V1", new ProbeInputV1("world"), TestContext.Current.CancellationToken));
	}
}
