// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui;

/// <summary>
/// One command that a module offers in the command palette of a shell: a place to go that a user finds by typing.
/// </summary>
/// <remarks>
/// <para>
/// A module lists its commands in <see cref="UiModule.Commands"/>. Its navigation entries are places to go already, so
/// a command is for what has none, such as a form or a filtered list.
/// </para>
/// <para>
/// A command that names <see cref="RequiredPermissions"/> is offered only when the permission provider of its module
/// grants every one of them; without such a provider it stays hidden.
/// </para>
/// <para>
/// <see cref="Keywords"/> and <see cref="RequiredPermissions"/> are compared by reference. Two commands are equal only
/// when each of those members is the same list instance in both (as the shared empty list of a member that was not set
/// is); a caller that means equal contents compares the lists itself.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// new UiModule("contoso", typeof(Program).Assembly)
/// {
///     Commands = [new UiCommand("New report", "reports/new") { Category = "Reports", RequiredPermissions = ["reports.write"] }],
/// };
/// </code>
/// </example>
public sealed record UiCommand
{
	/// <summary>
	/// Describes a command.
	/// </summary>
	/// <param name="title">What the command is called, which the user types to find it.</param>
	/// <param name="href">Where it leads, relative to the application base; an empty value is the home page.</param>
	/// <exception cref="ArgumentNullException"><paramref name="title"/> or <paramref name="href"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="title"/> is empty or white space.</exception>
	public UiCommand(string title, string href)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(title);
		ArgumentNullException.ThrowIfNull(href);

		Title = title;
		Href = href;
	}

	/// <summary>
	/// Gets what the command is called.
	/// </summary>
	/// <value>A non-empty <see langword="string"/> shown to the user.</value>
	public string Title { get; }

	/// <summary>
	/// Gets where the command leads.
	/// </summary>
	/// <value>A reference relative to the application base, such as <c>reports/new</c>, which may carry a query.</value>
	public string Href { get; }

	/// <summary>
	/// Gets the heading under which the command is known, shown beside it.
	/// </summary>
	/// <value>A short text, or <see langword="null"/> for none. It is matched when the user types, as the title is.</value>
	public string? Category { get; init; }

	/// <summary>
	/// Gets the icon shown beside the title.
	/// </summary>
	/// <value>
	/// A key of the component kit's icons (<c>UiIcons</c>), SVG markup that is one well-formed <c>svg</c> element, or
	/// <see langword="null"/> for none; any other text draws no icon.
	/// </value>
	/// <remarks>
	/// <para>
	/// SVG markup is rendered unescaped, scripts and event handlers included. Write it in the module's own code; it must
	/// never come from user or server data.
	/// </para>
	/// </remarks>
	public string? Icon { get; init; }

	/// <summary>
	/// Gets further words that find the command, such as other names of what it does.
	/// </summary>
	/// <value>The words; empty by default. They are matched and not shown.</value>
	public IReadOnlyList<string> Keywords { get; init; } = [];

	/// <summary>
	/// Gets the permissions the current user needs for the command to be offered.
	/// </summary>
	/// <value>
	/// Names the permission provider of the module understands, all of which have to be granted; empty by default, for a
	/// command everyone sees.
	/// </value>
	/// <remarks>
	/// This hides a command only. The page behind it, and the API it calls, have to check the permissions themselves.
	/// </remarks>
	public IReadOnlyList<string> RequiredPermissions { get; init; } = [];
}
