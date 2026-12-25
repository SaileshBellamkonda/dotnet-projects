// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// The built-in redaction rules of <see cref="ConfigRedactor"/>.
/// </summary>
/// <remarks>
/// <para>
/// Every rule is evaluated against one line at a time, so input length is bounded by the line length (long lines are
/// masked rather than scanned). Patterns are written without nested unbounded quantifiers: the repeated groups are
/// bounded (<c>{0,2}</c> or <c>{0,3}</c>) or consist of mutually exclusive alternatives, and unanchored keyword patterns start at a
/// word boundary. Each has a match timeout, and the redactor fails closed (masks the whole line) when one is exceeded.
/// </para>
/// <para>
/// A rule has an identifier, a one-line description of the secret it masks and where that secret sits (<see cref="RedactionRule.Coverage"/>,
/// free text that the code never parses), a list of gate words, and a regular expression with a group named <c>secret</c>. A rule runs only on
/// a line that contains one of its gate words, and the redactor replaces the text of its <c>secret</c> group by <see cref="MASK"/>.
/// Over-masking is deliberate: a word that merely looks like a secret is masked, because a leaked secret costs more than an unreadable line.
/// A rule for which no vendor document was found says so in its coverage and is pinned by the repository tests alone.
/// </para>
/// <para>
/// A rule is generic (<see cref="RedactionRule.IsGeneric"/>) unless it belongs to one platform family. Every rule is always applied: no verb and no option takes one out.
/// </para>
/// </remarks>
internal static partial class BuiltInRedactionRules
{
	/// <summary>The mask that replaces a secret value.</summary>
	internal const string MASK = "<redacted>";

	private const int TIMEOUT_MILLISECONDS = 500;

	private const RegexOptions OPTIONS = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

	// The secret value: a quoted string, or a run of non-space characters that does not swallow a trailing ';' (Junos).
	private const string VALUE = @"(?<secret>""[^""\r\n]*""|'[^'\r\n]*'|\S+?)(?=;?(?:\s|$))";

	// The encoding markers that can precede a value: 'password 7 X', 'secret sha512 X', 'password level 5 0 X', 'password cipher X'.
	private const string TYPE_WORDS = @"level\s+\d{1,2}|\d{1,2}|cipher|irreversible-cipher|simple|plain-text|plaintext|plain|enc|encrypted|sha512|sha256|md5|scrypt|pbkdf2|clear|hash|hex|hexadecimal|ascii|ascii-text";

	// Up to two optional encoding markers before a value.
	private const string TYPE = @"(?:(?:" + TYPE_WORDS + @")\s+){0,2}";

	// Up to three markers, for keywords that follow a digest key id and algorithm: 'authentication-key 1 md5 encrypted X' (IOS XR NTP).
	private const string TYPE_DIGEST = @"(?:(?:" + TYPE_WORDS + @")\s+){0,3}";

	// Markers of a password, which also include the IS-IS authentication type of IOS XR: 'hello-password hmac-md5 encrypted X', 'lsp-password text clear X'.
	private const string TYPE_PASSWORD = @"(?:(?:" + TYPE_WORDS + @"|hmac-md5|text)\s+){0,2}";

	// Words that follow 'password' as a keyword, not as a value ('password encryption aes', 'authentication-order [ password radius ]', IOS XR 'hello-password keychain KC').
	private const string NOT_A_KEYWORD = @"(?!(?:encryption|radius|tacacs\+?|tacplus|ldap|local|none|policy|strength-check|min-length|complexity|history|keychain|key-chain)(?:[\s;\]]|$))(?![{\[\];])";

	/// <summary>Gets substrings whose presence in an over-long line makes the redactor mask it whole: secret-like words, and the markers of crypt-style password hashes.</summary>
	internal static IReadOnlyList<string> SecretWords { get; } =
	[
		"password", "passwd", "passphrase", "pass-phrase", "secret", "community", "key", "token", "psk", "phash", "cipher", "credential", "SECRET-DATA", "$9$", "://", "%^%#", "%$%$", "%#%#", "%@%@",
		"$1$", "$5$", "$6$", "$8$", "$2y$", "$y$",
	];

