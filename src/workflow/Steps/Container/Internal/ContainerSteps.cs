// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.ComponentModel;
using System.Diagnostics.Metrics;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GoldBull.Workflow.Steps.Container.Internal;

/// <summary>Runs one container of an allowed image and removes it.</summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by the dependency injection registration.")]
internal sealed partial class ContainerSteps(
	ContainerEngines engines,
	IConnectionSecrets secrets,
	ContainerStepOptions options,
	string optionsName,
	TimeProvider clock,
	ILogger<ContainerSteps>? logger = null,
	IMeterFactory? meterFactory = null) : IContainerSteps
{
	public const string SECRET_MARKER = "secret:";
	public const string RUN_LABEL = "goldbull.container-run";

	private const string SPEC_LABEL = RUN_LABEL + ".spec";
	private const string ATTEMPT_LABEL = RUN_LABEL + ".attempt";
	private const string STEP = "Container/Run";
	private const int MAX_KEY_LENGTH = 256;
	private const int MAX_SERVER_TEXT = 200;

	// Calls that must end also when the step is cancelled: the creation, whose container would be left otherwise, and the removal
	private static readonly TimeSpan _cleanupTimeout = TimeSpan.FromSeconds(60);

	private readonly Meter _meter = meterFactory?.Create(WorkflowInfrastructureMeter.Instance.Name, "V1") ?? WorkflowInfrastructureMeter.Instance;

	public static bool IsVariable(string name) => Variable().IsMatch(name);

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Any failure becomes a StepFailureException that holds no secret.")]
	public async Task<ContainerRunResultV1> RunV1Async(
		ContainerRunRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		cancellationToken.ThrowIfCancellationRequested();
		UpDownCounter<long> active = _meter.CreateUpDownCounter<long>("step.container_run.active");
		_meter.CreateCounter<long>("step.container_run.runs").Add(1);
		active.Add(1);
		// Every secret that can come back: those read now, and those a joined container was created with
		List<string> known = [];
		try
		{
			(ContainerImageOptions image, TimeSpan timeout) = Check(request);
			Dictionary<string, string> values = await ReadSecretsAsync(image, cancellationToken).ConfigureAwait(false);
			known.AddRange(values.Values);
			return await RunAsync(request, context?.Instance.InstanceId ?? string.Empty, image, values, timeout, known, cancellationToken)
				.ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception exception) when (exception is not (OutOfMemoryException or StackOverflowException))
		{
			_meter.CreateCounter<long>("step.container_run.failures").Add(1);
			StepFailureException failure = exception switch
			{
				StepFailureException refused => refused,
				RuntimeSettingNotSupportedException { Setting.Name: "HostConfig.MemorySwap" } => Deny(
					"The container engine cannot limit swap (HostConfig.MemorySwap). Set ContainerStepOptions.AllowSwap to run without a swap limit."),
				RuntimeSettingNotSupportedException unsupported => Deny($"The container engine cannot keep the container within the limits of the step: {unsupported.Setting.Name}."),
				DockerImageNotFoundException => Refuse("The image is not on the engine; the step does not pull images."),
				// The message of the engine can repeat what was sent to it
				DockerApiException api => Refuse($"The container engine refused the call: {Shorten(new ContainerRedaction(known).Apply(api.Message))}"),
				// E2BIG, and ERROR_FILENAME_EXCED_RANGE of Windows
				Win32Exception { NativeErrorCode: 7 or 206 } => Deny(
					"A command argument or an environment value is longer than the operating system allows for the docker command."),
				ConnectionException
				{
					Reason: ConnectionFailureReason.UnknownConnection or ConnectionFailureReason.StepNotAllowed or ConnectionFailureReason.UnknownAuthentication
						or ConnectionFailureReason.RequestRefused or ConnectionFailureReason.AddressBlocked
				} => Deny("A secret of the image could not be read."),
				ConnectionException => Refuse("A secret of the image could not be read."),
				_ => Refuse($"The container engine could not be used: {exception.GetType().Name}."),
			};
			if (logger is not null)
			{
				LogFailedStep(logger, STEP, failure.Message);
				if (exception is RuntimeSettingNotSupportedException { LeftContainerId: { } left })
				{
					LogLeftContainer(logger, left, "the engine did not remove the container it had refused.");
				}
			}

			throw failure;
		}
		finally
		{
			active.Add(-1);
		}
	}

	// Any other value is set in the environment of the docker command itself
	private static bool FitsIntoEnvironmentFile(string name, string value)
		=> value.AsSpan().IndexOfAny('\r', '\n') < 0 && Encoding.UTF8.GetByteCount(name) + 1 + Encoding.UTF8.GetByteCount(value) < 64 * 1024;

	private static bool SteersTheCommand(string name) => SteeringVariable().IsMatch(name);

	private static StepFailureException Refuse(string message) => new(message, (FailureDetails?)null);

	// A refusal that stays the same on every attempt
	private static StepFailureException Deny(string message) => new(message, new FailureDetails(typeof(StepFailureException).FullName!, message, isNonRetriable: true));

	// Redacted before it is cut, so that no half of a secret is left
	private static string Shorten(string text)
		=> text.Length <= MAX_SERVER_TEXT ? text : text[..(char.IsHighSurrogate(text[MAX_SERVER_TEXT - 1]) ? MAX_SERVER_TEXT - 1 : MAX_SERVER_TEXT)];

	// Everything of the request is judged here, so that a refused request reaches no engine
	private (ContainerImageOptions Image, TimeSpan Timeout) Check(ContainerRunRequestV1 request)
	{
		ContainerImageOptions image = (request.Image is not null && ImageReference.IsImage(request.Image)
				? options.AllowedImages.FirstOrDefault(entry => ImageReference.Matches(request.Image, entry.Image))
				: null)
			?? throw Deny("The image is not in ContainerStepOptions.AllowedImages.");

		if (string.IsNullOrWhiteSpace(request.Key) || request.Key.Length > MAX_KEY_LENGTH)
		{
			throw Deny("The request needs a key of at most 256 characters.");
		}

		if (request.Command?.Any(static argument => argument?.Contains('\0', StringComparison.Ordinal) != false) == true)
		{
			throw Deny("An argument of the command is missing or holds a null character.");
		}

		foreach ((string name, string value) in request.Environment ?? new Dictionary<string, string>())
		{
			// Neither is quoted: a value could stand in the name
			if (!IsVariable(name) || value?.Contains('\0', StringComparison.Ordinal) != false || image.SecretEnvironment.ContainsKey(name))
			{
				throw Deny("An environment variable of the request has no usable name or value, or is one the host fills.");
			}
		}

		if (request.Environment?.Any(static pair => !FitsIntoEnvironmentFile(pair.Key, pair.Value) && SteersTheCommand(pair.Key)) == true)
		{
			throw Deny("A value of several lines or of 64 KiB cannot be given to a variable that would change how the docker command runs.");
		}

		// Who chooses what runs beside a secret can print it in any form
		if (image is { SecretEnvironment.Count: > 0, AllowRequestInput: false } && (request.Command is not null || request.Environment is { Count: > 0 }))
		{
			throw Deny("An image with secrets takes no command and no environment unless its AllowRequestInput is set.");
		}

		TimeSpan timeout = request.Timeout ?? options.DefaultTimeout;
		return timeout > TimeSpan.Zero && timeout <= options.MaxTimeout
			? (image, timeout)
			: throw Deny("The timeout is not above zero and at most ContainerStepOptions.MaxTimeout.");
	}

	private async Task<Dictionary<string, string>> ReadSecretsAsync(ContainerImageOptions image, CancellationToken cancellationToken)
	{
		Dictionary<string, string> values = new(StringComparer.Ordinal);
		foreach ((string variable, string reference) in image.SecretEnvironment)
		{
			// The resolver reads settings of a connection, so the reference is given to it as one
			ConnectionDefinition holder = new()
			{
				Name = "container-options",
				Type = "container",
				Settings = new Dictionary<string, string> { ["Value"] = reference },
			};
			values[variable] = await secrets.ReadAsync(holder, "Value", cancellationToken).ConfigureAwait(false)
				?? throw Deny("A secret of the image could not be read.");
		}

		return values;
	}

	private async Task<ContainerRunResultV1> RunAsync(
		ContainerRunRequestV1 request,
		string instance,
		ContainerImageOptions image,
		Dictionary<string, string> values,
		TimeSpan timeout,
		List<string> known,
		CancellationToken cancellationToken)
	{
		// The instance is part of the name, so that two runs of a workflow never meet in one container
		string name = "gb-run-" + Hash(JsonSerializer.SerializeToUtf8Bytes([optionsName, instance, request.Key], ContainerJsonContext.Default.StringArray))[..40];
		string spec = Specification(request, image);

		using IContainerEngine engine = engines.Open(options.Endpoint);
		ContainerState? present = await engine.InspectAsync(name, cancellationToken).ConfigureAwait(false);
		string? id = null;
		if (present is null)
		{
			cancellationToken.ThrowIfCancellationRequested();
			id = await CreateAsync(engine, Describe(name, spec, request, values), known).ConfigureAwait(false);
		}

		bool created = id is not null;
		if (id is null)
		{
			present ??= await engine.InspectAsync(name, cancellationToken).ConfigureAwait(false) ?? throw Gone();
			Join(present, spec, image, known);
			id = present.Id;
		}

		ContainerRedaction redaction = new(known);
		bool succeeded = false;
		try
		{
			using CancellationTokenSource limit = new(timeout, clock);
			using CancellationTokenSource either = CancellationTokenSource.CreateLinkedTokenSource(limit.Token, cancellationToken);
			long exitCode;
			try
			{
				cancellationToken.ThrowIfCancellationRequested();
				if (created || present!.Status == "created")
				{
					await engine.StartAsync(id, either.Token).ConfigureAwait(false);
				}

				exitCode = await engine.WaitAsync(id, either.Token).ConfigureAwait(false);
			}
			catch (OperationCanceledException) when (limit.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
			{
				throw Refuse(string.Create(CultureInfo.InvariantCulture, $"The container did not end within {timeout.TotalSeconds} seconds."));
			}

			string text = string.Empty;
			bool cut = false;
			if (!request.OmitOutput)
			{
				// Room for the characters asked for, at up to four bytes each, and for one secret at the cut
				ContainerLogs logs = await engine
					.ReadLogsAsync(id, (options.MaxLogLength * 4) + (redaction.LongestBytes * 2), cancellationToken)
					.ConfigureAwait(false);
				(text, cut) = redaction.ApplyAndCut(logs, options.MaxLogLength);
			}

			succeeded = true;
			return new ContainerRunResultV1(exitCode, text, cut);
		}
		catch (DockerContainerNotFoundException)
		{
			throw Gone();
		}
		finally
		{
			// Who only waited stops nothing: the container belongs to the one who created it until its result has been read
			if (created || succeeded)
			{
				await RemoveAsync(engine, id, redaction).ConfigureAwait(false);
			}
		}
	}

	// Another attempt ended the run; running the image again for this one would do its work twice
	private static StepFailureException Gone()
	{
		const string MESSAGE = "The container of this run was removed while it was awaited; the image is not run again.";
		return new StepFailureException(MESSAGE, new FailureDetails(typeof(StepFailureException).FullName!, MESSAGE, isNonRetriable: true));
	}

	private static void Join(ContainerState present, string spec, ContainerImageOptions image, List<string> known)
	{
		if (!present.Labels.TryGetValue(SPEC_LABEL, out string? held) || held != spec)
		{
			// Neither its logs nor its removal: it is not the run that was asked for
			throw Deny("The key was used for a run with another image, command or environment.");
		}

		// The values can have changed since it was created, so the ones it holds are taken out as well
		foreach (string variable in image.SecretEnvironment.Keys)
		{
			string prefix = variable + "=";
			string entry = present.Environment.LastOrDefault(item => item.StartsWith(prefix, StringComparison.Ordinal))
				?? throw Refuse("The secrets of the container of this run cannot be read, so its logs cannot be returned.");
			known.Add(entry[prefix.Length..]);
		}
	}

	// Not stopped by the step: an abandoned call can still create the container, with its secrets, and nobody would know of it
	private async Task<string?> CreateAsync(IContainerEngine engine, CreateContainerParameters parameters, List<string> known)
	{
		string attempt = Guid.NewGuid().ToString("N");
		parameters.Labels![ATTEMPT_LABEL] = attempt;
		using CancellationTokenSource creating = new(_cleanupTimeout, clock);
		try
		{
			return await engine.CreateAsync(parameters, creating.Token).ConfigureAwait(false);
		}
		catch
		{
			await RemoveLostAsync(engine, parameters.Name!, attempt, new ContainerRedaction(known)).ConfigureAwait(false);
			throw;
		}
	}

	// The answer to a creation can be lost after the container was made
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The failure of the creation is the one to report.")]
	private async Task RemoveLostAsync(IContainerEngine engine, string name, string attempt, ContainerRedaction redaction)
	{
		try
		{
			using CancellationTokenSource limit = new(_cleanupTimeout, clock);
			ContainerState? left = await engine.InspectAsync(name, limit.Token).ConfigureAwait(false);
			if (left is not null && left.Labels.TryGetValue(ATTEMPT_LABEL, out string? held) && held == attempt)
			{
				await RemoveAsync(engine, left.Id, redaction).ConfigureAwait(false);
			}
		}
		catch (Exception exception) when (exception is not (OutOfMemoryException or StackOverflowException))
		{
			if (logger is not null)
			{
				LogLeftContainer(logger, name, Shorten(redaction.Apply(exception.Message)));
			}
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A removal that fails must not hide the result or the failure of the run.")]
	private async Task RemoveAsync(IContainerEngine engine, string id, ContainerRedaction redaction)
	{
		try
		{
			using CancellationTokenSource limit = new(_cleanupTimeout, clock);
			await engine.RemoveAsync(id, limit.Token).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is not (OutOfMemoryException or StackOverflowException))
		{
			if (logger is not null)
			{
				LogLeftContainer(logger, id, Shorten(redaction.Apply(exception.Message)));
			}
		}
	}

	private CreateContainerParameters Describe(string name, string spec, ContainerRunRequestV1 request, Dictionary<string, string> values) => new()
	{
		Name = name,
		Image = request.Image,
		Cmd = request.Command is null ? null : [.. request.Command],
		Env =
		[
			.. (request.Environment ?? new Dictionary<string, string>()).Select(static pair => $"{pair.Key}={pair.Value}"),
			.. values.Select(static pair => $"{pair.Key}={pair.Value}"),
		],
		Labels = new Dictionary<string, string> { [RUN_LABEL] = "true", [SPEC_LABEL] = spec },
		HostConfig = new HostConfig
		{
			Privileged = false,
			CapDrop = ["ALL"],
			SecurityOpt = ["no-new-privileges"],
			Memory = options.MemoryLimitBytes,
			// -1 is no limit; left unset, an engine that cannot limit swap would warn all the same
			MemorySwap = options.AllowSwap ? -1 : options.MemoryLimitBytes,
			NanoCPUs = options.NanoCpus,
			PidsLimit = options.PidsLimit,
			// Bounds the disk the logs take on the engine
			LogConfig = new LogConfig
			{
				Type = "json-file",
				Config = new Dictionary<string, string>
				{
					["max-size"] = string.Create(CultureInfo.InvariantCulture, $"{LogTail.FILE_BYTES}"),
					["max-file"] = "2",
				},
			},
		},
		NetworkingConfig = new NetworkingConfig
		{
			EndpointsConfig = new Dictionary<string, EndpointSettings> { [options.AllowNetwork ? "bridge" : "none"] = new() },
		},
	};

	// What makes a run the same run; the references of the secrets stand for their values
	private static string Specification(ContainerRunRequestV1 request, ContainerImageOptions image)
	{
		ArrayBufferWriter<byte> buffer = new();
		using (Utf8JsonWriter writer = new(buffer))
		{
			writer.WriteStartObject();
			writer.WriteString("image", request.Image);
			if (request.Command is not null)
			{
				writer.WriteStartArray("command");
				foreach (string argument in request.Command)
				{
					writer.WriteStringValue(argument);
				}

				writer.WriteEndArray();
			}

			Write(writer, "environment", request.Environment ?? new Dictionary<string, string>());
			Write(writer, "secrets", image.SecretEnvironment);
			writer.WriteEndObject();
		}

		return Hash(buffer.WrittenSpan);

		static void Write(Utf8JsonWriter writer, string name, IEnumerable<KeyValuePair<string, string>> pairs)
		{
			writer.WriteStartObject(name);
			foreach ((string key, string value) in pairs.OrderBy(static pair => pair.Key, StringComparer.Ordinal))
			{
				writer.WriteString(key, value);
			}

			writer.WriteEndObject();
		}
	}

	private static string Hash(ReadOnlySpan<byte> data) => Convert.ToHexStringLower(SHA256.HashData(data));

	[LoggerMessage(EventId = 2901, Level = LogLevel.Warning, Message = "{Step} failed: {Error}")]
	private static partial void LogFailedStep(ILogger logger, string step, string error);

	[LoggerMessage(EventId = 2902, Level = LogLevel.Warning, Message = "The container {Container} could not be removed: {Error}")]
	private static partial void LogLeftContainer(ILogger logger, string container, string error);

	[GeneratedRegex(@"^[A-Za-z_][A-Za-z0-9_]*\z", RegexOptions.CultureInvariant)]
	private static partial Regex Variable();

	// What the docker command, its runtime, its TLS and its helpers read
	[GeneratedRegex(
		@"^(PATH|PATHEXT|HOME|USERPROFILE|APPDATA|LOCALAPPDATA|PROGRAMDATA|PROGRAMFILES|SYSTEMROOT|SYSTEMDRIVE|WINDIR|COMSPEC|TEMP|TMP|TMPDIR|SSLKEYLOGFILE|GODEBUG|GOTRACEBACK|GOGC|GOMEMLIMIT|GOMAXPROCS|.*_PROXY|(DOCKER|CONTAINERD|NERDCTL|BUILDKIT|BUILDX|LD|DYLD|WSL|SSL_CERT|XDG|SSH|OTEL|GRPC)_.*|WSLENV)\z",
		RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
	private static partial Regex SteeringVariable();
}
