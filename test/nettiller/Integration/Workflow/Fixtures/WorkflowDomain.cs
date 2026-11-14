// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// One credential domain of the worker: the default (unkeyed) one, or a keyed one. Every domain is a separate <c>AddNetTillerSteps</c> registration with its own
/// credentials, so the tests can prove that a request reaches the domain its target names.
/// </summary>
/// <param name="Key">The service key, or <see langword="null"/> for the default domain.</param>
/// <param name="User">The login user.</param>
/// <param name="Password">The login password.</param>
/// <param name="Secret">The enable (or <c>sudo</c>) secret, or <see langword="null"/> for none.</param>
/// <param name="Fingerprint">The SHA-256 host-key fingerprint pinned for <c>127.0.0.1</c> (all scripted servers of the test process share one host key).</param>
internal sealed record WorkflowDomain(string? Key, string User, string Password, string? Secret, string Fingerprint)
{
	/// <summary>The key of the second credential domain, the one with its own account.</summary>
	public const string LAB = "lab";

	/// <summary>The key of the domain whose host-key pin is wrong on purpose.</summary>
	public const string BAD_PIN = "badpin";

	/// <summary>The key of the domain that speaks Telnet; every other domain speaks SSH, because a credential domain has one session protocol.</summary>
	public const string TELNET = "telnet";

	private static readonly string _wrongFingerprint = new('A', 43);

	/// <summary>Gets the default domain: the default account and the enable secret.</summary>
	public static WorkflowDomain Default => new(null, ScriptedCredentials.USER, ScriptedCredentials.PASSWORD, ScriptedCredentials.SECRET, ScriptedSshServer.HostKeyFingerprintSha256);

	/// <summary>Gets the <c>lab</c> domain: its own account (a device that only knows the default account refuses it).</summary>
	public static WorkflowDomain Lab => new(LAB, ScriptedCredentials.LAB_USER, ScriptedCredentials.LAB_PASSWORD, ScriptedCredentials.SECRET, ScriptedSshServer.HostKeyFingerprintSha256);

	/// <summary>Gets the <c>badpin</c> domain: the default account, but a host-key pin that no scripted server matches.</summary>
	public static WorkflowDomain BadPin => new(BAD_PIN, ScriptedCredentials.USER, ScriptedCredentials.PASSWORD, ScriptedCredentials.SECRET, _wrongFingerprint);

	/// <summary>Gets the <c>telnet</c> domain: the default account, with Telnet as its session protocol. A host registers it only when its options ask for it.</summary>
	public static WorkflowDomain Telnet => Default with { Key = TELNET, IsTelnet = true };

	/// <summary>Gets the domains a host has unless a test asks for others.</summary>
	public static IReadOnlyList<WorkflowDomain> Defaults => [Default, Lab, BadPin];

	/// <summary>Gets whether the domain selects Telnet, instead of SSH, as its session protocol.</summary>
	public bool IsTelnet { get; init; }

	/// <summary>Gets a name for messages.</summary>
	public string Name => Key ?? "(default)";

	/// <summary>
	/// Gets the secrets the secrecy scans look for when they are not just <see cref="Password"/> and <see cref="Secret"/> (a domain built from full Core options also has a
	/// private key passphrase and the credentials of a jump host); <see langword="null"/> for those two.
	/// </summary>
	public IReadOnlyList<string>? ScannedSecrets { get; init; }

	/// <summary>Gets every secret this domain is configured with, for the secrecy scans.</summary>
	public IReadOnlyList<string> Secrets => ScannedSecrets ?? (Secret is null ? [Password] : [Password, Secret]);
}