	/// <summary>Gets the rules in application order (specific before generic).</summary>
	internal static IReadOnlyList<RedactionRule> All { get; } =
	[
		new("junos.secret-data-marker", "Quoted secret values that Junos marks with a trailing comment saying the data is secret.", ["SECRET-DATA"], JunosSecretData(), IsGeneric: false),
		new("url.credentials", "The password inside a URL with embedded credentials. Pinned by repository tests; no vendor document was found.", ["://"], UrlCredentials()),
		new("vrp.cipher-marker", "VRP cipher text enclosed in the delimiter pairs of its releases (percent-caret-hash and others). Pinned by repository tests; no vendor document was found.", ["%^%#", "%$%$", "%#%#", "%@%@"], VrpCipherMarker(), IsGeneric: false),
		new("fortios.enc", "FortiOS values stored in encrypted form after the ENC keyword. Pinned by repository tests; no vendor document was found.", ["enc"], FortiOsEnc(), IsGeneric: false),
		new("fortios.field", "FortiOS secret fields written in clear text, such as passwords, pre-shared secrets, keys and tokens. Pinned by repository tests; no vendor document was found.", ["set "], FortiOsField(), IsGeneric: false),
		new("panos.xml-element", "PAN-OS XML elements that hold password hashes, community strings and keys.", ["</"], PanOsXmlElement(), IsGeneric: false),
		new("snmp.community", "SNMP community strings configured at the top level, in the global community commands of the supported platforms.", ["community"], SnmpCommunity()),
		new("junos.snmp-community-block", "Junos SNMP community names, which act as secrets.", ["community"], JunosSnmpCommunity(), IsGeneric: false),
		new("junos.snmp-trap-group", "Junos trap group names, which act as community strings, in block and set form.", ["trap-group"], JunosSnmpTrapGroup(), IsGeneric: false),
		new("snmp.host", "Trap community strings given on an SNMP host line after the host and the version.", ["snmp-server host"], SnmpHost()),
		new("snmp.community-map", "Community name of an SNMP MIB community map, as the Cisco IOS, NX-OS and IOS XR command references print it (snmp mib community-map, snmp-server mib community-map, snmp-server community-map).", ["community-map"], SnmpCommunityMap()),
		new("snmp.user-auth", "SNMPv3 authentication keys in a user definition, in clear, encrypted and hexadecimal notation.", ["snmp-server user"], SnmpUserAuth()),
		new("snmp.user-priv", "SNMPv3 privacy keys in a user definition, in every notation the platforms accept, with or without a named cipher.", ["snmp-server user"], SnmpUserPriv()),
		new("vrp.mode-cipher", "VRP cipher keys given with an authentication or privacy mode. Pinned by repository tests; no vendor document was found.", ["-mode"], VrpModeCipher(), IsGeneric: false),
		new("vrp.mode-plain", "VRP authentication and privacy keys written after the mode, plain or with no type. Pinned by repository tests; no vendor document was checked.", ["-mode"], VrpModePlain(), IsGeneric: false),
		new("vrp.trap-securityname", "The SNMP v1 or v2c community of a VRP trap host line. Pinned by repository tests; no vendor document was checked.", ["securityname"], VrpTrapSecurityName(), IsGeneric: false),
		new("vrp.ipsec-sa-key", "Manually configured IPsec SA keys of VRP. Pinned by repository tests; no vendor document was checked.", ["-key", "-hex"], VrpIpsecSaKey(), IsGeneric: false),
		new("aaa.server-key", "Shared secrets for TACACS+ and RADIUS servers, in the global form and in the per-host form.", ["key"], AaaServerKey()),
		new("vyos.api-key", "VyOS HTTPS API keys in the set command form. Pinned by repository tests; no vendor document was found.", ["keys"], VyosApiKey(), IsGeneric: false),
		new("crypto.isakmp-key", "IKE phase 1 pre-shared keys, in the global command and in the keyring form.", ["key"], IsakmpKey()),
		new("crypto.ikev2-psk", "The key of an IKEv2 or legacy keyring peer and of an IKEv2 profile pre-share line, as the Cisco IOS Security Command Reference, FlexVPN and IKEv2 guide and IOS XR System Security guide print it.", ["pre-share"], Ikev2PreSharedKey()),
		new("panos.ike-psk", "The pre-shared key of a PAN-OS IKE gateway set line, as the Palo Alto Networks Knowledge Base article on IPSec VPN from CLI prints it and the PAN-OS 10.2 CLI Quick Start describes the set format.", ["pre-shared-key"], PanOsIkePsk(), IsGeneric: false),
		new("crypto.session-key", "Keys on the set session-key lines of a manually keyed IPsec crypto map entry, as the Cisco IOS security command reference prints them.", ["session-key"], SessionKey()),
		new("crypto.ipsec-spi-key", "Manually configured IPsec keys of routing protocols, given with a security parameter index. Pinned by repository tests; no vendor document was found.", ["spi"], IpsecSpiKey()),
		new("routing.digest-key", "Message digest keys of routing and time protocols.", ["-key", "md5"], DigestKey()),
		new("nhrp.authentication", "NHRP authentication strings.", ["nhrp"], NhrpAuthentication()),
		new("hsrp.authentication", "HSRP authentication strings, and the plain authentication string of a VRRP group.", ["standby", "vrrp"], StandbyAuthentication()),
		new("eigrp.authentication", "EIGRP named mode HMAC-SHA-256 passwords and ASA EIGRP authentication keys. Pinned by repository tests; no vendor document was checked.", ["hmac-sha-256", "eigrp"], EigrpAuthentication()),
		new("cts.sap-pmk", "The pairwise master key of a TrustSec SAP line. Pinned by repository tests; no vendor document was checked.", ["pmk"], SapPmk()),
		new("routing.pim-hello", "PIM hello authentication keys. Pinned by repository tests; no vendor document was checked.", ["hello-authentication"], PimHello()),
		new("vrrp.authentication-text", "VRRP and GLBP clear-text authentication strings.", ["authentication"], AuthenticationText()),
		new("failover.key", "ASA failover shared keys.", ["failover"], FailoverKey()),
		new("crypto.import-export-passphrase", "Passphrases of key import and export commands, written as the last word of the line.", ["crypto"], CryptoImportExport()),
		new("crypto.macsec-cak", "The connectivity association key written after its key name on a MACsec key line. Pinned by repository tests; no vendor document was checked.", ["key"], MacsecCak()),
		new("clear-text.rest-of-line", "Clear-text secrets marked with type 0, which may contain spaces; the rest of the line is masked.", ["0"], ClearTextRestOfLine()),
		new("key.typed", "Typed keys written as the word key followed by a type and a value.", ["key"], KeyTyped()),
		new("keyword.value", "Values that follow keywords naming a key, a token or a shared secret.", ["key", "token", "psk", "phash", "encrypted-password", "auth-pwd", "priv-pwd", "authpwd", "privpwd", "shared-secret", "client-secret", "community-string", "community-name"], KeywordValue()),
		new("routing.peer-password", "Passwords written after a peer address or an LDP option, as MSDP and LDP lines have them. Pinned by repository tests; no vendor document was checked.", ["password"], PeerPassword()),
		new("keyword.password", "Values that follow the keyword password, typed or not, including routing protocol passwords.", ["password", "passwd", "passphrase", "pass-phrase"], PasswordValue()),
		new("keyword.secret", "Values that follow the keyword secret, in every hash type.", ["secret"], SecretValue()),
		new("assignment.form", "Secret-like names in assignment, colon and JSON forms. Pinned by repository tests; no vendor document was found.", ["password", "passwd", "passphrase", "secret", "token", "key"], AssignmentForm()),
		new("hash.literal", "Crypt-style password hashes anywhere in a line.", ["$"], HashLiteral()),
	];

