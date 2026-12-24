// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Archive;

/// <summary>
/// Reads the configuration of a device, checks and normalizes it and gives it to the store.
/// </summary>
/// <remarks>
/// Capturing only reads the device. No configuration command is sent.
/// </remarks>
public sealed class ConfigArchiver
{
	/// <summary>Initializes a new instance of the <see cref="ConfigArchiver"/> class.</summary>
	/// <param name="store">The store that keeps the versions.</param>
	/// <param name="normalizer">The normalizer of the container, which gives the stored text its form.</param>
	/// <param name="options">The archive options.</param>
	/// <param name="timeProvider">The clock of the capture time.</param>
	/// <param name="logger">The logger.</param>
	public ConfigArchiver(IConfigArchiveStore store, ConfigNormalizer normalizer, ConfigArchiveOptions options, TimeProvider timeProvider, ILogger<ConfigArchiver> logger) =>
		throw new NotImplementedException();

	/// <summary>Captures one configuration of a device and adds it to the store.</summary>
	/// <param name="client">The client that reads the device.</param>
	/// <param name="target">The device.</param>
	/// <param name="source">Which configuration to read.</param>
	/// <param name="archiveKey">The key to keep the versions under, or <see langword="null"/> for the <see cref="DeviceTarget.DeviceKey"/> of the target, else its name.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns what the store did.</returns>
	/// <exception cref="InvalidOperationException">
	/// Thrown when the configuration is not redacted or is empty, or when the device type has no built-in redaction rule and
	/// <see cref="ConfigArchiveOptions.UncoveredPlatforms"/> names no pattern for it. Nothing is stored, and the message holds no configuration text.
	/// </exception>
	public Task<ConfigArchiveAddResult> CaptureAsync(INetTillerClient client, DeviceTarget target, ConfigSource source = ConfigSource.Running, string? archiveKey = null, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();
}
