// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui.Services;

/// <summary>
/// The list of instances as the user last saw it, so that the way back from an instance keeps its filters.
/// </summary>
/// <remarks>
/// <para>
/// Registered with a scoped lifetime, so one per circuit or browser tab; a page loaded anew starts without it.
/// </para>
/// </remarks>
internal sealed class InstanceListReturn
{
	private string? _taskHub;
	private string _query = string.Empty;

	/// <summary>Keeps what the list shows.</summary>
	/// <param name="taskHub">The hub whose instances are listed.</param>
	/// <param name="filters">What the address of the list says.</param>
	public void Remember(string taskHub, InstanceFilters filters)
	{
		ArgumentNullException.ThrowIfNull(taskHub);
		ArgumentNullException.ThrowIfNull(filters);

		_taskHub = taskHub;
		_query = filters.ToQueryString();
	}

	/// <summary>Gets the address to go back to.</summary>
	/// <param name="list">The address of the list without a query.</param>
	/// <param name="taskHub">The hub of the page that links back.</param>
	/// <returns>The address with the remembered filters, which belong to their hub only.</returns>
	public string Address(string list, string taskHub)
		=> _query.Length > 0 && string.Equals(_taskHub, taskHub, StringComparison.Ordinal) ? $"{list}?{_query}" : list;
}
