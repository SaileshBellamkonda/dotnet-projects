// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.DTFx.Orchestrations;

/// <summary>
/// Implements <see cref="ServiceNowDTFxConstants.ORCH_TICKET_DEDUP_NAME"/>: finds duplicate tickets within one assignment group, or across several in order, and resolves them through the
/// resolve activity of the ITSM instance named by <see cref="TicketDedupInputV1.ServiceKey"/>.
/// </summary>
/// <remarks>
/// This is the default orchestration, which keeps every default of <see cref="TicketDedupOrchestrationBase{TInput}"/>. A team that resolves duplicates in another way derives its own class from
/// <see cref="TicketDedupOrchestrationBase"/> and registers it with
/// <see cref="ServiceNowDTFxDurableTaskWorkerBuilderExtensions.AddITSMTicketDedupOrchestration{TOrchestration}"/>.
/// </remarks>
/// <seealso cref="TicketDedupInputV1"/>
/// <seealso cref="TicketDedupResultV1"/>
[Orchestration(Name = ServiceNowDTFxConstants.ORCH_TICKET_DEDUP_NAME, Version = ServiceNowDTFxConstants.ORCH_TICKET_DEDUP_VERSION)]
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "This class is instantiated via reflection by the DTFx runtime, so it is not actually unused.")]
internal sealed class TicketDedupOrchestration(IJsonLogicEngine ruleEngine) : TicketDedupOrchestrationBase(ruleEngine);
