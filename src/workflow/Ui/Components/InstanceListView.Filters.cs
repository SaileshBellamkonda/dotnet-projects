// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Ui.Services;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.JSInterop;

namespace GoldBull.Workflow.Ui.Components;

public partial class InstanceListView
{
	private async Task ReadOrderAsync()
	{
		try
		{
			_rememberedOrder = InstanceFilters.OrderOf(await Preferences.GetAsync(InstanceFilters.OrderPreference, _lifetimeToken).ConfigureAwait(true));
			_orderRead = true;
		}
		catch (Exception exception) when (IsPreferenceFailure(exception))
		{
			// The list comes in the default order, and the next load asks again.
		}
	}

	// Only what the user picks is remembered, not what a shared link or a saved filter orders.
	private async Task RememberOrderAsync(string order)
	{
		_rememberedOrder = order;
		_orderRead = true;

		try
		{
			await Preferences.SetAsync(InstanceFilters.OrderPreference, order, _lifetimeToken).ConfigureAwait(true);
		}
		catch (Exception exception) when (IsPreferenceFailure(exception))
		{
			// The order holds for this screen.
		}
	}

	private static bool IsPreferenceFailure(Exception exception)
		=> exception is JSException or JSDisconnectedException or OperationCanceledException or InvalidOperationException;

	// The box takes effect at once, together with what the fields hold, so that nothing typed is lost. Where a field cannot
	// be read, it stays as the user set it, and the next search applies it.
	private Task ShowHiddenAsync(bool showHidden)
	{
		_showHidden = showHidden;
		return ApplyFiltersAsync();
	}

	// The filters live in the address, so that a reload or a shared link keeps them; the address change then applies them.
	private async Task ApplyFiltersAsync()
	{
		_filterError = null;
		ClearOutcome();

		if (!WorkflowLocalTime.TryToUtc(_createdFrom, Zone, out DateTimeOffset? createdFrom)
			|| !WorkflowLocalTime.TryToUtc(_createdTo, Zone, out DateTimeOffset? createdTo))
		{
			_filterError = "A creation time is not a valid date and time.";
			return;
		}

		if (!WorkflowLocalTime.TryToUtc(_completedFrom, Zone, out DateTimeOffset? completedFrom)
			|| !WorkflowLocalTime.TryToUtc(_completedTo, Zone, out DateTimeOffset? completedTo))
		{
			_filterError = "A completion time is not a valid date and time.";
			return;
		}

		// An order that was not picked stays as the address has it, which may be not at all.
		string? picked = _sort is { } sort && sort != ShownOrder ? sort : null;
		InstanceFilters wanted = new(
			Entered(_namePrefix), Entered(_idPrefix), Entered(_status), Entered(_tag), createdFrom, createdTo, completedFrom, completedTo, picked ?? _filters.Sort, _showHidden);

		if (picked is not null)
		{
			await RememberOrderAsync(picked).ConfigureAwait(true);
		}

		if (!_disposed)
		{
			await SearchAsync(wanted).ConfigureAwait(true);
		}
	}

	// A heading orders what is applied; what is typed and not applied stays out of it.
	private async Task SortByAsync(RecordSort sort)
	{
		ClearOutcome();
		string order = sort.Descending ? InstanceFilters.NEWEST_FIRST : InstanceFilters.OLDEST_FIRST;
		InstanceFilters wanted = _filters with { Sort = order };
		_sort = null;
		await RememberOrderAsync(order).ConfigureAwait(true);

		if (!_disposed)
		{
			await SearchAsync(wanted).ConfigureAwait(true);
		}
	}

	private void ClearOutcome()
	{
		_actionMessage = null;
		_actionError = null;
		_actionWarning = null;
	}

	// A saved filter replaces what the fields hold, applied or not.
	private Task ApplySavedAsync(string query)
	{
		_filterError = null;
		ClearOutcome();

		InstanceFilters wanted = InstanceFilters.FromQueryString(query);
		ShowFilters(_filters);
		return SearchAsync(wanted);
	}

	private Task SearchAsync(InstanceFilters wanted)
	{
		// Searching again for the same reads anew; there is no address to change.
		if (wanted == _filters)
		{
			return ReloadAsync();
		}

		Navigation.NavigateTo(Navigation.GetUriWithQueryParameters(wanted.ToQuery()), replace: true);
		return Task.CompletedTask;
	}

	private Task ClearFiltersAsync()
	{
		_namePrefix = null;
		_status = string.Empty;
		_tag = null;
		_idPrefix = null;
		_createdFrom = null;
		_createdTo = null;
		_completedFrom = null;
		_completedTo = null;
		_showHidden = false;
		return ApplyFiltersAsync();
	}

	private static string? Entered(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;

	private void OnLocationChanged(object? sender, LocationChangedEventArgs e) => _ = InvokeAsync(ApplyAddressAsync);

	private async Task ApplyAddressAsync()
	{
		// Leaving the page changes the address too.
		if (_disposed || !string.Equals(WorkflowAddress.PathOf(Navigation.Uri), _pagePath, StringComparison.OrdinalIgnoreCase))
		{
			return;
		}

		InstanceFilters filters = InstanceFilters.From(Navigation.Uri);

		if (filters == _filters)
		{
			return;
		}

		ShowFilters(filters);
		StateHasChanged();
		await ReloadAsync().ConfigureAwait(true);
		StateHasChanged();
	}
}
