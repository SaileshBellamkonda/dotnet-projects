// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Optional, validated extras for <see cref="IWorkflowClient.StartWorkflowAsync(string, string, string?, object?, StartWorkflowOptions?, CancellationToken)"/>.
/// </summary>
/// <remarks>
/// Every property here is independently optional and defaults to today's behavior when left unset: no tags, an
/// immediate start, and no existing instance ever replaced.
/// </remarks>
public sealed class StartWorkflowOptions
{
	/// <summary>Gets the user-supplied, queryable key/value tags to attach to the instance, or <see langword="null"/> for none.</summary>
	/// <remarks>
	/// At most 64 entries. Each key is 1-128 characters and may not contain <c>:</c> (reserved by the REST list
	/// filter's <c>tag=key:value</c> query-parameter syntax); each value is at most 1,024 characters. Violating
	/// any of these throws <see cref="ArgumentException"/> from the starting call, before anything is sent.
	/// </remarks>
	public IReadOnlyDictionary<string, string>? Tags { get; init; }

	/// <summary>Gets the UTC instant to defer the instance's first dispatch until, or <see langword="null"/> to start immediately.</summary>
	public DateTime? StartAt { get; init; }

	/// <summary>Gets the status an existing same-ID instance must be in for this call to replace it, or <see langword="null"/> to never replace one.</summary>
	/// <remarks>
	/// Must be a terminal status -- <see cref="WorkflowStatusExtensions.IsTerminal(WorkflowStatus)"/> -- or the
	/// starting call throws <see cref="ArgumentException"/>; replacing a Running, Pending, or Suspended instance
	/// would destroy history a live claim may still be replaying from. Structurally requires an explicit instance
	/// id to mean anything, since only the overload that takes one accepts <see cref="StartWorkflowOptions"/> at all.
	/// </remarks>
	public WorkflowStatus? ReuseIfStatus { get; init; }

	/// <summary>Gets the UTC instant this execution's first generation must finish by, or <see langword="null"/> for none.</summary>
	/// <remarks>
	/// Equivalent to calling <see cref="WorkflowRunContext.SetDeadline"/> as the very first thing the body does.
	/// Applies only to the generation this instance starts as — it does not carry across a
	/// <see cref="WorkflowRunContext.ContinueAsNew"/>; a body that wants the same deadline in its next generation
	/// must call <see cref="WorkflowRunContext.SetDeadline"/> again explicitly.
	/// </remarks>
	public DateTime? Deadline { get; init; }

	/// <summary>Gets a value indicating whether the instance is started hidden.</summary>
	/// <remarks>
	/// A hidden instance is left out of lists, counts, trends and recent runs unless the read asks for hidden instances,
	/// and is always returned by its id and among the children of its parent.
	/// </remarks>
	public bool IsHidden { get; init; }

	/// <summary>Gets the fairness key of the instance, a tenant id that the host chooses, or <see langword="null"/> for none.</summary>
	/// <value>The key that the steps of the instance are shared out under.</value>
	/// <remarks>
	/// The key is stored and shown in clear text, so use a neutral tenant id and no personal data. Do not let an untrusted
	/// caller choose it, because inventing keys buys a bigger share.
	/// </remarks>
	public string? FairnessKey { get; init; }
}
