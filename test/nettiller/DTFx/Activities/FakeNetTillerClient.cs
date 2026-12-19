// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx.Activities;

/// <summary>
/// A scripted, in-memory <see cref="INetTillerClient"/> that records every call and lets a test decide the outcome.
/// </summary>
/// <remarks>
/// <see cref="ExecuteAsync{T}"/> is not supported: <see cref="DeviceSession"/> cannot be constructed without a device, and
/// the activities under test only use the client's high-level methods.
/// </remarks>
internal sealed class FakeNetTillerClient : INetTillerClient
{
	private static readonly ConfigNormalizer _normalizer = TestNormalizers.Default;

	/// <summary>Gets the recorded <see cref="SendCommandAsync"/> calls.</summary>
	public List<(DeviceTarget Target, string Command, CommandOptions? Options)> Commands { get; } = [];

	/// <summary>Gets the recorded <see cref="SendConfigAsync"/> calls.</summary>
	public List<(DeviceTarget Target, IReadOnlyList<string> Lines, ConfigOptions? Options)> Configs { get; } = [];

	/// <summary>Gets the recorded <see cref="GetConfigAsync(DeviceTarget, ConfigSource, CancellationToken)"/> calls.</summary>
	public List<(DeviceTarget Target, ConfigSource Source)> ConfigReads { get; } = [];

	/// <summary>Gets the options of the recorded <see cref="GetConfigAsync(DeviceTarget, ConfigSource, ConfigRetrievalOptions, CancellationToken)"/> calls, which also appear in <see cref="ConfigReads"/>.</summary>
	public List<ConfigRetrievalOptions> ConfigReadOptions { get; } = [];

	/// <summary>Gets the recorded <see cref="TestConnectionAsync"/> calls.</summary>
	public List<DeviceTarget> Probes { get; } = [];

	/// <summary>Gets the recorded <see cref="TransferFileAsync"/> calls.</summary>
	public List<(DeviceTarget Target, FileTransferRequest Request)> Transfers { get; } = [];

	/// <summary>
	/// Gets the failures that an operation reported to its session (<see cref="DeviceSession.NoteOperationFailure"/>) because it swallowed them instead of
	/// raising them, in the order they were reported.
	/// </summary>
	public List<Exception> NotedFailures { get; } = [];

	/// <summary>Gets the cancellation token of the latest <see cref="SendConfigAsync"/> call, so a test can wait on the activity timeout.</summary>
	public CancellationToken LastConfigToken { get; private set; }

	/// <summary>Gets the cancellation token of the latest <see cref="SendCommandAsync"/> call, so a test can wait on the activity timeout in a guard's check.</summary>
	public CancellationToken LastCommandToken { get; private set; }

	/// <summary>
	/// Gets how many configuration lines the latest <see cref="SendConfigAsync"/> call wrote, as a session would report through
	/// <see cref="DeviceSession.ConfigLinesSent"/>: it is replaced by every call, so it describes the rollback once the rollback has run.
	/// </summary>
	public int ConfigLinesSent { get; private set; }

	/// <summary>
	/// Gets or sets how many lines a <see cref="SendConfigAsync"/> call writes, from the one-based number of the call and its lines. The default is
	/// every line, which is what a session reports when a push fails after it started sending; a test that models a failure before the first
	/// line (a read timeout while entering configuration mode) returns zero.
	/// </summary>
	public Func<int, IReadOnlyList<string>, int> LinesSentFor { get; set; } = static (_, lines) => lines.Count;

	/// <summary>Gets the cancellation token of the latest <see cref="TestConnectionAsync"/> call, so a test can wait on the activity timeout.</summary>
	public CancellationToken LastProbeToken { get; private set; }

	/// <summary>Gets the cancellation token of the latest <see cref="TransferFileAsync"/> call, so a test can wait on the activity timeout.</summary>
	public CancellationToken LastTransferToken { get; private set; }

	/// <summary>Gets or sets the behavior of <see cref="SendCommandAsync"/>; the default echoes an empty output.</summary>
	public Func<DeviceTarget, string, CommandOptions?, Task<CommandResult>> OnSendCommand { get; set; }
		= static (_, command, _) => Task.FromResult(new CommandResult { Command = command, Output = string.Empty });

