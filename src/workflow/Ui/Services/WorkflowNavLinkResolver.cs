// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Components;

namespace GoldBull.Workflow.Ui.Services;

/// <summary>
/// Makes the navigation entries and the commands of the workflow screens lead to the hub of the page the user is on.
/// </summary>
/// <remarks>
/// <para>
/// The entries a module declares lead to the hub the host is configured with. This resolver turns an address that starts
/// with that hub's address into the same address below another hub: the hub of the current address when it holds one, else
/// the hub the selection holds. An address that is not below the configured hub's, such as an administration page, is left
/// as it is. The address is read when it is asked for, so a page that was rendered ahead on the server already holds the
/// right hub before any selection event; a hub the page's scope found the user may not use is not followed.
/// </para>
/// <para>
/// Registered with a scoped lifetime by <c>AddWorkflowUi</c> and <c>AddWorkflowApprovalsUi</c>, one for each module.
/// </para>
/// </remarks>
public sealed class WorkflowNavLinkResolver : IUiNavLinkResolver, IDisposable
{
	private readonly WorkflowUiUrls _urls;
	private readonly WorkflowHubSelection _hubs;
	private readonly NavigationManager _navigation;
	private readonly string _defaultAddress;
	private bool _disposed;

	/// <summary>
	/// Creates the resolver of one module.
	/// </summary>
	/// <param name="moduleId">The identifier of the module whose entries it rewrites.</param>
	/// <param name="urls">The addresses of the workflow screens, which also say which hub the entries lead to.</param>
	/// <param name="hubs">The hub the tab has selected.</param>
	/// <param name="navigation">Gives the address of the page.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public WorkflowNavLinkResolver(string moduleId, WorkflowUiUrls urls, WorkflowHubSelection hubs, NavigationManager navigation)
	{
		ArgumentNullException.ThrowIfNull(moduleId);
		ArgumentNullException.ThrowIfNull(urls);
		ArgumentNullException.ThrowIfNull(hubs);
		ArgumentNullException.ThrowIfNull(navigation);

		ModuleId = moduleId;
		_urls = urls;
		_hubs = hubs;
		_navigation = navigation;
		_defaultAddress = urls.DefaultTaskHub.Length == 0 ? string.Empty : urls.ForHub(urls.DefaultTaskHub).Dashboard;
		_hubs.Changed += OnSelected;
		_hubs.Refused += OnSelected;
	}

	/// <inheritdoc/>
	public event EventHandler? Changed;

	/// <inheritdoc/>
	public string ModuleId { get; }

	/// <inheritdoc/>
	public string Resolve(string href)
	{
		ArgumentNullException.ThrowIfNull(href);

		if (_defaultAddress.Length == 0 || !IsBelow(href, _defaultAddress))
		{
			return href;
		}

		// The hub of the address, unless the page told that the user may not use it: the entries then lead to the hub the user has.
		string hub = WorkflowHubAddress.TryParse(_urls.BasePath, _navigation.ToBaseRelativePath(_navigation.Uri), out WorkflowHubAddress address)
			&& !string.Equals(address.Hub, _hubs.RefusedAddressHub, StringComparison.Ordinal)
			? address.Hub
			: _hubs.Current;

		return hub.Length == 0 ? href : _urls.ForHub(hub).Dashboard + href[_defaultAddress.Length..];
	}

	/// <summary>Stops listening to the selection.</summary>
	public void Dispose()
	{
		if (_disposed)
		{
			return;
		}

		_disposed = true;
		_hubs.Changed -= OnSelected;
		_hubs.Refused -= OnSelected;
	}

	// Whole segments only: the address of the hub "default" is not the start of that of "defaults".
	private static bool IsBelow(string href, string address)
		=> href.StartsWith(address, StringComparison.Ordinal)
			&& (href.Length == address.Length || href[address.Length] is '/' or '?' or '#');

	private void OnSelected(object? sender, EventArgs e) => Changed?.Invoke(this, EventArgs.Empty);
}
