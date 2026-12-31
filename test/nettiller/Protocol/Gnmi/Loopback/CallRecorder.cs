// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.NetTiller.Testing;

using Google.Protobuf;

using Grpc.Core;
using Grpc.Core.Interceptors;

namespace GoldBull.NetTiller.Protocol.Gnmi.Loopback;

/// <summary>
/// One call that reached the device.
/// </summary>
/// <param name="Method">The full name of the method, for example <c>/gnmi.gNMI/Get</c>.</param>
/// <param name="Metadata">The headers of the request, which hold the metadata the client sent.</param>
/// <param name="ClientCertificateThumbprint">The thumbprint of the certificate the client presented, or <see langword="null"/>.</param>
internal sealed record RecordedCall(string Method, IReadOnlyList<KeyValuePair<string, string>> Metadata, string? ClientCertificateThumbprint);

/// <summary>
/// One message a client sent.
/// </summary>
/// <param name="Method">The full name of the method that received it.</param>
/// <param name="Message">The message.</param>
internal sealed record RecordedMessage(string Method, IMessage Message);

/// <summary>
/// What reached a loopback device: its connections, its calls and the messages of the calls. A call is one request of the base class and so is each message of a request stream, so a device that
/// nothing reached counts no byte and a message on an open call is noticed. The bytes are those of the texts of the requests, not the octets of the connection.
/// </summary>
internal sealed class CallRecorder : LoopbackDeviceBase
{
	private readonly Lock _state = new();

	private readonly List<RecordedCall> _calls = [];

	private readonly List<RecordedMessage> _messages = [];

	/// <summary>Gets the calls, in the order they arrived.</summary>
	public IReadOnlyList<RecordedCall> Calls
	{
		get
		{
			lock (_state)
			{
				return [.. _calls];
			}
		}
	}

	/// <summary>Gets the messages, in the order they arrived.</summary>
	public IReadOnlyList<RecordedMessage> Messages
	{
		get
		{
			lock (_state)
			{
				return [.. _messages];
			}
		}
	}

	/// <summary>Counts a connection.</summary>
	public void Connected() => NoteConnection();

	/// <summary>Records a call.</summary>
	/// <param name="call">The call.</param>
	public void Called(RecordedCall call)
	{
		lock (_state)
		{
			_calls.Add(call);
		}

		NoteRequest(call.Method);
	}

	/// <summary>Records a message.</summary>
	/// <param name="method">The method that received it.</param>
	/// <param name="message">The message.</param>
	public void Received(string method, IMessage message)
	{
		lock (_state)
		{
			_messages.Add(new RecordedMessage(method, message));
		}
	}

	/// <summary>Records a message of a request stream and counts it as a request.</summary>
	/// <param name="method">The method that received it.</param>
	/// <param name="message">The message.</param>
	public void Streamed(string method, IMessage message)
	{
		Received(method, message);
		NoteRequest($"{method} {message}");
	}
}

/// <summary>
/// Records every message of every method, the first one of a unary call and each one of a request stream.
/// </summary>
/// <param name="recorder">The recorder of the device.</param>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The gRPC server creates it.")]
internal sealed class RecordingInterceptor(CallRecorder recorder) : Interceptor
{
	/// <inheritdoc/>
	public override Task<TResponse> UnaryServerHandler<TRequest, TResponse>(TRequest request, ServerCallContext context, UnaryServerMethod<TRequest, TResponse> continuation)
	{
		Record(request, context);
		return continuation(request, context);
	}

	/// <inheritdoc/>
	public override Task ServerStreamingServerHandler<TRequest, TResponse>(TRequest request, IServerStreamWriter<TResponse> responseStream, ServerCallContext context, ServerStreamingServerMethod<TRequest, TResponse> continuation)
	{
		Record(request, context);
		return continuation(request, responseStream, context);
	}

	/// <inheritdoc/>
	public override Task<TResponse> ClientStreamingServerHandler<TRequest, TResponse>(IAsyncStreamReader<TRequest> requestStream, ServerCallContext context, ClientStreamingServerMethod<TRequest, TResponse> continuation) =>
		continuation(new RecordingReader<TRequest>(requestStream, message => recorder.Streamed(context.Method, (IMessage)message)), context);

	/// <inheritdoc/>
	public override Task DuplexStreamingServerHandler<TRequest, TResponse>(IAsyncStreamReader<TRequest> requestStream, IServerStreamWriter<TResponse> responseStream, ServerCallContext context, DuplexStreamingServerMethod<TRequest, TResponse> continuation) =>
		continuation(new RecordingReader<TRequest>(requestStream, message => recorder.Streamed(context.Method, (IMessage)message)), responseStream, context);

	private void Record(object request, ServerCallContext context) => recorder.Received(context.Method, (IMessage)request);

	private sealed class RecordingReader<T>(IAsyncStreamReader<T> inner, Action<T> record) : IAsyncStreamReader<T>
	{
		public T Current => inner.Current;

		public async Task<bool> MoveNext(CancellationToken cancellationToken)
		{
			bool more = await inner.MoveNext(cancellationToken).ConfigureAwait(false);
			if (more)
			{
				record(inner.Current);
			}

			return more;
		}
	}
}
