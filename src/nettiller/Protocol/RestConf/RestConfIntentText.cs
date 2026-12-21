// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

using GoldBull.NetTiller.Core.Operations;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// Writes the one-line intent of a call, <c>restconf &lt;verb&gt; &lt;target&gt;</c>, which policies, approval hooks, write gates and the audit read.
/// </summary>
/// <remarks>
/// <para>Specification: RFC 8040 sections 3.5.3 and 3.6, RFC 8072 sections 2.4 and 2.5 and RFC 3986 section 6.2.2; the grammar of the line is none (GoldBull design).</para>
/// <para>
/// The verb is a method in lower case: <c>get</c>, <c>put</c>, <c>patch</c>, <c>post</c> or <c>delete</c>. The target is a resource below the root, without a query. It holds no value of a body. A path is written in one way, so that
/// a rule on it cannot be passed by spelling it differently: an unreserved character is not escaped, an escape is in upper case and a module is named only where it differs from that of the parent.
/// </para>
/// <para>
/// The key values of a list whose name the payload redaction lists are replaced by <see cref="SecretMasker.MASK"/>, so a policy, a gate, an approval hook and the audit never hear them, and a rule on the path can match the list but not its value.
/// </para>
/// </remarks>
internal static partial class RestConfIntentText
{
	private const int MAX_OPERATION_LENGTH = 256;

	private const string NOT_AN_OPERATION = "An operation is named by its module and its name, such as module:operation.";

	private const string NOT_A_TARGET = "The target of an edit starts with a slash and names a data node below the resource of the request.";

	/// <summary>Writes the intent of a method on a data resource or a datastore.</summary>
	/// <param name="method">The method: GET, PUT, PATCH, POST or DELETE.</param>
	/// <param name="datastore">The identity of the datastore, or <see langword="null"/> for the data resource.</param>
	/// <param name="path">The encoded path; empty for the datastore itself.</param>
	/// <param name="lists">The lists whose key values are masked, or <see langword="null"/> for none.</param>
	/// <returns>The line.</returns>
	/// <exception cref="ArgumentException">A part is not allowed or the line is longer than 2,048 characters; the message never repeats a value.</exception>
	internal static string ForData(HttpMethod method, string? datastore, string path, RestConfSecretLists? lists = null)
	{
		ArgumentNullException.ThrowIfNull(method);
		RestConfResourcePath.Require(path, nameof(path));

		string verb = method == HttpMethod.Get ? "get"
			: method == HttpMethod.Put ? "put"
			: method == HttpMethod.Patch ? "patch"
			: method == HttpMethod.Post ? "post"
			: method == HttpMethod.Delete ? "delete"
			: throw new ArgumentException("RESTCONF has no intent for the method.", nameof(method));

		string target = RestConfResourcePath.Under(string.Empty, datastore, Canonical(path));

		// The mask is no part of an encoded path, so it goes on last.
		return Line(verb, lists is null ? target : lists.Mask(target));
	}

	/// <summary>Writes the intent of the invocation of an operation.</summary>
	/// <param name="operation">The operation, <c>module:name</c>.</param>
	/// <returns>The line.</returns>
	/// <exception cref="ArgumentException">The text does not name an operation; the message never repeats it.</exception>
	internal static string ForOperation(string operation) =>
		IsOperation(operation) ? Line("post", $"/operations/{operation}") : throw new ArgumentException(NOT_AN_OPERATION, nameof(operation));