	/// <summary>Gets or sets the behavior of <see cref="SendConfigAsync"/>; the default reports an accepted configuration.</summary>
	public Func<DeviceTarget, IReadOnlyList<string>, ConfigOptions?, Task<ConfigResult>> OnSendConfig { get; set; }
		= static (_, _, _) => Task.FromResult(new ConfigResult { Output = string.Empty });

	/// <summary>Gets or sets the raw configuration text from which <see cref="GetConfigAsync(DeviceTarget, ConfigSource, CancellationToken)"/> builds its snapshot.</summary>
	public Func<DeviceTarget, ConfigSource, Task<string>> OnGetConfig { get; set; }
		= static (_, _) => Task.FromResult("hostname r1");

	/// <summary>
	/// Gets or sets the snapshot that <see cref="GetConfigAsync(DeviceTarget, ConfigSource, CancellationToken)"/> returns as it is, instead of building one from the text of
	/// <see cref="OnGetConfig"/>, so a test can prove that the activity takes the hash and the flags from the client and computes none of them itself.
	/// </summary>
	public Func<DeviceTarget, ConfigSource, Task<ConfigSnapshot>>? OnGetConfigSnapshot { get; set; }

	/// <summary>
	/// Gets or sets the options whose redaction settings (<see cref="NetTillerOptions.RedactConfigSecrets"/>, <see cref="NetTillerOptions.SecretLinePatterns"/>) and device type the snapshot of
	/// <see cref="GetConfigAsync(DeviceTarget, ConfigSource, CancellationToken)"/> follows, as the options of a real client's credential domain would; <see langword="null"/> redacts with the defaults.
	/// </summary>
	public NetTillerOptions? SnapshotOptions { get; set; }

	/// <summary>Gets or sets the behavior of <see cref="TestConnectionAsync"/>.</summary>
	public Func<DeviceTarget, Task<DeviceProbeResult>> OnTestConnection { get; set; }
		= static target => Task.FromResult(new DeviceProbeResult { Connected = true, Host = target.Host, Port = target.Port ?? 22 });

	/// <summary>Gets or sets the behavior of <see cref="TransferFileAsync"/>.</summary>
	public Func<DeviceTarget, FileTransferRequest, Task<FileTransferResult>> OnTransferFile { get; set; }
		= static (_, _) => Task.FromResult(new FileTransferResult());

	/// <summary>Gets the recorded <see cref="DetectDeviceTypeAsync"/> calls.</summary>
	public List<DeviceTarget> Detections { get; } = [];

	/// <summary>
	/// Gets or sets the behavior of <see cref="DetectDeviceTypeAsync"/>. The default reports no candidates, since the interface's
	/// default implementation cannot be reused here (it calls <see cref="ExecuteAsync{T}"/>, which this fake does not support).
	/// </summary>
	public Func<DeviceTarget, Task<DeviceTypeDetectionResult>> OnDetectDeviceType { get; set; }
		= static _ => Task.FromResult(new DeviceTypeDetectionResult([], null, 0));

	/// <inheritdoc/>
	public Task<CommandResult> SendCommandAsync(DeviceTarget target, string command, CommandOptions? options = null, CancellationToken cancellationToken = default)
	{
		Commands.Add((target, command, options));
		LastCommandToken = cancellationToken;
		return OnSendCommand(target, command, options);
	}

	/// <inheritdoc/>
	public async Task<IReadOnlyList<CommandResult>> SendCommandsAsync(DeviceTarget target, IReadOnlyList<string> commands, CommandOptions? options = null, CancellationToken cancellationToken = default)
	{
		List<CommandResult> results = [];
		foreach (string command in commands)
		{
			results.Add(await SendCommandAsync(target, command, options, cancellationToken).ConfigureAwait(true));
		}

		return results;
	}

