// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>
/// The result of a deadline reminder.
/// </summary>
/// <param name="Notified">How many reminders were sent by this call or had been sent before.</param>
/// <param name="Superseded"><see langword="true"/> when the alert holds another run number than the one that asked.</param>
public sealed record RemindAcknowledgerResultV1(int Notified, bool Superseded);
