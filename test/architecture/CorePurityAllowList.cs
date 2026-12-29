// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// The allow-list and the budgets of the core purity rule (<see cref="CorePurityRules"/>): what the device core still holds
/// today that it must not hold in the end.
/// </summary>
/// <remarks>
/// <para>
/// The lists describe today's tree and may only shrink. A change that moves code out of the core lowers or deletes the
/// entries of the files it touches in the same commit, and only the maintainer's decision adds or raises one: a file above its entry fails, a
/// file below it fails too, and an entry for a file that is gone fails (see <see cref="CorePurityRules.Scan"/>).
/// <see cref="Entries"/> carries, for each file, the most vocabulary hits it may hold and a neutral remover label: the project
/// that takes the code (for example the driver project of one vendor) or a short description of the change that removes the
/// hits. A label that describes the needed change marks entries no project takes.
/// </para>
/// <para>
/// No entry exists for a protocol. A file may still hold a protocol word only while it is a vendor file that moves into the
/// driver project of its vendor, and then its entry names that project in the remover label and says in the reason which text
/// holds the word. The count of such an entry covers vendor and protocol words together, so the rule tests also record the
/// protocol hits themselves (file, word and count); a word that moves into another listed file or into a second place fails
/// there even while every count holds.
/// </para>
/// <para>
/// <see cref="Folders"/>, <see cref="Packages"/> and <see cref="Grants"/> are the budgets of the core: its folders (top level
/// and second level), its package references and its <c>InternalsVisibleTo</c> grants. An entry without a remover label is
/// part of the shape that the core keeps; an entry with one is going and carries the label of what takes it.
/// </para>
/// <para>
/// Regenerate the entries from the tree with the report mode of <see cref="CorePurityRules.RenderReport"/> (the environment
/// variable named by <see cref="CorePurityRules.REPORT_VARIABLE"/> and the report test), never by counting by hand.
/// </para>
/// </remarks>
internal static class CorePurityAllowList
{
	/// <summary>
	/// The files that still hold vocabulary words, with the most hits each may hold.
	/// </summary>
	public static readonly ImmutableArray<PurityAllowance> Entries =
	[
		// What stays in the core on purpose: the redaction rows of the vendor families, because no public contribution path reproduces their output.
		new("src/nettiller/Core/Configuration/BuiltInRedactionRules.cs", 61, "redaction rows stay in the core", "The built-in redaction rows of the vendor families stay in the core, because no public contribution path reproduces their output; they keep their vendor words, and the generic rules stay as well. The rows added for the missed secret forms stay in the core too."),
		new("src/nettiller/Core/Configuration/ConfigRedactor.cs", 2, "redaction rows stay in the core", "The stateful redaction flag that tracks a vendor SNMP block stays in the core with the redaction rows. The rows added for the missed secret forms stay in the core, and so does the depth of that block, which they need when it is nested."),
	];

	/// <summary>
	/// The top-level and second-level folders of the core.
	/// </summary>
	public static readonly ImmutableArray<PurityBudgetEntry> Folders =
	[
		new("Capabilities", null, "Capability contexts, providers and events that extension projects plug into."),
		new("Configuration", null, "Configuration engines: normalizer, hash, diff, redactor, rule registry and the generic built-in rules."),
		new("Connections", null, "The connect pipeline: endpoints, identities, the connection resolver and the connect options."),
		new("Detection", null, "The signature detection engine and its signature model."),
		new("Drivers", null, "The driver kernel: descriptors, specs, the registry and the generic and terminal-server drivers."),
		new("Drivers/Platforms", null, "The platform descriptions of the generic and terminal-server drivers."),
		new("Endpoints", null, "The neutral channel contract today, the endpoint model next."),
		new("Engine", null, "The read engine: prompts, patterns, output limits and command text."),
		new("Exceptions", null, "The device exception hierarchy."),
		new("Features", null, "The feature model, builders, seams and the default-group machinery."),
		new("Files", null, "File-transfer contracts, digests and the generic command-set machinery."),
		new("Governance", null, "Governance seams, filters, the enforcer and the reference command policy."),
		new("Health", null, "Engine-fed health counters and the health snapshot."),
		new("Operations", null, "The operation runner and its vocabulary."),
		new("Parsing", null, "The parsing seams and the parser chain."),
		new("Sessions", null, "Sessions, commands, configuration operations and their options."),
		new("State", null, "State sources and the inventory sources (file and configuration)."),
		new("Structured", null, "Structured snapshots, canonical form and diff."),
		new("Telemetry", null, "Telemetry names, log events, transcripts and the secret masker."),
		new("Transport", null, "Transport contracts and the primitives that every protocol package uses."),
		new("build", null, "The build props of the project (the project usings)."),
	];

	/// <summary>
	/// The package references of the core project.
	/// </summary>
	public static readonly ImmutableArray<PurityBudgetEntry> Packages =
	[
		new("Microsoft.Extensions.DependencyInjection.Abstractions", null, "The registration surface of the core."),
		new("Microsoft.Extensions.Logging.Abstractions", null, "Logging through the logging abstractions."),
		new("Microsoft.Extensions.Options", null, "Options binding of the core."),
		new("Microsoft.Extensions.Options.ConfigurationExtensions", null, "Options binding from configuration."),
	];

	/// <summary>
	/// The assemblies that the core grants access to its internals.
	/// </summary>
	public static readonly ImmutableArray<PurityBudgetEntry> Grants =
	[
		new("NetTiller.Core.Tests", null, "The tests of the core reach its internals."),
	];
}
