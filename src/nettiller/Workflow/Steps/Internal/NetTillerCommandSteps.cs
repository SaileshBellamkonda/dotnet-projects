// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Steps.Internal;

/// <summary>
/// Provides the command execution and connectivity step implementations for workflows, backed by <see cref="INetTillerClient"/>.
/// </summary>
/// <remarks>
/// <para>
/// A thin wrapper: request DTOs are mapped to Core calls, results are scrubbed of configured secrets and capped to the
/// configured maximum output length, and every failure is re-raised through <see cref="NetTillerStepExecutor"/> as a
/// <see cref="StepFailureException"/> with an <c>[NT:Code]</c> reason. The connection, credential, prompt, and mode
/// logic lives in Core.
/// </para>
/// <para>
/// A command sequence runs over a single device session (see <see cref="IDeviceRunner"/>).
/// </para>
/// <para>
/// The port profile step (<see cref="GetPortProfileV2Async"/>) is the one step of this class that reaches no device: it answers from the driver registry of the worker and opens no session, so it needs no
/// runner, and the session protocol of the credential domain is no obstacle to it. It still runs inside the executor, with the same override policy, timeout, telemetry and failure classification as the others.
/// </para>
/// <para>
/// Before a session is opened the request is checked for what Core would only reject after connecting, or not at all: a negative read
/// timeout, a control character in a command (a line break would run several commands), and a request pattern (<c>ErrorPattern</c>,
/// <c>ExpectPattern</c>) that is not a valid regular expression; each is <see cref="DeviceErrorCodes.UNSUPPORTED"/> (non-retriable). A request pattern that
/// compiles but takes too long to evaluate is the same code, and neither reaches a retry. Only the request's own patterns are blamed: a regular expression of
/// the driver or of the prompt that times out is an ordinary read failure (see <see cref="NetTillerFailureMapper"/>).
/// </para>
/// <para>
/// The parsed records of an invocation are bounded (<see cref="NetTillerStepOptions.MaxParsedRecords"/>,
/// <see cref="NetTillerStepOptions.MaxParsedLength"/>) like the raw output is, and the result says when they were cut
/// (<see cref="DeviceCommandResultV2.ParsedTruncated"/>).
/// </para>
/// <para>
/// A template that did not match is found after the command was sent, so its code follows the intent of the request: <see cref="DeviceErrorCodes.PARSE_FAILED"/> (retriable) for a command declared as reading, and
/// <see cref="DeviceErrorCodes.PARSE_FAILED_AFTER_CHANGE"/> (non-retriable) for any other, whether it is returned in the result or raised.
/// </para>
/// <para>
/// The intent decides the codes of the step's own limit and of a timeout or an unknown failure too: for a command that is not declared as reading they are <see cref="DeviceErrorCodes.TIMEOUT_AFTER_CHANGE"/> and <see cref="DeviceErrorCodes.UNKNOWN_AFTER_CHANGE"/>
/// (see <see cref="NetTillerStepExecutor"/>). The probe, the detection and the port profile send no command of the caller and keep their codes.
/// </para>
/// <para>
/// Every method's <see cref="CancellationToken"/> parameter observes a lost lease or a worker shutdown, cooperatively — it is not
/// itself a deadline; <see cref="NetTillerStepOptions.StepTimeout"/> is the only protection against a hung device (see
/// <see cref="NetTillerStepExecutor"/>).
/// </para>
/// <para>
/// Parsing (<see cref="DeviceCommandOptions.ParseOutput"/>) runs in the step through the optional
/// <see cref="ICliOutputParser"/>, so the parse status distinguishes a missing template from a template that did not match. The parser
/// receives the platform names a Core session would pass, <see cref="DeviceDriver.GetTemplatePlatforms(string)"/> of the driver the device type resolves
/// to in the shared <see cref="DeviceDriverRegistry"/> (for example <c>juniper</c> selects the <c>juniper_junos</c> templates and
/// <c>huawei</c> the <c>huawei_vrp</c> ones), and is asked for them in order until one answer holds records: a <c>cisco_xe</c> device whose output only the
/// <c>cisco_ios</c> templates parse is found by the second question. The answer of the last question is the outcome when none holds records, and a template named in the request is
/// asked for alone. A device type the registry does not know is asked alone.
/// </para>
/// </remarks>
/// <seealso cref="INetTillerCommandSteps"/>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated by the step registration factories and used as the implementation of INetTillerCommandSteps, whose methods the Workflow engine invokes reflectively, so it is not actually unused.")]
internal sealed partial class NetTillerCommandSteps : INetTillerCommandSteps
{
	internal const int MAX_PROMPT_LENGTH = 256;

