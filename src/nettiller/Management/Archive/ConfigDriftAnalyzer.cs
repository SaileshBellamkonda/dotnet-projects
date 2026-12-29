// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Archive;

/// <summary>
/// Compares the latest captured version of a device with the version before it or with an intended configuration.
/// </summary>
/// <remarks>
/// <para>
/// Both comparisons are over the stored form, redacted and normalized text, line by line with <see cref="ConfigDiff"/>. The analyzer reads the store and reaches no
/// device.
/// </para>
/// <para>
/// Against the previous version, equal text with another hash is <see cref="ConfigDriftStatus.SecretOnlyChange"/>. A plain and a keyed hash are never compared, so
/// only the text is judged when a hash key was set or removed between the two captures. A change of the key itself cannot be told from a change of a secret: after
/// a new key, the first comparison of two versions with equal text says that a secret changed.
/// </para>
/// <para>
/// An intended text is redacted with <see cref="ConfigRedactor.Redact"/>, the <see cref="NetTillerOptions.SecretLinePatterns"/> of the client and the patterns that
/// <see cref="ConfigArchiveOptions.UncoveredPlatforms"/> names for the device type, and then normalized like a capture. A masked value equals a masked value, so an
/// intended secret is not compared. Redaction rules that a host registers with the container apply to captures and not to an intended text, so such a line can
/// show as a difference and carry the intended value.
/// </para>
/// <para>
/// The options are read when the analyzer is made; a later change to them has no effect.
/// </para>
/// </remarks>
public sealed class ConfigDriftAnalyzer
{
	private readonly IConfigArchiveStore _store;

	private readonly ConfigNormalizer _normalizer;

	private readonly ConfigArchivePlatforms _platforms;

	private readonly string[] _clientPatterns;

	private readonly int _maxTextChars;

	private readonly int _maxHunks;

	private readonly int _maxLines;

	private readonly TimeProvider _timeProvider;

	/// <summary>Initializes a new instance of the <see cref="ConfigDriftAnalyzer"/> class.</summary>
	/// <param name="store">The store that holds the versions.</param>
	/// <param name="normalizer">The normalizer of the container, the one the captures were made with.</param>
	/// <param name="options">The archive options.</param>
	/// <param name="clientOptions">The options of the client that captures, for its secret line patterns.</param>
	/// <param name="timeProvider">The clock of the report time, or <see langword="null"/> for <see cref="TimeProvider.System"/>.</param>
	/// <exception cref="ArgumentNullException">Thrown when an argument other than <paramref name="timeProvider"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when a drift cap of <paramref name="options"/> is negative.</exception>
	public ConfigDriftAnalyzer(IConfigArchiveStore store, ConfigNormalizer normalizer, ConfigArchiveOptions options, NetTillerOptions clientOptions, TimeProvider? timeProvider = null)
	{
		ArgumentNullException.ThrowIfNull(store);
		ArgumentNullException.ThrowIfNull(normalizer);
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(clientOptions);
		ArgumentOutOfRangeException.ThrowIfNegative(options.MaxDriftHunks, nameof(options));
		ArgumentOutOfRangeException.ThrowIfNegative(options.MaxDriftLines, nameof(options));

		_store = store;
		_normalizer = normalizer;
		_platforms = new ConfigArchivePlatforms(options);
		_clientPatterns = [.. clientOptions.SecretLinePatterns];
		_maxTextChars = options.MaxTextChars;
		_maxHunks = options.MaxDriftHunks;
		_maxLines = options.MaxDriftLines;
		_timeProvider = timeProvider ?? TimeProvider.System;
	}

