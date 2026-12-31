// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

using Google.Protobuf;

using Grpc.Core;

namespace GoldBull.NetTiller.Protocol.Gnmi.Loopback;

/// <summary>
/// The full names of the methods a script can name.
/// </summary>
internal static class LoopbackMethods
{
	public const string CAPABILITIES = "/gnmi.gNMI/Capabilities";

	public const string GET = "/gnmi.gNMI/Get";

	public const string SET = "/gnmi.gNMI/Set";

	public const string SUBSCRIBE = "/gnmi.gNMI/Subscribe";

	public const string SYSTEM_TIME = "/gnoi.system.System/Time";

	public const string SYSTEM_REBOOT = "/gnoi.system.System/Reboot";

	public const string SYSTEM_REBOOT_STATUS = "/gnoi.system.System/RebootStatus";

	public const string SYSTEM_CANCEL_REBOOT = "/gnoi.system.System/CancelReboot";

	public const string FILE_STAT = "/gnoi.file.File/Stat";

	public const string FILE_REMOVE = "/gnoi.file.File/Remove";

	public const string FILE_TRANSFER_TO_REMOTE = "/gnoi.file.File/TransferToRemote";

	public const string OS_ACTIVATE = "/gnoi.os.OS/Activate";

	public const string OS_VERIFY = "/gnoi.os.OS/Verify";

	public const string FACTORY_RESET_START = "/gnoi.factory_reset.FactoryReset/Start";
}

/// <summary>
/// What the device does for one call instead of answering from its own state. The parts combine: a delay comes first, then a cut connection, then a status, then a message.
/// </summary>
internal sealed record ScriptedReply
{
	/// <summary>Gets how long the device waits before it goes on; the wait ends when the client gives up.</summary>
	public TimeSpan Delay { get; init; }

	/// <summary>Gets a value indicating whether the device cuts the connection.</summary>
	public bool Abort { get; init; }

	/// <summary>Gets the status the call ends with, or <see langword="null"/> for success.</summary>
	public Status? Status { get; init; }

	/// <summary>Gets the trailers of the status, for example the status details.</summary>
	public Metadata? Trailers { get; init; }

	/// <summary>Gets the reply, of the reply type of the method.</summary>
	public IMessage? Message { get; init; }

	/// <summary>Gets octets that are sent as the reply message as they are, to play a device that answers with something else than the message of the method. The request of such a call is not recorded as a message.</summary>
	public ReadOnlyMemory<byte> RawMessage { get; init; }
}

/// <summary>
/// The replies that are waiting, a queue for each method.
/// </summary>
internal sealed class ReplyScript
{
	private readonly ConcurrentDictionary<string, ConcurrentQueue<ScriptedReply>> _queues = new(StringComparer.Ordinal);

	/// <summary>Adds the reply of one further call of a method.</summary>
	/// <param name="method">The full name of the method.</param>
	/// <param name="reply">The reply.</param>
	public void Enqueue(string method, ScriptedReply reply) => _queues.GetOrAdd(method, static _ => new()).Enqueue(reply);

	/// <summary>Takes the reply that is next for a method, when it sends octets as they are.</summary>
	/// <param name="method">The full name of the method.</param>
	/// <param name="message">The octets, when the method answers <see langword="true"/>.</param>
	/// <returns><see langword="false"/> when the next reply is not octets or there is none.</returns>
	public bool TryTakeRaw(string method, out ReadOnlyMemory<byte> message)
	{
		if (_queues.TryGetValue(method, out ConcurrentQueue<ScriptedReply>? queue) && queue.TryPeek(out ScriptedReply? next) && !next.RawMessage.IsEmpty && queue.TryDequeue(out next))
		{
			message = next.RawMessage;
			return true;
		}

		message = default;
		return false;
	}

