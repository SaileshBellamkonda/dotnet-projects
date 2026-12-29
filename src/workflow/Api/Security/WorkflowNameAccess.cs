// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Http;

namespace GoldBull.Workflow.Api.Security;

/// <summary>
/// Reads, once per request, the workflow name patterns of the caller.
/// </summary>
/// <remarks>
/// The order is fixed so that no source can widen another: with authorization disabled the caller is unrestricted; an
/// API key gets the names of its key, whatever the host's authorizer would say; any other caller gets the answer of the
/// registered <see cref="IWorkflowNameAuthorizer"/>, or <c>*</c> when a host registered none. A failing authorizer
/// fails the request.
/// </remarks>
internal static class WorkflowNameAccess
{
	/// <summary>The key of <c>HttpContext.Items</c> under which the answer of a request is kept.</summary>
	private const string ITEM = "GoldBull.Workflow.Api.WorkflowNamePatterns";

	private static readonly IReadOnlyList<string> _everyName = ["*"];

	/// <summary>Gets the name patterns the caller of a request may see.</summary>
	/// <param name="context">The request.</param>
	/// <param name="taskHub">The task hub the request addresses.</param>
	/// <param name="cancellationToken">A token to observe while looking the patterns up.</param>
	/// <returns>A task completing with the patterns; empty for a caller who may see no name.</returns>
	public static async Task<IReadOnlyList<string>> GetPatternsAsync(HttpContext context, string taskHub, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);

		if (context.Items.TryGetValue(ITEM, out object? known) && known is IReadOnlyList<string> cached)
		{
			return cached;
		}

		IReadOnlyList<string> patterns = await ReadAsync(context, taskHub, cancellationToken).ConfigureAwait(false);
		context.Items[ITEM] = patterns;
		return patterns;
	}

	/// <summary>Drops what is kept for a request, for one whose caller is replaced.</summary>
	/// <param name="context">The request.</param>
	public static void Forget(HttpContext context)
	{
		ArgumentNullException.ThrowIfNull(context);

		context.Items.Remove(ITEM);
	}

	private static async Task<IReadOnlyList<string>> ReadAsync(HttpContext context, string taskHub, CancellationToken cancellationToken)
	{
		if (context.RequestServices.GetService<WorkflowApiOptions>() is { Authentication.DisableAuthorization: true })
		{
			return _everyName;
		}

		if (WorkflowApiKeyClaims.TryRead(context.User, out IReadOnlyList<string> keyNames))
		{
			return keyNames;
		}

		if (context.RequestServices.GetService<IWorkflowNameAuthorizer>() is not { } authorizer)
		{
			return _everyName;
		}

		IReadOnlyList<string>? patterns = await authorizer.GetNamePatternsAsync(context.User, taskHub, cancellationToken).ConfigureAwait(false);
		return patterns is null ? [] : [.. patterns.Where(static pattern => pattern is not null)];
	}
}
