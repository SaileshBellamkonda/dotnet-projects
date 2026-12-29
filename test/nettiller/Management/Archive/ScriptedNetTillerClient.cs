// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Archive;

/// <summary>
/// An <see cref="INetTillerClient"/> that answers configuration reads from a script, the way the real client does: the hash covers the normalized, unredacted text and the
/// text is redacted. It records the name of every call, and refuses every call that is not a configuration read.
/// </summary>
internal sealed class ScriptedNetTillerClient : INetTillerClient
{
	private readonly ConfigNormalizer _normalizer = new();

	/// <summary>Gets the names of the calls, in order.</summary>
	public List<string> Calls { get; } = [];

	/// <summary>Gets the options of the reads that gave options.</summary>
	public List<ConfigRetrievalOptions> ReadOptions { get; } = [];

	/// <summary>Gets or sets the text the device prints.</summary>
	public string Configuration { get; set; } = "hostname edge-1";

	/// <summary>Gets or sets whether the client redacts, as <see cref="NetTillerOptions.RedactConfigSecrets"/> does.</summary>
	public bool Redact { get; set; } = true;

	/// <inheritdoc/>
	public Task<ConfigSnapshot> GetConfigAsync(DeviceTarget target, ConfigSource source = ConfigSource.Running, CancellationToken cancellationToken = default)
	{
		Calls.Add(nameof(GetConfigAsync));
		string hash = ConfigHash.ComputeNormalized(Configuration, target.DeviceType, _normalizer);
		return Task.FromResult(Snapshot(target, source, hash, keyed: false));
	}

	/// <inheritdoc/>
	public Task<ConfigSnapshot> GetConfigAsync(DeviceTarget target, ConfigSource source, ConfigRetrievalOptions options, CancellationToken cancellationToken = default)
	{
		ReadOptions.Add(options);
		if (!options.KeyedHash)
		{
			return GetConfigAsync(target, source, cancellationToken);
		}

		Calls.Add(nameof(GetConfigAsync));
		string hash = ConfigHash.ComputeKeyedNormalized(Configuration, options.HashKey.Span, target.DeviceType, _normalizer);
		return Task.FromResult(Snapshot(target, source, hash, keyed: true));
	}

	/// <inheritdoc/>
	public Task<CommandResult> SendCommandAsync(DeviceTarget target, string command, CommandOptions? options = null, CancellationToken cancellationToken = default) =>
		Refuse<CommandResult>(nameof(SendCommandAsync));

	/// <inheritdoc/>
	public Task<IReadOnlyList<CommandResult>> SendCommandsAsync(DeviceTarget target, IReadOnlyList<string> commands, CommandOptions? options = null, CancellationToken cancellationToken = default) =>
		Refuse<IReadOnlyList<CommandResult>>(nameof(SendCommandsAsync));

	/// <inheritdoc/>
	public Task<ConfigResult> SendConfigAsync(DeviceTarget target, IReadOnlyList<string> commands, ConfigOptions? options = null, CancellationToken cancellationToken = default) =>
		Refuse<ConfigResult>(nameof(SendConfigAsync));

	/// <inheritdoc/>
	public Task<DeviceProbeResult> TestConnectionAsync(DeviceTarget target, CancellationToken cancellationToken = default) =>
		Refuse<DeviceProbeResult>(nameof(TestConnectionAsync));

	/// <inheritdoc/>
	public Task<FileTransferResult> TransferFileAsync(DeviceTarget target, FileTransferRequest request, CancellationToken cancellationToken = default) =>
		Refuse<FileTransferResult>(nameof(TransferFileAsync));

	/// <inheritdoc/>
	public Task<T> ExecuteAsync<T>(DeviceTarget target, Func<DeviceSession, CancellationToken, Task<T>> operation, CancellationToken cancellationToken = default) =>
		Refuse<T>(nameof(ExecuteAsync));

	private Task<T> Refuse<T>(string call)
	{
		Calls.Add(call);
		return Task.FromException<T>(new NotSupportedException("The scripted client only reads the configuration."));
	}

	private ConfigSnapshot Snapshot(DeviceTarget target, ConfigSource source, string hash, bool keyed) => new()
	{
		Text = Redact ? ConfigRedactor.Redact(Configuration) : Configuration,
		Sha256 = hash,
		IsKeyedHash = keyed,
		Source = source,
		IsRedacted = Redact,
		DeviceType = target.DeviceType ?? "unknown",
	};
}
