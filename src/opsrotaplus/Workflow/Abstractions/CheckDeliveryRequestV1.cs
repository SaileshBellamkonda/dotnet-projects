// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>
/// The input of the step that asks whether a sent page arrived.
/// </summary>
/// <param name="AlertId">The id of the alert.</param>
/// <param name="RunNumber">The run number of the escalation that asks. The step answers that it is superseded when the alert holds another one.</param>
/// <param name="UserId">The id of the user who was paged.</param>
/// <param name="Channel">The channel of the page.</param>
/// <param name="ProviderMessageId">The message or call id of the provider.</param>
public sealed record CheckDeliveryRequestV1(Guid AlertId, int RunNumber, Guid UserId, NotificationType Channel, string ProviderMessageId);