	/// <summary>Writes the intent of one edit of a YANG Patch, with the verb of the method that has the same effect.</summary>
	/// <param name="operation">The operation of the edit.</param>
	/// <param name="datastore">The identity of the datastore, or <see langword="null"/> for the data resource.</param>
	/// <param name="path">The encoded path of the request; empty for the datastore itself.</param>
	/// <param name="target">The target of the edit: <c>/</c> for the resource of the request, otherwise the path below it.</param>
	/// <param name="lists">The lists whose key values are masked, or <see langword="null"/> for none.</param>
	/// <returns>The line.</returns>
	/// <exception cref="ArgumentException">A part is not allowed or the line is longer than 2,048 characters; the message never repeats a value.</exception>
	internal static string ForEdit(RestConfEditOperation operation, string? datastore, string path, string target, RestConfSecretLists? lists = null)
	{
		HttpMethod method = operation switch
		{
			RestConfEditOperation.Create or RestConfEditOperation.Insert => HttpMethod.Post,
			RestConfEditOperation.Merge => HttpMethod.Patch,
			// A move changes the order, which outside a patch is a PUT with an insert parameter.
			RestConfEditOperation.Replace or RestConfEditOperation.Move => HttpMethod.Put,
			RestConfEditOperation.Delete or RestConfEditOperation.Remove => HttpMethod.Delete,
			_ => throw new ArgumentException("The operation of an edit is not a defined value.", nameof(operation)),
		};

		RestConfResourcePath.Require(path, nameof(path));
		ArgumentNullException.ThrowIfNull(target);
		if (!target.StartsWith('/'))
		{
			throw new ArgumentException(NOT_A_TARGET, nameof(target));
		}

		string below = target[1..];
		string resource = below.Length == 0 ? path : path.Length == 0 ? below : $"{path}/{below}";

		// The datastore itself is not a target of an edit (RFC 8072 section 2.4).
		return resource.Length > 0 ? ForData(method, datastore, resource, lists) : throw new ArgumentException(NOT_A_TARGET, nameof(target));
	}

	/// <summary>Says whether a text names an operation: a module name, a colon and a name.</summary>
	/// <param name="value">The text.</param>
	/// <returns><see langword="true"/> when it does.</returns>
	internal static bool IsOperation([NotNullWhen(true)] string? value) => value is { Length: <= MAX_OPERATION_LENGTH } && Operation().IsMatch(value);

	private static string Line(string verb, string target) => DeviceIntentText.Create(RestConfOptions.PROTOCOL_KEY, verb, target);

	// The path was checked: a node name holds no escape and every percent sign starts one.
	private static string Canonical(string path)
	{
		if (path.Length == 0)
		{
			return path;
		}

		StringBuilder canonical = new(path.Length);
		string? module = null;
		foreach (string segment in path.Split('/'))
		{
			if (canonical.Length > 0)
			{
				_ = canonical.Append('/');
			}

			int equals = segment.IndexOf('=', StringComparison.Ordinal);
			ReadOnlySpan<char> name = equals < 0 ? segment : segment.AsSpan(0, equals);
			int colon = name.IndexOf(':');
			if (colon >= 0)
			{
				if (module is not null && name[..colon].SequenceEqual(module))
				{
					name = name[(colon + 1)..];
				}
				else
				{
					module = name[..colon].ToString();
				}
			}

			_ = canonical.Append(name);
			if (equals >= 0)
			{
				AppendKeys(canonical, segment.AsSpan(equals));
			}
		}

		return canonical.ToString();
	}

	private static void AppendKeys(StringBuilder canonical, ReadOnlySpan<char> keys)
	{
		for (int index = 0; index < keys.Length; index++)
		{
			if (keys[index] != '%')
			{
				_ = canonical.Append(keys[index]);
				continue;
			}

			byte value = byte.Parse(keys.Slice(index + 1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
			index += 2;

			// The unreserved set of RFC 3986 section 2.3.
			_ = char.IsAsciiLetterOrDigit((char)value) || (char)value is '-' or '.' or '_' or '~'
				? canonical.Append((char)value)
				: canonical.Append('%').Append(value.ToString("X2", CultureInfo.InvariantCulture));
		}
	}

	[GeneratedRegex(@"^[A-Za-z_][A-Za-z0-9_.\-]*:[A-Za-z_][A-Za-z0-9_.\-]*\z", RegexOptions.CultureInvariant)]
	private static partial Regex Operation();
}