	/// <summary>Gets the FortiOS SNMP community <c>set name</c> rule, applied only inside <c>config system snmp community</c>.</summary>
	internal static RedactionRule FortiOsSnmpCommunityName { get; } =
		new("fortios.snmp-community-name", "FortiOS SNMP community names, masked only inside that block because the name field is otherwise ordinary.", ["name"], FortiOsSnmpName(), IsGeneric: false);

	/// <summary>Gets the VyOS brace-format <c>community &lt;value&gt;</c> rule, applied only to a line directly inside a <c>trap-target &lt;address&gt; {</c> block.</summary>
	/// <remarks>
	/// <para>
	/// A real VyOS 2026.03 masks <c>password</c>, <c>key</c> and <c>encrypted-password</c> in <c>show configuration</c> but prints the trap community in clear:
	/// <c>snmp { trap-target 192.0.2.5 { community SECRETTRAP } }</c>. The line holds no <c>snmp</c> and no brace, so <c>snmp.community</c> and <c>junos.snmp-community-block</c> do not match it.
	/// </para>
	/// <para>
	/// The line is only a secret in that block: a bare <c>community</c> leaf is also a BGP community in a route map (<c>set { community "add 65000:100" }</c>), which must stay readable so that a
	/// change to it still shows in a diff. The redactor therefore applies this rule only inside a <c>trap-target</c> block, like <see cref="FortiOsSnmpCommunityName"/>.
	/// </para>
	/// </remarks>
	internal static RedactionRule VyosTrapTargetCommunity { get; } =
		new("vyos.trap-target-community", "VyOS trap-target communities, masked only inside a trap-target block because route maps also use the word community.", ["community"], VyosTrapTargetCommunityValue(), IsGeneric: false);

