// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// The lists whose key values are secret: those whose name is in <c>PayloadRedaction:RedactedNames</c>, as a leaf of that name is.
/// </summary>
/// <remarks>
/// <para>Specification: RFC 8040 section 3.5.3 for the form of a path; the choice to hide key values is none (GoldBull design).</para>
/// <para>
/// A name is compared as the payload redactor compares it: its local name, without a module, ignoring case, hyphens and underscores. The key values of such a list are replaced by <see cref="SecretMasker.MASK"/> in
/// the intent that policies, write gates and the audit read, in the plan of a dry run, in the transcript and in the texts that a device sends back. The request that is sent is not changed.
/// Because the values are gone from the intent, a rule that matches a path cannot match the key value of a secret list.
/// </para>
/// </remarks>
internal sealed class RestConfSecretLists
{
	private readonly HashSet<string> _names;

	/// <summary>Initializes a new instance of the <see cref="RestConfSecretLists"/> class.</summary>
	/// <param name="names">The redacted names.</param>
	internal RestConfSecretLists(IEnumerable<string> names)
	{
		ArgumentNullException.ThrowIfNull(names);
		_names = new HashSet<string>(names.Select(Fold), StringComparer.OrdinalIgnoreCase);
	}

	/// <summary>Gets the lists of a domain that names none.</summary>
	internal static RestConfSecretLists Empty { get; } = new([]);

	/// <summary>Tells whether a node is a list whose keys are secret.</summary>
	/// <param name="nodeName">The name of the node, with or without its module.</param>
	/// <returns><see langword="true"/> when its local name is a redacted name.</returns>
	internal bool IsSecret(string nodeName)
	{
		ArgumentNullException.ThrowIfNull(nodeName);
		string local = nodeName[(nodeName.LastIndexOf(':') + 1)..];
		return local.Length > 0 && _names.Contains(Fold(local));
	}

	/// <summary>Replaces the key values of the secret lists of a path.</summary>
	/// <param name="path">The encoded path, an absolute URI, or a text that holds one. A query or a fragment is left as it is.</param>
	/// <returns>The path with the key values of its secret lists replaced by <see cref="SecretMasker.MASK"/>.</returns>
	internal string Mask(string path)
	{
		ArgumentNullException.ThrowIfNull(path);
		if (_names.Count == 0 || path.Length == 0)
		{
			return path;
		}

		(string head, string tail) = Split(path);
		return string.Join('/', head.Split('/').Select(MaskSegment)) + tail;
	}

	/// <summary>Finds the key values of the secret lists of a path, in every form that a body or a device text can repeat them in.</summary>
	/// <param name="path">The encoded path.</param>
	/// <returns>
	/// For each value, in the order of the path: the decoded value, the value as the path writes it and the value in the canonical escape, without duplicates. RFC 8040 section 3.5.3 escapes the reserved characters of
	/// a key, so a body holds the decoded value, a target or a device text may hold the escaped one, and the case of the escape (<c>%2f</c> or <c>%2F</c>) is the choice of the writer.
	/// </returns>
	internal IReadOnlyList<string> KeyValues(string path)
	{
		ArgumentNullException.ThrowIfNull(path);
		if (_names.Count == 0 || path.Length == 0)
		{
			return [];
		}

		List<string> values = [];
		foreach (string segment in Split(path).Head.Split('/'))
		{
			int equals = segment.IndexOf('=', StringComparison.Ordinal);
			if (equals > 0 && IsSecret(segment[..equals]))
			{
				foreach (string wire in segment[(equals + 1)..].Split(','))
				{
					string decoded = Uri.UnescapeDataString(wire);
					foreach (string form in new[] { decoded, wire, Uri.EscapeDataString(decoded) }.Distinct(StringComparer.Ordinal))
					{
						values.Add(form);
					}
				}
			}
		}

		return values;
	}

	/// <summary>Replaces the key values of the secret lists of an address, in its path, in the values of its query and in its fragment.</summary>
	/// <param name="uri">The address, absolute or relative.</param>
	/// <returns>The address with the key values replaced by <see cref="SecretMasker.MASK"/>.</returns>
	internal string MaskUri(string uri)
	{
		ArgumentNullException.ThrowIfNull(uri);
		if (_names.Count == 0 || uri.Length == 0)
		{
			return uri;
		}

		int fragment = uri.IndexOf('#', StringComparison.Ordinal);
		string beforeFragment = fragment < 0 ? uri : uri[..fragment];
		int query = beforeFragment.IndexOf('?', StringComparison.Ordinal);
		string path = query < 0 ? beforeFragment : beforeFragment[..query];
		StringBuilder masked = new(Mask(path));
		if (query >= 0)
		{
			_ = masked.Append('?').AppendJoin('&', beforeFragment[(query + 1)..].Split('&').Select(MaskParameter));
		}

		if (fragment >= 0)
		{
			_ = masked.Append('#').Append(MaskValue(uri[(fragment + 1)..]));
		}

		return masked.ToString();
	}

	// A value holds a path, written as it is or escaped once as the value of a parameter: the keys are found in either. The path as it is comes first, because decoding would turn the escape of
	// a slash in a key into a separator.
	private string MaskValue(string value)
	{
		string raw = Mask(value);
		if (!string.Equals(raw, value, StringComparison.Ordinal))
		{
			return raw;
		}

		string decoded = Uri.UnescapeDataString(value);
		string masked = Mask(decoded);
		if (string.Equals(masked, decoded, StringComparison.Ordinal))
		{
			return value;
		}

		// The mask is written as it is: its asterisks are legal in a query.
		return string.Equals(decoded, value, StringComparison.Ordinal) ? masked : Uri.EscapeDataString(masked).Replace("%2A", "*", StringComparison.Ordinal);
	}

	private string MaskParameter(string parameter)
	{
		int equals = parameter.IndexOf('=', StringComparison.Ordinal);
		return equals < 0 ? parameter : $"{parameter[..(equals + 1)]}{MaskValue(parameter[(equals + 1)..])}";
	}

	private static string Fold(string name) => name.Replace("-", string.Empty, StringComparison.Ordinal).Replace("_", string.Empty, StringComparison.Ordinal);

	private static (string Head, string Tail) Split(string path)
	{
		int end = path.AsSpan().IndexOfAny('?', '#');
		return end < 0 ? (path, string.Empty) : (path[..end], path[end..]);
	}

	private string MaskSegment(string segment)
	{
		int equals = segment.IndexOf('=', StringComparison.Ordinal);
		return equals > 0 && IsSecret(segment[..equals]) ? $"{segment[..(equals + 1)]}{SecretMasker.MASK}" : segment;
	}
}
