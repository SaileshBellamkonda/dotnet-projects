// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api;

/// <summary>Who used a chat approval card, as a callback whose signature or token was verified names them.</summary>
/// <param name="Provider">The chat service.</param>
/// <param name="TenantId">The tenant the user belongs to, as the service identifies it.</param>
/// <param name="UserId">The user, as the service identifies them inside that tenant.</param>
/// <remarks>
/// A user id means something only together with its provider and tenant: look a person up by all three. A display name
/// or an e-mail address is deliberately not here, as a chat user can often choose them.
/// </remarks>
public sealed record WorkflowChatIdentity(WorkflowChatProvider Provider, string TenantId, string UserId);
