// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>A capability URI split at its parameters, and the URIs that the package knows.</summary>
/// <remarks>Specification: RFC 6241 sections 8.1 to 8.9 and 10.3. URIs are compared by their exact characters.</remarks>
/// <param name="Name">The URI without its parameters.</param>
/// <param name="Parameters">The text after <c>?</c>, or <see langword="null"/>.</param>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
internal readonly record struct NetConfCapabilityUri(string Name, string? Parameters)
{
	/// <summary>Base 1.0 (section 8.1).</summary>
	internal const string BASE_10 = "urn:ietf:params:netconf:base:1.0";

	/// <summary>Base 1.1 (section 8.1).</summary>
	internal const string BASE_11 = "urn:ietf:params:netconf:base:1.1";

	/// <summary>What the URI of a base version starts with.</summary>
	internal const string BASE_PREFIX = "urn:ietf:params:netconf:base:";

	private const string CAPABILITY = "urn:ietf:params:netconf:capability:";

	/// <summary>Writable running (section 8.2).</summary>
	internal const string WRITABLE_RUNNING = CAPABILITY + "writable-running:1.0";

	/// <summary>Candidate configuration (section 8.3).</summary>
	internal const string CANDIDATE = CAPABILITY + "candidate:1.0";

	/// <summary>Confirmed commit (section 8.4).</summary>
	internal const string CONFIRMED_COMMIT_11 = CAPABILITY + "confirmed-commit:1.1";

	/// <summary>Rollback on error (section 8.5).</summary>
	internal const string ROLLBACK_ON_ERROR = CAPABILITY + "rollback-on-error:1.0";

	/// <summary>Validate (section 8.6).</summary>
	internal const string VALIDATE_11 = CAPABILITY + "validate:1.1";

	/// <summary>Distinct startup (section 8.7).</summary>
	internal const string STARTUP = CAPABILITY + "startup:1.0";

	/// <summary>URL (section 8.8).</summary>
	internal const string URL = CAPABILITY + "url:1.0";

	/// <summary>XPath filtering (section 8.9).</summary>
	internal const string XPATH = CAPABILITY + "xpath:1.0";

	/// <summary>Splits a URI.</summary>
	/// <param name="uri">The URI.</param>
	/// <returns>The parts.</returns>
	internal static NetConfCapabilityUri Parse(string uri)
	{
		int query = uri.IndexOf('?', StringComparison.Ordinal);
		return query < 0 ? new(uri, Parameters: null) : new(uri[..query], uri[(query + 1)..]);
	}

	/// <summary>Gets the value of a parameter.</summary>
	/// <param name="name">The name of the parameter.</param>
	/// <returns>The value of its first occurrence, or <see langword="null"/>.</returns>
	internal string? Parameter(string name)
	{
		foreach (string pair in Parameters?.Split('&') ?? [])
		{
			if (pair.Length > name.Length && pair[name.Length] == '=' && pair.StartsWith(name, StringComparison.Ordinal))
			{
				return pair[(name.Length + 1)..];
			}
		}

		return null;
	}
}
