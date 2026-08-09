// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui;

/// <summary>
/// Describes one page that <see cref="UiRouteAssemblies.Build"/> gives routes: the component and the route templates it
/// answers.
/// </summary>
/// <remarks>
/// <para>
/// The page itself carries no <c>@page</c> directive or <c>[Route]</c> attribute; the routes exist only on the class that is
/// built from this description.
/// </para>
/// </remarks>
public sealed record UiPageRoute
{
	/// <summary>
	/// Describes a page and its routes.
	/// </summary>
	/// <param name="page">
	/// The page component: a public class that is neither abstract nor sealed and has a public parameterless constructor.
	/// </param>
	/// <param name="templates">The route templates of the page, each starting with <c>/</c>, as a <c>[Route]</c> attribute takes them.</param>
	/// <exception cref="ArgumentNullException"><paramref name="page"/> or <paramref name="templates"/> is <see langword="null"/>.</exception>
	public UiPageRoute([DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] Type page, params string[] templates)
	{
		ArgumentNullException.ThrowIfNull(page);
		ArgumentNullException.ThrowIfNull(templates);

		Page = page;
		Templates = [.. templates];
	}

	/// <summary>Gets the page component.</summary>
	/// <value>The type that the generated route class derives from.</value>
	[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)]
	public Type Page { get; }

	/// <summary>Gets the route templates of the page.</summary>
	/// <value>The templates, each starting with <c>/</c>, in the order they were given.</value>
	public IReadOnlyList<string> Templates { get; }
}
