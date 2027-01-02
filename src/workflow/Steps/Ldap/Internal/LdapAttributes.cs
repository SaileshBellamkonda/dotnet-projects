// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;

namespace GoldBull.Workflow.Steps.Ldap.Internal;

/// <summary>The attributes that no option can open.</summary>
internal static partial class LdapAttributes
{
	// Passwords, their hashes and history, keys and recovery secrets: never read, filtered or written
	private static readonly HashSet<string> _secret = new(StringComparer.OrdinalIgnoreCase)
	{
		"userPassword", "unicodePwd", "unixUserPassword", "ms-Mcs-AdmPwd", "msLAPS-Password", "msLAPS-EncryptedPassword",
		"msLAPS-EncryptedPasswordHistory", "msLAPS-EncryptedDSRMPassword", "msLAPS-EncryptedDSRMPasswordHistory", "msDS-ManagedPassword",
		"pwdHistory", "ntPwdHistory", "lmPwdHistory", "dBCSPwd", "supplementalCredentials", "sambaNTPassword", "sambaLMPassword",
		"sambaPasswordHistory", "authPassword", "krbPrincipalKey", "userPKCS12", "msFVE-RecoveryPassword", "msFVE-KeyPackage",
		"msTPM-OwnerInformation", "trustAuthIncoming", "trustAuthOutgoing", "olcRootPW", "olcSyncrepl", "msPKIAccountCredentials",
		"msPKIDPAPIMasterKeys", "msPKI-CredentialRoamingTokens", "ipaNTHash", "passwordHistory", "sambaClearTextPassword",
	};

	// Membership, account control, names a service or a certificate signs in with, delegation and permissions: not for the general writes
	private static readonly HashSet<string> _guarded = new(StringComparer.OrdinalIgnoreCase)
	{
		"objectClass", "member", "uniqueMember", "memberUid", "memberOf", "primaryGroupID", "userAccountControl", "servicePrincipalName",
		"sIDHistory", "nTSecurityDescriptor", "msDS-AllowedToDelegateTo", "msDS-AllowedToActOnBehalfOfOtherIdentity", "msDS-KeyCredentialLink",
		"msDS-GroupMSAMembership", "altSecurityIdentities",
	};

	/// <summary>The attributes a host that names none can read.</summary>
	public static IReadOnlyList<string> DefaultReadable { get; } =
		["cn", "name", "displayName", "givenName", "sn", "mail", "uid", "sAMAccountName", "userPrincipalName"];

	/// <summary>Says whether a text is an attribute name; an OID is not one, since it would pass every list of names.</summary>
	public static bool IsName(string text) => Name().IsMatch(text);

	public static bool IsSecret(string name) => _secret.Contains(name);

	public static bool IsGuarded(string name) => _secret.Contains(name) || _guarded.Contains(name);

	/// <summary>Gets a name without its options, such as <c>;binary</c>.</summary>
	public static string BaseName(string description) => description.Split(';')[0];

	[GeneratedRegex(@"^[A-Za-z][A-Za-z0-9-]*\z", RegexOptions.CultureInvariant)]
	private static partial Regex Name();
}