	/// <summary>Gets the <c>authentication &lt;value&gt;</c> rule of NX-OS and IOS XR, applied only inside an <c>hsrp &lt;group&gt;</c> block, because the line names no protocol.</summary>
	internal static RedactionRule HsrpGroupAuthentication { get; } =
		new("hsrp.group-authentication", "The plain authentication string of an HSRP group, masked only inside its block because the line names no protocol.", ["authentication"], HsrpGroupAuthenticationValue());

	/// <summary>Gets the Junos rule of a <c>community</c> or <c>trap-group</c> without a block of its own, applied only inside an <c>snmp {</c> block.</summary>
	/// <remarks>Outside that block <c>community NAME;</c> names a BGP community in a routing policy, which has to stay readable.</remarks>
	internal static RedactionRule JunosSnmpBareName { get; } =
		new("junos.snmp-bare-name", "Junos SNMP community and trap group names without options, masked only inside an snmp block because routing policies also use the word community.", ["community", "trap-group"], JunosSnmpBareNameValue(), IsGeneric: false);

	/// <summary>Gets the indented <c>key &lt;value&gt;</c> rule (radius/tacacs/aaa-server sub-mode), skipped for key-chain key identifiers.</summary>
	internal static RedactionRule IndentedKey { get; } =
		new("key.indented", "Keys written on their own indented line in a RADIUS or TACACS+ server block; key chain identifiers are not masked.", ["key"], IndentedKeyValue());

	[GeneratedRegex(@"(?<![^\s])(?<secret>""[^""\r\n]*""|[^\s;""]+)(?=\s*;\s*##\s*SECRET-DATA)", OPTIONS, TIMEOUT_MILLISECONDS)]
	private static partial Regex JunosSecretData();

	[GeneratedRegex(@"\b[a-z][a-z0-9+.-]*://[^\s/@:""']+:(?<secret>[^\s@/""']+)@", OPTIONS, TIMEOUT_MILLISECONDS)]
	private static partial Regex UrlCredentials();

	[GeneratedRegex(@"(?<secret>%\^%#\S*?%\^%#|%\$%\$\S*?%\$%\$|%#%#\S*?%#%#|%@%@\S*?%@%@)", OPTIONS, TIMEOUT_MILLISECONDS)]
	private static partial Regex VrpCipherMarker();

	[GeneratedRegex(@"^\s*set\s+\S+\s+enc\s+(?<secret>\S+)", OPTIONS, TIMEOUT_MILLISECONDS)]
	private static partial Regex FortiOsEnc();

	[GeneratedRegex(@"^\s*set\s+(?:[a-z0-9]+-)*(?:passwd|password|pwd|psksecret|secret|key|token|passphrase)(?:-l[12])?\s+(?!(?:inbound|outbound)(?:\s|$))" + TYPE + VALUE, OPTIONS, TIMEOUT_MILLISECONDS)]
	private static partial Regex FortiOsField();

