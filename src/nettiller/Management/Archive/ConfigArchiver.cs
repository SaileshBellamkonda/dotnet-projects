// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Frozen;

namespace GoldBull.NetTiller.Management.Archive;

/// <summary>
/// Reads the configuration of a device, checks and normalizes it and gives it to the store.
/// </summary>
/// <remarks>
/// <para>
/// Capturing only reads the device. No configuration command is sent. A read that the client cannot finish (the channel closes, the read timeout passes or the output limit
/// is reached) fails in the client, so no part of a configuration is stored.
/// </para>
/// <para>
/// The device types that the built-in redaction rules cover are <c>cisco_ios</c>, <c>cisco_xe</c>, <c>cisco_xr</c>, <c>cisco_nxos</c>, <c>cisco_asa</c>,
/// <c>arista_eos</c>, <c>juniper</c>, <c>juniper_junos</c>, <c>paloalto_panos</c>, <c>fortinet</c>, <c>huawei</c>, <c>huawei_vrp</c>, <c>huawei_vrpv8</c> and
/// <c>vyos</c>, ignoring case. The list is exact: the name a target gives is compared, not the driver it resolves to. Other names that a driver takes for one of
/// these platforms, such as <c>cisco_ftd</c>, <c>cisco_ioswlc</c> or a name that only starts with <c>cisco_ios</c>, are refused unless
/// <see cref="ConfigArchiveOptions.UncoveredPlatforms"/> names them.
/// </para>
/// <para>
/// The options are read when the archiver is made; a later change to them has no effect.
/// </para>
/// </remarks>
public sealed partial class ConfigArchiver
{
	// Each is a name or an alias of a driver, and the built-in redaction rules mask the secrets of its configuration.
	private static readonly FrozenSet<string> _coveredDeviceTypes = FrozenSet.Create(
		StringComparer.OrdinalIgnoreCase,
		"cisco_ios",
		"cisco_xe",
		"cisco_xr",
		"cisco_nxos",
		"cisco_asa",
		"arista_eos",
		"juniper",
		"juniper_junos",
		"paloalto_panos",
		"fortinet",
		"huawei",
		"huawei_vrp",
		"huawei_vrpv8",
		"vyos");

	private readonly IConfigArchiveStore _store;

	private readonly ConfigNormalizer _normalizer;

	private readonly TimeProvider _timeProvider;

	private readonly ILogger<ConfigArchiver> _logger;

	private readonly byte[] _hashKey;

	private readonly int _maxTextChars;

	// The patterns that the host named, by device type, without the blank ones: a blank pattern would match every line and protect nothing in particular.
	private readonly FrozenDictionary<string, string[]> _namedPatterns;

	private int _warnedOfNoHashKey;

	/// <summary>Initializes a new instance of the <see cref="ConfigArchiver"/> class.</summary>
	/// <param name="store">The store that keeps the versions.</param>
	/// <param name="normalizer">The normalizer of the container, which gives the stored text its form.</param>
	/// <param name="options">The archive options.</param>
	/// <param name="timeProvider">The clock of the capture time.</param>
	/// <param name="logger">The logger.</param>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	public ConfigArchiver(IConfigArchiveStore store, ConfigNormalizer normalizer, ConfigArchiveOptions options, TimeProvider timeProvider, ILogger<ConfigArchiver> logger)
	{
		ArgumentNullException.ThrowIfNull(store);
		ArgumentNullException.ThrowIfNull(normalizer);
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(timeProvider);
		ArgumentNullException.ThrowIfNull(logger);

		_store = store;
		_normalizer = normalizer;
		_timeProvider = timeProvider;
		_logger = logger;
		_hashKey = options.HashKey.ToArray();
		_maxTextChars = options.MaxTextChars;
		_namedPatterns = options.UncoveredPlatforms.ToFrozenDictionary(
			static platform => platform.Key,
			static platform => platform.Value.Where(static pattern => !string.IsNullOrWhiteSpace(pattern)).ToArray(),
			StringComparer.OrdinalIgnoreCase);
	}

