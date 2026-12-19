// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Operations;

/// <summary>
/// The options of the redaction of typed payloads of one credential domain, bound from the <c>PayloadRedaction</c> subsection of its configuration section.
/// </summary>
[Experimental("GBNP0003", Message = "Payload redaction is experimental: it has no protocol package yet and may change in a minor release.")]
public sealed class PayloadRedactionOptions
{
	internal const string SECTION_NAME = "PayloadRedaction";

	/// <summary>
	/// Gets the names of the XML elements and attributes and of the JSON properties whose values are masked.
	/// </summary>
	/// <remarks>
	/// <para>A name is compared with the local name, without a namespace or module prefix, ignoring letter case, hyphens and underscores, so <c>private-key</c> also covers <c>privateKey</c>.</para>
	/// <para>Names from configuration are added to the defaults. Code can clear the list to replace it.</para>
	/// <para>At most 256 names of at most 64 characters each, none blank or with a control character.</para>
	/// </remarks>
	public IList<string> RedactedNames { get; } = new List<string>
	{
		"password", "secret", "passphrase", "private-key", "community", "token", "auth-key", "priv-key", "psk", "key",
		"md5", "sha", "md5-key", "sha-key", "hmac-key", "key-string", "key-value", "authentication-key", "auth-password", "priv-password",
		"encrypted-password", "hashed-password", "pre-shared-key", "shared-secret", "client-secret", "api-key", "access-token",
	};
}