	[GeneratedRegex(@"<(?<tag>phash|password|passwd|passphrase|secret|key|private-key|pre-shared-key|shared-secret|token|api-key|auth-password|priv-password|snmp-community-string|community-string|authpwd|privpwd|hash|encrypted-password|bind-password|authentication-key|md5-key)>(?<secret>[^<\r\n]+)</\k<tag>>", OPTIONS, TIMEOUT_MILLISECONDS)]
	private static partial Regex PanOsXmlElement();

	[GeneratedRegex(@"\bsnmp\b[^\r\n]*?\bcommunity\s+(?:(?:read|write)\s+)?(?:(?:clear|encrypted)\s+(?!(?:ro|rw|view|sdrowner|systemowner)(?!\S))(?=\S))?(?:(?:cipher|irreversible-cipher|simple|plain-text|\d)\s+)?(?![{\[\];])" + VALUE, OPTIONS, TIMEOUT_MILLISECONDS)]
	private static partial Regex SnmpCommunity();

	[GeneratedRegex(@"^\s*(?:(?:inactive|protect):\s+){0,2}community\s+(?<secret>""[^""\r\n]*""|[^\s{;""']+)\s*\{\s*$", OPTIONS, TIMEOUT_MILLISECONDS)]
	private static partial Regex JunosSnmpCommunity();

	[GeneratedRegex(@"^\s*(?:(?:(?:inactive|protect):\s+){0,2}trap-group\s+(?<secret>""[^""\r\n]*""|[^\s{;""']+)\s*\{\s*$|set\s+snmp\s+trap-group\s+(?<secret>""[^""\r\n]*""|[^\s{;""']+))", OPTIONS, TIMEOUT_MILLISECONDS)]
	private static partial Regex JunosSnmpTrapGroup();

	[GeneratedRegex(@"^\s*snmp-server\s+host\s+\S+(?:\s+(?:vrf\s+\S+|informs?|traps?|version\s+(?:1|2c|3(?:\s+(?:auth|noauth|priv))?)|udp-port\s+\d+|(?:clear|encrypted)(?:\s+7(?!\S))?))*\s+(?!community\b|version\b|udp-port\b|vrf\b|use-vrf\b|source-interface\b|\d{1,3}(?:\.\d{1,3}){3}(?:\s|$))" + VALUE, OPTIONS, TIMEOUT_MILLISECONDS)]
	private static partial Regex SnmpHost();

	[GeneratedRegex(@"^[ \t]*(?:snmp-server[ \t]+(?:mib[ \t]+)?|snmp[ \t]+mib[ \t]+)community-map(?>[ \t]+)(?:(?:clear|encrypted|[07])(?>[ \t]+)(?!(?:context|engineid|security-name|target-list)(?!\S)))?(?<secret>\S+)", OPTIONS, TIMEOUT_MILLISECONDS)]
	private static partial Regex SnmpCommunityMap();

	[GeneratedRegex(@"^\s*snmp-server\s+user\b[^\r\n]*?\bauth(?:entication)?\s+(?:md5|sha\d*)\s+(?:(?:0|7|encrypted|enc|clear)\s+)?" + VALUE, OPTIONS, TIMEOUT_MILLISECONDS)]
	private static partial Regex SnmpUserAuth();

	[GeneratedRegex(@"^\s*snmp-server\s+user\b[^\r\n]*?\bpriv(?:acy)?\s+(?:(?:des(?:56)?|3des|aes(?:-\d{3}|\s+\d{3}|\d{3})?)\s+)?(?:(?:0|7|encrypted|enc|clear)\s+)?" + VALUE, OPTIONS, TIMEOUT_MILLISECONDS)]
	private static partial Regex SnmpUserPriv();

	[GeneratedRegex(@"\b(?:authentication-mode|privacy-mode)\s+\S+\s+(?:\d+\s+)?(?:cipher|irreversible-cipher|simple|plain-text)\s+" + VALUE, OPTIONS, TIMEOUT_MILLISECONDS)]
	private static partial Regex VrpModeCipher();

	[GeneratedRegex(@"\b(?:authentication-mode|privacy-mode)\s+(?:simple|md5|hmac-md5|(?:hmac-)?sha[\w-]*|aes[\w-]*|des56|3des)\s+(?:(?:key-id\s+)?\d{1,5}\s+)?(?:(?:cipher|plain|plain-text)\s+)?(?!(?:cipher|plain|plain-text)(?!\S))" + VALUE, OPTIONS, TIMEOUT_MILLISECONDS)]
	private static partial Regex VrpModePlain();

