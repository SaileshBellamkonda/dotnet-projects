// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>
/// One NETCONF session over a duplex stream, from the <c>hello</c> exchange to its end. It owns the stream.
/// </summary>
/// <remarks>
/// <para>Specification: RFC 6241 section 8.1 and RFC 6242 sections 3 and 4.</para>
/// <para>
/// A send or a receive that does not complete, for whatever reason, leaves the position in the stream unknown: the session is then <see cref="IsBroken"/>, its stream is disposed and it is not used again. One caller at a time
/// sends and receives.
/// </para>
/// </remarks>
internal sealed partial class NetConfSession : IAsyncDisposable, INetConfExchange
{
	private readonly Stream _stream;

	private readonly NetConfFrameReader _reader;

	private readonly NetConfOptions _options;

	private readonly TimeProvider _timeProvider;

	private readonly INetConfExchange _exchange;

	// The persist tokens that this session has sent, which no transcript may hold.
	private readonly HashSet<string> _secretTokens = new(StringComparer.Ordinal);

	private NetConfSession(
		Stream stream, NetConfFrameReader reader, uint sessionId, NetConfCapabilities capabilities, NetConfOptions options, TimeProvider timeProvider, INetConfExchange? exchange = null)
	{
		_exchange = exchange ?? this;
		_options = options;
		_timeProvider = timeProvider;
		_stream = stream;
		_reader = reader;
		SessionId = sessionId;
		Capabilities = capabilities;
	}

	/// <summary>Makes a session whose requests are answered by an exchange instead of a stream, as a replay of a recording does.</summary>
	/// <param name="exchange">What answers.</param>
	/// <param name="capabilities">What the recorded server said it can do.</param>
	/// <param name="options">The limits.</param>
	/// <param name="timeProvider">The clock.</param>
	/// <returns>The session.</returns>
	internal static NetConfSession Over(INetConfExchange exchange, NetConfCapabilities capabilities, NetConfOptions options, TimeProvider timeProvider) =>
		new(Stream.Null, new NetConfFrameReader(Stream.Null, options.MaxMessageBytes), sessionId: 1, capabilities, options, timeProvider, exchange);

	/// <summary>Gets the framing that the <c>hello</c> exchange settled.</summary>
	internal NetConfFraming Framing => _reader.Framing;

	/// <summary>Gets the identifier that the server gave the session.</summary>
	internal uint SessionId { get; }

	/// <summary>Gets what the server said it can do.</summary>
	internal NetConfCapabilities Capabilities { get; }

	/// <summary>Gets a value indicating whether the session can no longer be used, so that no pool may hand it out again.</summary>
	internal bool IsBroken { get; private set; }

	/// <summary>Sends one message.</summary>
	/// <param name="message">The message.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that ends when the message is written.</returns>
	/// <exception cref="DeviceConnectionException">The session is broken or the stream failed.</exception>
	internal async Task SendAsync(ReadOnlyMemory<byte> message, CancellationToken cancellationToken = default)
	{
		ThrowIfBroken();
		bool sent = false;
		try
		{
			await NetConfFrameWriter.WriteAsync(_stream, message, Framing, cancellationToken).ConfigureAwait(false);
			sent = true;
		}
		catch (Exception ex) when (ex is IOException or ObjectDisposedException)
		{
			throw new DeviceConnectionException("The NETCONF stream failed while a message was sent.");
		}
		finally
		{
			if (!sent)
			{
				await BreakAsync().ConfigureAwait(false);
			}
		}
	}

	/// <summary>Receives the next message.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the message.</returns>
	/// <exception cref="DeviceConnectionException">The session is broken, or the stream failed or ended.</exception>
	/// <exception cref="DeviceProtocolException">The server broke the framing.</exception>
	/// <exception cref="DeviceOutputLimitExceededException">The message is longer than the limit.</exception>
	internal async Task<byte[]> ReceiveAsync(CancellationToken cancellationToken = default)
	{
		ThrowIfBroken();
		byte[]? message = null;
		try
		{
			message = await _reader.ReadMessageAsync(cancellationToken).ConfigureAwait(false);
			return message ?? throw new DeviceConnectionException("The NETCONF server closed the stream.");
		}
		finally
		{
			if (message is null)
			{
				await BreakAsync().ConfigureAwait(false);
			}
		}
	}

	/// <inheritdoc/>
	async Task<byte[]> INetConfExchange.SendAsync(ReadOnlyMemory<byte> request, CancellationToken cancellationToken)
	{
		await SendAsync(request, cancellationToken).ConfigureAwait(false);
		return await ReceiveAsync(cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Disposes the stream of the session.</summary>
	/// <returns>A <see cref="ValueTask"/> that ends when the stream is disposed.</returns>
	public ValueTask DisposeAsync() => _stream.DisposeAsync();

	private ValueTask BreakAsync()
	{
		IsBroken = true;
		return _stream.DisposeAsync();
	}

	private void ThrowIfBroken()
	{
		if (IsBroken)
		{
			throw new DeviceConnectionException("The NETCONF session is broken.");
		}
	}
}
