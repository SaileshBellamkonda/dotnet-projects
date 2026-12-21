// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Filters and paging for a workflow-instance query.
/// </summary>
/// <remarks>
/// A flat shape rather than the two-level base/derived pair it replaces. The split existed only because the
/// package owned the base class and this repo could add fields solely by deriving from it; owning the contract,
/// there is one type and no second implementation for inheritance to serve.
/// <para>
/// Every filter is optional and they combine with AND. A provider is permitted not to support a given filter —
/// see <see cref="FetchInputsAndOutputs"/> — but must never silently return <em>more</em> than was asked for.
/// </para>
/// </remarks>
public sealed record WorkflowQuery
{
	/// <summary>The page size used when a caller does not set one.</summary>
	/// <remarks>
	/// Private deliberately: the value is documented on <see cref="PageSize"/>, and a caller who wants it simply
	/// omits that property. Exposing it would add an underscore-cased public member — which this repo's
	/// convention requires of a <see langword="const"/> field, and CA1707 forbids on a public one — for no
	/// capability a caller lacks.
	/// </remarks>
	private const int DEFAULT_PAGE_SIZE = 100;

	/// <summary>Gets the statuses to include, or <see langword="null"/> for all of them.</summary>
	public IReadOnlyList<WorkflowStatus>? RuntimeStatus { get; init; }

	/// <summary>Gets the earliest creation time to include, inclusive.</summary>
	public DateTime? CreatedTimeFrom { get; init; }

	/// <summary>Gets the time every creation time must be before: the bound itself is excluded.</summary>
	public DateTime? CreatedTimeTo { get; init; }

	/// <summary>Gets the earliest completion time to include, inclusive.</summary>
	public DateTime? CompletedTimeFrom { get; init; }

	/// <summary>Gets the time every completion time must be before: the bound itself is excluded.</summary>
	public DateTime? CompletedTimeTo { get; init; }

	/// <summary>Gets the prefix an instance id must start with.</summary>
	public string? InstanceIdPrefix { get; init; }

	/// <summary>Gets the prefix a workflow name must start with.</summary>
	public string? NamePrefix { get; init; }

	/// <summary>Gets tag values every returned instance must carry, matched exactly and combined with AND.</summary>
	public IReadOnlyDictionary<string, string>? Tags { get; init; }

	/// <summary>Gets a value indicating whether durable entities are excluded from the results.</summary>
	public bool ExcludeEntities { get; init; }

	/// <summary>Gets a value indicating whether superseded executions are returned alongside the current one.</summary>
	/// <remarks>
	/// An instance gains a new execution on every continue-as-new and every rewind. The default returns only the
	/// current execution, which is what a monitoring view wants; set this to audit the whole chain.
	/// </remarks>
	public bool IncludePreviousExecutions { get; init; }

	/// <summary>Gets a value indicating whether hidden instances are returned too.</summary>
	/// <remarks>
	/// Hidden instances are left out of lists, counts, trends and recent runs unless this, or its counterpart on the read,
	/// is set. A read of one instance by its id and a read of an instance's children return them regardless.
	/// </remarks>
	public bool IncludeHidden { get; init; }

	/// <summary>Gets a value indicating whether inputs and outputs are fetched alongside the summary fields.</summary>
	/// <remarks>
	/// A hint, not a guarantee: payloads can be large, so a provider may serve summary fields only and document
	/// that it ignores this. It stays on the contract rather than being dropped because it is a legitimate
	/// capability another provider can offer — baking one provider's limitation into the SPI would defeat the
	/// point of having one.
	/// </remarks>
	public bool FetchInputsAndOutputs { get; init; }

	/// <summary>Gets a value indicating whether instances are returned newest first rather than oldest first, by creation time.</summary>
	/// <remarks>
	/// Ties on creation time are broken by instance id, in the same direction. A continuation token belongs to the order
	/// that produced it: presenting it with the other order is an error rather than a page from somewhere else in the
	/// result set. A count ignores this, as it describes no order.
	/// </remarks>
	public bool SortDescending { get; init; }

	/// <summary>Gets the maximum number of instances to return in one page.</summary>
	public int PageSize { get; init; } = DEFAULT_PAGE_SIZE;

	/// <summary>Gets the opaque token continuing a previous page, or <see langword="null"/> to start at the first.</summary>
	/// <remarks>Opaque to callers: its encoding is the provider's business and must not be parsed or constructed.</remarks>
	public string? ContinuationToken { get; init; }

	/// <summary>Gets the name patterns the results are limited to, or <see langword="null"/> for no restriction.</summary>
	/// <remarks>
	/// The patterns are read as <see cref="WorkflowNamePatterns"/> describes, and an empty list selects nothing.
	/// Only the server sets this, from what the caller may see. It is not part of the JSON form, so a request body cannot.
	/// A store applies it only if it implements <see cref="IWorkflowNameFilteringStore"/>.
	/// </remarks>
	[JsonIgnore]
	public IReadOnlyList<string>? AllowedNamePatterns { get; init; }
}