	/// <inheritdoc/>
	public Task<ConfigResult> SendConfigAsync(DeviceTarget target, IReadOnlyList<string> commands, ConfigOptions? options = null, CancellationToken cancellationToken = default)
	{
		Configs.Add((target, commands, options));
		LastConfigToken = cancellationToken;
		ConfigLinesSent = LinesSentFor(Configs.Count, commands);
		return OnSendConfig(target, commands, options);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// Stands in for what a real client does with the text it reads: the hash covers the normalized, unredacted text, and the text is redacted by the settings of <see cref="SnapshotOptions"/>.
	/// The activities add only the scrubbing and the cap.
	/// </remarks>
	public async Task<ConfigSnapshot> GetConfigAsync(DeviceTarget target, ConfigSource source = ConfigSource.Running, CancellationToken cancellationToken = default)
	{
		ConfigReads.Add((target, source));
		if (OnGetConfigSnapshot is { } snapshotFactory)
		{
			return await snapshotFactory(target, source).ConfigureAwait(false);
		}

		string text = await OnGetConfig(target, source).ConfigureAwait(false);
		string deviceType = target.DeviceType ?? SnapshotOptions?.DeviceType ?? "unknown";
		bool redact = SnapshotOptions?.RedactConfigSecrets ?? true;
		return new ConfigSnapshot
		{
			Text = redact ? ConfigRedactor.Redact(text, SnapshotOptions?.SecretLinePatterns) : text,
			Sha256 = ConfigHash.ComputeNormalized(text, deviceType, _normalizer),
			Source = source,
			IsRedacted = redact,
			DeviceType = deviceType,
		};
	}

	/// <inheritdoc/>
	/// <remarks>
	/// Records the options in <see cref="ConfigReadOptions"/> and, when they switch the keyed hash on, replaces the plain hash with the HMAC-SHA256 of the normalized text under the key, as a real client does.
	/// </remarks>
	public async Task<ConfigSnapshot> GetConfigAsync(DeviceTarget target, ConfigSource source, ConfigRetrievalOptions options, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(options);

		ConfigReadOptions.Add(options);
		if (!options.KeyedHash || OnGetConfigSnapshot is not null)
		{
			return await GetConfigAsync(target, source, cancellationToken).ConfigureAwait(false);
		}

		ConfigReads.Add((target, source));
		string text = await OnGetConfig(target, source).ConfigureAwait(false);
		string deviceType = target.DeviceType ?? SnapshotOptions?.DeviceType ?? "unknown";
		bool redact = SnapshotOptions?.RedactConfigSecrets ?? true;
		return new ConfigSnapshot
		{
			Text = redact ? ConfigRedactor.Redact(text, SnapshotOptions?.SecretLinePatterns) : text,
			Sha256 = ConfigHash.ComputeKeyedNormalized(text, options.HashKey.Span, deviceType, _normalizer),
			Source = source,
			IsRedacted = redact,
			DeviceType = deviceType,
			IsKeyedHash = true,
		};
	}

	/// <inheritdoc/>
	public Task<DeviceProbeResult> TestConnectionAsync(DeviceTarget target, CancellationToken cancellationToken = default)
	{
		Probes.Add(target);
		LastProbeToken = cancellationToken;
		return OnTestConnection(target);
	}

	/// <inheritdoc/>
	public Task<FileTransferResult> TransferFileAsync(DeviceTarget target, FileTransferRequest request, CancellationToken cancellationToken = default)
	{
		Transfers.Add((target, request));
		LastTransferToken = cancellationToken;
		return OnTransferFile(target, request);
	}

	/// <inheritdoc/>
	public Task<T> ExecuteAsync<T>(DeviceTarget target, Func<DeviceSession, CancellationToken, Task<T>> operation, CancellationToken cancellationToken = default)
		=> throw new NotSupportedException("A DeviceSession cannot be created without a device.");

	/// <summary>Explicit implementation: the interface's default method calls <see cref="ExecuteAsync{T}"/>, which this fake does not support.</summary>
	public Task<DeviceTypeDetectionResult> DetectDeviceTypeAsync(DeviceTarget target, DeviceTypeDetectionOptions? options = null, CancellationToken cancellationToken = default)
	{
		Detections.Add(target);
		return OnDetectDeviceType(target);
	}
}
