// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui;

/// <summary>
/// One feature that a host adds to its user interface: the assembly that holds its pages and the entries it puts into
/// the navigation of the shell.
/// </summary>
/// <remarks>
/// <para>
/// A host registers each module once. A shell reads the registered modules to build its navigation, and
/// <see cref="UiModuleAssemblies"/> tells the router which assemblies hold their pages. The host's own pages outside the
/// application assembly are a module like any other.
/// </para>
/// <para>
/// The list members, such as <see cref="NavItems"/>, are compared by reference. Two modules are equal only when each of
/// those members is the same list instance in both (as the shared empty list of a member that was not set is); a caller
/// that means equal contents compares the lists itself.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// builder.Services.AddUiModule(new UiModule("contoso", typeof(Program).Assembly)
/// {
///     NavItems = [new("Reports", "reports")],
/// });
/// </code>
/// </example>
public sealed record UiModule
{
	/// <summary>
	/// Describes a module.
	/// </summary>
	/// <param name="id">The identifier of the module, unique within a host and compared ordinally.</param>
	/// <param name="assembly">The assembly that holds the routable components of the module.</param>
	/// <exception cref="ArgumentNullException"><paramref name="id"/> or <paramref name="assembly"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="id"/> is empty or white space.</exception>
	public UiModule(string id, Assembly assembly)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(id);
		ArgumentNullException.ThrowIfNull(assembly);

		Id = id;
		Assembly = assembly;
	}

	/// <summary>
	/// Gets the identifier of the module.
	/// </summary>
	/// <value>A non-empty <see langword="string"/>, unique within a host.</value>
	/// <remarks>
	/// The permission provider of the module carries the same value in <see cref="IUiPermissionProvider.ModuleId"/>.
	/// </remarks>
	public string Id { get; }

	/// <summary>
	/// Gets the assembly that holds the routable components of the module.
	/// </summary>
	/// <value>The assembly a router has to search for the module's pages.</value>
	public Assembly Assembly { get; }

	/// <summary>
	/// Gets the route prefixes under which the pages of the module live.
	/// </summary>
	/// <value>Prefixes relative to the application base, without a leading slash, such as <c>workflow</c>; empty by default.</value>
	/// <remarks>
	/// A shell can use them to tell which module the current page belongs to. They do not configure any route.
	/// </remarks>
	public IReadOnlyList<string> RoutePrefixes { get; init; } = [];

	/// <summary>
	/// Gets the navigation groups that the module declares.
	/// </summary>
	/// <value>The groups; empty by default.</value>
	/// <remarks>
	/// Groups of different modules that have the same <see cref="UiNavGroup.Id"/> are one group.
	/// </remarks>
	public IReadOnlyList<UiNavGroup> NavGroups { get; init; } = [];

	/// <summary>
	/// Gets the navigation entries of the module.
	/// </summary>
	/// <value>The entries; empty by default.</value>
	public IReadOnlyList<UiNavItem> NavItems { get; init; } = [];

	/// <summary>
	/// Gets the commands that the module offers besides its navigation entries.
	/// </summary>
	/// <value>The commands; empty by default.</value>
	/// <remarks>
	/// A shell with a command palette lists them there, those the permission provider of the module grants. A shell
	/// without one ignores them.
	/// </remarks>
	public IReadOnlyList<UiCommand> Commands { get; init; } = [];

	/// <summary>
	/// Gets the components that the module puts into the header of a shell.
	/// </summary>
	/// <value>The items; empty by default.</value>
	/// <remarks>
	/// A shell with a header renders them there, before its own controls; a shell without one ignores them. Registering
	/// the module refuses an item whose type is not a concrete component.
	/// </remarks>
	public IReadOnlyList<UiHeaderItem> HeaderItems { get; init; } = [];

	/// <summary>
	/// Gets the style sheets that the pages and components of the module need.
	/// </summary>
	/// <value>
	/// References relative to the application base, such as <c>_content/Contoso.Reports/reports.css</c>; empty by default.
	/// </value>
	/// <remarks>
	/// A shell links them in its document. A host that writes its own document links them itself.
	/// </remarks>
	public IReadOnlyList<string> StyleSheets { get; init; } = [];
}
