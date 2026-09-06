// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Workflow.Workflows;

/// <summary>
/// Implements <see cref="ServiceNowWorkflowConstants.WORKFLOW_TICKET_DEDUP_NAME"/>: finds duplicate tickets within one assignment group, or across several in order, and resolves them through the
/// resolve step of the ITSM instance named by <see cref="TicketDedupInputV1.ServiceKey"/>.
/// </summary>
/// <remarks>
/// This is the default workflow, which keeps every default of <see cref="TicketDedupWorkflowBase{TInput}"/>. A team that resolves duplicates in another way derives its own class from
/// <see cref="TicketDedupWorkflowBase"/> and registers it with
/// <see cref="WorkflowStepsServiceNowWorkerBuilderExtensions.AddITSMTicketDedupWorkflow{TWorkflow}"/>.
/// </remarks>
/// <seealso cref="TicketDedupInputV1"/>
/// <seealso cref="TicketDedupResultV1"/>
[Workflow(Name = ServiceNowWorkflowConstants.WORKFLOW_TICKET_DEDUP_NAME, Version = ServiceNowWorkflowConstants.WORKFLOW_TICKET_DEDUP_VERSION)]
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "This class is instantiated via reflection by the workflow engine, so it is not actually unused.")]
internal sealed class TicketDedupWorkflow(IJsonLogicEngine ruleEngine) : TicketDedupWorkflowBase(ruleEngine);
