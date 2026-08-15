// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Authorization;

namespace GoldBull.Workflow.Api.Security;

/// <summary>
/// Requires the caller to be a signed-in user, as <see cref="IWorkflowApprovalUserResolver"/> judges it.
/// </summary>
internal sealed class ApprovalDeciderRequirement : IAuthorizationRequirement;
