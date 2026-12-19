// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.NetTiller.DTFx.Activities.Internal;

/// <summary>
/// Turns the problems that <see cref="DeviceRequestValidation"/> finds in a request into the one failure an activity raises, before any connection is opened.
/// </summary>
/// <remarks>
/// <para>
/// The rules of what a request may contain live with the contract, in <see cref="DeviceRequestValidation"/>, so that an orchestration and a worker apply the same ones. This class only holds what is
/// the worker's: the limits it passes in (the most commands in one request, the largest inline upload), the one request it refuses whatever it contains (a confirmed commit), and the translation into a
/// failure. The failure is a single <see cref="DeviceErrorCodes.UNSUPPORTED"/> failure that holds every problem of the request (joined, and bounded), so that a caller fixes the whole request in one go. It is
/// deliberately not an <see cref="ArgumentException"/>: an argument exception carries no code, so a retry policy that retries what it does not know would repeat a request that no retry can fix.
/// </para>
/// <para>
/// The messages name a field, an index or a limit and never quote a command, a line, a path or a pattern, so a rejected request cannot put a secret of the request into a failure reason.
/// </para>
/// </remarks>
internal static class NetTillerRequestValidation
{
	/// <summary>The problem reported for a request that asks for a confirmed commit, which this worker does not support.</summary>
	internal const string CONFIRMED_COMMIT_MESSAGE = "Confirmed commits are not supported by this worker.";

	/// <summary>The problem reported for a request that asks for the keyed hash on a worker that holds no key: it names the option and never a key.</summary>
	internal const string CONFIG_HASH_KEY_MISSING_MESSAGE = "The keyed hash is not available on this worker: set the ConfigHashKey option of the activity options to the base64 text of a key, or do not ask for the keyed hash.";

	/// <summary>
	/// Raises the failure for a list of problems.
	/// </summary>
	/// <param name="problems">The problems found in a request; empty when it is valid.</param>
	/// <exception cref="ArgumentNullException"><paramref name="problems"/> is <see langword="null"/>.</exception>
	/// <exception cref="DurableTaskFailureException">Thrown with the <c>Unsupported</c> error code, holding all the problems, when the list is not empty.</exception>
	public static void Require(IReadOnlyList<string> problems)
	{
		ArgumentNullException.ThrowIfNull(problems);

		if (problems.Count > 0)
		{
			throw NetTillerFailure.Create(DeviceErrorCodes.UNSUPPORTED, DeviceRequestValidation.Join(problems));
		}
	}

	/// <summary>
	/// Checks the request of the single-command activity.
	/// </summary>
	/// <param name="request">The request.</param>
	/// <exception cref="DurableTaskFailureException">Thrown with the <c>Unsupported</c> error code when the request has a problem.</exception>
	public static void RequireCommand(DeviceCommandRequestV2 request)
		=> Require(DeviceRequestValidation.ValidateCommandRequest(request));

	/// <summary>
	/// Checks the request of the command-sequence activity.
	/// </summary>
	/// <param name="request">The request.</param>
	/// <param name="maxCommands">The most commands the worker accepts in one request.</param>
	/// <exception cref="ArgumentNullException"><paramref name="request"/> or <c>request.Commands</c> is <see langword="null"/>.</exception>
	/// <exception cref="DurableTaskFailureException">Thrown with the <c>Unsupported</c> error code when the request has a problem.</exception>
	public static void RequireCommandBatch(DeviceCommandBatchRequestV2 request, int maxCommands)
		=> Require(DeviceRequestValidation.ValidateCommandBatchRequest(request, maxCommands));

	/// <summary>
	/// Checks the request of the configuration-push activity, and refuses a confirmed commit, which this worker does not support.
	/// </summary>
	/// <param name="request">The request.</param>
	/// <param name="maxCommands">The most lines the worker accepts in one list.</param>
	/// <exception cref="ArgumentNullException"><paramref name="request"/> or <c>request.Commands</c> is <see langword="null"/>.</exception>
	/// <exception cref="DurableTaskFailureException">Thrown with the <c>Unsupported</c> error code when the request has a problem.</exception>
	public static void RequireConfig(DeviceConfigRequestV2 request, int maxCommands)
		=> Require(WithConfirmedCommit(DeviceRequestValidation.ValidateConfigRequest(request, maxCommands), request.ConfirmedCommitMinutes));

