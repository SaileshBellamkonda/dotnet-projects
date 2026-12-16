// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx.Activities.Internal;

internal sealed partial class NetTillerCommandActivities
{
	private async Task<DeviceCommandBatchResultV2> RunBatchAsync(IDeviceOperations operations, DeviceCommandBatchRequestV2 request, IReadOnlyList<string>? parsePlatforms, CancellationToken cancellationToken)
	{
		long startTimestamp = _executor.TimeProvider.GetTimestamp();
		CommandOptions options = ToCommandOptions(request.ReadTimeout, expectPattern: null, request.Intent);
		List<DeviceCommandResultV2> results = new(request.Commands.Count);
		DeviceCommandResultV2? firstFailure = null;
		bool completed = true;
		int outputBudget = _executor.Options.MaxBatchOutputLength;
		ParsedRecordBudget parsedBudget = NewParsedBudget();

		for (int index = 0; index < request.Commands.Count; index++)
		{
			string command = request.Commands[index];
			CommandResult raw = await operations.SendCommandAsync(command, options, cancellationToken).ConfigureAwait(false);
			DeviceCommandResultV2 result = BuildResult(command, raw, request.Options, request.Intent, request.ErrorPattern, templateName: null, parsePlatforms, parsedBudget, cancellationToken);

			// The error pattern and the parser saw the full output; only the text that is returned is bounded.
			results.Add(NetTillerOutputPolicy.FitBatchBudget(result, ref outputBudget));

			if (!result.IsSuccess())
			{
				firstFailure ??= result;
				if (request.StopOnError)
				{
					completed = index == request.Commands.Count - 1;
					break;
				}
			}
		}

		// StopOnError decides whether the sequence stops; OnErrorRaiseException decides whether the failure is raised.
		// A raise is deferred to here so that a non-stopping sequence still runs every command first.
		if (firstFailure is not null)
		{
			RaiseIfRequested(firstFailure, request.Options);
		}

		return new DeviceCommandBatchResultV2(
			results,
			completed,
			_executor.TimeProvider.GetElapsedTime(startTimestamp));
	}

	private DeviceCommandResultV2 BuildResult(
		string command,
		CommandResult raw,
		DeviceCommandOptions options,
		DeviceCommandIntent intent,
		string? errorPattern,
		string? templateName,
		IReadOnlyList<string>? parsePlatforms,
		ParsedRecordBudget parsedBudget,
		CancellationToken cancellationToken)
	{
		string rawOutput = raw.Output ?? string.Empty;
		bool parseRequested = (options & (DeviceCommandOptions.ParseOutput | DeviceCommandOptions.ReturnParsedOnly)) != DeviceCommandOptions.None;

		string? errorCode = null;
		string? error = null;
		List<DeviceParsedRecordV2>? parsed = null;
		bool parsedTruncated = false;

		if (!string.IsNullOrEmpty(errorPattern) && NetTillerPatterns.IsMatch(errorPattern, rawOutput, "error"))
		{
			errorCode = DeviceErrorCodes.COMMAND_REJECTED;
			error = "The command output matched the request's error pattern.";
		}

		if (parseRequested && errorCode is null)
		{
			(parsed, parsedTruncated, errorCode, error) = Parse(command, rawOutput, intent, templateName, parsePlatforms, parsedBudget, cancellationToken);
		}

		bool failed = errorCode is not null;
		bool skipOutput = (options & DeviceCommandOptions.SkipOutput) == DeviceCommandOptions.SkipOutput;
		bool returnParsedOnly = (options & DeviceCommandOptions.ReturnParsedOnly) == DeviceCommandOptions.ReturnParsedOnly;
		bool returnOnError = (options & DeviceCommandOptions.OnErrorReturnOutput) == DeviceCommandOptions.OnErrorReturnOutput;

		// SkipOutput and ReturnParsedOnly guard the success path; OnErrorReturnOutput re-enables capture on the failure path.
		bool includeOutput = !(skipOutput || (returnParsedOnly && parsed is not null)) || (failed && returnOnError);

		(string? output, bool truncated) = includeOutput
			? NetTillerOutputPolicy.Cap(_executor.Scrub(rawOutput), _executor.Options.MaxOutputLength)
			: (null, false);

		(string? prompt, _) = NetTillerOutputPolicy.Cap(_executor.Scrub(raw.Prompt), MAX_PROMPT_LENGTH);

		// A rejection by the request's error pattern and a parse that did not succeed are the activity's own findings, not failures the library raised, so they carry no
		// category; their retry flag is the retry class of the code, the same fact an orchestration's retry policy reads.
		return new DeviceCommandResultV2(
			command,
			output,
			prompt,
			truncated,
			parsed,
			errorCode,
			error,
			raw.Duration)
		{
			ParsedTruncated = parsedTruncated,
			IsRetriable = errorCode is null ? null : !NetTillerFailure.IsNonRetriableCode(errorCode),
		};
	}

