// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0002 // The state-source seam is experimental; NetTiller.Core registers, validates and lists it itself.

using System.Collections.Frozen;

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// The well-known ids of the seams that NetTiller opens to packages, and the kind of each.
/// </summary>
/// <remarks>
/// <para>
/// A seam is a place where a package can supply or replace something, for example the session protocol of a credential domain or the lease coordinator of the container. A verb names the seam it works on when it
/// records itself (<see cref="FeatureRecording.RecordFeature{TBuilder}"/>), and a package that needs a feature names the seam when it states the requirement (<see cref="FeatureRequirementExtensions.RequireFeature"/>).
/// The ids are lower-case words joined by hyphens. A package may record a seam of its own with any id that follows the name grammar; such a seam has no entry in this table, and its items are additive. The table is fixed.
/// </para>
/// <para>
/// The kind decides which verb fits the seam (<c>Use</c> for the exclusive kinds, <c>Add</c>, <c>Remove</c> and <c>Update</c> for the others) and how the records of the seam add up to the effective view of the
/// <see cref="FeatureCatalog"/>. The kinds of the well-known seams are looked up with <see cref="KindOf"/>, and <see cref="FeatureCatalog.KindOf"/> answers the same on the catalog of a container.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public static class FeatureSeams
{
	/// <summary>The protocol that opens the sessions of a credential domain, for example <c>ssh</c> or <c>telnet</c>. The key is the protocol name.</summary>
	public const string SESSION_PROTOCOL = "session-protocol";

	/// <summary>A management capability that is offered beside the session protocol, for example a management protocol of another family. The key is the protocol name.</summary>
	public const string MANAGEMENT_CAPABILITY = "management-capability";

	/// <summary>A decorator that wraps the transport of the active protocol, for example a recorder or a fault injector.</summary>
	public const string TRANSPORT_DECORATOR = "transport-decorator";

	/// <summary>A device driver. The key is the device type.</summary>
	public const string DRIVER = "driver";

	/// <summary>Data that is attached to a driver: aliases, platform extensions, port-state profiles, command sets, config families and detection signatures.</summary>
	public const string PLATFORM_DATA = "platform-data";

	/// <summary>The detector that infers the device type of a device.</summary>
	public const string DEVICE_TYPE_DETECTOR = "device-type-detector";

	/// <summary>A rule that normalizes or redacts configuration text: a volatile-line rule, a secret-line rule or a redaction rule.</summary>
	public const string CONFIG_RULE = "config-rule";

	/// <summary>The parser that turns command output into records.</summary>
	public const string OUTPUT_PARSER = "output-parser";

	/// <summary>A parser in the chain of structured output parsers.</summary>
	public const string STRUCTURED_PARSER = "structured-parser";

	/// <summary>The provider that looks up the credentials of a device.</summary>
	public const string CREDENTIAL_PROVIDER = "credential-provider";

	/// <summary>A decoder of secret values. The key is the scheme.</summary>
	public const string SECRET_DECODER = "secret-decoder";

	/// <summary>A governance item: an audit sink, an approval hook, a command policy, an operation filter or a connection guard.</summary>
	public const string GOVERNANCE = "governance";

	/// <summary>A sink for the transcripts of sessions.</summary>
	public const string TRANSCRIPT_SINK = "transcript-sink";

	/// <summary>A health check.</summary>
	public const string HEALTH_CHECK = "health-check";

	/// <summary>A provider of a facility that a lease can ask for, for example the channels of a protocol. The key names the facility and the provider.</summary>
	public const string CAPABILITY_PROVIDER = "capability-provider";

	/// <summary>A source of device state. The seam is experimental (diagnostic <c>GBNP0002</c>).</summary>
	[Experimental("GBNP0002", Message = "The state-source seam is experimental: it has no state records yet and may change or be removed in a minor release.")]
	public const string STATE_SOURCE = "state-source";

	/// <summary>A source of the device inventory.</summary>
	public const string INVENTORY_SOURCE = "inventory-source";

	/// <summary>The coordinator, or the store behind it, that limits the sessions to a device. The container has one.</summary>
	public const string LEASE_COORDINATOR = "lease-coordinator";

	/// <summary>The factory that opens device sessions.</summary>
	public const string SESSION_FACTORY = "session-factory";

	/// <summary>The policy that decides which connect failures are repeated.</summary>
	public const string CONNECT_RETRY_POLICY = "connect-retry-policy";

	/// <summary>A classifier of failures.</summary>
	public const string FAILURE_CLASSIFIER = "failure-classifier";

	/// <summary>The provider that tells who is calling when neither the target nor an ambient scope names the actor. The container has one.</summary>
	public const string ACTOR_PROVIDER = "actor-provider";

	/// <summary>The engine that reads templates and parses command output with them. The key is the id of the content format that the engine reads.</summary>
	public const string TEMPLATE_ENGINE = "template-engine";

	private static readonly FrozenDictionary<string, SeamKind> _kinds = new Dictionary<string, SeamKind>
	{
		[SESSION_PROTOCOL] = SeamKind.ExclusivePerKey,
		[MANAGEMENT_CAPABILITY] = SeamKind.Multi,
		[TRANSPORT_DECORATOR] = SeamKind.Ordered,
		[DRIVER] = SeamKind.Keyed,
		[PLATFORM_DATA] = SeamKind.Keyed,
		[DEVICE_TYPE_DETECTOR] = SeamKind.Exclusive,
		[CONFIG_RULE] = SeamKind.Multi,
		[OUTPUT_PARSER] = SeamKind.Exclusive,
		[STRUCTURED_PARSER] = SeamKind.Ordered,
		[CREDENTIAL_PROVIDER] = SeamKind.Exclusive,
		[SECRET_DECODER] = SeamKind.Keyed,
		[GOVERNANCE] = SeamKind.Multi,
		[TRANSCRIPT_SINK] = SeamKind.Multi,
		[HEALTH_CHECK] = SeamKind.Multi,
		[CAPABILITY_PROVIDER] = SeamKind.Multi,
		[STATE_SOURCE] = SeamKind.Ordered,
		[INVENTORY_SOURCE] = SeamKind.Ordered,
		[LEASE_COORDINATOR] = SeamKind.Exclusive,
		[SESSION_FACTORY] = SeamKind.Exclusive,
		[CONNECT_RETRY_POLICY] = SeamKind.Exclusive,
		[FAILURE_CLASSIFIER] = SeamKind.Ordered,
		[ACTOR_PROVIDER] = SeamKind.Exclusive,
		[TEMPLATE_ENGINE] = SeamKind.ExclusivePerKey,
	}.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

	/// <summary>Gets the kind of a well-known seam.</summary>
	/// <param name="seam">The id of the seam, compared ignoring case.</param>
	/// <returns>The kind of the seam, or <see langword="null"/> for a seam that is not one of the well-known ones.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="seam"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="seam"/> is empty or whitespace.</exception>
	public static SeamKind? KindOf(string seam)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(seam);

		return _kinds.TryGetValue(seam, out SeamKind kind) ? kind : null;
	}
}