	private readonly INetTillerClient _client;
	private readonly IDeviceRunner _runner;
	private readonly NetTillerStepExecutor _executor;
	private readonly ICliOutputParser? _parser;
	private readonly DeviceDriverRegistry _registry;

	/// <summary>
	/// Initializes a new instance of the <see cref="NetTillerCommandSteps"/> class.
	/// </summary>
	/// <param name="client">The Core client.</param>
	/// <param name="runner">The runner for multi-step flows.</param>
	/// <param name="executor">The shared executor.</param>
	/// <param name="parser">The optional output parser. When <see langword="null"/>, parse requests fail with the <c>TemplateNotFound</c> error code.</param>
	/// <remarks>
	/// The driver registry is the executor's (<see cref="NetTillerStepExecutor.Registry"/>), the one the Core client uses, which names the parser platform of a device type
	/// (<see cref="DeviceDriver.GetTemplatePlatforms(string)"/>); there is one registry per step set, so no two decisions about a device type can disagree.
	/// </remarks>
	public NetTillerCommandSteps(INetTillerClient client, IDeviceRunner runner, NetTillerStepExecutor executor, ICliOutputParser? parser)
	{
		ArgumentNullException.ThrowIfNull(client);
		ArgumentNullException.ThrowIfNull(runner);
		ArgumentNullException.ThrowIfNull(executor);

		_client = client;
		_runner = runner;
		_executor = executor;
		_parser = parser;
		_registry = executor.Registry;
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="StepFailureException">
	/// Thrown with an <c>[NT:Code]</c> reason when <c>request.Command</c> is <see langword="null"/> or whitespace (<c>Unsupported</c>), the target cannot be resolved, the device cannot be reached, or the command fails and <see cref="DeviceCommandOptions.OnErrorRaiseException"/> is set.
	/// </exception>
	public async Task<DeviceCommandResultV2> SendCommandV2Async(DeviceCommandRequestV2 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		NetTillerRequestValidation.RequireCommand(request);

		DeviceTarget target = _executor.ResolveTarget(request.Connection);
		string? deviceType = _executor.ResolveDeviceType(target);
		CommandOptions options = ToCommandOptions(request.ReadTimeout, request.ExpectPattern, request.Intent);

		return await _executor.RunAsync(
			NetTillerOperations.COMMAND_SEND,
			deviceType,
			async token =>
			{
				// Before a session is opened: an invalid pattern is a request problem, not something a connection attempt should discover.
				NetTillerPatterns.EnsureValid(request.ExpectPattern, "expect");
				NetTillerPatterns.EnsureValid(request.ErrorPattern, "error");

				CommandResult raw = await SendAsync(target, request, options, token).ConfigureAwait(false);

				// Inside the executor: creating the driver runs its factory, which a host may have customized, and a failure there must be classified like any other.
				IReadOnlyList<string>? parsePlatforms = IsParseRequested(request.Options) ? ResolveParsePlatforms(deviceType) : null;
				DeviceCommandResultV2 result = BuildResult(request.Command, raw, request.Options, request.Intent, request.ErrorPattern, request.TemplateName, parsePlatforms, NewParsedBudget(), token);
				RaiseIfRequested(result, request.Options);
				return result;
			},
			cancellationToken,
			target: target,
			commandMayChange: MayChange(request.Intent)).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> or <c>request.Commands</c> is <see langword="null"/>.</exception>
	/// <exception cref="StepFailureException">
	/// Thrown with an <c>[NT:Code]</c> reason when <c>request.Commands</c> is empty or contains a <see langword="null"/> element, or the request exceeds the configured command limit (<c>Unsupported</c>), the device cannot be reached, a command cannot run, or a command fails and <see cref="DeviceCommandOptions.OnErrorRaiseException"/> is set.
	/// </exception>
	public async Task<DeviceCommandBatchResultV2> SendCommandsV2Async(DeviceCommandBatchRequestV2 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		NetTillerRequestValidation.RequireCommandBatch(request, _executor.Options.MaxCommandsPerRequest);

		DeviceTarget target = _executor.ResolveTarget(request.Connection);
		string? deviceType = _executor.ResolveDeviceType(target);

		return await _executor.RunAsync(
			NetTillerOperations.COMMAND_SEND_BATCH,
			deviceType,
			token =>
			{
				// Before a session is opened.
				NetTillerPatterns.EnsureValid(request.ErrorPattern, "error");
				return _runner.RunAsync(
					target,
					(operations, innerToken) => RunBatchAsync(operations, request, IsParseRequested(request.Options) ? ResolveParsePlatforms(deviceType) : null, innerToken),
					token);
			},
			cancellationToken,
			target: target,
			commandMayChange: MayChange(request.Intent)).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="StepFailureException">
	/// Thrown with an <c>[NT:Code]</c> reason when the target cannot be resolved or a non-transport failure occurs. A
	/// transport-level failure (authentication, host key, connection, timeout, busy) is reported in the returned result.
	/// </exception>
	public async Task<DeviceProbeResultV2> TestConnectionV2Async(DeviceProbeRequestV2 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		DeviceTarget target = _executor.ResolveTarget(request.Connection);
		string? deviceType = _executor.ResolveDeviceType(target);
		int port = _executor.ReportedPort(target);
		long startTimestamp = _executor.TimeProvider.GetTimestamp();

		return await _executor.RunAsync(
			NetTillerOperations.CONNECTION_TEST,
			deviceType,
			async token =>
			{
				DeviceProbeResult raw = await _client.TestConnectionAsync(target, token).ConfigureAwait(false);
				return MapProbe(raw, target, port, deviceType);
			},
			cancellationToken,
			onTransportFailure: info => new DeviceProbeResultV2(
				Connected: false,
				Host: target.Host,
				Port: port,
				DeviceType: deviceType,
				ErrorCode: info.Code,
				Error: info.Message,
				Duration: _executor.TimeProvider.GetElapsedTime(startTimestamp))
			{
				FailureKind = info.Kind,
				IsRetriable = info.IsRetriable,
			},
			isSuccess: static result => result.Connected,
			target: target).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="StepFailureException">
	/// Thrown with an <c>[NT:Code]</c> reason when the target cannot be resolved or a non-transport failure occurs. A
	/// transport-level failure (authentication, host key, connection, timeout, busy) is reported in the returned result.
	/// </exception>
	public async Task<DeviceDetectResultV2> DetectDeviceTypeV2Async(DeviceDetectRequestV2 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		DeviceTarget target = _executor.ResolveTarget(request.Connection);
		int port = _executor.ReportedPort(target);
		long startTimestamp = _executor.TimeProvider.GetTimestamp();

		return await _executor.RunAsync(
			NetTillerOperations.DEVICE_DETECT,
			_executor.ResolveDeviceType(target),
			async token =>
			{
				DeviceTypeDetectionResult raw = await _client.DetectDeviceTypeAsync(target, cancellationToken: token).ConfigureAwait(false);
				return MapDetect(raw, target, port, _executor.TimeProvider.GetElapsedTime(startTimestamp));
			},
			cancellationToken,
			onTransportFailure: info => new DeviceDetectResultV2(
				Connected: false,
				Host: target.Host,
				Port: port,
				ErrorCode: info.Code,
				Error: info.Message,
				Duration: _executor.TimeProvider.GetElapsedTime(startTimestamp))
			{
				FailureKind = info.Kind,
				IsRetriable = info.IsRetriable,
			},
			isSuccess: static result => result.Connected,
			target: target).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="StepFailureException">
	/// Thrown with an <c>[NT:Code]</c> reason when the target cannot be resolved (the request names a host, port or device type that the worker's override policy refuses, or no host is configured), or when the driver of the device type cannot be created.
	/// </exception>
	/// <remarks>
	/// The step opens no connection. The device type is resolved like every other step resolves it (the request's, else the configured one) and the profile is read from the driver registry of the worker
	/// (<see cref="PortStateExtensions.GetPortStateProfile"/> of the profiles project), so a platform that a host or a plug-in registered, or attached a profile to, is answered, and a device type that the profile excludes (an alias such as <c>cisco_ioswlc</c>) is answered with no profile.
	/// The lookup runs inside the executor: it can create the driver of a host or a plug-in, and a failure there is classified like any other.
	/// </remarks>
	public async Task<PortProfileResultV2> GetPortProfileV2Async(PortProfileRequestV2 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		DeviceTarget target = _executor.ResolveTarget(request.Connection);
		string? deviceType = _executor.ResolveDeviceType(target);

		return await _executor.RunAsync(
			NetTillerOperations.PORT_PROFILE,
			deviceType,
			_ => Task.FromResult(new PortProfileResultV2(_registry.GetPortStateProfile(deviceType) is { } state ? PortProfileMapper.ToDto(state) : null)),
			cancellationToken,
			target: target).ConfigureAwait(false);
	}

	/// <summary>
	/// Sends the command through the Core client and tells a request problem from a driver problem when a regular expression times out.
	/// </summary>
	/// <exception cref="NetTillerRequestException">Thrown when the request's expect pattern is too expensive for the device output (mapped to <c>Unsupported</c>).</exception>
	/// <remarks>
	/// A timeout of any other pattern (the driver's, the prompt's) is left as it is: it is an ordinary read failure, and the request cannot be blamed for it.
	/// </remarks>
	private async Task<CommandResult> SendAsync(DeviceTarget target, DeviceCommandRequestV2 request, CommandOptions options, CancellationToken cancellationToken)
	{
		try
		{
			return await _client.SendCommandAsync(target, request.Command, options, cancellationToken).ConfigureAwait(false);
		}
		catch (DeviceReadException ex) when (NetTillerPatterns.TimedOutOnRequestPattern(ex, request.ExpectPattern))
		{
			throw new NetTillerRequestException(NetTillerFailureMapper.REGEX_TIMEOUT_MESSAGE, ex);
		}
		catch (RegexMatchTimeoutException ex) when (NetTillerPatterns.TimedOutOnRequestPattern(ex, request.ExpectPattern))
		{
			throw new NetTillerRequestException(NetTillerFailureMapper.REGEX_TIMEOUT_MESSAGE, ex);
		}
	}

	private static CommandOptions ToCommandOptions(TimeSpan? readTimeout, string? expectPattern, DeviceCommandIntent intent) => new()
	{
		ReadTimeout = readTimeout,
		ReplyEndPattern = string.IsNullOrEmpty(expectPattern) ? null : expectPattern,

		Intent = MayChange(intent) ? CommandIntent.MayChange : CommandIntent.ReadOnly,
	};

	// Only the declared value counts: anything else is a command that may change the device.
	private static bool MayChange(DeviceCommandIntent intent) => intent != DeviceCommandIntent.ReadOnly;

	private void RaiseIfRequested(DeviceCommandResultV2 result, DeviceCommandOptions options)
	{
		if (result.ErrorCode is not null && (options & DeviceCommandOptions.OnErrorRaiseException) == DeviceCommandOptions.OnErrorRaiseException)
		{
			throw _executor.CreateFailure(result.ErrorCode, result.Error);
		}
	}
}
