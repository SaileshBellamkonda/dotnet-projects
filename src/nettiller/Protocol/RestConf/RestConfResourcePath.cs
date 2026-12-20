// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// Builds the identifier of a data resource from node names and key values, in the encoded form that <see cref="RestConfRequest.Path"/> takes.
/// </summary>
/// <remarks>
/// <para>Specification: RFC 8040 section 3.5.3 and RFC 3986 section 2.</para>
/// <para>
/// An instance does not change; every call returns a new one. A node name is <c>module:name</c> or <c>name</c>: the first node names its module, and a module is written only where it differs from that of the parent. Key values are
/// given as they are and are encoded here, once, in the canonical form of their YANG type, which the library cannot check. A segment has at most 256 characters and a path at most 2,048.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// string path = RestConfResourcePath.Root.Child("ietf-interfaces:interfaces").Entry("interface", "ge-0/0").Value;
/// // ietf-interfaces:interfaces/interface=ge-0%2F0
/// </code>
/// </example>
public sealed partial class RestConfResourcePath
{
	private const int MAX_PATH_LENGTH = 2048;

	private const int MAX_SEGMENT_LENGTH = 256;

	private const string NOT_A_NAME = "A node name is an identifier, with an optional module name and a colon before it; the first node names its module.";

	private const string NOT_A_KEY = "A list entry needs at least one key value, without control characters or unpaired surrogates.";

	private const string TOO_LONG = "A path segment has at most 256 characters and a path at most 2048.";

	private const string NOT_A_PATH = "The value is not an encoded data resource path.";

	// The module of the last node, which a child without one of its own is in.
	private readonly string? _module;

	private RestConfResourcePath(string value, string? module)
	{
		Value = value;
		_module = module;
	}

	/// <summary>Gets the path of the datastore itself, where every path starts.</summary>
	/// <value>The empty path.</value>
	public static RestConfResourcePath Root { get; } = new(string.Empty, null);

	/// <summary>Gets the encoded path.</summary>
	/// <value>The identifier without a leading slash; empty for the datastore.</value>
	public string Value { get; }

	/// <summary>Adds a container, a leaf, or a whole list.</summary>
	/// <param name="name">The name of the node.</param>
	/// <returns>The longer path.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The name is not allowed here or the path grows too long; the message never repeats the value.</exception>
	public RestConfResourcePath Child(string name)
	{
		(string module, string segment) = Segment(name);
		return Append(segment, module);
	}

	/// <summary>Adds one entry of a list or of a leaf-list.</summary>
	/// <param name="name">The name of the list or leaf-list.</param>
	/// <param name="keys">The values of all keys, in the order of the <c>key</c> statement; for a leaf-list, the value of the entry.</param>
	/// <returns>The longer path.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="name"/> or <paramref name="keys"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The name or a key is not allowed or the path grows too long; the message never repeats a value.</exception>
	public RestConfResourcePath Entry(string name, params string[] keys)
	{
		(string module, string segment) = Segment(name);
		ArgumentNullException.ThrowIfNull(keys);
		if (keys.Length == 0 || keys.Any(static key => key is null || !IsText(key)))
		{
			throw new ArgumentException(NOT_A_KEY, nameof(keys));
		}

		// The length is judged before the values are encoded, which only makes them longer.
		if (keys.Sum(static key => (long)key.Length) > MAX_SEGMENT_LENGTH)
		{
			throw new ArgumentException(TOO_LONG, nameof(keys));
		}

		return Append($"{segment}={string.Join(',', keys.Select(Uri.EscapeDataString))}", module);
	}

