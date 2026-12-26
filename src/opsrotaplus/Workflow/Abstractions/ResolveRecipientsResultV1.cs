// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>
/// Who a level notifies.
/// </summary>
/// <param name="UserIds">The ids of the active users to notify, at most as many as the configured cap. Empty when there is nobody.</param>
/// <param name="Superseded"><see langword="true"/> when the alert holds another run number than the one that asked.</param>
public sealed record ResolveRecipientsResultV1(IReadOnlyList<Guid> UserIds, bool Superseded);