	/// <summary>Compares the latest version of a device with the version before it.</summary>
	/// <param name="deviceKey">The archive key of the device.</param>
	/// <param name="source">Which configuration to compare.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A task that returns the drift. The status is <see cref="ConfigDriftStatus.NoBaseline"/> when the history holds fewer than two versions.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="deviceKey"/> is blank.</exception>
	public async Task<ConfigDrift> AgainstPreviousAsync(string deviceKey, ConfigSource source = ConfigSource.Running, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(deviceKey);

		IReadOnlyList<ConfigArchiveVersion> versions = await _store.ListAsync(deviceKey, source, 2, cancellationToken).ConfigureAwait(false);
		if (versions.Count < 2)
		{
			return Describe(deviceKey, source, versions.Count == 0 ? null : versions[0], ConfigDriftStatus.NoBaseline);
		}

		ConfigArchiveVersion current = versions[0];
		ConfigArchiveVersion previous = versions[1];
		ConfigDrift drift = Compare(deviceKey, source, current, previous.Entry.Text) with { BaselineVersionId = previous.VersionId };

		bool secretChanged = drift.Status == ConfigDriftStatus.NoChange
			&& previous.Entry.IsKeyedHash == current.Entry.IsKeyedHash
			&& !string.Equals(previous.Entry.Sha256, current.Entry.Sha256, StringComparison.OrdinalIgnoreCase);

		return secretChanged ? drift with { Status = ConfigDriftStatus.SecretOnlyChange } : drift;
	}

	/// <summary>Compares the latest version of a device with its intended configuration.</summary>
	/// <param name="deviceKey">The archive key of the device.</param>
	/// <param name="intended">Gives the intended configuration.</param>
	/// <param name="source">Which configuration to compare.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A task that returns the drift, with the intended text as the old side. The status is <see cref="ConfigDriftStatus.NoBaseline"/> when there is no version or no
	/// intended configuration, <see cref="ConfigDriftStatus.TooLarge"/> when the intended text is longer than <see cref="ConfigArchiveOptions.MaxTextChars"/> or the
	/// two differ by too much, and <see cref="ConfigDriftStatus.NotComparable"/> when the intended text cannot be masked or holds nothing.
	/// </returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="intended"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="deviceKey"/> is blank.</exception>
	/// <remarks>A failure of <paramref name="intended"/> is passed on.</remarks>
	public async Task<ConfigDrift> AgainstIntendedAsync(string deviceKey, IIntendedConfigSource intended, ConfigSource source = ConfigSource.Running, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(deviceKey);
		ArgumentNullException.ThrowIfNull(intended);

		ConfigArchiveVersion? current = await _store.GetLatestAsync(deviceKey, source, cancellationToken).ConfigureAwait(false);
		string? text = current is null ? null : await intended.GetAsync(current.Entry, cancellationToken).ConfigureAwait(false);
		if (current is null || text is null)
		{
			return Describe(deviceKey, source, current, ConfigDriftStatus.NoBaseline);
		}

		if (text.Length > _maxTextChars)
		{
			return Describe(deviceKey, source, current, ConfigDriftStatus.TooLarge);
		}

		// Without a way to mask it, the lines of the intended text must not reach a hunk.
		string deviceType = current.Entry.DeviceType;
		if (!_platforms.CanMask(deviceType))
		{
			return Describe(deviceKey, source, current, ConfigDriftStatus.NotComparable);
		}

		// Masked again once normalized, as a capture is.
		string[] patterns = [.. _clientPatterns, .. _platforms.NamedPatterns(deviceType)];
		string baseline = ConfigRedactor.Redact(_normalizer.Normalize(ConfigRedactor.Redact(text, patterns), deviceType), patterns);

		return string.IsNullOrWhiteSpace(baseline)
			? Describe(deviceKey, source, current, ConfigDriftStatus.NotComparable)
			: Compare(deviceKey, source, current, baseline);
	}

