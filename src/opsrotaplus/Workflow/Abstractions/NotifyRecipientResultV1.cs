// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>
/// The result of paging one user.
/// </summary>
/// <param name="Outcome">What happened. A send that fails throws instead, so the retry policy of the step applies.</param>
/// <param name="ProviderMessageId">The message or call id of the provider, or <see langword="null"/> when the channel has none.</param>
public sealed record NotifyRecipientResultV1(AlertNotificationOutcome Outcome, string? ProviderMessageId);
