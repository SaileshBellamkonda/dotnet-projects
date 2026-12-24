// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.HostKeys.Rotation;

// Takes part where the client already trusted the plain host key of the connection by itself.
// Specification: draft-ietf-sshm-hostkey-update-02 sections 2.1, 2.2 and 5.2.
internal sealed class SshClientHostKeyRotation(IServiceProvider provider, string? name) : ISshClientConnectionHook
{
	// Gap EXP-G62.
	public ISshConnectionHookSession? Attach(SshClientConnectionSetup setup)
	{
		if (!setup.IsHostKeyTrustedByVerifier || setup.HostKey is not { } hostKey || !SshRotationWire.IsPlainKey(hostKey.KeyType))
		{
			return null;
		}

		ISshKnownHostStore? store = name is null ? provider.GetService<ISshKnownHostStore>() : provider.GetKeyedService<ISshKnownHostStore>(name);

		if (store is null)
		{
			return null;
		}

		return new Session(
			store,
			name is null ? provider.GetRequiredService<ISshRegistry>() : provider.GetRequiredKeyedService<ISshRegistry>(name),
			provider.GetRequiredService<IOptionsMonitor<SshHostKeyRotationOptions>>().Get(SshHostKeyRotationBuilderExtensions.ClientSettingsName(name)),
			setup.HostName,
			setup.Port,
			hostKey.Blob,
			SshHostKeyRotationLog.Create(provider));
	}

	private sealed class Session : ISshConnectionHookSession
	{
		private readonly ISshKnownHostStore _store;
		private readonly ISshRegistry _registry;
		private readonly SshHostKeyRotationOptions _options;
		private readonly string _hostName;
		private readonly int _port;
		private readonly ReadOnlyMemory<byte> _current;
		private readonly ILogger? _logger;
		private int _advertised;

		public Session(
			ISshKnownHostStore store,
			ISshRegistry registry,
			SshHostKeyRotationOptions options,
			string hostName,
			int port,
			ReadOnlyMemory<byte> current,
			ILogger? logger)
		{
			_store = store;
			_registry = registry;
			_options = options;
			_hostName = hostName;
			_port = port;
			_current = current;
			_logger = logger;
			GlobalRequestHandlers = [new Advertisement(this, SshRotationNames.Standard), new Advertisement(this, SshRotationNames.Vendor)];
		}

		public IReadOnlyList<ISshGlobalRequestHandler> GlobalRequestHandlers { get; }

		public ValueTask StartedAsync(ISshConnection connection, CancellationToken cancellationToken) => ValueTask.CompletedTask;

