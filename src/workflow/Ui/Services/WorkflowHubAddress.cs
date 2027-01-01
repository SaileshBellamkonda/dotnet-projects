// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui.Services;

/// <summary>An address of a screen of one task hub, read apart: <c>&lt;base&gt;/hubs/{hub}/{tail}</c>.</summary>
/// <param name="Hub">The name of the hub, as the router decodes it.</param>
/// <param name="Tail">What follows the hub, still escaped as in the address, without a query, a fragment or a leading or trailing slash; empty for the dashboard.</param>
/// <remarks>
/// The hub switcher reads the address it stands on with this, and builds the address of the matching page of another hub.
/// </remarks>
internal readonly record struct WorkflowHubAddress(string Hub, string Tail)
{
	private const string HUBS_SEGMENT = "hubs";

	/// <summary>Reads an address that belongs to a hub.</summary>
	/// <param name="basePath">The path the screens are mounted at, as <see cref="WorkflowUiUrls.BasePath"/> gives it; empty for the application base.</param>
	/// <param name="relativeUri">The address relative to the application base, as <c>ToBaseRelativePath</c> gives it, with or without a query or a fragment.</param>
	/// <param name="address">The hub and the tail, when the address belongs to a hub.</param>
	/// <returns><see langword="true"/> for an address below <c>&lt;base&gt;/hubs/{hub}</c> whose hub is a valid hub name; <see langword="false"/> for any other, including the address of the entry page, the administration pages and another module's pages.</returns>
	public static bool TryParse(string basePath, string relativeUri, out WorkflowHubAddress address)
	{
		ArgumentNullException.ThrowIfNull(basePath);
		ArgumentNullException.ThrowIfNull(relativeUri);

		address = default;
		int end = relativeUri.AsSpan().IndexOfAny('?', '#');
		string[] segments = (end < 0 ? relativeUri : relativeUri[..end]).Split('/', StringSplitOptions.RemoveEmptyEntries);
		string[] prefix = basePath.Split('/', StringSplitOptions.RemoveEmptyEntries);

		if (segments.Length < prefix.Length + 2)
		{
			return false;
		}

		for (int index = 0; index < prefix.Length; index++)
		{
			if (!string.Equals(segments[index], prefix[index], StringComparison.OrdinalIgnoreCase))
			{
				return false;
			}
		}

		if (!string.Equals(segments[prefix.Length], HUBS_SEGMENT, StringComparison.OrdinalIgnoreCase))
		{
			return false;
		}

		string hub = Uri.UnescapeDataString(segments[prefix.Length + 1]);

		if (!WorkflowHubName.IsValid(hub))
		{
			return false;
		}

		address = new WorkflowHubAddress(hub, string.Join('/', segments[(prefix.Length + 2)..]));

		return true;
	}

	/// <summary>Builds the address of the matching page of another hub.</summary>
	/// <param name="urls">The addresses of the other hub.</param>
	/// <returns>
	/// The same kind of page: a list, an instance or an entity leads to the list, a screen that has one place leads to it, and
	/// the dashboard to the dashboard. The query is dropped: a filter or an id of one hub means nothing in another.
	/// </returns>
	public string In(WorkflowHubUrls urls)
	{
		ArgumentNullException.ThrowIfNull(urls);

		string[] segments = Tail.Split('/', StringSplitOptions.RemoveEmptyEntries);

		return segments.Length == 0 ? urls.Dashboard : segments[0].ToUpperInvariant() switch
		{
			"INSTANCES" => urls.Instances,
			"RUNS" => urls.Runs,
			"START" => urls.Start,
			"WORKERS" => urls.Workers,
			"LIMITS" => urls.Limits,
			// A schedule belongs to its hub, so another hub shows its list.
			"SCHEDULES" => urls.Schedules,
			// So does a connector.
			"CONNECTORS" => urls.Connectors,
			"ENTITIES" when segments.Length == 2 && string.Equals(segments[1], "cleanup", StringComparison.OrdinalIgnoreCase) => urls.EntityCleanup,
			"ENTITIES" => urls.Entities,
			// The inbox of the approvals package is at the same place below the hub as its own address builder says.
			"APPROVALS" => urls.Dashboard + "/approvals",
			_ => urls.Dashboard,
		};
	}
}