	/// <summary>Answers a call with the reply that is next for its method, or with the state of the device when there is none.</summary>
	/// <typeparam name="TReply">The reply type of the method.</typeparam>
	/// <param name="context">The call.</param>
	/// <param name="fallback">The answer of the device itself.</param>
	/// <returns>The reply.</returns>
	/// <exception cref="RpcException">The script ends the call with a status, or cuts the connection.</exception>
	public async Task<TReply> AnswerAsync<TReply>(ServerCallContext context, Func<TReply> fallback)
		where TReply : class, IMessage
	{
		if (!_queues.TryGetValue(context.Method, out ConcurrentQueue<ScriptedReply>? queue) || !queue.TryDequeue(out ScriptedReply? reply))
		{
			return fallback();
		}

		if (reply.Delay > TimeSpan.Zero)
		{
			await Task.Delay(reply.Delay, context.CancellationToken).ConfigureAwait(false);
		}

		if (reply.Abort)
		{
			context.GetHttpContext().Abort();
			throw new RpcException(new Status(StatusCode.Unavailable, "The script cuts the connection."));
		}

		if (reply.Status is { } status)
		{
			throw new RpcException(status, reply.Trailers ?? []);
		}

		return reply.Message is null ? fallback() : (TReply)reply.Message;
	}
}

/// <summary>
/// The gNMI service of the device: the script first, and without one a fixed set of capabilities and a few values to get. Set and Subscribe answer that they are not implemented until a script says otherwise; Subscribe reads the first request before it answers.
/// </summary>
/// <param name="replies">The script of the device.</param>
internal sealed class ScriptedGnmiService(ReplyScript replies) : global::Gnmi.gNMI.gNMIBase
{
	/// <summary>Gets the values a get can read, by path.</summary>
	public ConcurrentDictionary<string, global::Gnmi.TypedValue> Values { get; } = new(
		[new KeyValuePair<string, global::Gnmi.TypedValue>("/system/config/hostname", new global::Gnmi.TypedValue { JsonIetfVal = ByteString.CopyFromUtf8("\"r1\"") })],
		StringComparer.Ordinal);

	/// <inheritdoc/>
	public override Task<global::Gnmi.CapabilityResponse> Capabilities(global::Gnmi.CapabilityRequest request, ServerCallContext context) =>
		replies.AnswerAsync(context, static () => new global::Gnmi.CapabilityResponse
		{
			GNMIVersion = "0.10.0",
			SupportedEncodings = { global::Gnmi.Encoding.JsonIetf, global::Gnmi.Encoding.Proto },
			SupportedModels = { new global::Gnmi.ModelData { Name = "openconfig-system", Organization = "OpenConfig", Version = "1.0.0" } },
		});

	/// <inheritdoc/>
	public override Task<global::Gnmi.GetResponse> Get(global::Gnmi.GetRequest request, ServerCallContext context) =>
		replies.AnswerAsync(context, () => Read(request));

	/// <inheritdoc/>
	public override Task<global::Gnmi.SetResponse> Set(global::Gnmi.SetRequest request, ServerCallContext context) =>
		replies.AnswerAsync<global::Gnmi.SetResponse>(context, static () => throw new RpcException(new Status(StatusCode.Unimplemented, "The device has no script for Set.")));

	/// <inheritdoc/>
	public override async Task Subscribe(IAsyncStreamReader<global::Gnmi.SubscribeRequest> requestStream, IServerStreamWriter<global::Gnmi.SubscribeResponse> responseStream, ServerCallContext context)
	{
		_ = await requestStream.MoveNext(context.CancellationToken).ConfigureAwait(false);
		await responseStream.WriteAsync(await replies.AnswerAsync<global::Gnmi.SubscribeResponse>(context, static () => throw new RpcException(new Status(StatusCode.Unimplemented, "The device has no script for Subscribe."))).ConfigureAwait(false), context.CancellationToken).ConfigureAwait(false);
	}

	private static string Text(global::Gnmi.Path? prefix, global::Gnmi.Path path) => string.Concat((prefix?.Elem ?? []).Concat(path.Elem).Select(static element =>
		"/" + element.Name + string.Concat(element.Key.OrderBy(static key => key.Key, StringComparer.Ordinal).Select(static key => $"[{key.Key}={key.Value}]"))));

	private global::Gnmi.GetResponse Read(global::Gnmi.GetRequest request)
	{
		global::Gnmi.Notification notification = new() { Timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() * 1_000_000, Prefix = request.Prefix };
		foreach (global::Gnmi.Path path in request.Path)
		{
			string name = Text(request.Prefix, path);
			if (!Values.TryGetValue(name, out global::Gnmi.TypedValue? value))
			{
				throw new RpcException(new Status(StatusCode.NotFound, $"The device has no value at {name}."));
			}

			notification.Update.Add(new global::Gnmi.Update { Path = path, Val = value });
		}

		return new global::Gnmi.GetResponse { Notification = { notification } };
	}
}