	private ParsedRecordBudget NewParsedBudget() => new(_executor.Options.MaxParsedRecords, _executor.Options.MaxParsedLength);

	private static bool IsParseRequested(DeviceCommandOptions options)
		=> (options & (DeviceCommandOptions.ParseOutput | DeviceCommandOptions.ReturnParsedOnly)) != DeviceCommandOptions.None;

	/// <summary>
	/// Names the platforms the parser looks templates up by, in the order they are asked: what <see cref="DeviceDriver.GetTemplatePlatforms(string)"/> returns for the driver
	/// the device type resolves to, the same list a Core session asks. A device type the registry does not know is asked alone, and a blank one with an empty name.
	/// </summary>
	private IReadOnlyList<string> ResolveParsePlatforms(string? deviceType)
	{
		if (string.IsNullOrWhiteSpace(deviceType))
		{
			return [string.Empty];
		}

		string trimmed = deviceType.Trim();
		return _registry.TryResolve(trimmed, out DeviceDriver? driver) ? driver.GetTemplatePlatforms(trimmed) : [trimmed];
	}

	/// <summary>
	/// Asks the parser for the platforms in order and stops at the first answer that holds records. When none does, the first <see cref="ParseStatus.Empty"/> answer is returned, and without one the answer of the
	/// last question. A named template is asked for alone, and a name that is empty or white space names nothing. Every call gets the token, which is also observed before each further platform. The invoker of the
	/// session and of the structured chain is internal to the core library, so the activity layer follows the same rule here.
	/// </summary>
	private static ParseOutcome AskParser(ICliOutputParser parser, IReadOnlyList<string> platforms, string command, string rawOutput, string? templateName, CancellationToken cancellationToken)
	{
		if (platforms.Count == 0)
		{
			return new ParseOutcome(ParseStatus.TemplateNotFound, []);
		}

		ParseOutcome outcome = parser.TryParse(platforms[0], command, rawOutput, hostname: null, templateName, cancellationToken);
		if (!string.IsNullOrWhiteSpace(templateName))
		{
			return outcome;
		}

		ParseOutcome? empty = null;
		for (int index = 1; index < platforms.Count && !HasRecords(outcome); index++)
		{
			if (outcome.Status == ParseStatus.Empty)
			{
				empty ??= outcome;
			}

			cancellationToken.ThrowIfCancellationRequested();
			outcome = parser.TryParse(platforms[index], command, rawOutput, hostname: null, templateName: null, cancellationToken);
		}

		return HasRecords(outcome) ? outcome : empty ?? outcome;

		static bool HasRecords(ParseOutcome answer) => answer.Status == ParseStatus.Parsed && answer.Records.Count > 0;
	}

	private (List<DeviceParsedRecordV2>? Parsed, bool Truncated, string? ErrorCode, string? Error) Parse(string command, string rawOutput, DeviceCommandIntent intent, string? templateName, IReadOnlyList<string>? platforms, ParsedRecordBudget budget, CancellationToken cancellationToken)
	{
		if (_parser is null)
		{
			return (null, false, DeviceErrorCodes.TEMPLATE_NOT_FOUND, "No output parser is registered, so the output cannot be parsed.");
		}

		ParseOutcome outcome = AskParser(_parser, platforms ?? [string.Empty], command, rawOutput, templateName, cancellationToken);
		switch (outcome.Status)
		{
			case ParseStatus.Parsed:
				(List<DeviceParsedRecordV2> records, bool truncated) = MapRecords(outcome.Records, budget);
				return (records, truncated, null, null);
			case ParseStatus.Empty:
				// A template that fits the output and finds no row is a success without records.
				return ([], false, null, null);
			case ParseStatus.TemplateNotFound:
				return (null, false, DeviceErrorCodes.TEMPLATE_NOT_FOUND, _executor.SafeMessage(outcome.Error ?? "No parse template exists for the device type and command."));
			default:
				// The command was already sent, and a retry policy reads only the code.
				string code = MayChange(intent) ? DeviceErrorCodes.PARSE_FAILED_AFTER_CHANGE : DeviceErrorCodes.PARSE_FAILED;
				return (null, false, code, _executor.SafeMessage(outcome.Error ?? "The output did not match the parse template."));
		}
	}

