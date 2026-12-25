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
		ISshSigner[] keys =
		[
			.. setup.HostKeys
				.Where(static signer => SshRotationWire.IsPlainKey(signer.PublicKey.KeyType))
				.DistinctBy(static signer => Convert.ToBase64String(signer.PublicKey.Blob.Span), StringComparer.Ordinal),
		];

		return keys.Length == 0
			? null
			: new Session(
				keys,
				provider.GetRequiredService<IOptionsMonitor<SshHostKeyRotationOptions>>().Get(SshHostKeyRotationBuilderExtensions.ServerSettingsName(name)),
				SshHostKeyRotationLog.Create(provider));
	}

	private sealed class Session : ISshConnectionHookSession
	{
		private readonly ISshSigner[] _keys;
		private readonly SshHostKeyRotationOptions _options;
		private readonly ILogger? _logger;

		public Session(ISshSigner[] keys, SshHostKeyRotationOptions options, ILogger? logger)
		{
			_keys = keys;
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
					new SshRequest(names.Advertisement, SshRotationWire.Strings(_keys.Select(static key => key.PublicKey.Blob)), WantReply: false),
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

			List<(ISshSigner Signer, string Algorithm)> signers = [];

			foreach (ReadOnlyMemory<byte> blob in asked)
			{
				ISshSigner? signer = Array.Find(_keys, key => key.PublicKey.Blob.Span.SequenceEqual(blob.Span));

				if (signer is null || signers.Exists(chosen => chosen.Signer == signer) || Algorithm(signer, connection.Algorithms.HostKey) is not { } algorithm)
				{
					return failure;
				}

				signers.Add((signer, algorithm));
			}

			try
			{
				List<ReadOnlyMemory<byte>> signatures = [];

				foreach ((ISshSigner signer, string algorithm) in signers)
				{
					ReadOnlyMemory<byte> signed = SshRotationWire.SignedData(names, connection.SessionId, signer.PublicKey.Blob);
					signatures.Add(await signer.SignAsync(algorithm, signed, cancellationToken).ConfigureAwait(false));
				}

				return new SshRequestReply(true, SshRotationWire.Strings(signatures));
			}
			catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
			{
				SshHostKeyRotationLog.SigningFailed(_logger, exception.GetType().Name);

				return failure;
			}
		}

		// RSA keys never sign with SHA-1, so after such a key exchange there is no proof for them.
		// Gap EXP-G23.
		private static string? Algorithm(ISshSigner signer, string negotiated)
		{
			string type = signer.PublicKey.KeyType;
			IReadOnlyList<string> allowed = type == SshRotationWire.RSA_KEY_TYPE ? SshRotationWire.RsaAlgorithms(negotiated) : [type];

			return allowed.FirstOrDefault(algorithm => signer.Algorithms.Contains(algorithm, StringComparer.Ordinal));
		}

		private sealed class Proof(Session session, SshRotationNames names) : ISshGlobalRequestHandler
		{
			public string RequestName => names.Proof;

			public async ValueTask<SshRequestReply> HandleAsync(ISshConnection connection, SshRequest request, CancellationToken cancellationToken = default) =>
				await session.ProveAsync(connection, request.Data, names, cancellationToken).ConfigureAwait(false);
		}
	}
}