	/// <summary>Refuses a text that is not the encoded path of a data resource.</summary>
	/// <param name="path">The path; empty for the datastore.</param>
	/// <param name="parameterName">The name of the argument that the refusal reports.</param>
	/// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The text is not allowed; the message never repeats it.</exception>
	internal static void Require(string path, string parameterName)
	{
		ArgumentNullException.ThrowIfNull(path, parameterName);
		if (path.Length == 0)
		{
			return;
		}

		if (path.Length > MAX_PATH_LENGTH)
		{
			throw new ArgumentException(TOO_LONG, parameterName);
		}

		bool first = true;
		foreach (string segment in path.Split('/'))
		{
			if (segment.Length > MAX_SEGMENT_LENGTH)
			{
				throw new ArgumentException(TOO_LONG, parameterName);
			}

			int equals = segment.IndexOf('=', StringComparison.Ordinal);
			string name = equals < 0 ? segment : segment[..equals];
			string keys = equals < 0 ? string.Empty : segment[(equals + 1)..];

			// Only a node name can be a dot segment, and no identifier starts with a dot; a key value of two dots is part of its segment.
			if (!Identifier().IsMatch(name) || (first && !name.Contains(':', StringComparison.Ordinal)) || !EncodedKeys().IsMatch(keys) || Uri.UnescapeDataString(keys).Any(char.IsControl))
			{
				throw new ArgumentException(NOT_A_PATH, parameterName);
			}

			first = false;
		}
	}

	/// <summary>Joins the root of the server, the datastore and a data resource path.</summary>
	/// <param name="rootPath">The path of the root resource; a slash at its end is dropped.</param>
	/// <param name="datastore">The identity of the datastore, <c>module:name</c>, or <see langword="null"/> for the data resource.</param>
	/// <param name="path">The encoded path; empty for the datastore itself.</param>
	/// <returns>The path of the resource on the server.</returns>
	/// <exception cref="ArgumentException">The datastore or the path is not allowed; the message never repeats it.</exception>
	internal static string Under(string rootPath, string? datastore, string path)
	{
		ArgumentNullException.ThrowIfNull(rootPath);
		Require(path, nameof(path));
		if (datastore is not null && !(datastore.Length <= MAX_SEGMENT_LENGTH && Identifier().IsMatch(datastore) && datastore.Contains(':', StringComparison.Ordinal)))
		{
			throw new ArgumentException("A datastore is an identity with its module name, such as ietf-datastores:operational.", nameof(datastore));
		}

		string resource = $"{rootPath.TrimEnd('/')}/{(datastore is null ? "data" : $"ds/{datastore}")}";
		return path.Length == 0 ? resource : $"{resource}/{path}";
	}

	private (string Module, string Segment) Segment(string name)
	{
		ArgumentNullException.ThrowIfNull(name);
		if (name.Length > MAX_SEGMENT_LENGTH)
		{
			throw new ArgumentException(TOO_LONG, nameof(name));
		}

		if (!Identifier().IsMatch(name))
		{
			throw new ArgumentException(NOT_A_NAME, nameof(name));
		}

		int colon = name.IndexOf(':', StringComparison.Ordinal);
		string module = colon >= 0 ? name[..colon] : _module ?? throw new ArgumentException(NOT_A_NAME, nameof(name));
		string local = name[(colon + 1)..];
		return (module, module == _module ? local : $"{module}:{local}");
	}

	private RestConfResourcePath Append(string segment, string module)
	{
		string value = Value.Length == 0 ? segment : $"{Value}/{segment}";
		return segment.Length <= MAX_SEGMENT_LENGTH && value.Length <= MAX_PATH_LENGTH ? new(value, module) : throw new ArgumentException(TOO_LONG, nameof(segment));
	}

	private static bool IsText(string value)
	{
		for (int index = 0; index < value.Length; index++)
		{
			if (char.IsSurrogatePair(value, index))
			{
				index++;
			}
			else if (char.IsSurrogate(value[index]) || char.IsControl(value[index]))
			{
				return false;
			}
		}

		return true;
	}

	// api-identifier of RFC 8040 section 3.5.3.1.
	[GeneratedRegex(@"^(?:[A-Za-z_][A-Za-z0-9_.\-]*:)?[A-Za-z_][A-Za-z0-9_.\-]*\z", RegexOptions.CultureInvariant)]
	private static partial Regex Identifier();

	// Unreserved characters and escapes (RFC 3986 section 2), with the comma between keys.
	[GeneratedRegex(@"^(?:[A-Za-z0-9._~,\-]|%[0-9A-Fa-f]{2})*\z", RegexOptions.CultureInvariant)]
	private static partial Regex EncodedKeys();
}
