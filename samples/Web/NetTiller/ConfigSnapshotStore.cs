// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Web.NetTiller;

/// <summary>
/// Writes snapshots below <see cref="BackupOptions.Directory"/>, one folder per device, and only when the hash changed.
/// </summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by dependency injection.")]
internal sealed class ConfigSnapshotStore(IOptionsMonitor<SampleOptions> options, TimeProvider timeProvider)
{
	private const string LATEST_HASH_FILE_NAME = "latest.sha256";

	/// <summary>Stores a snapshot unless it is identical to the previous one.</summary>
	/// <param name="deviceName">The validated inventory name, used as the folder name.</param>
	/// <param name="snapshot">The snapshot.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns><see langword="true"/> when a new file was written; <see langword="false"/> when the configuration is unchanged.</returns>
	public async Task<bool> SaveIfChangedAsync(string deviceName, ConfigSnapshot snapshot, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(deviceName);
		ArgumentNullException.ThrowIfNull(snapshot);

		string root = Path.GetFullPath(options.CurrentValue.Backup.Directory);
		string folder = Path.GetFullPath(Path.Combine(root, deviceName));

		// The name was validated at start-up; this is the second line of defence against a path that escapes the root.
		if (!folder.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
		{
			throw new InvalidOperationException("The device name resolves outside the backup directory.");
		}

		Directory.CreateDirectory(folder);

		string latestPath = Path.Combine(folder, LATEST_HASH_FILE_NAME);
		string? previous = File.Exists(latestPath)
			? (await File.ReadAllTextAsync(latestPath, cancellationToken).ConfigureAwait(false)).Trim()
			: null;

		if (string.Equals(previous, snapshot.Sha256, StringComparison.OrdinalIgnoreCase))
		{
			return false;
		}

		string stamp = timeProvider.GetUtcNow().ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
		await WriteAtomicallyAsync(Path.Combine(folder, $"{stamp}-{snapshot.Sha256[..12]}.cfg"), snapshot.Text, cancellationToken).ConfigureAwait(false);
		await WriteAtomicallyAsync(latestPath, snapshot.Sha256, cancellationToken).ConfigureAwait(false);
		return true;
	}

	private static async Task WriteAtomicallyAsync(string path, string content, CancellationToken cancellationToken)
	{
		string temporary = path + ".tmp";

		// Backups are owner-only where the platform has file modes.
		FileStreamOptions streamOptions = new() { Mode = FileMode.Create, Access = FileAccess.Write };
		if (!OperatingSystem.IsWindows())
		{
			streamOptions.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
		}

		FileStream stream = new(temporary, streamOptions);
		await using (stream.ConfigureAwait(false))
		{
			await stream.WriteAsync(new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(content), cancellationToken).ConfigureAwait(false);
		}

		File.Move(temporary, path, overwrite: true);
	}
}
