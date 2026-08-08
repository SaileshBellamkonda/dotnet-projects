// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.ObjectModel;

namespace GoldBull.TextExtract;

/// <summary>
/// One entry of a catalog: a platform pattern and a command pattern that select one or more templates.
/// </summary>
/// <remarks>
/// <para>
/// The platform pattern matches when it matches the whole platform string. The command pattern matches when it matches
/// from the start of the command string; characters after the match are ignored unless the pattern ends in <c>$</c>.
/// Both are case-sensitive, neither side is trimmed or normalized, and both are matched with the ordinary
/// (backtracking) regular-expression engine with the culture-invariant and explicit-capture options and the match
/// timeout of the catalog options.
/// </para>
/// <para>
/// An entry lists one or more templates, at most 16; several templates form a template set in the order written. An
/// entry is immutable and safe for concurrent use.
/// </para>
/// </remarks>
/// <seealso cref="TemplateCatalog"/>
public sealed class CatalogEntry
{
	private readonly Regex _platformRegex;
	private readonly Regex _commandRegex;
	private readonly ReadOnlyCollection<string> _templateNames;

	/// <summary>
	/// Initializes an entry.
	/// </summary>
	/// <param name="position">The zero-based index of the entry in file order.</param>
	/// <param name="line">The 1-based line of the entry in the catalog source.</param>
	/// <param name="platformPattern">The platform pattern as written.</param>
	/// <param name="commandPattern">The command pattern as written.</param>
	/// <param name="templateNames">The template names in the order written.</param>
	/// <param name="platformRegex">The regular expression that matches the whole platform.</param>
	/// <param name="commandRegex">The regular expression that matches from the start of the command.</param>
	internal CatalogEntry(
		int position,
		int line,
		string platformPattern,
		string commandPattern,
		string[] templateNames,
		Regex platformRegex,
		Regex commandRegex)
	{
		Position = position;
		Line = line;
		PlatformPattern = platformPattern;
		CommandPattern = commandPattern;
		_templateNames = Array.AsReadOnly(templateNames);
		_platformRegex = platformRegex;
		_commandRegex = commandRegex;
	}

	/// <summary>
	/// Gets the zero-based index of the entry in file order.
	/// </summary>
	/// <value>The position among the entries of the catalog.</value>
	public int Position { get; }

	/// <summary>
	/// Gets the line of the entry in the catalog source.
	/// </summary>
	/// <value>The 1-based line.</value>
	public int Line { get; }

	/// <summary>
	/// Gets the platform pattern.
	/// </summary>
	/// <value>The regular expression as written in the catalog, without the quoting backticks.</value>
	public string PlatformPattern { get; }

	/// <summary>
	/// Gets the command pattern.
	/// </summary>
	/// <value>The regular expression as written in the catalog, without the quoting backticks.</value>
	public string CommandPattern { get; }

	/// <summary>
	/// Gets the names of the templates the entry selects.
	/// </summary>
	/// <value>A read-only list of one to 16 names in the order written.</value>
	public IReadOnlyList<string> TemplateNames => _templateNames;

	/// <summary>
	/// Applies the matching rule of the entry: the platform pattern has to match the whole platform text, and the command
	/// pattern is anchored at the start of the command text.
	/// </summary>
	/// <param name="platform">The platform text; the platform pattern must match all of it.</param>
	/// <param name="command">The command text; the command pattern must match from its first character, and what follows the match is ignored unless the pattern ends in <c>$</c>.</param>
	/// <returns><see langword="true"/> when both patterns match; otherwise <see langword="false"/>.</returns>
	/// <exception cref="ArgumentNullException">
	/// Thrown for a <see langword="null"/> <paramref name="platform"/> or <paramref name="command"/>; an empty text is an
	/// ordinary argument and simply may not match.
	/// </exception>
	/// <exception cref="RegexMatchTimeoutException">Thrown when a match exceeds the match timeout of the catalog options.</exception>
	/// <remarks>
	/// <para>
	/// The platform is tested first. Matching is case-sensitive and neither text is trimmed.
	/// </para>
	/// </remarks>
	public bool IsMatch(string platform, string command)
	{
		ArgumentNullException.ThrowIfNull(platform);
		ArgumentNullException.ThrowIfNull(command);

		return _platformRegex.IsMatch(platform) && _commandRegex.IsMatch(command);
	}
}
