// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Ui.Services;

namespace GoldBull.Workflow.Ui;

/// <summary>
/// Builds the address of every workflow screen that belongs to one task hub: <c>&lt;base&gt;/hubs/{hub}/...</c>.
/// </summary>
/// <remarks>
/// <para>
/// Get it from <see cref="WorkflowUiUrls.ForHub"/>. The addresses are relative to the application base, like those of
/// <see cref="WorkflowUiUrls"/>. The hub is escaped as one path segment. An instance id or an entity key is escaped one
/// segment at a time: a slash in it stays a separator, as the routes take both as the rest of the path.
/// </para>
/// </remarks>
public sealed class WorkflowHubUrls
{
	// The name, in the query of the address of an instance, of the execution its page shows.
	internal const string EXECUTION_PARAMETER = "execution";

	private readonly string _root;

	internal WorkflowHubUrls(string prefix, string hub)
	{
		_root = $"{prefix}hubs/{Uri.EscapeDataString(hub)}";
	}

	/// <summary>Gets the address of the dashboard of the hub.</summary>
	/// <value>A reference relative to the application base.</value>
	public string Dashboard => _root;

	/// <summary>Gets the address of the list of instances of the hub.</summary>
	/// <value>A reference relative to the application base.</value>
	public string Instances => _root + "/instances";

	/// <summary>Gets the address of the list of the instances of the hub with one status.</summary>
	/// <param name="status">The published name of the status.</param>
	/// <returns>A reference relative to the application base.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="status"/> is <see langword="null"/>.</exception>
	public string InstancesWithStatus(string status)
	{
		ArgumentNullException.ThrowIfNull(status);

		return $"{Instances}?status={Uri.EscapeDataString(status)}";
	}

	/// <summary>Gets the address of the screen that starts a workflow in the hub, filled in from an existing instance.</summary>
	/// <param name="instanceId">The id of the instance whose name, version, input and tags to start with.</param>
	/// <returns>A reference relative to the application base.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="instanceId"/> is <see langword="null"/>.</exception>
	public string StartFrom(string instanceId)
	{
		ArgumentNullException.ThrowIfNull(instanceId);

		return $"{Start}?from={Uri.EscapeDataString(instanceId)}";
	}

	/// <summary>Gets the address of the screen that starts a workflow in the hub.</summary>
	/// <value>A reference relative to the application base.</value>
	public string Start => _root + "/start";

	/// <summary>Gets the address of the grid of recent runs of the hub.</summary>
	/// <value>A reference relative to the application base.</value>
	public string Runs => _root + "/runs";

	/// <summary>Gets the address of the list of entities of the hub.</summary>
	/// <value>A reference relative to the application base.</value>
	public string Entities => _root + "/entities";

	/// <summary>Gets the address of the cleanup of entities of the hub.</summary>
	/// <value>A reference relative to the application base.</value>
	public string EntityCleanup => _root + "/entities/cleanup";

	/// <summary>Gets the address of the list of schedules of the hub.</summary>
	/// <value>A reference relative to the application base.</value>
	public string Schedules => _root + "/schedules";

	/// <summary>Gets the address of the list of connectors of the hub.</summary>
	/// <value>A reference relative to the application base.</value>
	public string Connectors => _root + "/connectors";

	/// <summary>Gets the address of the screen that publishes a connector document to the hub.</summary>
	/// <value>A reference relative to the application base.</value>
	public string ConnectorPublish => Connectors + "/publish";

	/// <summary>Gets the address of the screen that drafts a connector from an OpenAPI document.</summary>
	/// <value>A reference relative to the application base.</value>
	public string ConnectorImport => Connectors + "/import";

	/// <summary>Gets the address of one connector version of the hub.</summary>
	/// <param name="name">The name of the connector.</param>
	/// <param name="version">The version.</param>
	/// <returns>A reference relative to the application base.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
	public string Connector(string name, int version)
	{
		ArgumentNullException.ThrowIfNull(name);

		return $"{Connectors}/{Uri.EscapeDataString(name)}/versions/{version.ToString(CultureInfo.InvariantCulture)}";
	}

	/// <summary>Gets the address of the list of workers of the hub.</summary>
	/// <value>A reference relative to the application base.</value>
	public string Workers => _root + "/workers";

	/// <summary>Gets the address of the limits and fairness screen.</summary>
	/// <value>A reference relative to the application base.</value>
	public string Limits => _root + "/limits";

	/// <summary>Gets the address of one instance of the hub.</summary>
	/// <param name="instanceId">The id of the instance.</param>
	/// <returns>A reference relative to the application base.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="instanceId"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// No escape can put a dot segment into a path: a browser, like <see cref="Uri"/>, also reads <c>%2e</c> as one. An id with
	/// a <c>.</c> or <c>..</c> segment (after splitting on <c>/</c>) therefore has no page of its own address; the address
	/// returned is the list of instances filtered by that id, which finds it.
	/// </para>
	/// </remarks>
	public string Instance(string instanceId)
	{
		ArgumentNullException.ThrowIfNull(instanceId);

		return instanceId.Split('/').Any(static segment => segment is "." or "..")
			? $"{Instances}?{InstanceFilters.ID_PARAMETER}={Uri.EscapeDataString(instanceId)}"
			: $"{Instances}/{EscapeSegments(instanceId)}";
	}

	/// <summary>Gets the address of one instance of the hub, showing one of its executions.</summary>
	/// <param name="instanceId">The id of the instance.</param>
	/// <param name="executionId">The execution to show, or <see langword="null"/> for the current one.</param>
	/// <returns>A reference relative to the application base.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="instanceId"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// An instance without a page of its own (see <see cref="Instance(string)"/>) has the list filtered by its id as its
	/// address, and a list shows no execution, so none is named there. Build the address here rather than appending the query
	/// to <see cref="Instance(string)"/>: a second <c>?</c> would become part of the id the list filters by.
	/// </para>
	/// </remarks>
	public string Instance(string instanceId, string? executionId)
	{
		string address = Instance(instanceId);

		return executionId is null || address.Contains('?', StringComparison.Ordinal)
			? address
			: $"{address}?{EXECUTION_PARAMETER}={Uri.EscapeDataString(executionId)}";
	}

	/// <summary>Gets the address of one entity of the hub.</summary>
	/// <param name="entityName">The name of the entity.</param>
	/// <param name="entityKey">The key of the entity; an entity may have an empty one.</param>
	/// <returns>A reference relative to the application base.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="entityName"/> or <paramref name="entityKey"/> is <see langword="null"/>.</exception>
	public string Entity(string entityName, string entityKey)
	{
		ArgumentNullException.ThrowIfNull(entityName);
		ArgumentNullException.ThrowIfNull(entityKey);

		return $"{Entities}/{Uri.EscapeDataString(entityName)}/{EscapeSegments(entityKey)}";
	}

	/// <summary>Gets the address of one schedule of the hub.</summary>
	/// <param name="scheduleId">The id of the schedule.</param>
	/// <returns>A reference relative to the application base.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="scheduleId"/> is <see langword="null"/>.</exception>
	public string Schedule(string scheduleId)
	{
		ArgumentNullException.ThrowIfNull(scheduleId);

		return $"{Schedules}/{Uri.EscapeDataString(scheduleId)}";
	}

	private static string EscapeSegments(string value) => string.Join('/', value.Split('/').Select(static segment => Uri.EscapeDataString(segment)));
}
