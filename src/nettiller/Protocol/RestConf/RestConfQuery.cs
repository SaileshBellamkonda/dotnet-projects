// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Text.RegularExpressions;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// The query parameters of a RESTCONF request. A member that is <see langword="null"/> is not sent.
/// </summary>
/// <remarks>
/// <para>Specification: RFC 8040 section 4.8.</para>
/// </remarks>
public sealed partial record RestConfQuery
{
	private const int MAX_DEPTH = 65535;

	private const int MAX_FIELDS_LENGTH = 1024;

	/// <summary>Gets which nodes a read returns.</summary>
	/// <value>The <c>content</c> parameter.</value>
	public RestConfContent? Content { get; init; }

	/// <summary>Gets how many levels of the tree a read returns.</summary>
	/// <value>The <c>depth</c> parameter, 1 to 65535; <see langword="null"/> for every level.</value>
	public int? Depth { get; init; }

	/// <summary>Gets the nodes that a read is limited to.</summary>
	/// <value>The <c>fields</c> expression.</value>
	/// <remarks>Its node identifiers have the form of a request URI and are already percent-encoded (RFC 8040 section 3.5.3).</remarks>
	public string? Fields { get; init; }

	/// <summary>Gets how a read reports default values.</summary>
	/// <value>The <c>with-defaults</c> parameter.</value>
	public RestConfDefaultsMode? WithDefaults { get; init; }

	/// <summary>Gets where a created entry of a list that the user orders goes.</summary>
	/// <value>The <c>insert</c> parameter of a <c>POST</c> or <c>PUT</c>.</value>
	public RestConfInsertPosition? Insert { get; init; }

	/// <summary>Gets the entry that <see cref="Insert"/> refers to.</summary>
	/// <value>The <c>point</c> parameter: the path of a list entry below the datastore, with or without a leading slash; used with <see cref="RestConfInsertPosition.Before"/> and <see cref="RestConfInsertPosition.After"/>.</value>
	/// <remarks>The text has the form of a resource path (RFC 8040 section 3.5.3) and is already percent-encoded, for example <c>/ietf-interfaces:interfaces/interface=ge-0%2F0</c>.</remarks>
	public string? Point { get; init; }

	/// <summary>Writes the query of a request, after checking that the method and the resource take each parameter (RFC 8040 section 4.8).</summary>
	/// <param name="method">The method of the request.</param>
	/// <param name="datastore">Whether the target is a datastore itself and not a data resource below it.</param>
	/// <returns>The query with its leading question mark, or the empty string.</returns>
	/// <exception cref="ArgumentException">A parameter is not allowed or its value is not valid; the message names the parameter and never repeats a value.</exception>
	internal string ToQueryString(HttpMethod method, bool datastore)
	{
		ArgumentNullException.ThrowIfNull(method);

		bool read = method == HttpMethod.Get;
		bool write = method == HttpMethod.Post || method == HttpMethod.Put;
		List<string> parameters = [];
		if (Content is { } content)
		{
			Add(parameters, "content", read, content switch
			{
				RestConfContent.Config => "config",
				RestConfContent.NonConfig => "nonconfig",
				RestConfContent.All => "all",
				_ => null,
			});
		}

		if (Depth is { } depth)
		{
			Add(parameters, "depth", read, depth is >= 1 and <= MAX_DEPTH ? depth.ToString(CultureInfo.InvariantCulture) : null);
		}

		if (Fields is { } fields)
		{
			Add(parameters, "fields", read, IsFields(fields) ? fields : null);
		}

		if (WithDefaults is { } defaults)
		{
			Add(parameters, "with-defaults", read && !datastore, defaults switch
			{
				RestConfDefaultsMode.ReportAll => "report-all",
				RestConfDefaultsMode.Trim => "trim",
				RestConfDefaultsMode.Explicit => "explicit",
				RestConfDefaultsMode.ReportAllTagged => "report-all-tagged",
				_ => null,
			});
		}

		if (Insert is { } insert)
		{
			Add(parameters, "insert", write, insert switch
			{
				RestConfInsertPosition.First => "first",
				RestConfInsertPosition.Last => "last",
				RestConfInsertPosition.Before => "before",
				RestConfInsertPosition.After => "after",
				_ => null,
			});
		}

		// RFC 8040 sections 4.8.5 and 4.8.6: before and after need a point, and nothing else takes one.
		if ((Insert is RestConfInsertPosition.Before or RestConfInsertPosition.After) != (Point is not null))
		{
			throw new ArgumentException("The point parameter goes with an insert of before or after, and only with those.");
		}

		if (Point is { } point)
		{
			string path = point.StartsWith('/') ? point[1..] : point;
			RestConfResourcePath.Require(path, nameof(Point));
			Add(parameters, "point", write, path.Length > 0 ? Uri.EscapeDataString($"/{path}") : null);
		}

		return parameters.Count == 0 ? string.Empty : $"?{string.Join('&', parameters)}";
	}

	private static void Add(List<string> parameters, string name, bool allowed, string? value)
	{
		if (!allowed)
		{
			throw new ArgumentException($"The method or the resource does not take the {name} parameter.", name);
		}

		parameters.Add($"{name}={value ?? throw new ArgumentException($"The value of the {name} parameter is not valid.", name)}");
	}

	// The fields-expr of RFC 8040 section 4.8.3: a path, followed by nothing, by a parenthesised expression, or by a semicolon and another expression.
	private static bool IsFields(string text)
	{
		if (text.Length > MAX_FIELDS_LENGTH)
		{
			return false;
		}

		int position = 0;
		return IsExpression(text, ref position) && position == text.Length;
	}

	private static bool IsExpression(string text, ref int position)
	{
		while (true)
		{
			Match path = FieldPath().Match(text, position);
			if (!path.Success)
			{
				return false;
			}

			position += path.Length;
			if (position == text.Length)
			{
				return true;
			}

			switch (text[position])
			{
				case ';':
					position++;
					continue;
				case '(':
					position++;
					if (!IsExpression(text, ref position) || position == text.Length || text[position] != ')')
					{
						return false;
					}

					position++;
					return true;
				default:
					return true;
			}
		}
	}

	[GeneratedRegex(@"\G(?:[A-Za-z_][A-Za-z0-9_.\-]*:)?[A-Za-z_][A-Za-z0-9_.\-]*(?:/(?:[A-Za-z_][A-Za-z0-9_.\-]*:)?[A-Za-z_][A-Za-z0-9_.\-]*)*", RegexOptions.CultureInvariant)]
	private static partial Regex FieldPath();
}