	/// <summary>
	/// Checks the request of the commit activity, and refuses a confirmed commit, which this worker does not support.
	/// </summary>
	/// <param name="request">The request.</param>
	/// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="DurableTaskFailureException">Thrown with the <c>Unsupported</c> error code when the request has a problem.</exception>
	public static void RequireCommit(DeviceConfigCommitRequestV2 request)
		=> Require(WithConfirmedCommit(DeviceRequestValidation.ValidateCommitRequest(request), request.ConfirmedCommitMinutes));

	/// <summary>
	/// Checks the request of the upload activity.
	/// </summary>
	/// <param name="request">The request.</param>
	/// <param name="maxInlineBytes">The largest inline content the worker accepts, in decoded bytes; zero disables inline uploads.</param>
	/// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="DurableTaskFailureException">Thrown with the <c>Unsupported</c> error code when the request has a problem.</exception>
	public static void RequireUpload(DeviceFileUploadRequestV2 request, int maxInlineBytes)
		=> Require(DeviceRequestValidation.ValidateUploadRequest(request, maxInlineBytes));

	/// <summary>
	/// Checks the request of the download activity.
	/// </summary>
	/// <param name="request">The request.</param>
	/// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="DurableTaskFailureException">Thrown with the <c>Unsupported</c> error code when the request has a problem.</exception>
	public static void RequireDownload(DeviceFileDownloadRequestV2 request)
		=> Require(DeviceRequestValidation.ValidateDownloadRequest(request));

	/// <summary>
	/// Checks the connection override of a request.
	/// </summary>
	/// <param name="connection">The override, or <see langword="null"/> for none.</param>
	/// <exception cref="DurableTaskFailureException">Thrown with the <c>Unsupported</c> error code when the override is malformed.</exception>
	public static void RequireConnection(DeviceConnectionOverrideV2? connection)
		=> Require(DeviceRequestValidation.ValidateConnection(connection));

	/// <summary>
	/// Reads the key of the keyed hash that the worker holds, for a request that asks for the keyed hash.
	/// </summary>
	/// <param name="options">The activity options of the worker.</param>
	/// <returns>The key bytes. The caller owns them and clears them after the call.</returns>
	/// <exception cref="DurableTaskFailureException">Thrown with the <c>Unsupported</c> code, before the device is contacted, when the worker holds no usable key. The message names the option and never the key.</exception>
	public static byte[] RequireConfigHashKey(NetTillerActivityOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);

		if (options.ConfigHashKey is { } text && TryDecodeConfigHashKey(text, out byte[]? key))
		{
			return key;
		}

		throw NetTillerFailure.Create(DeviceErrorCodes.UNSUPPORTED, CONFIG_HASH_KEY_MISSING_MESSAGE);
	}

	/// <summary>
	/// Decodes the text of the key of the keyed hash.
	/// </summary>
	/// <param name="text">The base64 text of the key.</param>
	/// <param name="key">Receives the key bytes when the text is base64 of at least <see cref="ConfigHash.MINIMUM_KEY_LENGTH"/> bytes; otherwise <see langword="null"/>.</param>
	/// <returns><see langword="true"/> when the text holds a usable key.</returns>
	public static bool TryDecodeConfigHashKey(string text, [NotNullWhen(true)] out byte[]? key)
	{
		ArgumentNullException.ThrowIfNull(text);

		key = null;
		byte[] buffer = new byte[text.Length];
		if (!Convert.TryFromBase64String(text, buffer, out int written) || written < ConfigHash.MINIMUM_KEY_LENGTH)
		{
			CryptographicOperations.ZeroMemory(buffer);
			return false;
		}

		key = buffer[..written];
		CryptographicOperations.ZeroMemory(buffer);
		return true;
	}

	// The worker's own refusal joins the problems of the contract, so a request with several problems learns them all.
	private static IReadOnlyList<string> WithConfirmedCommit(IReadOnlyList<string> problems, int? confirmedCommitMinutes)
		=> confirmedCommitMinutes is null || problems.Count >= NetTillerDTFxConstants.MAX_VALIDATION_MESSAGES
			? problems
			: [.. problems, CONFIRMED_COMMIT_MESSAGE];
}