		// One advertisement is taken from a connection, whichever name it comes under.
		[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The store and the algorithms are plug-ins, and the connection goes on without them.")]
		private async Task LearnAsync(ISshConnection connection, ReadOnlyMemory<byte> data, SshRotationNames names, CancellationToken cancellationToken)
		{
			// Gap EXP-G7.
			if (Interlocked.Exchange(ref _advertised, 1) != 0)
			{
				return;
			}

			if (!SshRotationWire.TryReadStrings(data, _options.MaximumAdvertisedKeys, out List<ReadOnlyMemory<byte>>? listed))
			{
				SshHostKeyRotationLog.AdvertisementIgnored(_logger);

				return;
			}

			try
			{
				IReadOnlyList<SshKnownHost> known = await _store.FindAsync(_hostName, _port, cancellationToken).ConfigureAwait(false);

				// The verifier may trust for reasons of its own; the store is added to only where it vouches already.
				// Gap EXP-G60.
				if (!Vouches(known))
				{
					return;
				}

				List<SshPublicKey> unknown = Unknown(listed, known, connection.Algorithms.HostKey);

				if (unknown.Count > 0 && !await RecordAsync(connection, unknown, names, cancellationToken).ConfigureAwait(false))
				{
					return;
				}

				// Gap EXP-G22.
				if (_options.RemoveUnlistedKeys)
				{
					await RemoveAsync(known, listed, cancellationToken).ConfigureAwait(false);
				}
			}
			catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
			{
				SshHostKeyRotationLog.UpdateFailed(_logger, exception.GetType().Name);
			}
		}

		private bool Vouches(IReadOnlyList<SshKnownHost> known) =>
			known.Any(entry => entry.Kind == SshKnownHostKind.Trusted && Same(entry, _current))
			&& !known.Any(entry => entry.Kind == SshKnownHostKind.Revoked && Same(entry, _current));

		// The listed keys the store says nothing about, a revocation included, and whose proof could be checked.
		// Gap EXP-G61.
		private List<SshPublicKey> Unknown(List<ReadOnlyMemory<byte>> listed, IReadOnlyList<SshKnownHost> known, string negotiated)
		{
			List<SshPublicKey> unknown = [];

			foreach (ReadOnlyMemory<byte> blob in listed)
			{
				if (known.Any(entry => Same(entry, blob))
					|| unknown.Exists(key => key.Blob.Span.SequenceEqual(blob.Span))
					|| SshRotationWire.NameOf(blob) is not { } type
					|| !SshRotationWire.IsPlainKey(type))
				{
					continue;
				}

				IReadOnlyList<string> algorithms = Algorithms(type, negotiated);

				if (algorithms.Any(algorithm => _registry.PublicKeyAlgorithms.TryGet(algorithm, out _)))
				{
					unknown.Add(new SshPublicKey { KeyType = type, Blob = blob });
				}
			}

			return unknown;
		}

		// Every signature is checked before the first key is recorded; one that fails rejects all of them.
		[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A store that cannot be written is reported, and the other keys are still tried.")]
		private async Task<bool> RecordAsync(ISshConnection connection, List<SshPublicKey> keys, SshRotationNames names, CancellationToken cancellationToken)
		{
			SshRequestReply reply = await connection
				.SendGlobalRequestAsync(
					new SshRequest(names.Proof, SshRotationWire.Strings(keys.Select(static key => key.Blob)), WantReply: true),
					cancellationToken)
				.ConfigureAwait(false);

			if (!reply.Succeeded || !Proven(connection, keys, names, reply.Data))
			{
				SshHostKeyRotationLog.NotProven(_logger);

				return false;
			}

			// Asked again, since the key may have been revoked or recorded in the meantime.
			IReadOnlyList<SshKnownHost> known = await _store.FindAsync(_hostName, _port, cancellationToken).ConfigureAwait(false);

			if (!Vouches(known))
			{
				return false;
			}

			int recorded = 0;
			bool failed = false;

			foreach (SshPublicKey key in keys.Where(key => !known.Any(entry => Same(entry, key.Blob))))
			{
				try
				{
					await _store
						.AddAsync(new SshKnownHost { HostName = _hostName, Port = _port, Key = key, Kind = SshKnownHostKind.Trusted }, cancellationToken)
						.ConfigureAwait(false);
					recorded++;
				}
				catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
				{
					failed = true;
					SshHostKeyRotationLog.UpdateFailed(_logger, exception.GetType().Name);
				}
			}

			if (recorded > 0)
			{
				SshHostKeyRotationLog.Recorded(_logger, recorded);
			}

			// Where a new key is missing, the old ones are kept.
			return !failed;
		}

		// Gap EXP-G30.
		private bool Proven(ISshConnection connection, List<SshPublicKey> keys, SshRotationNames names, ReadOnlyMemory<byte> data)
		{
			if (!SshRotationWire.TryReadStrings(data, keys.Count, out List<ReadOnlyMemory<byte>>? signatures) || signatures.Count != keys.Count)
			{
				return false;
			}

			for (int i = 0; i < keys.Count; i++)
			{
				if (SshRotationWire.NameOf(signatures[i]) is not { } algorithm
					|| !Algorithms(keys[i].KeyType, connection.Algorithms.HostKey).Contains(algorithm, StringComparer.Ordinal)
					|| !_registry.PublicKeyAlgorithms.TryGet(algorithm, out ISshPublicKeyAlgorithm? verifier)
					|| verifier.KeyType != keys[i].KeyType
					|| !verifier.Verify(keys[i], SshRotationWire.SignedData(names, connection.SessionId, keys[i].Blob).Span, signatures[i].Span))
				{
					return false;
				}
			}

			return true;
		}

		private async Task RemoveAsync(IReadOnlyList<SshKnownHost> known, List<ReadOnlyMemory<byte>> listed, CancellationToken cancellationToken)
		{
			foreach (SshKnownHost entry in known)
			{
				if (entry.Kind == SshKnownHostKind.Trusted && !Same(entry, _current) && !listed.Exists(blob => Same(entry, blob)))
				{
					await _store.RemoveAsync(entry, cancellationToken).ConfigureAwait(false);
				}
			}
		}

		private static IReadOnlyList<string> Algorithms(string keyType, string negotiated) =>
			keyType == SshRotationWire.RSA_KEY_TYPE ? SshRotationWire.RsaAlgorithms(negotiated) : [keyType];

		private static bool Same(SshKnownHost entry, ReadOnlyMemory<byte> blob) => entry.Key.Blob.Span.SequenceEqual(blob.Span);

		private sealed class Advertisement(Session session, SshRotationNames names) : ISshGlobalRequestHandler
		{
			public string RequestName => names.Advertisement;

			// The advertisement asks for no reply.
			public async ValueTask<SshRequestReply> HandleAsync(ISshConnection connection, SshRequest request, CancellationToken cancellationToken = default)
			{
				await session.LearnAsync(connection, request.Data, names, cancellationToken).ConfigureAwait(false);

				return new SshRequestReply(false, default);
			}
		}
	}
}
