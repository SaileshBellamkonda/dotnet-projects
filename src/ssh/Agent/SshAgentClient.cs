// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Net.Sockets;
using System.Text;

namespace GoldBull.Ssh.Agent;

/// <summary>
/// The client of an agent: it lists the keys the agent holds and has the agent sign with them.
/// </summary>
/// <remarks>
/// <para>
/// It connects when first used and sends one request at a time. A reply that is too long, too late or damaged, a lost
/// connection and a request the caller cancels close the connection; the next request connects again. A request the
/// agent refuses keeps it. The time limit covers connecting as well, and applies to a connector or connection that pays
/// no attention to its cancellation token. All members are safe to call from several threads at once.
/// </para>
/// <para>
/// Everything the agent sends is checked against the limits of <see cref="SshAgentClientOptions"/> before memory is
/// taken for it.
/// </para>
/// <para>
/// Specification: RFC 9987 sections 3 and 5.
/// </para>
/// </remarks>
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "It is disposable, asynchronously only.")]
[SuppressMessage("Reliability", "CA2213:Disposable fields should be disposed", Justification = "Neither field holds a system handle, and a request may still use them.")]
public sealed class SshAgentClient : IAsyncDisposable
{
	// The longest a timer can be set for.
	private static readonly TimeSpan LongestTimeout = TimeSpan.FromMilliseconds(int.MaxValue);

	private readonly ISshAgentConnector _connector;
	private readonly TimeSpan _timeout;
	private readonly TimeProvider _time;
	private readonly int _maximumIdentities;
	private readonly int _maximumLength;

	// Neither is disposed: a request may still be on its way out when the client is, and neither holds a system handle.
	private readonly SemaphoreSlim _turn = new(1, 1);
	private readonly CancellationTokenSource _disposing = new();

	private ISshDuplex? _connection;

	/// <summary>Initializes a new instance of the <see cref="SshAgentClient"/> class.</summary>
	/// <param name="connector">What reaches the agent.</param>
	/// <param name="options">The limits, or <see langword="null"/> for the defaults.</param>
	/// <exception cref="ArgumentNullException">
	/// Thrown when <paramref name="connector"/> or the clock of <paramref name="options"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// Thrown when the reply timeout is not positive or is longer than a timer can be set for, the number of identities is
	/// negative, or the message length is not positive or is longer than an array can be.
	/// </exception>
	public SshAgentClient(ISshAgentConnector connector, SshAgentClientOptions? options = null)
	{
		ArgumentNullException.ThrowIfNull(connector);
		options ??= new SshAgentClientOptions();
		ArgumentNullException.ThrowIfNull(options.TimeProvider, nameof(options));
		ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(options.ReplyTimeout, TimeSpan.Zero, nameof(options));
		ArgumentOutOfRangeException.ThrowIfGreaterThan(options.ReplyTimeout, LongestTimeout, nameof(options));
		ArgumentOutOfRangeException.ThrowIfNegative(options.MaximumIdentities, nameof(options));
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaximumMessageLength, nameof(options));
		ArgumentOutOfRangeException.ThrowIfGreaterThan(options.MaximumMessageLength, Array.MaxLength, nameof(options));

