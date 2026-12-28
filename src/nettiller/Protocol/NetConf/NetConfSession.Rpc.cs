// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Xml;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <content>Requests and their replies (RFC 6241 sections 4 and 7.8).</content>
internal sealed partial class NetConfSession
{
	private const string UNASKED = "The NETCONF server sent a message that no request asked for.";

	// How long close-session waits: the session ends with its stream whatever the server says.
	private static readonly TimeSpan _closeBound = TimeSpan.FromSeconds(5);

	// One request is outstanding at a time (RFC 6241 section 4.5); the wait handle is never asked for, so there is nothing to dispose.
	[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "A caller may still wait on it when the session is disposed, and it holds no handle.")]
	private readonly SemaphoreSlim _turn = new(1, 1);

	private readonly NetConfMessageId _messageIds = new();

	/// <summary>Sends one request and returns the reply that echoes its id. The request is never sent again.</summary>
	/// <param name="operation">Writes the element of the operation inside <c>rpc</c>.</param>
	/// <param name="changes">Whether the operation changes the device, so that a reply that does not come leaves its state unknown.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the reply.</returns>
	/// <exception cref="DeviceReadTimeoutException">No reply came within <see cref="NetConfOptions.RequestTimeout"/>.</exception>
	/// <exception cref="DeviceProtocolException">The message that came is not the reply to the request.</exception>
	/// <exception cref="DeviceConnectionException">The session is broken, or the stream failed or ended.</exception>
	/// <exception cref="DeviceOutputLimitExceededException">The reply is longer than the limit.</exception>
	internal Task<NetConfReply> SendRpcAsync(Action<XmlWriter> operation, bool changes = false, CancellationToken cancellationToken = default) =>
		SendRpcAsync(operation, changes, writing: null, cancellationToken);

	// writing runs immediately before the first byte of an operation that changes the device.
	private async Task<NetConfReply> SendRpcAsync(Action<XmlWriter> operation, bool changes, Action? writing, CancellationToken cancellationToken)
	{
		await _turn.WaitAsync(cancellationToken).ConfigureAwait(false);
		try
		{
			return await ExchangeRpcAsync(operation, changes, writing, _options.RequestTimeout, cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			_ = _turn.Release();
		}
	}

	/// <summary>Ends the session with <c>close-session</c> within a bound and disposes the stream. It does not throw.</summary>
	/// <returns>A <see cref="ValueTask"/> that ends when the stream is disposed.</returns>
	internal async ValueTask CloseAsync()
	{
		// A request that is still out keeps the turn; the stream is then only disposed.
		if (!IsBroken && await _turn.WaitAsync(TimeSpan.Zero).ConfigureAwait(false))
		{
			try
			{
				TimeSpan bound = _options.RequestTimeout < _closeBound ? _options.RequestTimeout : _closeBound;
				_ = await ExchangeRpcAsync(static writer => WriteElement(writer, "close-session"), changes: false, writing: null, bound, CancellationToken.None).ConfigureAwait(false);
			}
			catch (NetTillerException)
			{
				// The session ends with its stream.
			}
			finally
			{
				IsBroken = true;
				_ = _turn.Release();
			}
		}

		await DisposeAsync().ConfigureAwait(false);
	}

	private static void WriteElement(XmlWriter writer, string name)
	{
		writer.WriteStartElement(name, NetConfNamespaces.BASE);
		writer.WriteEndElement();
	}

	private async Task<NetConfReply> ExchangeRpcAsync(Action<XmlWriter> operation, bool changes, Action? writing, TimeSpan bound, CancellationToken cancellationToken)
	{
		ThrowIfBroken();
		string messageId = _messageIds.Next();
		byte[] request = NetConfXmlWriterFactory.Rpc(messageId, operation);

		if (_reader.HasBufferedContent)
		{
			await BreakAsync().ConfigureAwait(false);
			throw new DeviceProtocolException(UNASKED);
		}

		NetConfTranscriptRecorder? transcript = NetConfTranscriptRecorder.Current;
		transcript?.Request(messageId, request, Capabilities, _secretTokens, _options.MaxMessageBytes);

		using CancellationTokenSource timeout = new(bound, _timeProvider);
		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
		bool answered = false;
		try
		{
			writing?.Invoke();
			byte[] message = await _exchange.SendAsync(request, limit.Token).ConfigureAwait(false);
			transcript?.Reply(messageId, message, _secretTokens, _options.MaxMessageBytes);
			NetConfReply reply = NetConfReply.Parse(message, _options.MaxMessageBytes);
			if (reply.MessageId != messageId)
			{
				throw new DeviceProtocolException(UNASKED);
			}

			answered = true;
			return reply;
		}
		catch (OperationCanceledException) when (timeout.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
		{
			DeviceStateImpact impact = changes ? DeviceStateImpact.Unknown : DeviceStateImpact.None;
			DeviceReadTimeoutException late = new("The NETCONF server did not reply in time.") { DeviceStateImpact = impact };
			transcript?.Failed(messageId, late.FailureKind);
			throw late;
		}
		catch (NetTillerException ex)
		{
			transcript?.Failed(messageId, ex.FailureKind);
			throw;
		}
		finally
		{
			if (!answered)
			{
				await BreakAsync().ConfigureAwait(false);
			}
		}
	}
}