	[GeneratedRegex(@"\bsecurityname\s+(?:cipher\s+)?(?<secret>\S+)(?=\s+v(?:1|2c)(?!\S))", OPTIONS, TIMEOUT_MILLISECONDS)]
	private static partial Regex VrpTrapSecurityName();

	[GeneratedRegex(@"\bsa\s+(?:string-key|authentication-hex|encryption-hex)\s+(?:inbound|outbound)\s+(?:ah|esp)\s+(?:(?:cipher|simple|plain)\s+)?(?!(?:cipher|simple|plain)(?!\S))" + VALUE, OPTIONS, TIMEOUT_MILLISECONDS)]
	private static partial Regex VrpIpsecSaKey();

	[GeneratedRegex(@"\b(?:tacacs|radius|server-private)\b[^\r\n]*?\skey\s+(?:(?:\d{1,2}|hex|hexadecimal|ascii-text|encrypted)\s+)?" + VALUE, OPTIONS, TIMEOUT_MILLISECONDS)]
	private static partial Regex AaaServerKey();

	[GeneratedRegex(@"\bapi\s+keys\s+id\s+\S+\s+key\s+" + VALUE, OPTIONS, TIMEOUT_MILLISECONDS)]
	private static partial Regex VyosApiKey();

	[GeneratedRegex(@"\b(?:isakmp\s+key|pre-shared-key\s+(?:address|hostname)\s+\S+(?:\s+(?!key\b)\S+)?\s+key)\s+(?:\d\s+)?" + VALUE, OPTIONS, TIMEOUT_MILLISECONDS)]
	private static partial Regex IsakmpKey();

	[GeneratedRegex(@"^(?>[ \t]*)(?:pre-shared-key(?>[ \t]+)(?:(?:address(?>[ \t]+)(?>\S+)(?:(?>[ \t]+)(?!key(?!\S))(?>\S+))?|(?:hostname|ipv6)(?>[ \t]+)(?>\S+))(?>[ \t]+)key(?>[ \t]+)(?>(?:[067](?>[ \t]+)(?=\S))?)|(?!(?:address|hostname|ipv6)(?!\S))(?>(?:(?:local|remote)(?>[ \t]+))?)(?>(?:(?:[067]|hex|clear|password6?)(?>[ \t]+)(?=\S))?)(?!(?:local|remote|key|hex|clear|password6?)(?>[ \t]*)(?![^\r\n]))(?!\{(?!\S)))|authentication(?>[ \t]+)(?:local|remote)(?>[ \t]+)pre-share(?>[ \t]+)key(?>[ \t]+)(?>(?:[067](?>[ \t]+)(?=\S))?))(?<secret>\S(?:[^\r\n]*\S)?)", OPTIONS, TIMEOUT_MILLISECONDS)]
	private static partial Regex Ikev2PreSharedKey();

	[GeneratedRegex(@"(?m)^[ \t]*(?:\S*[#>][ \t]*)?set(?>[ \t]+)(?:(?>\S+)(?>[ \t]+))*?authentication(?>[ \t]+)pre-shared-key(?>[ \t]+)key(?>[ \t]+)(?:""(?=[^""\r\n]+""[ \t]*\r?$))?(?<secret>(?<="")[^""\r\n]+(?="")|\S(?:[^\r\n]*\S)?)", OPTIONS, TIMEOUT_MILLISECONDS)]
	private static partial Regex PanOsIkePsk();

	[GeneratedRegex(@"(?<![\w-])set[ \t]+session-key[ \t]+(?:inbound|outbound)[ \t]+(?:ah[ \t]+[0-9]{1,10}[ \t]+(?:key[ \t]+)?(?!key(?!\S))(?<secret>\S{1,512})|esp[ \t]+[0-9]{1,10}[ \t]+(?:cipher[ \t]+(?<secret>\S{1,512})(?:[ \t]+authenticat(?:or|ion)[ \t]+(?<secret>\S{1,512}))?|authenticat(?:or|ion)[ \t]+(?<secret>\S{1,512})))", OPTIONS, TIMEOUT_MILLISECONDS)]
	private static partial Regex SessionKey();

