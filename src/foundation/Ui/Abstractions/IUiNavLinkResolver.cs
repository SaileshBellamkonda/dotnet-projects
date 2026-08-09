// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui;

/// <summary>
/// Gives the address a shell renders for a navigation entry or a command of one module, when that address depends on the
/// state of the user's tab, such as the task hub a page shows.
/// </summary>
/// <remarks>
/// <para>
/// A module registers its resolver with a scoped lifetime, because the state belongs to one tab. A shell picks the resolver
/// whose <see cref="ModuleId"/> matches the <see cref="UiModule.Id"/> of an entry, and applies it to the static
/// <see cref="UiNavItem.Href"/> or <see cref="UiCommand.Href"/>: a menu renders the result as the <c>href</c> of the link, so
/// that a modified click or a new tab opens it, and a palette applies it when the command is chosen. An entry of a module
/// without a resolver keeps its address.
/// </para>
/// <para>
/// A resolver rewrites addresses of its own module only, is cheap and does no I/O, and leaves an address it does not know as it is.
/// </para>
/// </remarks>
public interface IUiNavLinkResolver
{
	/// <summary>
	/// Raised when the addresses it gives may have changed, for example after another hub was selected.
	/// </summary>
	/// <remarks>
	/// The event can be raised on any thread, so a component that reacts to it has to return to its renderer first. A component
	/// that listens stops listening when it is disposed.
	/// </remarks>
	event EventHandler? Changed;

	/// <summary>
	/// Gets the identifier of the module whose entries this resolver rewrites.
	/// </summary>
	/// <value>The <see cref="UiModule.Id"/> of the module.</value>
	string ModuleId { get; }

	/// <summary>
	/// Gives the address to render for an entry.
	/// </summary>
	/// <param name="href">The address the module declared, relative to the application base.</param>
	/// <returns>The address to render, relative to the application base; <paramref name="href"/> itself when nothing applies.</returns>
	string Resolve(string href);
}