	/// <summary>Captures one configuration of a device and adds it to the store.</summary>
	/// <param name="client">The client that reads the device.</param>
	/// <param name="target">The device.</param>
	/// <param name="source">Which configuration to read.</param>
	/// <param name="archiveKey">
	/// The key to keep the versions under. When it is <see langword="null"/> or blank, the key is the <see cref="DeviceTarget.DeviceKey"/> of the target, else its name. The
	/// host is never used: an address can move to another device, which would split or merge histories.
	/// </param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns what the store did.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="client"/> or <paramref name="target"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">
	/// Thrown when there is no key, before the device is read. Thrown when the configuration is not redacted, is longer than
	/// <see cref="ConfigArchiveOptions.MaxTextChars"/> as it was read, or is empty as read or after normalizing. Thrown when the device type has no built-in redaction rule
	/// and <see cref="ConfigArchiveOptions.UncoveredPlatforms"/> names no pattern for it. Nothing is stored, and the message holds no configuration text.
	/// </exception>
	/// <remarks>
	/// Without a <see cref="ConfigArchiveOptions.HashKey"/> the version is kept with a plain hash, and the archiver logs one warning about it.
	/// </remarks>
	public async Task<ConfigArchiveAddResult> CaptureAsync(INetTillerClient client, DeviceTarget target, ConfigSource source = ConfigSource.Running, string? archiveKey = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(client);
		ArgumentNullException.ThrowIfNull(target);

		string deviceKey = FirstNonBlank(archiveKey, target.DeviceKey, target.Name)
			?? throw new InvalidOperationException("The configuration has no archive key. Pass one, or give the target a device key or a name.");

		ConfigSnapshot snapshot = await ReadAsync(client, target, source, cancellationToken).ConfigureAwait(false);
		ConfigArchiveEntry entry = new()
		{
			DeviceKey = deviceKey,
			Name = target.Name,
			Source = source,
			DeviceType = snapshot.DeviceType,
			Text = PrepareText(snapshot),
			Sha256 = snapshot.Sha256,
			IsKeyedHash = snapshot.IsKeyedHash,
			CapturedAt = _timeProvider.GetUtcNow(),
			Actor = target.Actor?.Id,
		};

		return await _store.AddAsync(entry, cancellationToken).ConfigureAwait(false);
	}

	private static string? FirstNonBlank(params ReadOnlySpan<string?> values)
	{
		foreach (string? value in values)
		{
			if (!string.IsNullOrWhiteSpace(value))
			{
				return value;
			}
		}

		return null;
	}

	[LoggerMessage(
		EventId = ArchiveLogBlock.UNKEYED_HASH,
		Level = LogLevel.Warning,
		Message = "The configuration archive has no hash key, so each version is kept with a plain SHA-256 of the unredacted text. Set ConfigArchiveOptions.HashKey.")]
	private static partial void LogNoHashKey(ILogger logger);

	private Task<ConfigSnapshot> ReadAsync(INetTillerClient client, DeviceTarget target, ConfigSource source, CancellationToken cancellationToken)
	{
		if (_hashKey.Length > 0)
		{
			return client.GetConfigAsync(target, source, new ConfigRetrievalOptions { KeyedHash = true, HashKey = _hashKey }, cancellationToken);
		}

		if (Interlocked.Exchange(ref _warnedOfNoHashKey, 1) == 0)
		{
			LogNoHashKey(_logger);
		}

		return client.GetConfigAsync(target, source, cancellationToken);
	}

	// The checks of a snapshot, then the text to store: masked with the patterns of the host, then normalized.
	private string PrepareText(ConfigSnapshot snapshot)
	{
		if (!snapshot.IsRedacted)
		{
			throw new InvalidOperationException("The configuration is not redacted, so it is not archived. Leave NetTillerOptions.RedactConfigSecrets on.");
		}

		// Before any redaction or normalizing, so that no work is spent on a text that is too long.
		if (snapshot.Text.Length > _maxTextChars)
		{
			throw new InvalidOperationException("The configuration is longer than ConfigArchiveOptions.MaxTextChars, so it is not archived.");
		}

		if (string.IsNullOrWhiteSpace(snapshot.Text))
		{
			throw new InvalidOperationException("The configuration is empty, so it is not archived.");
		}

		_ = _namedPatterns.TryGetValue(snapshot.DeviceType, out string[]? patterns);
		if (patterns is not { Length: > 0 } && !_coveredDeviceTypes.Contains(snapshot.DeviceType))
		{
			throw new InvalidOperationException(
				$"Device type '{snapshot.DeviceType}' has no built-in redaction rule, so its configuration is not archived. Name it in ConfigArchiveOptions.UncoveredPlatforms with the patterns of its secret lines.");
		}

		string masked = patterns is { Length: > 0 } ? ConfigRedactor.Redact(snapshot.Text, patterns) : snapshot.Text;
		string text = _normalizer.Normalize(masked, snapshot.DeviceType);

		return string.IsNullOrWhiteSpace(text)
			? throw new InvalidOperationException("Nothing of the configuration is left after normalizing, so it is not archived.")
			: text;
	}
}