		_connector = connector;
		_timeout = options.ReplyTimeout;
		_time = options.TimeProvider;
		_maximumIdentities = options.MaximumIdentities;
		_maximumLength = options.MaximumMessageLength;
	}

	/// <summary>Gets the keys the agent holds.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns a signer for each key, in the order of the agent. They work as long
	/// as this client is not disposed.
	/// </returns>
	/// <exception cref="SshKeyException">
	/// Thrown with <see cref="SshKeyFailure.DeviceUnavailable"/> when the agent cannot be reached or does not answer in
	/// time, with <see cref="SshKeyFailure.LimitExceeded"/> for a reply or a number of keys above the limits, with
	/// <see cref="SshKeyFailure.Malformed"/> for a damaged reply and with <see cref="SshKeyFailure.Unspecified"/> when the
	/// agent refuses.
	/// </exception>
	/// <exception cref="ObjectDisposedException">Thrown when the client is or gets disposed.</exception>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is cancelled.</exception>
	public async ValueTask<IReadOnlyList<SshAgentIdentity>> GetIdentitiesAsync(CancellationToken cancellationToken = default)
	{
		byte[] request = [0, 0, 0, 1, SshAgentMessages.REQUEST_IDENTITIES];

		return await ExchangeAsync(request, SshAgentMessages.IDENTITIES_ANSWER, ReadIdentities, cancellationToken).ConfigureAwait(false)
			?? throw new SshKeyException("The agent refused to list its keys.");
	}

	/// <summary>Closes the connection to the agent.</summary>
	/// <returns>A <see cref="ValueTask"/> that completes when it is closed.</returns>
	/// <remarks>A request that waits for the agent is given up.</remarks>
	public async ValueTask DisposeAsync()
	{
		if (_disposing.IsCancellationRequested)
		{
			return;
		}

		await _disposing.CancelAsync().ConfigureAwait(false);
		await _turn.WaitAsync().ConfigureAwait(false);

		try
		{
			await CloseAsync().ConfigureAwait(false);
		}
		finally
		{
			_turn.Release();
		}
	}

	internal async ValueTask<ReadOnlyMemory<byte>> SignAsync(
		ReadOnlyMemory<byte> key,
		string algorithm,
		ReadOnlyMemory<byte> data,
		CancellationToken cancellationToken)
	{
		uint flags = algorithm switch
		{
			SshPublicKeyAlgorithmNames.RSA_SHA2_256 => SshAgentMessages.RSA_SHA2_256_FLAG,
			SshPublicKeyAlgorithmNames.RSA_SHA2_512 => SshAgentMessages.RSA_SHA2_512_FLAG,
			_ => 0,
		};

		ArrayBufferWriter<byte> output = new();
		SshDataWriter writer = new(output);
		writer.WriteUInt32(0);
		writer.WriteByte(SshAgentMessages.SIGN_REQUEST);
		writer.WriteString(key.Span);
		writer.WriteString(data.Span);
		writer.WriteUInt32(flags);

		byte[] request = output.WrittenSpan.ToArray();
		BinaryPrimitives.WriteInt32BigEndian(request, request.Length - sizeof(int));

		return await ExchangeAsync(request, SshAgentMessages.SIGN_RESPONSE, contents => ReadSignature(contents, algorithm), cancellationToken)
			.ConfigureAwait(false)
			?? throw new SshKeyException("The agent refused to sign.");
	}

	private static SshKeyException Damaged(string message, Exception? cause = null) =>
		new(message, cause) { Failure = SshKeyFailure.Malformed };

	private static SshKeyException TooMuch(string message) => new(message) { Failure = SshKeyFailure.LimitExceeded };

	private static SshKeyException Unavailable(string message, Exception? cause = null) =>
		new(message, cause) { Failure = SshKeyFailure.DeviceUnavailable };

	// The name of the signature has to be the one asked for: an agent that ignores a flag would sign with SHA-1.
	private static byte[] ReadSignature(ReadOnlyMemory<byte> contents, string algorithm)
	{
		SshDataReader reader = new(contents.Span);
		ReadOnlySpan<byte> signature = reader.ReadString();

		if (reader.Remaining != 0 || new SshDataReader(signature).ReadName() != algorithm)
		{
			throw Damaged("The agent did not answer with a signature of the algorithm asked for.");
		}

		return signature.ToArray();
	}

	private SshAgentIdentity[] ReadIdentities(ReadOnlyMemory<byte> contents)
	{
		SshDataReader reader = new(contents.Span);
		uint count = reader.ReadUInt32();

		// A key takes two length fields at least, so a count the reply cannot hold is refused before it sizes anything.
		if (count > (uint)(reader.Remaining / (2 * sizeof(uint))))
		{
			throw Damaged("The agent lists more keys than its reply holds.");
		}

		if (count > _maximumIdentities)
		{
			throw TooMuch("The agent holds more keys than the limit allows.");
		}

		SshAgentIdentity[] identities = new SshAgentIdentity[count];

		for (int index = 0; index < identities.Length; index++)
		{
			byte[] blob = reader.ReadString().ToArray();
			string comment = Encoding.UTF8.GetString(reader.ReadString());
			string type = new SshDataReader(blob).ReadName();

			if (type.Length == 0)
			{
				throw Damaged("A key of the agent names no type.");
			}

			identities[index] = new SshAgentIdentity(this, new SshPublicKey { KeyType = type, Blob = blob }, comment);
		}

		return reader.Remaining == 0 ? identities : throw Damaged("The list of the agent goes on after its last key.");
	}

	// Sends one request and reads its reply. Null is a refusal. The connection is kept only after a whole, sound reply.
	private async ValueTask<T?> ExchangeAsync<T>(
		byte[] request,
		byte answer,
		Func<ReadOnlyMemory<byte>, T> read,
		CancellationToken cancellationToken)
		where T : class
	{
		ObjectDisposedException.ThrowIf(_disposing.IsCancellationRequested, this);

		using CancellationTokenSource given = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _disposing.Token);

		try
		{
			await _turn.WaitAsync(given.Token).ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			ObjectDisposedException.ThrowIf(_disposing.IsCancellationRequested, this);
			cancellationToken.ThrowIfCancellationRequested();

			throw;
		}

		bool kept = false;

		try
		{
			using CancellationTokenSource limit = new(_timeout, _time);
			using CancellationTokenSource either = CancellationTokenSource.CreateLinkedTokenSource(given.Token, limit.Token);

			try
			{
				byte[] reply = await AskAsync(request, either.Token).ConfigureAwait(false);

				if (reply[0] == SshAgentMessages.FAILURE)
				{
					kept = true;

					return null;
				}

				if (reply[0] != answer)
				{
					throw Damaged("The agent answered with a message of another kind.");
				}

				T result;

				try
				{
					result = read(reply.AsMemory(1));
				}
				catch (SshException exception) when (exception is not SshKeyException)
				{
					throw Damaged("The reply of the agent is damaged.", exception);
				}

				kept = true;

				return result;
			}
			catch (Exception) when (either.IsCancellationRequested)
			{
				// Whatever a connection says when it is given up, the reason is the token.
				ObjectDisposedException.ThrowIf(_disposing.IsCancellationRequested, this);
				cancellationToken.ThrowIfCancellationRequested();

				throw Unavailable("The agent did not answer in time.");
			}
			catch (Exception exception) when (exception is IOException or SocketException or UnauthorizedAccessException
				or (SshException and not SshKeyException))
			{
				throw Unavailable("The agent cannot be reached.", exception);
			}
		}
		finally
		{
			// The turn is given back also when closing a connection of the caller's own throws.
			try
			{
				if (!kept)
				{
					await CloseAsync().ConfigureAwait(false);
				}
			}
			finally
			{
				_turn.Release();
			}
		}
	}

	private async Task<byte[]> AskAsync(byte[] request, CancellationToken cancellationToken)
	{
		_connection ??= await ConnectAsync(cancellationToken).ConfigureAwait(false);

		Task<byte[]> talking = TalkAsync(_connection.Stream, request, cancellationToken);

		try
		{
			// Closing the connection, which follows, ends whatever a stream that ignores the token is still doing.
			return await talking.WaitAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			_ = talking.ContinueWith(
				static task => _ = task.Exception,
				CancellationToken.None,
				TaskContinuationOptions.OnlyOnFaulted,
				TaskScheduler.Default);

			throw;
		}
	}

	private async Task<ISshDuplex> ConnectAsync(CancellationToken cancellationToken)
	{
		Task<ISshDuplex> connecting = _connector.ConnectAsync(cancellationToken).AsTask();

		try
		{
			return await connecting.WaitAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			_ = DisposeLateAsync(connecting);

			throw;
		}
	}

	// Nobody waits for the connection any more: one that still comes is disposed, a failure is only observed.
	private static async Task DisposeLateAsync(Task<ISshDuplex> connecting)
	{
		await ((Task)connecting).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

		if (connecting.IsCompletedSuccessfully)
		{
			ISshDuplex late = await connecting.ConfigureAwait(false);
			await late.DisposeAsync().ConfigureAwait(false);
		}
		else
		{
			_ = connecting.Exception;
		}
	}

	private async Task<byte[]> TalkAsync(Stream stream, byte[] request, CancellationToken cancellationToken)
	{
		await stream.WriteAsync(request, cancellationToken).ConfigureAwait(false);
		await stream.FlushAsync(cancellationToken).ConfigureAwait(false);

		byte[] prefix = new byte[sizeof(uint)];
		int read = await stream.ReadAtLeastAsync(prefix, prefix.Length, throwOnEndOfStream: false, cancellationToken).ConfigureAwait(false);

		if (read == 0)
		{
			throw Unavailable("The agent closed the connection without an answer.");
		}

		if (read < prefix.Length)
		{
			throw Damaged("The reply of the agent ends early.");
		}

		uint length = BinaryPrimitives.ReadUInt32BigEndian(prefix);

		if (length == 0)
		{
			throw Damaged("The agent sent an empty message.");
		}

		if (length > (uint)_maximumLength)
		{
			throw TooMuch("The reply of the agent is longer than the limit allows.");
		}

		byte[] reply = new byte[length];
		read = await stream.ReadAtLeastAsync(reply, reply.Length, throwOnEndOfStream: false, cancellationToken).ConfigureAwait(false);

		return read == reply.Length ? reply : throw Damaged("The reply of the agent ends early.");
	}

	private async ValueTask CloseAsync()
	{
		if (_connection is not { } connection)
		{
			return;
		}

		_connection = null;

		try
		{
			await connection.DisposeAsync().ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is IOException or SocketException or SshException)
		{
			// The connection is being given up, so what goes wrong in closing it changes nothing.
		}
	}
}
