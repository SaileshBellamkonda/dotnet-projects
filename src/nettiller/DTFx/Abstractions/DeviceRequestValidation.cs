// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Text;

namespace GoldBull.NetTiller.DTFx;

/// <summary>
/// Checks the shape of an activity request and reports every problem at once.
/// </summary>
/// <remarks>
/// <para>
/// Every method is pure: it reads the request and the limits it is given, and returns messages that are safe to surface (a message names a field, an index or a limit, and never quotes a command, a
/// line, a path or a pattern). The limits that belong to a worker (the most commands in one request, the largest inline upload) are parameters, so a caller that does not know them cannot guess them,
/// and nothing here reads the registry of device types, the platform of a device or the clock: a rule that needs the worker's drivers (a commit that would be lost, a save that a platform cannot do) stays in the
/// worker, and the regular expressions of a request are compiled there too.
/// </para>
/// <para>
/// A method returns every problem it found, at most <see cref="NetTillerDTFxConstants.MAX_VALIDATION_MESSAGES"/>, in a fixed order, so that a caller fixes everything in one go; the list is empty
/// when the request is valid. The activities raise one <see cref="DeviceErrorCodes.UNSUPPORTED"/> failure that holds all of them, before any connection is opened. An orchestration that builds the same
/// request throws an <see cref="ArgumentException"/> with <see cref="Join"/> before it schedules the activity, which is the convention of the other DTFx.Core contracts.
/// </para>
/// <para>
/// A <see langword="null"/> request is a programming error and throws <see cref="ArgumentNullException"/>, as does a request whose list of commands is <see langword="null"/>.
/// </para>
/// </remarks>
/// <seealso cref="DeviceErrorCodes.UNSUPPORTED"/>
public static class DeviceRequestValidation
{
	private const string ENTER_SEQUENCE_REQUIREMENT = "Enter sequence must be CR, LF, CRLF, or one or two carriage return or line feed characters.";

	private const string MESSAGE_SEPARATOR = "; ";
	private const string TRUNCATION_MARK = "...";

	/// <summary>
	/// Checks the request of the single-command activity.
	/// </summary>
	/// <param name="request">The request.</param>
	/// <returns>The problems found, at most <see cref="NetTillerDTFxConstants.MAX_VALIDATION_MESSAGES"/>; empty when the request is valid.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
	public static IReadOnlyList<string> ValidateCommandRequest(DeviceCommandRequestV2 request)
	{
		ArgumentNullException.ThrowIfNull(request);

		ProblemList problems = new();
		CollectNotBlank(request.Command, "command", problems);
		CollectNotNegative(request.ReadTimeout, "read timeout", problems);
		CollectControlCharacters(request.Command, "command", index: null, problems);
		CollectConnection(request.Connection, problems);
		return problems.Messages;
	}

	/// <summary>
	/// Checks the request of the command-sequence activity.
	/// </summary>
	/// <param name="request">The request.</param>
	/// <param name="maxCommands">The most commands the worker accepts in one request (its <c>MaxCommandsPerRequest</c> option).</param>
	/// <returns>The problems found, at most <see cref="NetTillerDTFxConstants.MAX_VALIDATION_MESSAGES"/>; empty when the request is valid.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="request"/> or <c>request.Commands</c> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="maxCommands"/> is negative.</exception>
	public static IReadOnlyList<string> ValidateCommandBatchRequest(DeviceCommandBatchRequestV2 request, int maxCommands)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentNullException.ThrowIfNull(request.Commands, nameof(request));
		ArgumentOutOfRangeException.ThrowIfNegative(maxCommands);