	/// <summary>
	/// Maps the parser's records, stopping at the first one that does not fit the invocation's record budget so that the result stays bounded.
	/// </summary>
	private (List<DeviceParsedRecordV2> Records, bool Truncated) MapRecords(IReadOnlyList<ParsedRecord> records, ParsedRecordBudget budget)
	{
		List<DeviceParsedRecordV2> mapped = [];
		foreach (ParsedRecord record in records)
		{
			DeviceParsedRecordV2 item = MapRecord(record);
			if (!budget.TryTake(item))
			{
				return (mapped, true);
			}

			mapped.Add(item);
		}

		return (mapped, false);
	}

	private DeviceParsedRecordV2 MapRecord(ParsedRecord record)
	{
		Dictionary<string, string> values = new(record.Values.Count, StringComparer.Ordinal);
		foreach (KeyValuePair<string, string> pair in record.Values)
		{
			values[pair.Key] = _executor.Scrub(pair.Value);
		}

		Dictionary<string, List<string>> listValues = new(record.ListValues.Count, StringComparer.Ordinal);
		foreach (KeyValuePair<string, IReadOnlyList<string>> pair in record.ListValues)
		{
			listValues[pair.Key] = [.. pair.Value.Select(value => _executor.Scrub(value) ?? string.Empty)];
		}

		return new DeviceParsedRecordV2(values, listValues);
	}

	private DeviceProbeResultV2 MapProbe(DeviceProbeResult raw, DeviceTarget target, int port, string? deviceType)
	{
		if (raw.Connected)
		{
			(string? prompt, _) = NetTillerOutputPolicy.Cap(_executor.Scrub(raw.Prompt), MAX_PROMPT_LENGTH);
			return new DeviceProbeResultV2(
				Connected: true,
				Host: string.IsNullOrEmpty(raw.Host) ? target.Host : raw.Host,
				Port: raw.Port > 0 ? raw.Port : port,
				DeviceType: raw.DeviceType ?? deviceType,
				Prompt: prompt,
				ServerVersion: raw.ServerVersion,
				HostKeyName: raw.HostKeyName,
				HostKeyFingerprintSha256: raw.HostKeyFingerprintSha256,
				Duration: raw.Duration);
		}

		string probeCode = NetTillerFailureMapper.CodeForKind(raw.ErrorKind);
		return new DeviceProbeResultV2(
			Connected: false,
			Host: string.IsNullOrEmpty(raw.Host) ? target.Host : raw.Host,
			Port: raw.Port > 0 ? raw.Port : port,
			DeviceType: raw.DeviceType ?? deviceType,
			HostKeyName: raw.HostKeyName,
			HostKeyFingerprintSha256: raw.HostKeyFingerprintSha256,
			ErrorCode: probeCode,
			Error: _executor.SafeMessage(raw.Error),
			Duration: raw.Duration)
		{
			FailureKind = NetTillerFailureMapper.KindForTypeName(raw.ErrorKind),
			IsRetriable = !NetTillerFailure.IsNonRetriableCode(probeCode),
		};
	}

	private static DeviceDetectResultV2 MapDetect(DeviceTypeDetectionResult raw, DeviceTarget target, int port, TimeSpan duration)
	{
		List<DeviceTypeCandidateV2> candidates = [.. raw.Candidates.Select(static match => new DeviceTypeCandidateV2(match.DeviceType, match.Accuracy))];
		return new DeviceDetectResultV2(
			Connected: true,
			Host: target.Host,
			Port: port,
			BestMatch: raw.BestMatch,
			BestAccuracy: raw.BestAccuracy,
			Candidates: candidates,
			Duration: duration);
	}
}
