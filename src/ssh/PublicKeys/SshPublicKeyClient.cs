// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Protocol.Packets;

namespace GoldBull.Ssh.PublicKeys;

/// <summary>
/// Manages the keys and certificates of the logged-in user through the public key subsystem.
/// </summary>
/// <remarks>
/// <para>
/// One request is outstanding at a time: a call made while another runs waits for its status. A status other than
/// success is a <see cref="SshPublicKeySubsystemException"/>, and the session stays usable.
/// </para>
/// <para>
/// A request that ends without a status, because it was cancelled, the server closed the channel or the answer broke a
/// limit, leaves the two sides out of step: every later call fails, and a new client has to be opened.
/// </para>
/// <para>
/// Specification: RFC 4819 sections 3 and 4; RFC 7076 sections 4 and 5.
/// </para>
/// </remarks>
public sealed class SshPublicKeyClient : IAsyncDisposable
{
	[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "The semaphore has nothing to release without a wait handle, and disposing it would strand a waiting call.")]
	private readonly SemaphoreSlim _gate = new(1, 1);
	private readonly ISshChannel _channel;
	private readonly int _maximumPacketLength;
	private readonly int _maximumResponseLength;
	private bool _outOfStep;
	private int _disposed;

	private SshPublicKeyClient(ISshChannel channel, int version, int maximumPacketLength, int maximumResponseLength)
	{
		_channel = channel;
		Version = version;
		_maximumPacketLength = maximumPacketLength;
		_maximumResponseLength = maximumResponseLength;
	}

	private delegate T Reading<T>(ref SshDataReader reader);

	/// <summary>Gets the version both sides use.</summary>
	/// <value>The lower of the two versions.</value>
	public int Version { get; }

	/// <summary>Opens a session, starts the subsystem and exchanges versions.</summary>
	/// <param name="connection">The authenticated connection, which the caller keeps.</param>
	/// <param name="options">The settings, or <see langword="null"/> for the defaults.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the client.</returns>
	/// <exception cref="SshPublicKeySubsystemException">
	/// Thrown when the server refuses the subsystem, answers with something other than its version, or has a version
	/// below 2.
	/// </exception>
	public static async ValueTask<SshPublicKeyClient> OpenAsync(ISshConnection connection, SshPublicKeyClientOptions? options = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(connection);
		SshPublicKeyClientOptions settings = options ?? new();
		int asked = settings.Version;
		ArgumentOutOfRangeException.ThrowIfLessThan(asked, 2, nameof(options));
		ArgumentOutOfRangeException.ThrowIfGreaterThan(asked, 3, nameof(options));
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(settings.MaximumPacketLength, nameof(options));
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(settings.MaximumResponseLength, nameof(options));

		ISshChannel channel = await connection.OpenChannelAsync(SshChannelTypes.SESSION, cancellationToken: cancellationToken).ConfigureAwait(false);

		try
		{
			string subsystem = asked >= 3 ? SshPublicKeySubsystemNames.PUBLICKEY_P6R : SshPublicKeySubsystemNames.PUBLICKEY;

			if (!await channel.SendRequestAsync(SshSessionRequests.Subsystem(subsystem), cancellationToken).ConfigureAwait(false))
			{
				throw new SshPublicKeySubsystemException("The server refused the public key subsystem.");
			}

			await SshPublicKeyPackets.WriteAsync(channel.Stream, SshPublicKeyPackets.Version(asked), cancellationToken).ConfigureAwait(false);
			byte[] first = await SshPublicKeyPackets.ReadAsync(channel.Stream, settings.MaximumPacketLength, cancellationToken).ConfigureAwait(false)
				?? throw new SshPublicKeySubsystemException("The server closed the public key subsystem.");
			uint server = ServerVersion(first);

			if (server < 2)
			{
				ArrayBufferWriter<byte> refusal = SshPublicKeyPackets.Status(SshPublicKeyStatus.VersionNotSupported, "Version 2 is the lowest supported.");
				await SshPublicKeyPackets.WriteAsync(channel.Stream, refusal, cancellationToken).ConfigureAwait(false);

				throw new SshPublicKeySubsystemException("The server's version of the public key subsystem is too old.")
				{
					Status = SshPublicKeyStatus.VersionNotSupported,
				};
			}

			return new SshPublicKeyClient(channel, (int)Math.Min(server, (uint)asked), settings.MaximumPacketLength, settings.MaximumResponseLength);
		}
		catch
		{
			await channel.DisposeAsync().ConfigureAwait(false);

			throw;
		}
	}

	/// <summary>Adds a key.</summary>
	/// <param name="key">The key and its attributes. Its owner and expiry are not sent.</param>
	/// <param name="overwrite">Whether to replace a stored key.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when the server confirms.</returns>
	public Task AddAsync(SshAuthorizedKey key, bool overwrite = false, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(key);

		return CommandAsync(Add(SshPublicKeyWireNames.ADD, key.Key.KeyType, key.Key.Blob.Span, overwrite, key.Options), cancellationToken);
	}

	/// <summary>Removes a key.</summary>
	/// <param name="key">The key.</param>
	/// <param name="attributes">Attributes of the request, which only version 3 carries.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when the server confirms.</returns>
	/// <exception cref="InvalidOperationException">Thrown when attributes are given and the version is 2.</exception>
	public Task RemoveAsync(SshPublicKey key, IReadOnlyList<SshAuthorizedKeyOption>? attributes = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(key);
		RequireVersion3(attributes is { Count: > 0 });
		ArrayBufferWriter<byte> request = SshPublicKeyPackets.Start(SshPublicKeyWireNames.REMOVE);
		SshDataWriter writer = new(request);
		writer.WriteString(key.KeyType);
		writer.WriteString(key.Blob.Span);

		if (Version >= 3)
		{
			Write(ref writer, attributes ?? [], critical: true);
		}

		return CommandAsync(request, cancellationToken);
	}

	/// <summary>Lists the user's keys.</summary>
	/// <param name="attributes">Attributes of the request, which only version 3 carries.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the keys.</returns>
	/// <exception cref="InvalidOperationException">Thrown when attributes are given and the version is 2.</exception>
	public Task<IReadOnlyList<SshAuthorizedKey>> ListAsync(IReadOnlyList<SshAuthorizedKeyOption>? attributes = null, CancellationToken cancellationToken = default)
	{
		RequireVersion3(attributes is { Count: > 0 });
		ArrayBufferWriter<byte> request = SshPublicKeyPackets.Start(SshPublicKeyWireNames.LIST);

		if (Version >= 3)
		{
			SshDataWriter writer = new(request);
			Write(ref writer, attributes ?? [], critical: true);
		}

		return ExchangeAsync(request, SshPublicKeyWireNames.PUBLIC_KEY, ReadKey, cancellationToken);
	}

	/// <summary>Lists the attributes the server implements.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the attributes.</returns>
	public Task<IReadOnlyList<SshPublicKeyAttributeSupport>> ListAttributesAsync(CancellationToken cancellationToken = default) =>
		ExchangeAsync(
			SshPublicKeyPackets.Start(SshPublicKeyWireNames.LIST_ATTRIBUTES),
			SshPublicKeyWireNames.ATTRIBUTE,
			static (ref SshDataReader reader) => new SshPublicKeyAttributeSupport(reader.ReadName(), reader.ReadBoolean()),
			cancellationToken);

	/// <summary>Adds a certificate. Version 3 only.</summary>
	/// <param name="certificate">The certificate.</param>
	/// <param name="overwrite">Whether to replace a stored certificate.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when the server confirms.</returns>
	/// <exception cref="InvalidOperationException">Thrown when the version is 2.</exception>
	public Task AddCertificateAsync(SshPublicKeyCertificate certificate, bool overwrite = false, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(certificate);
		RequireVersion3(true);
		SshAuthorizedKeyOption[] attributes =
		[
			new(SshPublicKeyWireNames.NAMESPACE, certificate.Namespace, true),
			.. certificate.Attributes.Where(static attribute => attribute.Name != SshPublicKeyWireNames.NAMESPACE),
		];

		return CommandAsync(
			Add(SshPublicKeyWireNames.ADD_CERTIFICATE, certificate.Format, certificate.Blob.Span, overwrite, attributes),
			cancellationToken);
	}

	/// <summary>Removes a certificate. Version 3 only.</summary>
	/// <param name="certificate">The certificate.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when the server confirms.</returns>
	/// <exception cref="InvalidOperationException">Thrown when the version is 2.</exception>
	public Task RemoveCertificateAsync(SshPublicKeyCertificate certificate, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(certificate);
		RequireVersion3(true);
		ArrayBufferWriter<byte> request = SshPublicKeyPackets.Start(SshPublicKeyWireNames.REMOVE_CERTIFICATE);
		SshDataWriter writer = new(request);
		writer.WriteString(certificate.Format);
		writer.WriteString(certificate.Blob.Span);
		Write(ref writer, [new(SshPublicKeyWireNames.NAMESPACE, certificate.Namespace, false)], critical: false);

		return CommandAsync(request, cancellationToken);
	}

	/// <summary>Lists the user's certificates. Version 3 only.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the certificates.</returns>
	/// <exception cref="InvalidOperationException">Thrown when the version is 2.</exception>
	public Task<IReadOnlyList<SshPublicKeyCertificate>> ListCertificatesAsync(CancellationToken cancellationToken = default)
	{
		RequireVersion3(true);

		return ExchangeAsync(
			SshPublicKeyPackets.Start(SshPublicKeyWireNames.LIST_CERTIFICATES),
			SshPublicKeyWireNames.CERTIFICATE,
			ReadCertificate,
			cancellationToken);
	}

	/// <summary>Lists the namespaces the server has. Version 3 only.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the names.</returns>
	/// <exception cref="InvalidOperationException">Thrown when the version is 2.</exception>
	public Task<IReadOnlyList<string>> ListNamespacesAsync(CancellationToken cancellationToken = default)
	{
		RequireVersion3(true);

		return ExchangeAsync(
			SshPublicKeyPackets.Start(SshPublicKeyWireNames.LIST_NAMESPACES),
			SshPublicKeyWireNames.NAMESPACE,
			static (ref SshDataReader reader) => reader.ReadText(),
			cancellationToken);
	}

	/// <summary>Closes the subsystem's channel.</summary>
	/// <returns>A <see cref="ValueTask"/> that completes when it is closed.</returns>
	public ValueTask DisposeAsync() => Interlocked.Exchange(ref _disposed, 1) == 0 ? _channel.DisposeAsync() : ValueTask.CompletedTask;

	private static uint ServerVersion(byte[] packet)
	{
		SshDataReader reader = new(packet);
		string name = reader.ReadName();

		if (name == SshPublicKeyWireNames.STATUS)
		{
			throw Failure(reader.ReadUInt32());
		}

		return name == SshPublicKeyWireNames.VERSION
			? reader.ReadUInt32()
			: throw new SshPublicKeySubsystemException("The server did not start with its version.");
	}

	// The description the server sends is its own text, so it is not repeated.
	private static SshPublicKeySubsystemException Failure(uint status) =>
		new($"The server answered with status {(SshPublicKeyStatus)status}.") { Status = (SshPublicKeyStatus)status };

	private static ArrayBufferWriter<byte> Add(
		string name,
		string format,
		ReadOnlySpan<byte> blob,
		bool overwrite,
		IReadOnlyList<SshAuthorizedKeyOption> attributes)
	{
		ArrayBufferWriter<byte> request = SshPublicKeyPackets.Start(name);
		SshDataWriter writer = new(request);
		writer.WriteString(format);
		writer.WriteString(blob);
		writer.WriteBoolean(overwrite);
		Write(ref writer, attributes, critical: true);

		return request;
	}

	private static void Write(ref SshDataWriter writer, IReadOnlyList<SshAuthorizedKeyOption> attributes, bool critical)
	{
		writer.WriteUInt32((uint)attributes.Count);

		foreach (SshAuthorizedKeyOption attribute in attributes)
		{
			writer.WriteString(attribute.Name);
			writer.WriteString(attribute.Value);

			if (critical)
			{
				writer.WriteBoolean(attribute.IsCritical);
			}
		}
	}

	// A listed attribute carries no critical flag. The count is the server's, so nothing is set aside for it up front.
	private static List<SshAuthorizedKeyOption> ReadAttributes(ref SshDataReader reader)
	{
		uint count = reader.ReadUInt32();
		List<SshAuthorizedKeyOption> attributes = [];

		for (uint index = 0; index < count; index++)
		{
			attributes.Add(new SshAuthorizedKeyOption(reader.ReadName(), reader.ReadText(), false));
		}

		return attributes;
	}

	private static SshAuthorizedKey ReadKey(ref SshDataReader reader)
	{
		SshPublicKey key = new() { KeyType = reader.ReadName(), Blob = reader.ReadString().ToArray() };

		return new SshAuthorizedKey { Key = key, Options = ReadAttributes(ref reader) };
	}

	private static SshPublicKeyCertificate ReadCertificate(ref SshDataReader reader)
	{
		string format = reader.ReadName();
		byte[] blob = reader.ReadString().ToArray();
		List<SshAuthorizedKeyOption> attributes = ReadAttributes(ref reader);
		string certificateNamespace = attributes.FirstOrDefault(static attribute => attribute.Name == SshPublicKeyWireNames.NAMESPACE).Value
			?? throw new SshPublicKeySubsystemException("A listed certificate has no namespace.");
		attributes.RemoveAll(static attribute => attribute.Name == SshPublicKeyWireNames.NAMESPACE);

		return new SshPublicKeyCertificate { Format = format, Blob = blob, Namespace = certificateNamespace, Attributes = attributes };
	}

	// Takes one packet of an answer: the status, which ends it, or one more entry.
	private static uint? Take<T>(byte[] packet, string? entryName, Reading<T>? read, List<T> entries)
	{
		SshDataReader reader = new(packet);
		string name = reader.ReadName();

		if (name == SshPublicKeyWireNames.STATUS)
		{
			return reader.ReadUInt32();
		}

		if (read is null || name != entryName)
		{
			throw new SshPublicKeySubsystemException("The server sent a packet the request does not call for.");
		}

		entries.Add(read(ref reader));

		return null;
	}

	private void RequireVersion3(bool needed)
	{
		if (needed && Version < 3)
		{
			throw new InvalidOperationException("This needs version 3 of the public key subsystem.");
		}
	}

	private Task<IReadOnlyList<object>> CommandAsync(ArrayBufferWriter<byte> request, CancellationToken cancellationToken) =>
		ExchangeAsync<object>(request, null, null, cancellationToken);

	private async Task<IReadOnlyList<T>> ExchangeAsync<T>(
		ArrayBufferWriter<byte> request,
		string? entryName,
		Reading<T>? read,
		CancellationToken cancellationToken)
	{
		await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);

		try
		{
			ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

			if (_outOfStep)
			{
				throw new SshPublicKeySubsystemException("An earlier request did not finish, so this client cannot be used.");
			}

			_outOfStep = true;
			await SshPublicKeyPackets.WriteAsync(_channel.Stream, request, cancellationToken).ConfigureAwait(false);
			List<T> entries = [];
			long received = 0;

			while (true)
			{
				byte[] packet = await SshPublicKeyPackets.ReadAsync(_channel.Stream, _maximumPacketLength, cancellationToken).ConfigureAwait(false)
					?? throw new SshPublicKeySubsystemException("The server closed the public key subsystem.");
				received += packet.Length;

				if (received > _maximumResponseLength)
				{
					throw new SshPublicKeySubsystemException("The server's answer is longer than the limit.");
				}

				if (Take(packet, entryName, read, entries) is uint status)
				{
					_outOfStep = false;

					return status == 0 ? entries : throw Failure(status);
				}
			}
		}
		finally
		{
			_gate.Release();
		}
	}
}