		ProblemList problems = new();
		CollectCommandCount(request.Commands, maxCommands, allowEmpty: false, problems);
		CollectNotNegative(request.ReadTimeout, "read timeout", problems);
		CollectCommandLines(request.Commands, "command", problems);
		CollectConnection(request.Connection, problems);
		return problems.Messages;
	}

	/// <summary>
	/// Checks the request of the configuration-push activity, including its rollback lines and its guard.
	/// </summary>
	/// <param name="request">The request.</param>
	/// <param name="maxCommands">The most lines the worker accepts in one list (its <c>MaxCommandsPerRequest</c> option); it bounds the lines and the rollback lines each.</param>
	/// <returns>The problems found, at most <see cref="NetTillerDTFxConstants.MAX_VALIDATION_MESSAGES"/>; empty when the request is valid.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="request"/> or <c>request.Commands</c> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="maxCommands"/> is negative.</exception>
	/// <remarks>
	/// The options are checked against each other: a discard of the candidate configuration on error needs a commit to discard against, cannot be combined with staying in configuration mode, and needs the
	/// error pattern that detects the rejected line.
	/// </remarks>
	public static IReadOnlyList<string> ValidateConfigRequest(DeviceConfigRequestV2 request, int maxCommands)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentNullException.ThrowIfNull(request.Commands, nameof(request));
		ArgumentOutOfRangeException.ThrowIfNegative(maxCommands);

		ProblemList problems = new();
		CollectNotNegative(request.CommitTimeout, "commit timeout", problems);
		CollectNotNegative(request.ReadTimeout, "read timeout", problems);
		CollectCommandCount(request.Commands, maxCommands, allowEmpty: false, problems);
		CollectCommandLines(request.Commands, "configuration line", problems);
		if (request.RollbackCommands is not null)
		{
			CollectCommandCount(request.RollbackCommands, maxCommands, allowEmpty: true, problems);
			CollectCommandLines(request.RollbackCommands, "rollback line", problems);
		}

		if (request.Guard is not null)
		{
			CollectNotBlank(request.Guard.Command, "guard command", problems);
			CollectControlCharacters(request.Guard.Command, "guard command", index: null, problems);
		}

		CollectDiscardCandidate(request.Options, request.ErrorPattern, problems);
		CollectConnection(request.Connection, problems);
		return problems.Messages;
	}

	/// <summary>
	/// Checks the request of the commit activity.
	/// </summary>
	/// <param name="request">The request.</param>
	/// <returns>The problems found, at most <see cref="NetTillerDTFxConstants.MAX_VALIDATION_MESSAGES"/>; empty when the request is valid.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
	public static IReadOnlyList<string> ValidateCommitRequest(DeviceConfigCommitRequestV2 request)
	{
		ArgumentNullException.ThrowIfNull(request);

		ProblemList problems = new();
		CollectNotNegative(request.CommitTimeout, "commit timeout", problems);
		CollectConnection(request.Connection, problems);
		return problems.Messages;
	}

	/// <summary>
	/// Checks the request of the upload activity.
	/// </summary>
	/// <param name="request">The request.</param>
	/// <param name="maxInlineBytes">The largest inline content, in decoded bytes, that the worker accepts (its <c>MaxInlineTransferBytes</c> option); zero means that inline uploads are disabled.</param>
	/// <returns>The problems found, at most <see cref="NetTillerDTFxConstants.MAX_VALIDATION_MESSAGES"/>; empty when the request is valid.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="maxInlineBytes"/> is negative.</exception>
	/// <remarks>The content is checked for being base64 text of an allowed size without decoding it into a buffer; whether the local path lies inside the transfer root is the library's decision, at transfer time.</remarks>
	public static IReadOnlyList<string> ValidateUploadRequest(DeviceFileUploadRequestV2 request, int maxInlineBytes)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentOutOfRangeException.ThrowIfNegative(maxInlineBytes);

		ProblemList problems = new();
		CollectNotBlank(request.RemotePath, "remote path", problems);
		bool hasLocalPath = !string.IsNullOrWhiteSpace(request.LocalPath);
		bool hasInline = request.InlineContentBase64 is not null;
		if (hasLocalPath == hasInline)
		{
			problems.Add("Exactly one of LocalPath and InlineContentBase64 must be set.");
		}
		else if (hasInline)
		{
			CollectInlineContent(request.InlineContentBase64!, maxInlineBytes, problems);
		}

		CollectConnection(request.Connection, problems);
		return problems.Messages;
	}

	/// <summary>
	/// Checks the request of the download activity.
	/// </summary>
	/// <param name="request">The request.</param>
	/// <returns>The problems found, at most <see cref="NetTillerDTFxConstants.MAX_VALIDATION_MESSAGES"/>; empty when the request is valid.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
	public static IReadOnlyList<string> ValidateDownloadRequest(DeviceFileDownloadRequestV2 request)
	{
		ArgumentNullException.ThrowIfNull(request);

		ProblemList problems = new();
		CollectNotBlank(request.RemotePath, "remote path", problems);
		CollectNotBlank(request.LocalPath, "local path", problems);
		CollectConnection(request.Connection, problems);
		return problems.Messages;
	}

	/// <summary>
	/// Checks the connection override of a request.
	/// </summary>
	/// <param name="connection">The override, or <see langword="null"/> for none.</param>
	/// <returns>
	/// The problems found; empty when the override is absent or well formed: a host that is a non-empty name of at most <see cref="NetTillerDTFxConstants.MAX_HOST_LENGTH"/> characters without whitespace or
	/// control characters, a port from 1 to 65535, and a device type of at most <see cref="NetTillerDTFxConstants.MAX_DEVICE_TYPE_LENGTH"/> letters, digits, underscores or hyphens.
	/// </returns>
	/// <remarks>Whether the worker allows an override at all, and whether it names another device than the one configured, is the worker's policy and is not judged here.</remarks>
	public static IReadOnlyList<string> ValidateConnection(DeviceConnectionOverrideV2? connection)
	{
		ProblemList problems = new();
		CollectConnection(connection, problems);
		return problems.Messages;
	}

	/// <summary>
	/// Joins the problems of a validation into one message that is short enough to surface.
	/// </summary>
	/// <param name="problems">The problems, as returned by a <c>Validate…</c> method.</param>
	/// <returns>
	/// The problems separated by <c>"; "</c>, cut to at most <see cref="NetTillerDTFxConstants.MAX_VALIDATION_TEXT_LENGTH"/> characters (ending in <c>...</c> when cut, and one character shorter
	/// when the cut would split a surrogate pair); empty when there are none. The list itself holds every problem, in full.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="problems"/> is <see langword="null"/>.</exception>
	public static string Join(IReadOnlyList<string> problems)
	{
		ArgumentNullException.ThrowIfNull(problems);

		string joined = string.Join(MESSAGE_SEPARATOR, problems);
		if (joined.Length <= NetTillerDTFxConstants.MAX_VALIDATION_TEXT_LENGTH)
		{
			return joined;
		}

		// Half of a surrogate pair is not valid text, so a cut that would end on its first half backs up one character.
		int kept = NetTillerDTFxConstants.MAX_VALIDATION_TEXT_LENGTH - TRUNCATION_MARK.Length;
		if (char.IsHighSurrogate(joined[kept - 1]))
		{
			kept--;
		}

		return string.Concat(joined.AsSpan(0, kept), TRUNCATION_MARK);
	}

	private static void CollectNotBlank(string? value, string description, ProblemList problems)
	{
		if (string.IsNullOrWhiteSpace(value))
		{
			problems.Add($"The {description} must not be blank.");
		}
	}

	private static void CollectNotNegative(TimeSpan? value, string description, ProblemList problems)
	{
		if (value is { } timeout && timeout < TimeSpan.Zero)
		{
			problems.Add($"The {description} must not be negative (zero means no limit).");
		}
	}

	private static void CollectCommandCount(IReadOnlyList<string> commands, int maxCommands, bool allowEmpty, ProblemList problems)
	{
		if (commands.Count == 0 && !allowEmpty)
		{
			problems.Add("At least one command must be supplied.");
		}

		if (commands.Count > maxCommands)
		{
			problems.Add(string.Create(CultureInfo.InvariantCulture, $"The request contains {commands.Count} commands, which exceeds the configured maximum of {maxCommands}."));
		}

		if (commands.Any(static command => command is null))
		{
			problems.Add("A command must not be null.");
		}
	}

	private static void CollectCommandLines(IReadOnlyList<string> commands, string description, ProblemList problems)
	{
		for (int index = 0; index < commands.Count; index++)
		{
			CollectControlCharacters(commands[index], description, index, problems);
		}
	}

	// A trailing line break is allowed (the session adds its own); any other control character except a tab would run more than one command.
	private static void CollectControlCharacters(string? command, string description, int? index, ProblemList problems)
	{
		if (string.IsNullOrEmpty(command))
		{
			return;
		}

		int end = command.Length;
		while (end > 0 && command[end - 1] is '\r' or '\n')
		{
			end--;
		}

		for (int position = 0; position < end; position++)
		{
			if (char.IsControl(command[position]) && command[position] != '\t')
			{
				string where = index is { } value ? string.Create(CultureInfo.InvariantCulture, $" #{value}") : string.Empty;
				problems.Add($"The {description}{where} contains a control character (a line break, NUL, or another control character other than a tab), which would run more than one command. Send each command as a separate list element.");
				return;
			}
		}
	}

	private static void CollectDiscardCandidate(DeviceConfigOptions options, string? errorPattern, ProblemList problems)
	{
		if ((options & DeviceConfigOptions.DiscardCandidateOnError) != DeviceConfigOptions.DiscardCandidateOnError)
		{
			return;
		}

		if ((options & DeviceConfigOptions.CommitAfter) != DeviceConfigOptions.CommitAfter)
		{
			problems.Add("The DiscardCandidateOnError option requires the CommitAfter option: without a commit the lines are meant to stay in the candidate configuration, and a discard would remove them.");
		}

		if ((options & DeviceConfigOptions.StayInConfigMode) == DeviceConfigOptions.StayInConfigMode)
		{
			problems.Add("The DiscardCandidateOnError option cannot be combined with the StayInConfigMode option: staying in configuration mode keeps the lines in the candidate on purpose.");
		}

		if (string.IsNullOrEmpty(errorPattern))
		{
			problems.Add("The DiscardCandidateOnError option requires an ErrorPattern: a rejected line is detected only through it, and this worker does not fall back to a default pattern of the driver for a discard, so without a pattern nothing would ever be discarded.");
		}
	}

	private static void CollectInlineContent(string content, int maxInlineBytes, ProblemList problems)
	{
		if (maxInlineBytes == 0)
		{
			problems.Add("Inline uploads are disabled by the worker configuration; use a local path.");
			return;
		}

		// Valid base64 text has a decoded length, found without a buffer; text that is not valid is reported as that and not as too big.
		if (!Base64.IsValid(content, out int decodedLength))
		{
			problems.Add("The inline content is not valid base64.");
		}
		else if (decodedLength > maxInlineBytes)
		{
			problems.Add(string.Create(CultureInfo.InvariantCulture, $"The inline content exceeds the configured maximum of {maxInlineBytes} bytes."));
		}
	}

	private static void CollectConnection(DeviceConnectionOverrideV2? connection, ProblemList problems)
	{
		if (connection is null)
		{
			return;
		}

		if (connection.Host is { } host && !(host.Length is > 0 and <= NetTillerDTFxConstants.MAX_HOST_LENGTH && host.All(static c => !char.IsWhiteSpace(c) && !char.IsControl(c))))
		{
			problems.Add("The overridden host must be a non-empty host name or address without whitespace.");
		}

		if (connection.Port is { } port && port is < 1 or > 65_535)
		{
			problems.Add("The overridden port must be between 1 and 65535.");
		}

		if (connection.DeviceType is { } deviceType && !(deviceType.Length is > 0 and <= NetTillerDTFxConstants.MAX_DEVICE_TYPE_LENGTH && deviceType.All(static c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-')))
		{
			problems.Add("The overridden device type may contain only letters, digits, underscores, and hyphens.");
		}

		if (connection.EnterSequence is { } enterSequence && !IsEnterSequence(enterSequence))
		{
			problems.Add("The overridden " + ENTER_SEQUENCE_REQUIREMENT);
		}
	}

	/// <summary>
	/// Tells whether a text is a valid Enter sequence of a connection override or a target: one of the names <c>CR</c>, <c>LF</c> and <c>CRLF</c> (any case, white space around it ignored), or one or two carriage return or line feed characters.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <returns><see langword="true"/> when the text is valid.</returns>
	/// <remarks>The rule is the one of the core of NetTiller for its own settings, written out here because the contracts do not reference the core; a test keeps the two equal.</remarks>
	public static bool IsEnterSequence(string? text) =>
		text is { Length: > 0 }
		&& ((text.Length <= 2 && text.All(static c => c is '\r' or '\n')) || text.Trim().ToUpperInvariant() is "CR" or "LF" or "CRLF");

	/// <summary>
	/// Gets what an Enter sequence has to be, as the end of a refusal that never repeats the value.
	/// </summary>
	/// <value>A sentence that starts with <c>Enter sequence must be</c>, to follow a subject such as <c>The target </c>.</value>
	public static string EnterSequenceRequirement => ENTER_SEQUENCE_REQUIREMENT;

	// Collects the messages of one validation, up to the bound; a message past the bound is dropped, so a badly broken request does not produce an unbounded list.
	private sealed class ProblemList
	{
		private readonly List<string> _messages = [];

		public IReadOnlyList<string> Messages => _messages;

		public void Add(string message)
		{
			if (_messages.Count < NetTillerDTFxConstants.MAX_VALIDATION_MESSAGES)
			{
				_messages.Add(message);
			}
		}
	}
}