	/// <summary>Compares the latest version of every archived device and gives the result as one report.</summary>
	/// <param name="source">Which configuration to compare.</param>
	/// <param name="intended">Gives the intended configurations, or <see langword="null"/> to compare each device with its previous version.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the report. A device without a version of <paramref name="source"/> is <see cref="ConfigDriftStatus.NoBaseline"/>.</returns>
	/// <remarks>A failure of the store or of <paramref name="intended"/> is passed on, and there is then no report.</remarks>
	public async Task<ConfigDriftReport> ReportAsync(ConfigSource source = ConfigSource.Running, IIntendedConfigSource? intended = null, CancellationToken cancellationToken = default)
	{
		IReadOnlyList<string> devices = await _store.ListDevicesAsync(cancellationToken).ConfigureAwait(false);
		List<ConfigDrift> drifts = new(devices.Count);
		foreach (string deviceKey in devices)
		{
			drifts.Add(intended is null
				? await AgainstPreviousAsync(deviceKey, source, cancellationToken).ConfigureAwait(false)
				: await AgainstIntendedAsync(deviceKey, intended, source, cancellationToken).ConfigureAwait(false));
		}

		return new ConfigDriftReport { CreatedAt = _timeProvider.GetUtcNow(), Source = source, AgainstIntended = intended is not null, Drifts = drifts };
	}

	private static ConfigDrift Describe(string deviceKey, ConfigSource source, ConfigArchiveVersion? current, ConfigDriftStatus status) => new()
	{
		DeviceKey = deviceKey,
		Source = source,
		Status = status,
		Name = current?.Entry.Name,
		DeviceType = current?.Entry.DeviceType,
		CurrentVersionId = current?.VersionId,
	};

	// A side of a cut hunk that keeps no line starts at the line before the hunk, as a unified diff has it.
	private static ConfigDiffHunk Cut(ConfigDiffHunk hunk, int count)
	{
		ConfigDiffLine[] lines = [.. hunk.Lines.Take(count)];
		int oldCount = lines.Count(static line => line.OldLineNumber is not null);
		int newCount = lines.Count(static line => line.NewLineNumber is not null);

		return new ConfigDiffHunk(
			oldCount == 0 && hunk.OldCount > 0 ? hunk.OldStart - 1 : hunk.OldStart,
			oldCount,
			newCount == 0 && hunk.NewCount > 0 ? hunk.NewStart - 1 : hunk.NewStart,
			newCount,
			lines);
	}

	private ConfigDrift Compare(string deviceKey, ConfigSource source, ConfigArchiveVersion current, string baseline)
	{
		// Equal texts are told first: past its line limit the diff gives a summary without looking whether the two are equal.
		if (string.Equals(baseline, current.Entry.Text, StringComparison.Ordinal))
		{
			return Describe(deviceKey, source, current, ConfigDriftStatus.NoChange);
		}

		ConfigDiffResult diff = ConfigDiff.Compare(baseline, current.Entry.Text);
		if (diff.AreEqual)
		{
			return Describe(deviceKey, source, current, ConfigDriftStatus.NoChange);
		}

		(List<ConfigDiffHunk> hunks, bool truncated) = Cap(diff.Hunks);

		return Describe(deviceKey, source, current, diff.TooLarge ? ConfigDriftStatus.TooLarge : ConfigDriftStatus.Changed) with
		{
			AddedCount = diff.AddedCount,
			RemovedCount = diff.RemovedCount,
			Hunks = hunks,
			IsTruncated = truncated,
		};
	}

	private (List<ConfigDiffHunk> Hunks, bool Truncated) Cap(IReadOnlyList<ConfigDiffHunk> hunks)
	{
		List<ConfigDiffHunk> kept = [];
		int left = _maxLines;
		foreach (ConfigDiffHunk hunk in hunks)
		{
			if (kept.Count == _maxHunks || left == 0)
			{
				return (kept, true);
			}

			if (hunk.Lines.Count > left)
			{
				kept.Add(Cut(hunk, left));
				return (kept, true);
			}

			kept.Add(hunk);
			left -= hunk.Lines.Count;
		}

		return (kept, false);
	}
}
