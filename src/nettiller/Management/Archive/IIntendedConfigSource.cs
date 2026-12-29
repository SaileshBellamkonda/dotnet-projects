// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Archive;

/// <summary>
/// Gives the configuration that a device is meant to have, as the operator wrote it.
/// </summary>
/// <remarks>
/// An intended configuration is only compared with what was captured. It is never sent to a device.
/// </remarks>
public interface IIntendedConfigSource
{
	/// <summary>Gets the intended configuration of a device.</summary>
	/// <param name="current">The latest captured version of the device, which carries its key, name, device type and configuration source.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A task that returns the text as the operator wrote it, or <see langword="null"/> when there is none for the device. <see cref="ConfigDriftAnalyzer"/> redacts
	/// and normalizes it before it compares.
	/// </returns>
	/// <remarks>An implementation throws with fixed text: a failure must quote no configuration text and no path.</remarks>
	Task<string?> GetAsync(ConfigArchiveEntry current, CancellationToken cancellationToken = default);
}
