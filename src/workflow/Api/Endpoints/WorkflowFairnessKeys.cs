// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Api.Configuration;

using Microsoft.AspNetCore.Http;

namespace GoldBull.Workflow.Api.Endpoints;

/// <summary>Which fairness key a request starts work under.</summary>
internal static class WorkflowFairnessKeys
{
	/// <summary>Says whether the host lets a caller choose the key.</summary>
	/// <param name="context">The request.</param>
	/// <returns><see langword="true"/> where <see cref="WorkflowApiOptions.AllowCallerFairnessKey"/> is on.</returns>
	public static bool MayChooseFairnessKey(this HttpContext context)
		=> context.RequestServices.GetRequiredService<WorkflowApiOptions>().AllowCallerFairnessKey;

	/// <summary>Takes the key the caller sent where the host allows that, and otherwise the resolver's.</summary>
	/// <param name="context">The request.</param>
	/// <param name="taskHub">The task hub of the request.</param>
	/// <param name="requested">The key in the body, or <see langword="null"/> when there is none.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the key, or <see langword="null"/> for none.</returns>
	public static async Task<string?> ResolveFairnessKeyAsync(this HttpContext context, string taskHub, string? requested, CancellationToken cancellationToken = default)
	{
		if (!string.IsNullOrEmpty(requested) && context.MayChooseFairnessKey())
		{
			return requested;
		}

		if (context.RequestServices.GetService<IWorkflowFairnessKeyResolver>() is not { } resolver)
		{
			return null;
		}

		string? key = await resolver.GetFairnessKeyAsync(context.User, taskHub, cancellationToken).ConfigureAwait(false);
		return string.IsNullOrEmpty(key) ? null : key;
	}
}
