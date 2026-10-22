// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.ServiceNow.Workflow.Harness;

namespace GoldBull.ServiceNow.Workflow.Workflows;

/// <summary>
/// Unit tests for the worker registration extensions of the ticket-dedup workflows. That a registered workflow runs is covered by the replay harness tests.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TicketDedupWorkflowRegistrationTests
{
	/// <summary>
	/// A derived workflow that forgot its own <c>[Workflow]</c> attribute.
	/// </summary>
	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Only its type is used by the registration tests.")]
	private sealed class UnattributedDedupWorkflow(IJsonLogicEngine ruleEngine) : TicketDedupWorkflowBase(ruleEngine);

	/// <summary>
	/// An abstract workflow that carries an attribute, which a class deriving from it inherits.
	/// </summary>
	[Workflow(Name = "Test/ITSM/Ticket/AttributedBase", Version = "V1")]
	private abstract class AttributedDedupWorkflowBase(IJsonLogicEngine ruleEngine) : TicketDedupWorkflowBase(ruleEngine);

	/// <summary>
	/// A derived workflow that only inherits its <c>[Workflow]</c> attribute from its base.
	/// </summary>
	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Only its type is used by the registration tests.")]
	private sealed class InheritingDedupWorkflow(IJsonLogicEngine ruleEngine) : AttributedDedupWorkflowBase(ruleEngine);

	private static RecordingWorkflowWorkerBuilder NewBuilder() => new(new ServiceCollection());

	/// <summary>
	/// Verifies that the default registration rejects a null builder and returns the builder it was given.
	/// </summary>
	[Fact]
	public void AddITSMTicketDedupWorkflow_NullBuilder_ThrowsAndOtherwiseChains()
	{
		// Arrange
		RecordingWorkflowWorkerBuilder builder = NewBuilder();

		// Act & Assert
		Assert.Throws<ArgumentNullException>(() => WorkflowStepsServiceNowWorkerBuilderExtensions.AddITSMTicketDedupWorkflow(null!));
		Assert.Same(builder, builder.AddITSMTicketDedupWorkflow());
	}

	/// <summary>
	/// Verifies that the default registration adds exactly one workflow, under the name and version of the constants.
	/// </summary>
	[Fact]
	public void AddITSMTicketDedupWorkflow_RegistersTheDefaultUnderItsConstantNameAndVersion()
	{
		// Arrange
		RecordingWorkflowWorkerBuilder builder = NewBuilder();

		// Act
		_ = builder.AddITSMTicketDedupWorkflow();

		// Assert
		(string Name, string Version) key = Assert.Single(builder.Workflows.Keys);
		Assert.Equal((ServiceNowWorkflowConstants.WORKFLOW_TICKET_DEDUP_NAME, ServiceNowWorkflowConstants.WORKFLOW_TICKET_DEDUP_VERSION), key);
		Assert.Empty(builder.Steps);
	}

	/// <summary>
	/// Verifies that the generic registration rejects a null builder and returns the builder it was given for an attributed derived workflow, under that workflow's own name and version.
	/// </summary>
	[Fact]
	public void AddITSMTicketDedupWorkflowOfT_NullBuilder_ThrowsAndOtherwiseChains()
	{
		// Arrange
		RecordingWorkflowWorkerBuilder builder = NewBuilder();

		// Act & Assert
		Assert.Throws<ArgumentNullException>(() => WorkflowStepsServiceNowWorkerBuilderExtensions.AddITSMTicketDedupWorkflow<ImportDedupTestWorkflow>(null!));
		Assert.Same(builder, builder.AddITSMTicketDedupWorkflow<ImportDedupTestWorkflow>());
		Assert.Equal([(ImportDedupTestWorkflow.NAME, "V1")], builder.Workflows.Keys);
	}

	/// <summary>
	/// Verifies that the default and a derived workflow can both be registered on one worker, and that registering the default twice does not fail the call.
	/// </summary>
	[Fact]
	public void AddITSMTicketDedupWorkflow_DefaultAndDerived_RegisterTogether()
	{
		// Arrange
		RecordingWorkflowWorkerBuilder builder = NewBuilder();

		// Act
		IWorkflowWorkerBuilder chained = builder.AddITSMTicketDedupWorkflow().AddITSMTicketDedupWorkflow<ImportDedupTestWorkflow>().AddITSMTicketDedupWorkflow();

		// Assert
		Assert.Same(builder, chained);
		Assert.Equal(
			[(ServiceNowWorkflowConstants.WORKFLOW_TICKET_DEDUP_NAME, ServiceNowWorkflowConstants.WORKFLOW_TICKET_DEDUP_VERSION), (ImportDedupTestWorkflow.NAME, "V1")],
			builder.Workflows.Keys.Order());
	}

	/// <summary>
	/// Verifies that a derived workflow without its own attribute is rejected with a message that names the type and the attribute, because the base classes carry none and an attribute is not
	/// read from a base class.
	/// </summary>
	[Fact]
	public void AddITSMTicketDedupWorkflowOfT_WithoutAnAttribute_Throws()
	{
		// Arrange
		RecordingWorkflowWorkerBuilder builder = NewBuilder();

		// Act
		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(builder.AddITSMTicketDedupWorkflow<UnattributedDedupWorkflow>);

		// Assert
		Assert.Contains(nameof(UnattributedDedupWorkflow), exception.Message, StringComparison.Ordinal);
		Assert.Contains("[Workflow]", exception.Message, StringComparison.Ordinal);
		Assert.Empty(builder.Workflows);
	}

	/// <summary>
	/// Verifies that an attribute inherited from a base class is not accepted, so a derived class that forgets its own cannot register under the name of its base.
	/// </summary>
	[Fact]
	public void AddITSMTicketDedupWorkflowOfT_WithAnInheritedAttribute_Throws()
	{
		// Arrange
		RecordingWorkflowWorkerBuilder builder = NewBuilder();

		// Act
		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(builder.AddITSMTicketDedupWorkflow<InheritingDedupWorkflow>);

		// Assert
		Assert.NotNull(typeof(InheritingDedupWorkflow).GetCustomAttribute<WorkflowAttribute>(inherit: true));
		Assert.Contains(nameof(InheritingDedupWorkflow), exception.Message, StringComparison.Ordinal);
		Assert.Empty(builder.Workflows);
	}

	/// <summary>
	/// Verifies that an abstract class, such as the public base itself, is rejected.
	/// </summary>
	[Fact]
	public void AddITSMTicketDedupWorkflowOfT_WithAnAbstractClass_Throws()
	{
		// Arrange
		RecordingWorkflowWorkerBuilder builder = NewBuilder();

		// Act
		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(builder.AddITSMTicketDedupWorkflow<TicketDedupWorkflowBase>);

		// Assert
		Assert.Contains("abstract", exception.Message, StringComparison.Ordinal);
		Assert.Empty(builder.Workflows);
	}
}
