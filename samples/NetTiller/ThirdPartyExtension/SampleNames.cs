// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Sample;

/// <summary>
/// The names of the sample: the owner that every verb records in the feature log, the device type of the platform it registers, and the key of each feature its verbs record.
/// </summary>
/// <remarks>
/// <para>
/// The owner is a constant, the full name of the assembly that declares the verbs, which is the rule for every package: the owner of a record says which package wrote it, and two packages that write the same item are told apart by it.
/// The keys are the names a host uses when it states a requirement on a feature of the sample or reads the catalog.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public static class SampleNames
{
	/// <summary>The owner that every verb of the sample records: the full name of the assembly that declares the verbs.</summary>
	public const string OWNER = "GoldBull.NetTiller.Sample";

	/// <summary>The contract of NetTiller.Core that the sample was built for, which its verbs state with <see cref="FeatureOperations.RequireContract"/>: a constant of the sample, compiled into it, and never read from the loaded NetTiller.Core.</summary>
	internal const int BUILT_FOR_CONTRACT = 1;

	/// <summary>The name of the platform that the sample registers, which is the key of its driver in the feature catalog.</summary>
	public const string PLATFORM = SamplePlatform.NAME;

	/// <summary>The device type of the platform that the sample registers: the name of the platform. The device type names no protocol; the credential domain that selects the sample transport (<see cref="SampleTransportFactory.TRANSPORT_NAME"/>) reaches it over that transport.</summary>
	public const string DEVICE_TYPE = SamplePlatform.NAME;

	/// <summary>The key of the transcript sink of the sample.</summary>
	public const string TRANSCRIPT_SINK_KEY = "sample-transcripts";

	/// <summary>The key of the audit sink of the sample.</summary>
	public const string AUDIT_SINK_KEY = "sample-audit";

	/// <summary>The key of the approval hook of the sample.</summary>
	public const string APPROVAL_HOOK_KEY = "sample-approval";

	/// <summary>The key of the command policy of the sample.</summary>
	public const string COMMAND_POLICY_KEY = "sample-policy";

	/// <summary>The key of the line rules of the sample for configuration snapshots.</summary>
	public const string CONFIG_RULES_KEY = "sample-config-rules";

	/// <summary>The key of the template provider of the sample.</summary>
	public const string TEMPLATES_KEY = "sample-templates";

	/// <summary>The key of the inventory source of the sample: the name of the source.</summary>
	public const string INVENTORY_SOURCE_KEY = LoopbackInventorySource.SOURCE_NAME;
}