	[GeneratedRegex(@"\bipsec\s+spi\s+\d+\s+(?:(?:md5|sha1)|esp\s+(?:null|(?:des|3des|aes-cbc\s+\d{3})\s+(?:\d\s+)?(?<secret>\S+))\s+(?:md5|sha1))\s+(?:\d\s+)?(?<secret>\S+)", OPTIONS, TIMEOUT_MILLISECONDS)]
	private static partial Regex IpsecSpiKey();

	[GeneratedRegex(@"\b(?:(?:message-digest-key|authentication-key|md5-key)\s+\d+\s+(?:md5|sha1|sha256|sha512|hmac-sha\d?-\d+|cmac-aes-128)\s+(?:(?:\d|encrypted|clear|enc)\s+){0,2}|(?:authentication-key\s+\d+\s+type\s+\S+\s+value|md5\s+\d{1,3}\s+key)\s+(?![""'](?:\$|" + MASK + @")))" + VALUE, OPTIONS, TIMEOUT_MILLISECONDS)]
	private static partial Regex DigestKey();

	[GeneratedRegex(@"\b(?:ip|ipv6)\s+nhrp\s+authentication\s+" + VALUE, OPTIONS, TIMEOUT_MILLISECONDS)]
	private static partial Regex NhrpAuthentication();

	// VRRP only with the group number in front, as IOS writes it: in "vrrp group NAME authentication password X" of VyOS the next word is a keyword.
	[GeneratedRegex(@"\b(?:standby\b[^\r\n]*?\s|vrrp\s+\d{1,3}\s+)authentication\s+(?:text\s+)?(?!md5\b|key-chain\b|key-string\b)" + VALUE, OPTIONS, TIMEOUT_MILLISECONDS)]
	private static partial Regex StandbyAuthentication();

	[GeneratedRegex(@"\bauthentication\s+(?:mode\s+hmac-sha-256\s+(?>(?:[067]\s+(?=\S))?)(?<secret>\S(?:[^\r\n]*\S)?)|key\s+eigrp\s+\d{1,5}\s+(?>(?:[08]\s+(?=\S))?)(?<secret>\S+))", OPTIONS, TIMEOUT_MILLISECONDS)]
	private static partial Regex EigrpAuthentication();

	[GeneratedRegex(@"\bsap\s+pmk\s+(?>(?:[067]\s+(?=\S))?)" + VALUE, OPTIONS, TIMEOUT_MILLISECONDS)]
	private static partial Regex SapPmk();

	[GeneratedRegex(@"\bhello-authentication\s+ah-md5\s+(?>(?:\d\s+(?=\S))?)" + VALUE, OPTIONS, TIMEOUT_MILLISECONDS)]
	private static partial Regex PimHello();

	[GeneratedRegex(@"^\s*key\s+[0-9a-f]{1,64}\s+(?:0|7|8a)\s+(?<secret>\S+)\s*$", OPTIONS, TIMEOUT_MILLISECONDS)]
	private static partial Regex MacsecCak();

	[GeneratedRegex(@"\bauthentication\s+text\s+" + VALUE, OPTIONS, TIMEOUT_MILLISECONDS)]
	private static partial Regex AuthenticationText();

	[GeneratedRegex(@"\bfailover\s+(?:ipsec\s+)?key\s+(?:hex\s+|\d\s+)?" + VALUE, OPTIONS, TIMEOUT_MILLISECONDS)]
	private static partial Regex FailoverKey();

	[GeneratedRegex(@"^\s*crypto\s+(?:key|pki)\s+(?:import|export)\b[^\r\n]*\s(?<secret>\S+)\s*$", OPTIONS, TIMEOUT_MILLISECONDS)]
	private static partial Regex CryptoImportExport();

	[GeneratedRegex(@"(?<![\w-])(?:password|passwd|passphrase|secret|set-key|psk|key|pre-shared-key|key-string|server-key|authentication-key)\s+(?:(?:hex|ascii|ascii-text|hexadecimal|encrypted|local|remote)\s+)?0\s+(?<secret>\S.*?)\s*$", OPTIONS, TIMEOUT_MILLISECONDS)]
	private static partial Regex ClearTextRestOfLine();

