// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Ui.Options;
using GoldBull.Workflow.Ui.Services;

namespace GoldBull.Workflow.Ui;

/// <summary>
/// Builds the address of every workflow screen. All links of the screens come from here.
/// </summary>
/// <remarks>
/// <para>
/// The addresses are relative to the application base, so that they work behind a path base. This type holds the entry
/// address and the administration addresses; the addresses of the screens of one task hub come from <see cref="ForHub"/>,
/// which escapes identifiers one path segment at a time: a slash in an instance id or an entity key stays a separator, as
/// the routes take both as the rest of the path.
/// </para>
/// <para>
/// Registered by <see cref="WorkflowUiServiceCollectionExtensions.AddWorkflowUi"/>; a component injects it. Where the
/// screens are mounted is <see cref="WorkflowUiOptions.BasePath"/>.
/// </para>
/// </remarks>
public sealed class WorkflowUiUrls
{
	private readonly string _prefix;

	/// <summary>
	/// Builds addresses below a path.
	/// </summary>
	/// <param name="basePath">A relative path such as <c>workflow</c>; slashes around it are ignored, and an empty value is the application base.</param>
	/// <exception cref="ArgumentNullException"><paramref name="basePath"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="basePath"/> has a scheme, a query or a fragment.</exception>
	public WorkflowUiUrls(string basePath)
		: this(basePath, string.Empty)
	{
	}

	/// <summary>
	/// Builds addresses below a path, for a host whose registration names the hub its navigation leads to.
	/// </summary>
	/// <param name="basePath">A relative path such as <c>workflow</c>; slashes around it are ignored, and an empty value is the application base.</param>
	/// <param name="defaultTaskHub">The hub the navigation entries lead to; empty when there is none.</param>
	/// <exception cref="ArgumentNullException"><paramref name="basePath"/> or <paramref name="defaultTaskHub"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="basePath"/> has a scheme, a query or a fragment.</exception>
	public WorkflowUiUrls(string basePath, string defaultTaskHub)
	{
		ArgumentNullException.ThrowIfNull(basePath);
		ArgumentNullException.ThrowIfNull(defaultTaskHub);

		if (!IsBasePath(basePath))
		{
			throw new ArgumentException("The base path of the workflow screens must be a relative path without query or fragment.", nameof(basePath));
		}

		BasePath = basePath.Trim('/');
		_prefix = BasePath.Length == 0 ? string.Empty : BasePath + "/";
		DefaultTaskHub = WorkflowHubName.IsValid(defaultTaskHub) ? defaultTaskHub : string.Empty;
	}

	/// <summary>Gets the path the screens are mounted at.</summary>
	/// <value>A relative path without surrounding slashes; empty for the application base.</value>
	public string BasePath { get; }

	/// <summary>Gets the hub the navigation entries of the registration lead to.</summary>
	/// <value>The name of the hub as it is, not escaped; empty when none was given or the name cannot be addressed.</value>
	public string DefaultTaskHub { get; }

	/// <summary>Gets the entry address of the screens, which leads to a task hub.</summary>
	/// <value>
	/// A reference relative to the application base: the base path, and <c>hubs</c> for the application base itself, whose empty
	/// address belongs to the shell.
	/// </value>
	public string Dashboard => BasePath.Length == 0 ? "hubs" : BasePath;

	/// <summary>Gets the address of the administration of task hubs.</summary>
	/// <value>A reference relative to the application base.</value>
	public string AdminHubs => _prefix + "admin/hubs";

	/// <summary>Gets the address of the administration of API keys.</summary>
	/// <value>A reference relative to the application base.</value>
	public string AdminKeys => _prefix + "admin/keys";

	/// <summary>Gets the address of the maintenance of the store.</summary>
	/// <value>A reference relative to the application base.</value>
	public string AdminMaintenance => _prefix + "admin/maintenance";

	/// <summary>Gets the builder of the addresses of the screens that belong to one task hub.</summary>
	/// <param name="hub">The name of the hub as it is, not escaped.</param>
	/// <returns>The addresses below <c>&lt;base&gt;/hubs/{hub}</c>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="hub"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="hub"/> is empty, longer than 255 characters, <c>.</c> or <c>..</c>, or holds a <c>/</c>, a <c>\</c> or a control character.
	/// </exception>
	public WorkflowHubUrls ForHub(string hub)
	{
		ArgumentNullException.ThrowIfNull(hub);

		return WorkflowHubName.IsValid(hub)
			? new WorkflowHubUrls(_prefix, hub)
			: throw new ArgumentException("A task hub name has 1 to 255 characters, is not '.' or '..' and holds no '/', '\\' or control character.", nameof(hub));
	}

	/// <summary>Gets whether a value can be the path the screens are mounted at.</summary>
	/// <param name="basePath">The value.</param>
	/// <returns><see langword="true"/> for a relative path without scheme, query or fragment.</returns>
	internal static bool IsBasePath(string? basePath)
		=> basePath is not null && basePath.AsSpan().IndexOfAny(':', '?', '#') < 0;
}
