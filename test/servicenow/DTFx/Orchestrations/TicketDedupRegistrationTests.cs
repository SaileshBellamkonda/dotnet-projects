// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.DTFx.Orchestrations;

/// <summary>
/// Unit tests for the worker registration extensions of the ticket-dedup orchestrations. That a registered orchestration runs is covered by the engine tests.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TicketDedupRegistrationTests
{
	/// <summary>
	/// A derived orchestration that forgot its own <c>[Orchestration]</c> attribute.
	/// </summary>
	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Only its type is used by the registration tests.")]
	private sealed class UnattributedDedupOrchestration(IJsonLogicEngine ruleEngine) : TicketDedupOrchestrationBase(ruleEngine);

	/// <summary>
	/// Verifies that the default registration rejects a null builder and returns the builder it was given.
	/// </summary>
	[Fact]
	public void AddITSMTicketDedupOrchestration_NullBuilder_ThrowsAndOtherwiseChains()
	{
		// Arrange
		DurableTaskWorkerBuilder builder = new(new ServiceCollection());

		// Act & Assert
		Assert.Throws<ArgumentNullException>(() => ServiceNowDTFxDurableTaskWorkerBuilderExtensions.AddITSMTicketDedupOrchestration(null!));
		Assert.Same(builder, builder.AddITSMTicketDedupOrchestration());
	}

	/// <summary>
	/// Verifies that the generic registration rejects a null builder and returns the builder it was given for an attributed derived orchestration.
	/// </summary>
	[Fact]
	public void AddITSMTicketDedupOrchestrationOfT_NullBuilder_ThrowsAndOtherwiseChains()
	{
		// Arrange
		DurableTaskWorkerBuilder builder = new(new ServiceCollection());

		// Act & Assert
		Assert.Throws<ArgumentNullException>(() => ServiceNowDTFxDurableTaskWorkerBuilderExtensions.AddITSMTicketDedupOrchestration<ImportDedupTestOrchestration>(null!));
		Assert.Same(builder, builder.AddITSMTicketDedupOrchestration<ImportDedupTestOrchestration>());
	}

	/// <summary>
	/// Verifies that the default and a derived orchestration can both be registered on one worker, and that registering the default twice does not fail the call.
	/// </summary>
	[Fact]
	public void AddITSMTicketDedupOrchestration_DefaultAndDerived_RegisterTogether()
	{
		// Arrange
		DurableTaskWorkerBuilder builder = new(new ServiceCollection());

		// Act
		IDurableTaskWorkerBuilder chained = builder.AddITSMTicketDedupOrchestration().AddITSMTicketDedupOrchestration<ImportDedupTestOrchestration>();

		// Assert
		Assert.Same(builder, chained);
	}

	/// <summary>
	/// Verifies that a derived orchestration without its own attribute is rejected with a message that names the type and the attribute, because the base classes carry none and an attribute is not
	/// read from a base class.
	/// </summary>
	[Fact]
	public void AddITSMTicketDedupOrchestrationOfT_WithoutAnAttribute_Throws()
	{
		// Arrange
		DurableTaskWorkerBuilder builder = new(new ServiceCollection());

		// Act
		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(builder.AddITSMTicketDedupOrchestration<UnattributedDedupOrchestration>);

		// Assert
		Assert.Contains(nameof(UnattributedDedupOrchestration), exception.Message, StringComparison.Ordinal);
		Assert.Contains("[Orchestration]", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an abstract class, such as the public base itself, is rejected.
	/// </summary>
	[Fact]
	public void AddITSMTicketDedupOrchestrationOfT_WithAnAbstractClass_Throws()
	{
		// Arrange
		DurableTaskWorkerBuilder builder = new(new ServiceCollection());

		// Act
		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(builder.AddITSMTicketDedupOrchestration<TicketDedupOrchestrationBase>);

		// Assert
		Assert.Contains("abstract", exception.Message, StringComparison.Ordinal);
	}
}
