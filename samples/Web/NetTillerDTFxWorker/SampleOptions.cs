// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Web.NetTillerDTFxWorker;

/// <summary>
/// Options of the sample itself (not of NetTiller): which demonstration scenario the hosted driver runs, and against which device.
/// </summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by options binding.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores are required by the repository's constant naming convention.")]
internal sealed class SampleOptions
{
	/// <summary>The configuration section these options bind to.</summary>
	public const string SECTION_NAME = "Sample";

	/// <summary>
	/// Gets or sets the scenario to run once at start-up: <c>o2</c> (commands on one device), <c>o3</c> (fleet run), <c>o4</c> (configuration
	/// backup), <c>o6</c> (guarded push with verify and rollback) or <c>o6-rollback</c> (a push whose verification cannot pass).
	/// <see langword="null"/> or <c>none</c> runs the worker only.
	/// </summary>
	public string? Run { get; set; }

	/// <summary>Gets or sets the inventory name of the device the single-device scenarios target, or <see langword="null"/> for the first device.</summary>
	public string? Device { get; set; }

	/// <summary>Gets or sets the inventory file, absolute or relative to the application folder.</summary>
	public string InventoryPath { get; set; } = "inventory.json";

	/// <summary>Gets or sets a folder to write each started orchestration's history JSON to, or <see langword="null"/> to skip.</summary>
	public string? HistoryDirectory { get; set; }
}
