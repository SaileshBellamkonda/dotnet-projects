// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Ui.Options;
using GoldBull.Workflow.Ui.Services;

namespace GoldBull.Workflow.Ui;

/// <summary>
/// The task hub that the workflow screens of one user show.
/// </summary>
/// <param name="options">Supplies the hub to start with.</param>
/// <remarks>
/// <para>
/// Registered with a scoped lifetime, so one per circuit or browser tab. Selecting another hub drops the permissions
/// answered for the previous one, and every <c>WorkflowHubScope</c> builds its screen anew.
/// </para>
/// </remarks>
public sealed class WorkflowHubSelection(IOptions<WorkflowUiOptions> options)
{
	private string? _selected;

	/// <summary>
	/// Raised after another hub was selected.
	/// </summary>
	public event EventHandler? Changed;

	/// <summary>
	/// Raised before <see cref="Changed"/>, so that whatever keeps what the previous hub answered drops it before anyone
	/// asks again.
	/// </summary>
	internal event Action? Switching;

	/// <summary>
	/// Raised after <see cref="MarkRefused"/>, so that whatever builds addresses from the address of the page stops following a hub the user may not use.
	/// </summary>
	internal event EventHandler? Refused;

	/// <summary>Gets the hub of the address of the page that the user may not use, or <see langword="null"/>.</summary>
	/// <value>Set by the scope of a page whose hub is not among the user's; cleared when that hub is selected after all.</value>
	internal string? RefusedAddressHub { get; private set; }

	/// <summary>Gets the selected hub.</summary>
	/// <value><see cref="WorkflowUiOptions.DefaultTaskHub"/> until <see cref="Select"/> chooses another.</value>
	public string Current => _selected ?? options.Value.DefaultTaskHub;

	/// <summary>Gets whether a hub was selected, as against the one the options name.</summary>
	/// <value><see langword="true"/> once <see cref="Select"/> was called, also with the hub that was current.</value>
	internal bool HasSelection => _selected is not null;

	/// <summary>Gets the hub that was selected, or <see langword="null"/> when none was.</summary>
	/// <value>What <see cref="Restore"/> takes to put the selection back.</value>
	internal string? Selected => _selected;

	/// <summary>Chooses the hub to start with.</summary>
	/// <param name="access">Tells which hubs the user may use.</param>
	/// <param name="remembered">The hub the user used last, or <see langword="null"/> when there is none.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns, when the hubs are listed, <paramref name="remembered"/> if it is listed, else
	/// <see cref="WorkflowUiOptions.DefaultTaskHub"/> if it is listed, else the first listed hub, and <see langword="null"/> for an
	/// empty list. Without a list no check is possible, and it returns <paramref name="remembered"/> when it is a valid hub name, else the
	/// configured hub.
	/// </returns>
	/// <remarks>It selects nothing; it only says which hub a page that has none in its address should select.</remarks>
	internal async ValueTask<string?> ChooseAsync(WorkflowHubAccess access, string? remembered, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(access);

		WorkflowHubList list = await access.GetAsync(cancellationToken).ConfigureAwait(false);
		string defaultHub = options.Value.DefaultTaskHub;

		if (list.Status != WorkflowHubListStatus.Listed)
		{
			return WorkflowHubName.IsValid(remembered) ? remembered : defaultHub;
		}

		if (remembered is not null && list.Hubs.Contains(remembered, StringComparer.Ordinal))
		{
			return remembered;
		}

		return list.Hubs.Contains(defaultHub, StringComparer.Ordinal) ? defaultHub : list.Hubs.Count > 0 ? list.Hubs[0] : null;
	}

	/// <summary>Notes that the hub of the address of the page is one the user may not use.</summary>
	/// <param name="taskHub">The name of the hub; it is not selected.</param>
	/// <remarks>Call it from the renderer, as <see cref="Select"/>.</remarks>
	internal void MarkRefused(string taskHub)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(taskHub);

		RefusedAddressHub = taskHub;
		Refused?.Invoke(this, EventArgs.Empty);
	}

	/// <summary>Puts the selection back as <see cref="Selected"/> told it.</summary>
	/// <param name="selected">The hub that was selected, or <see langword="null"/> for none.</param>
	/// <remarks>Call it from the renderer, as <see cref="Select"/>.</remarks>
	internal void Restore(string? selected)
	{
		if (selected is not null)
		{
			Select(selected);
			return;
		}

		bool changed = !string.Equals(Current, options.Value.DefaultTaskHub, StringComparison.Ordinal);
		_selected = null;

		if (changed)
		{
			Switching?.Invoke();
			Changed?.Invoke(this, EventArgs.Empty);
		}
	}

	/// <summary>Selects a hub.</summary>
	/// <param name="taskHub">The name of the hub.</param>
	/// <exception cref="ArgumentException"><paramref name="taskHub"/> is <see langword="null"/>, empty or white space.</exception>
	/// <remarks>
	/// Call it from the renderer, as a component does. Selecting the hub already selected raises nothing, but still counts as a selection.
	/// </remarks>
	public void Select(string taskHub)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(taskHub);

		bool changed = !string.Equals(taskHub, Current, StringComparison.Ordinal);
		_selected = taskHub;

		if (string.Equals(taskHub, RefusedAddressHub, StringComparison.Ordinal))
		{
			RefusedAddressHub = null;
		}

		if (!changed)
		{
			return;
		}

		Switching?.Invoke();
		Changed?.Invoke(this, EventArgs.Empty);
	}
}