	[GeneratedRegex(@"(?<![\w-])key\s+(?:\d{1,2}|hex|hexadecimal|ascii-text|encrypted|enc)\s+(?!key-string(?!\S))" + VALUE, OPTIONS, TIMEOUT_MILLISECONDS)]
	private static partial Regex KeyTyped();

	[GeneratedRegex(@"(?<![\w-])(?:private[- ]?key|pre-shared-key|preshared-key|psksecret|wpa-psk|shared-secret|server-key|authentication-key|auth-key|api-key|apikey|secret-key|client-secret|access-key|auth-token|access-token|refresh-token|token|snmp-community-string|md5-key|key-string|set-key|plaintext-key|encrypted-key|encrypted-password|phash|auth-pwd|priv-pwd|authpwd|privpwd|shared-key|community-name|otp\s+key)\s+" + TYPE_DIGEST + @"(?!(?:address|hostname|remote|local|ipv6|key|set-key|password|passwd|secret)(?:\s|;|$))(?![{\[\];])" + VALUE, OPTIONS, TIMEOUT_MILLISECONDS)]
	private static partial Regex KeywordValue();

	[GeneratedRegex(@"\bpassword\s+(?:peer\s+\S+|option\s+\d{1,5}\s+for\s+\S+|fallback)\s+(?>(?:[07]\s+(?=\S))?)" + VALUE, OPTIONS, TIMEOUT_MILLISECONDS)]
	private static partial Regex PeerPassword();

	[GeneratedRegex(@"\b(?:password|passwd|passphrase|pass-phrase)\s+" + TYPE_PASSWORD + NOT_A_KEYWORD + VALUE, OPTIONS, TIMEOUT_MILLISECONDS)]
	private static partial Regex PasswordValue();

	[GeneratedRegex(@"\bsecret\s+" + TYPE + NOT_A_KEYWORD + VALUE, OPTIONS, TIMEOUT_MILLISECONDS)]
	private static partial Regex SecretValue();

	[GeneratedRegex(@"(?<![A-Za-z0-9])(?:password|passwd|passphrase|secret|token|api[_-]?key|apikey|client[_-]?secret|private[_-]?key|access[_-]?key|auth[_-]?token)[""']?\s*[:=]\s*(?![a-z][a-z0-9+.-]*://)" + VALUE, OPTIONS, TIMEOUT_MILLISECONDS)]
	private static partial Regex AssignmentForm();

	[GeneratedRegex(@"(?<![\w$])(?<secret>\$(?:1a|9|8|6|5|1|2[abxy]|y|aes1|sha512|sha256|pbkdf2)\$[^\s;""',)]+)", OPTIONS, TIMEOUT_MILLISECONDS)]
	private static partial Regex HashLiteral();

	[GeneratedRegex(@"^\s*set\s+name\s+" + VALUE, OPTIONS, TIMEOUT_MILLISECONDS)]
	private static partial Regex FortiOsSnmpName();

	[GeneratedRegex(@"^[ \t]+key\s+" + VALUE + @"\s*$", OPTIONS, TIMEOUT_MILLISECONDS)]
	private static partial Regex IndentedKeyValue();

	[GeneratedRegex(@"^[ \t]+community\s+(?![{\[\];])" + VALUE + @"\s*$", OPTIONS, TIMEOUT_MILLISECONDS)]
	private static partial Regex VyosTrapTargetCommunityValue();

	[GeneratedRegex(@"^\s*authentication\s+(?:(?:text|clear|encrypted|[07])\s+){0,2}(?!(?:md5|text|key-chain|key-string|clear|encrypted)(?!\S))(?<secret>\S+)\s*$", OPTIONS, TIMEOUT_MILLISECONDS)]
	private static partial Regex HsrpGroupAuthenticationValue();

	[GeneratedRegex(@"^\s*(?:(?:inactive|protect):\s+){0,2}(?:community|trap-group)\s+(?<secret>""[^""\r\n]*""|[^\s{};""']+)\s*;", OPTIONS, TIMEOUT_MILLISECONDS)]
	private static partial Regex JunosSnmpBareNameValue();
}
