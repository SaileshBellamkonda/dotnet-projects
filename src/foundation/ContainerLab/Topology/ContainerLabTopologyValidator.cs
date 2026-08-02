// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ContainerLab.Topology;

/// <summary>
/// Guards every user-supplied string written into a containerlab topology document against the two independent
/// expansion mechanisms containerlab applies to it before parsing the file as YAML.
/// </summary>
/// <remarks>
/// <para>
/// containerlab renders a topology file through Go's <c>text/template</c> engine first, then its own bash-like
/// <c>${var}</c>/<c>${var:-default}</c> variable expansion, and only then parses the result as YAML. Neither
/// mechanism is specific to any one field: both can fire anywhere in the document, including inside a node name, an
/// image reference, an environment value, a label, or a <c>cmd</c> string. <see cref="ContainerLabTopologyDocumentWriter"/>
/// therefore routes every such value through <see cref="ValidateAndEscape(string, string)"/> before writing it.
/// </para>
/// <para>
/// The two mechanisms are handled differently because only one of them has a documented escape:
/// <list type="bullet">
///   <item>A literal <c>{{</c> or <c>}}</c> is rejected outright, as a non-retriable
///   <see cref="ContainerLabException"/> coded <see cref="ContainerLabErrorCodes.INVALID_TOPOLOGY"/> — the same code
///   <c>containerlab validate</c> failures raise, since both mean "this topology cannot be deployed as written" —
///   because the Go template engine has no documented way to emit its own delimiters literally.</item>
///   <item>A literal <c>$</c> is escaped to <c>$$</c>, which is containerlab's own documented escape for its
///   variable-expansion syntax (including <c>${var}</c> itself), so a value that legitimately contains a dollar
///   sign — a password, a shell command referencing <c>$HOME</c> — still reaches the deployed node unchanged rather
///   than being expanded or rejected.</item>
/// </list>
/// </para>
/// </remarks>
internal static class ContainerLabTopologyValidator
{
	private const string TEMPLATE_OPEN_DELIMITER = "{{";
	private const string TEMPLATE_CLOSE_DELIMITER = "}}";

	/// <summary>
	/// Rejects a value that contains Go template syntax, then returns it with every literal <c>$</c> escaped as
	/// <c>$$</c>.
	/// </summary>
	/// <param name="value">The user-supplied string about to be written into the topology document.</param>
	/// <param name="fieldName">
	/// The name of the topology field <paramref name="value"/> came from, used only to identify the field in the
	/// exception message. The value itself is never included in the message, since fields such as environment
	/// values and <c>cmd</c> can carry secrets.
	/// </param>
	/// <returns><paramref name="value"/> unchanged except for every literal <c>$</c> replaced with <c>$$</c>.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="value"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// Thrown when <paramref name="fieldName"/> is <see langword="null"/>, empty, or consists only of white space.
	/// </exception>
	/// <exception cref="ContainerLabException">
	/// Thrown, coded <see cref="ContainerLabErrorCodes.INVALID_TOPOLOGY"/>, when <paramref name="value"/> contains a
	/// literal <c>{{</c> or <c>}}</c>. containerlab's Go template engine has no documented escape for its own
	/// delimiters, so the value is rejected rather than written through unchanged (which would let it be evaluated
	/// as a template expression) or silently altered.
	/// </exception>
	/// <remarks>
	/// Escaping runs only after the rejection check passes, so an input containing both a forbidden brace pair and a
	/// dollar sign still throws rather than returning a partially escaped value.
	/// </remarks>
	internal static string ValidateAndEscape(string value, string fieldName)
	{
		ArgumentNullException.ThrowIfNull(value);
		ArgumentException.ThrowIfNullOrWhiteSpace(fieldName);

		if (value.Contains(TEMPLATE_OPEN_DELIMITER, StringComparison.Ordinal) || value.Contains(TEMPLATE_CLOSE_DELIMITER, StringComparison.Ordinal))
		{
			throw ContainerLabException.Create(
				ContainerLabErrorCodes.INVALID_TOPOLOGY,
				$"The value of '{fieldName}' contains '{{{{' or '}}}}', which containerlab's Go template engine would evaluate as template syntax. There is no documented escape for these delimiters, so the value is rejected; remove the literal braces.");
		}

		return value.Replace("$", "$$", StringComparison.Ordinal);
	}
}
