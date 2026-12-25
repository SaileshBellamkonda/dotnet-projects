// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Routing;

namespace GoldBull.Workflow.Api.Endpoints;

/// <summary>
/// Maps the schedule endpoints onto a task-hub-scoped route group.
/// </summary>
internal static class WorkflowScheduleEndpoints
{
	/// <summary>Maps every schedule endpoint under the task-hub group.</summary>
	/// <param name="group">The <c>{taskHub}</c>-scoped route group.</param>
	/// <returns>The group, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="group"/> is <see langword="null"/>.</exception>
	public static RouteGroupBuilder MapWorkflowScheduleEndpoints(this RouteGroupBuilder group)
	{
		ArgumentNullException.ThrowIfNull(group);

		return group;
	}
}
