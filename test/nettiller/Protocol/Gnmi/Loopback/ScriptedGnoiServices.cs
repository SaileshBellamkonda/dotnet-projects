// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Google.Protobuf;

using Grpc.Core;

namespace GoldBull.NetTiller.Protocol.Gnmi.Loopback;

/// <summary>
/// The unary methods of gNOI answer their script and otherwise that they are not implemented; a device without an operation is the same to a client.
/// </summary>
internal static class Unscripted
{
	public static Task<TReply> AnswerAsync<TReply>(ReplyScript replies, ServerCallContext context)
		where TReply : class, IMessage =>
		replies.AnswerAsync<TReply>(context, () => throw new RpcException(new Status(StatusCode.Unimplemented, $"The device has no script for {context.Method}.")));
}

/// <summary>
/// The gNOI System service of the device.
/// </summary>
/// <param name="replies">The script of the device.</param>
internal sealed class ScriptedSystemService(ReplyScript replies) : global::Gnoi.System.System.SystemBase
{
	/// <inheritdoc/>
	public override Task<global::Gnoi.System.TimeResponse> Time(global::Gnoi.System.TimeRequest request, ServerCallContext context) =>
		Unscripted.AnswerAsync<global::Gnoi.System.TimeResponse>(replies, context);

	/// <inheritdoc/>
	public override Task<global::Gnoi.System.RebootResponse> Reboot(global::Gnoi.System.RebootRequest request, ServerCallContext context) =>
		Unscripted.AnswerAsync<global::Gnoi.System.RebootResponse>(replies, context);

	/// <inheritdoc/>
	public override Task<global::Gnoi.System.RebootStatusResponse> RebootStatus(global::Gnoi.System.RebootStatusRequest request, ServerCallContext context) =>
		Unscripted.AnswerAsync<global::Gnoi.System.RebootStatusResponse>(replies, context);

	/// <inheritdoc/>
	public override Task<global::Gnoi.System.CancelRebootResponse> CancelReboot(global::Gnoi.System.CancelRebootRequest request, ServerCallContext context) =>
		Unscripted.AnswerAsync<global::Gnoi.System.CancelRebootResponse>(replies, context);
}

/// <summary>
/// The gNOI File service of the device.
/// </summary>
/// <param name="replies">The script of the device.</param>
internal sealed class ScriptedFileService(ReplyScript replies) : global::Gnoi.File.File.FileBase
{
	/// <inheritdoc/>
	public override Task<global::Gnoi.File.StatResponse> Stat(global::Gnoi.File.StatRequest request, ServerCallContext context) =>
		Unscripted.AnswerAsync<global::Gnoi.File.StatResponse>(replies, context);

	/// <inheritdoc/>
	public override Task<global::Gnoi.File.RemoveResponse> Remove(global::Gnoi.File.RemoveRequest request, ServerCallContext context) =>
		Unscripted.AnswerAsync<global::Gnoi.File.RemoveResponse>(replies, context);

	/// <inheritdoc/>
	public override Task<global::Gnoi.File.TransferToRemoteResponse> TransferToRemote(global::Gnoi.File.TransferToRemoteRequest request, ServerCallContext context) =>
		Unscripted.AnswerAsync<global::Gnoi.File.TransferToRemoteResponse>(replies, context);
}

/// <summary>
/// The gNOI OS service of the device.
/// </summary>
/// <param name="replies">The script of the device.</param>
internal sealed class ScriptedOsService(ReplyScript replies) : global::Gnoi.Os.OS.OSBase
{
	/// <inheritdoc/>
	public override Task<global::Gnoi.Os.ActivateResponse> Activate(global::Gnoi.Os.ActivateRequest request, ServerCallContext context) =>
		Unscripted.AnswerAsync<global::Gnoi.Os.ActivateResponse>(replies, context);

	/// <inheritdoc/>
	public override Task<global::Gnoi.Os.VerifyResponse> Verify(global::Gnoi.Os.VerifyRequest request, ServerCallContext context) =>
		Unscripted.AnswerAsync<global::Gnoi.Os.VerifyResponse>(replies, context);
}

/// <summary>
/// The gNOI FactoryReset service of the device.
/// </summary>
/// <param name="replies">The script of the device.</param>
internal sealed class ScriptedFactoryResetService(ReplyScript replies) : global::Gnoi.FactoryReset.FactoryReset.FactoryResetBase
{
	/// <inheritdoc/>
	public override Task<global::Gnoi.FactoryReset.StartResponse> Start(global::Gnoi.FactoryReset.StartRequest request, ServerCallContext context) =>
		Unscripted.AnswerAsync<global::Gnoi.FactoryReset.StartResponse>(replies, context);
}
