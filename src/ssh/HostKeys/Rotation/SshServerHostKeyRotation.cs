// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.HostKeys.Rotation;

// Advertises the plain host keys of a connection and proves those it advertised.
// Specification: draft-ietf-sshm-hostkey-update-02 sections 2.1, 2.2 and 5.3.
internal sealed class SshServerHostKeyRotation(IServiceProvider provider, string? name) : ISshServerConnectionHook
{
	public ISshConnectionHookSession? Attach(SshServerConnectionSetup setup)
	{
		SshPublicKey[] keys =
		[
			.. setup.HostKeys
				.Where(static key => SshRotationWire.IsPlainKey(key.KeyType))
				.DistinctBy(static key => Convert.ToBase64String(key.Blob.Span), StringComparer.Ordinal),
		];

		return keys.Length == 0
			? null
			: new Session(
				keys,
				setup.Prover,
				provider.GetRequiredService<IOptionsMonitor<SshHostKeyRotationOptions>>().Get(SshHostKeyRotationBuilderExtensions.ServerSettingsName(name)),
				SshHostKeyRotationLog.Create(provider));
	}

	private sealed class Session : ISshConnectionHookSession
	{
		private readonly SshPublicKey[] _keys;
		private readonly ISshHostKeyProver _prover;
		private readonly SshHostKeyRotationOptions _options;
		private readonly ILogger? _logger;

		public Session(SshPublicKey[] keys, ISshHostKeyProver prover, SshHostKeyRotationOptions options, ILogger? logger)
		{
			_keys = keys;
			_prover = prover;
			_options = options;
			_logger = logger;
			GlobalRequestHandlers = [new Proof(this, SshRotationNames.Standard), new Proof(this, SshRotationNames.Vendor)];
		}

		public IReadOnlyList<ISshGlobalRequestHandler> GlobalRequestHandlers { get; }

		public async ValueTask StartedAsync(ISshConnection connection, CancellationToken cancellationToken)
		{
			// A peer that did not say it knows the standard names is addressed by the older ones.
			SshRotationNames names = connection.PeerExtensions.ContainsKey(SshRotationNames.EXTENSION)
				? SshRotationNames.Standard
				: SshRotationNames.Vendor;

			await connection
				.SendGlobalRequestAsync(
					new SshRequest(names.Advertisement, SshRotationWire.Strings(_keys.Select(static key => key.Blob)), WantReply: false),
					cancellationToken)
				.ConfigureAwait(false);
		}

		// Nothing is signed before every key of the request is known to be one of this server, named once.
		[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A signer is a plug-in; its failure fails this request.")]
		private async Task<SshRequestReply> ProveAsync(ISshConnection connection, ReadOnlyMemory<byte> data, SshRotationNames names, CancellationToken cancellationToken)
		{
			SshRequestReply failure = new(false, default);

			if (!SshRotationWire.TryReadStrings(data, _options.MaximumAdvertisedKeys, out List<ReadOnlyMemory<byte>>? asked) || asked.Count == 0)
			{
				return failure;
			}

			// Only keys that were advertised; the prover also refuses one named twice.
			if (asked.Any(blob => !Array.Exists(_keys, key => key.Blob.Span.SequenceEqual(blob.Span))))
			{
				return failure;
			}

			try
			{
				SshHostKeyProofForm form = names == SshRotationNames.Vendor ? SshHostKeyProofForm.Vendor : SshHostKeyProofForm.Standard;

				return await _prover.ProveAsync(form, asked, cancellationToken).ConfigureAwait(false) is { } signatures
					? new SshRequestReply(true, SshRotationWire.Strings(signatures))
					: failure;
			}
			catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
			{
				SshHostKeyRotationLog.SigningFailed(_logger, exception.GetType().Name);

				return failure;
			}
		}

		private sealed class Proof(Session session, SshRotationNames names) : ISshGlobalRequestHandler
		{
			public string RequestName => names.Proof;

			public async ValueTask<SshRequestReply> HandleAsync(ISshConnection connection, SshRequest request, CancellationToken cancellationToken = default) =>
				await session.ProveAsync(connection, request.Data, names, cancellationToken).ConfigureAwait(false);
		}
	}
}
