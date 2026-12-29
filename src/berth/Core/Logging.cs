// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth;

internal readonly struct TruncatedId
{
	private readonly string _id;

	public TruncatedId(string id)
	{
		_id = id;
	}

	public override string ToString()
	{
		return _id.Substring(0, Math.Min(12, _id.Length));
	}
}

internal static partial class Logging
{
	private static readonly string[] LineEndings = { "\r\n", "\n" };

	[LoggerMessage(Level = LogLevel.Information, Message = "Pattern {IgnorePattern} added to the regex cache")]
	private static partial void IgnorePatternAddedCore(ILogger logger, Regex ignorePattern);

	[LoggerMessage(Level = LogLevel.Information, Message = "Docker container {Id} created")]
	private static partial void DockerContainerCreatedCore(ILogger logger, TruncatedId id);

	[LoggerMessage(Level = LogLevel.Information, Message = "Start Docker container {Id}")]
	private static partial void StartDockerContainerCore(ILogger logger, TruncatedId id);

	[LoggerMessage(Level = LogLevel.Information, Message = "Stop Docker container {Id}")]
	private static partial void StopDockerContainerCore(ILogger logger, TruncatedId id);

	[LoggerMessage(Level = LogLevel.Information, Message = "Pause Docker container {Id}")]
	private static partial void PauseDockerContainerCore(ILogger logger, TruncatedId id);

	[LoggerMessage(Level = LogLevel.Information, Message = "Unpause Docker container {Id}")]
	private static partial void UnpauseDockerContainerCore(ILogger logger, TruncatedId id);

	[LoggerMessage(Level = LogLevel.Information, Message = "Delete Docker container {Id}")]
	private static partial void DeleteDockerContainerCore(ILogger logger, TruncatedId id);

	[LoggerMessage(Level = LogLevel.Information, Message = "Wait for Docker container {Id} to complete readiness checks")]
	private static partial void StartReadinessCheckCore(ILogger logger, TruncatedId id);

	[LoggerMessage(Level = LogLevel.Information, Message = "Docker container {Id} ready")]
	private static partial void CompleteReadinessCheckCore(ILogger logger, TruncatedId id);

	[LoggerMessage(Level = LogLevel.Information, Message = "Copy tar archive to container: Content length: {Length} byte(s), Docker container: {Id}")]
	private static partial void CopyArchiveToDockerContainerCore(ILogger logger, long length, TruncatedId id);

	[LoggerMessage(Level = LogLevel.Information, Message = "Read \"{Path}\" from Docker container {Id}")]
	private static partial void ReadArchiveFromDockerContainerCore(ILogger logger, string path, TruncatedId id);

	[LoggerMessage(Level = LogLevel.Information, Message = "Attach {OutputConsumer} at Docker container {Id}")]
	private static partial void AttachToDockerContainerCore(ILogger logger, Type outputConsumer, TruncatedId id);

	[LoggerMessage(Level = LogLevel.Warning, Message = "Cannot read the stdout and stderr of Docker container {Id}")]
	private static partial void CanNotReadDockerContainerOutputCore(ILogger logger, TruncatedId id, Exception exception);

	[LoggerMessage(Level = LogLevel.Information, Message = "Connect Docker container {ContainerId} to Docker network {NetworkId}")]
	private static partial void ConnectToDockerNetworkCore(ILogger logger, TruncatedId containerId, TruncatedId networkId);

	[LoggerMessage(Level = LogLevel.Information, Message = "Execute \"{Command}\" at Docker container {Id}")]
	private static partial void ExecuteCommandInDockerContainerCore(ILogger logger, string command, TruncatedId id);

	[LoggerMessage(Level = LogLevel.Information, Message = "Docker image {FullName} created")]
	private static partial void DockerImageCreatedCore(ILogger logger, string fullName);

	[LoggerMessage(Level = LogLevel.Warning, Message = "Retry creating Docker image {FullName}, Attempt: {Attempt}/{MaxAttempts}, Delay: {Delay} ms, Reason: {Reason}")]
	private static partial void RetryCreateDockerImageCore(ILogger logger, string fullName, int attempt, int maxAttempts, int delay, string reason);

	[LoggerMessage(Level = LogLevel.Information, Message = "Docker image {FullName} built")]
	private static partial void DockerImageBuiltCore(ILogger logger, string fullName);

	[LoggerMessage(Level = LogLevel.Debug, Message = "Build Docker image {FullName} with \"{Command}\"")]
	private static partial void BuildDockerImageCore(ILogger logger, string fullName, string command);

	[LoggerMessage(Level = LogLevel.Debug, Message = "Docker image {FullName} build output:{Output}")]
	private static partial void DockerImageBuildOutputCore(ILogger logger, string fullName, string output);

	[LoggerMessage(Level = LogLevel.Warning, Message = "The image build parameter {ParameterName} is not applied to the Docker image build because the Docker CLI does not provide an equivalent argument")]
	private static partial void ImageBuildParameterNotSupportedCore(ILogger logger, string parameterName);

	[LoggerMessage(Level = LogLevel.Information, Message = "Delete Docker image {FullName}")]
	private static partial void DeleteDockerImageCore(ILogger logger, string fullName);

	[LoggerMessage(Level = LogLevel.Information, Message = "Docker network {Id} created")]
	private static partial void DockerNetworkCreatedCore(ILogger logger, TruncatedId id);

	[LoggerMessage(Level = LogLevel.Information, Message = "Delete Docker network {Id}")]
	private static partial void DeleteDockerNetworkCore(ILogger logger, TruncatedId id);

	[LoggerMessage(Level = LogLevel.Information, Message = "Docker volume {Name} created")]
	private static partial void DockerVolumeCreatedCore(ILogger logger, string name);

	[LoggerMessage(Level = LogLevel.Information, Message = "Delete Docker volume {Name}")]
	private static partial void DeleteDockerVolumeCore(ILogger logger, string name);

	[LoggerMessage(Level = LogLevel.Information, Message = "{RuntimeInfo}")]
	private static partial void DockerRuntimeInfoCore(ILogger logger, string runtimeInfo);

	[LoggerMessage(Level = LogLevel.Error, Message = "Failed to retrieve Docker container runtime information")]
	private static partial void DockerRuntimeInfoFailedCore(ILogger logger, Exception exception);

	[LoggerMessage(Level = LogLevel.Error, Message = "ID={ID}: {Error}")]
	private static partial void EngineErrorCore(ILogger logger, string? id, string? error);

	[LoggerMessage(Level = LogLevel.Debug, Message = "{Stream}")]
	private static partial void EngineStreamCore(ILogger logger, string stream);

	[LoggerMessage(Level = LogLevel.Debug, Message = "ID={ID}: {Status} {Percentage,6:F2}% ({Current}/{Total})")]
	private static partial void EngineProgressCore(ILogger logger, string? id, string? status, double? percentage, long? current, long? total);

	[LoggerMessage(Level = LogLevel.Debug, Message = "ID={ID}: {Status}")]
	private static partial void EngineStatusCore(ILogger logger, string? id, string? status);

	[LoggerMessage(Level = LogLevel.Debug, Message = "Auxiliary data: {ExtensionData}")]
	private static partial void EngineAuxiliaryDataCore(ILogger logger, string extensionData);

	[LoggerMessage(Level = LogLevel.Information, Message = "Add file to tar archive: Content length: {Length} byte(s), Target file: \"{Target}\", UID: {Uid}, GID: {Gid}, Mode: {Mode}")]
	private static partial void AddFileToTarArchiveCore(ILogger logger, long length, string target, int uid, int gid, string mode);

	[LoggerMessage(Level = LogLevel.Information, Message = "Add file to tar archive: Source file: \"{Source}\", Target file: \"{Target}\", UID: {Uid}, GID: {Gid}, Mode: {Mode}")]
	private static partial void AddFileToTarArchiveCore(ILogger logger, string source, string target, int uid, int gid, string mode);

	[LoggerMessage(Level = LogLevel.Information, Message = "Docker config \"{DockerConfigFilePath}\" not found")]
	private static partial void DockerConfigFileNotFoundCore(ILogger logger, string dockerConfigFilePath);

	[LoggerMessage(Level = LogLevel.Information, Message = "Searching Docker registry credential in {CredentialStore}")]
	private static partial void SearchingDockerRegistryCredentialCore(ILogger logger, string credentialStore);

	[LoggerMessage(Level = LogLevel.Warning, Message = "The \"auth\" property value kind for {DockerRegistry} is invalid: {ValueKind}")]
	private static partial void DockerRegistryAuthPropertyValueKindInvalidCore(ILogger logger, string dockerRegistry, JsonValueKind valueKind);

	[LoggerMessage(Level = LogLevel.Warning, Message = "The \"auth\" property value for {DockerRegistry} not found")]
	private static partial void DockerRegistryAuthPropertyValueNotFoundCore(ILogger logger, string dockerRegistry);

	[LoggerMessage(Level = LogLevel.Warning, Message = "The \"auth\" property value for {DockerRegistry} is not a valid Base64 string")]
	private static partial void DockerRegistryAuthPropertyValueInvalidBase64Core(ILogger logger, string dockerRegistry, Exception exception);

	[LoggerMessage(Level = LogLevel.Warning, Message = "The \"auth\" property value for {DockerRegistry} should contain one colon separating the username and the password (basic authentication)")]
	private static partial void DockerRegistryAuthPropertyValueInvalidBasicAuthenticationFormatCore(ILogger logger, string dockerRegistry);

	[LoggerMessage(Level = LogLevel.Information, Message = "Docker registry credential {DockerRegistry} not found")]
	private static partial void DockerRegistryCredentialNotFoundCore(ILogger logger, string dockerRegistry);

	[LoggerMessage(Level = LogLevel.Information, Message = "Docker registry credential {DockerRegistry} found")]
	private static partial void DockerRegistryCredentialFoundCore(ILogger logger, string dockerRegistry);

	[LoggerMessage(Level = LogLevel.Warning, Message = "Reuse is an experimental feature. For more information, visit: https://dotnet.testcontainers.org/api/resource_reuse/")]
	private static partial void ReusableExperimentalFeatureCore(ILogger logger);

	[LoggerMessage(Level = LogLevel.Information, Message = "Reusable resource found")]
	private static partial void ReusableResourceFoundCore(ILogger logger);

	[LoggerMessage(Level = LogLevel.Information, Message = "Reusable resource not found, create resource")]
	private static partial void ReusableResourceNotFoundCore(ILogger logger);

	public static void IgnorePatternAdded(this ILogger logger, Regex ignorePattern)
	{
		IgnorePatternAddedCore(logger, ignorePattern);
	}

	public static void DockerContainerCreated(this ILogger logger, string id)
	{
		DockerContainerCreatedCore(logger, new TruncatedId(id));
	}

	public static void StartDockerContainer(this ILogger logger, string id)
	{
		StartDockerContainerCore(logger, new TruncatedId(id));
	}

	public static void StopDockerContainer(this ILogger logger, string id)
	{
		StopDockerContainerCore(logger, new TruncatedId(id));
	}

	public static void PauseDockerContainer(this ILogger logger, string id)
	{
		PauseDockerContainerCore(logger, new TruncatedId(id));
	}

	public static void UnpauseDockerContainer(this ILogger logger, string id)
	{
		UnpauseDockerContainerCore(logger, new TruncatedId(id));
	}

	public static void DeleteDockerContainer(this ILogger logger, string id)
	{
		DeleteDockerContainerCore(logger, new TruncatedId(id));
	}

	public static void StartReadinessCheck(this ILogger logger, string id)
	{
		StartReadinessCheckCore(logger, new TruncatedId(id));
	}

	public static void CompleteReadinessCheck(this ILogger logger, string id)
	{
		CompleteReadinessCheckCore(logger, new TruncatedId(id));
	}

	public static void CopyArchiveToDockerContainer(this ILogger logger, string id, long length)
	{
		CopyArchiveToDockerContainerCore(logger, length, new TruncatedId(id));
	}

	public static void ReadArchiveFromDockerContainer(this ILogger logger, string id, string path)
	{
		ReadArchiveFromDockerContainerCore(logger, path, new TruncatedId(id));
	}

	public static void AttachToDockerContainer(this ILogger logger, string id, Type type)
	{
		AttachToDockerContainerCore(logger, type, new TruncatedId(id));
	}

	public static void CanNotReadDockerContainerOutput(this ILogger logger, string id, Exception e)
	{
		CanNotReadDockerContainerOutputCore(logger, new TruncatedId(id), e);
	}

	public static void ConnectToDockerNetwork(this ILogger logger, string networkId, string containerId)
	{
		ConnectToDockerNetworkCore(logger, new TruncatedId(containerId), new TruncatedId(networkId));
	}

	public static void ExecuteCommandInDockerContainer(this ILogger logger, string id, IEnumerable<string> command)
	{
		var commandLine = string.Join(" ", command);
		ExecuteCommandInDockerContainerCore(logger, commandLine, new TruncatedId(id));
	}

	public static void DockerImageCreated(this ILogger logger, IImage image)
	{
		DockerImageCreatedCore(logger, image.FullName);
	}

	public static void RetryCreateDockerImage(this ILogger logger, IImage image, int attempt, int maxAttempts, TimeSpan delay, string reason)
	{
		RetryCreateDockerImageCore(logger, image.FullName, attempt, maxAttempts, (int)delay.TotalMilliseconds, reason);
	}

	public static void DockerImageBuilt(this ILogger logger, IImage image)
	{
		DockerImageBuiltCore(logger, image.FullName);
	}

	public static void BuildDockerImage(this ILogger logger, IImage image, IEnumerable<string> command)
	{
		if (logger.IsEnabled(LogLevel.Debug))
		{
			var commandLine = string.Join(" ", command);
			BuildDockerImageCore(logger, image.FullName, commandLine);
		}
	}

	public static void DockerImageBuildOutput(this ILogger logger, IImage image, ExecResult execResult)
	{
		if (logger.IsEnabled(LogLevel.Debug))
		{
			var output = GetOutput(execResult);
			DockerImageBuildOutputCore(logger, image.FullName, output);
		}
	}

	public static void ImageBuildParameterNotSupported(this ILogger logger, string parameterName)
	{
		ImageBuildParameterNotSupportedCore(logger, parameterName);
	}

	public static void DeleteDockerImage(this ILogger logger, IImage image)
	{
		DeleteDockerImageCore(logger, image.FullName);
	}

	public static void DockerNetworkCreated(this ILogger logger, string id)
	{
		DockerNetworkCreatedCore(logger, new TruncatedId(id));
	}

	public static void DeleteDockerNetwork(this ILogger logger, string id)
	{
		DeleteDockerNetworkCore(logger, new TruncatedId(id));
	}

	public static void DockerVolumeCreated(this ILogger logger, string name)
	{
		DockerVolumeCreatedCore(logger, name);
	}

	public static void DeleteDockerVolume(this ILogger logger, string name)
	{
		DeleteDockerVolumeCore(logger, name);
	}

	public static void DockerRuntimeInfo(this ILogger logger, string runtimeInfo)
	{
		DockerRuntimeInfoCore(logger, runtimeInfo);
	}

	public static void DockerRuntimeInfoFailed(this ILogger logger, Exception exception) => DockerRuntimeInfoFailedCore(logger, exception);

	public static void EngineError(this ILogger logger, string? id, string? error) => EngineErrorCore(logger, id, error);

	public static void EngineStream(this ILogger logger, string stream) => EngineStreamCore(logger, stream);

	public static void EngineProgress(this ILogger logger, string? id, string? status, double? percentage, long? current, long? total)
		=> EngineProgressCore(logger, id, status, percentage, current, total);

	public static void EngineStatus(this ILogger logger, string? id, string? status) => EngineStatusCore(logger, id, status);

	public static void EngineAuxiliaryData(this ILogger logger, string extensionData) => EngineAuxiliaryDataCore(logger, extensionData);

	public static void AddFileToTarArchive(this ILogger logger, long length, string target, int uid, int gid, string mode)
	{
		AddFileToTarArchiveCore(logger, length, target, uid, gid, mode);
	}

	public static void AddFileToTarArchive(this ILogger logger, string source, string target, int uid, int gid, string mode)
	{
		AddFileToTarArchiveCore(logger, source, target, uid, gid, mode);
	}

	public static void DockerConfigFileNotFound(this ILogger logger, string dockerConfigFilePath)
	{
		DockerConfigFileNotFoundCore(logger, dockerConfigFilePath);
	}

	public static void SearchingDockerRegistryCredential(this ILogger logger, string credentialStore)
	{
		SearchingDockerRegistryCredentialCore(logger, credentialStore);
	}

	public static void DockerRegistryAuthPropertyValueKindInvalid(this ILogger logger, string dockerRegistry, JsonValueKind valueKind)
	{
		DockerRegistryAuthPropertyValueKindInvalidCore(logger, dockerRegistry, valueKind);
	}

	public static void DockerRegistryAuthPropertyValueNotFound(this ILogger logger, string dockerRegistry)
	{
		DockerRegistryAuthPropertyValueNotFoundCore(logger, dockerRegistry);
	}

	public static void DockerRegistryAuthPropertyValueInvalidBase64(this ILogger logger, string dockerRegistry, Exception e)
	{
		DockerRegistryAuthPropertyValueInvalidBase64Core(logger, dockerRegistry, e);
	}

	public static void DockerRegistryAuthPropertyValueInvalidBasicAuthenticationFormat(this ILogger logger, string dockerRegistry)
	{
		DockerRegistryAuthPropertyValueInvalidBasicAuthenticationFormatCore(logger, dockerRegistry);
	}

	public static void DockerRegistryCredentialNotFound(this ILogger logger, string dockerRegistry)
	{
		DockerRegistryCredentialNotFoundCore(logger, dockerRegistry);
	}

	public static void DockerRegistryCredentialFound(this ILogger logger, string dockerRegistry)
	{
		DockerRegistryCredentialFoundCore(logger, dockerRegistry);
	}

	public static void ReusableExperimentalFeature(this ILogger logger)
	{
		ReusableExperimentalFeatureCore(logger);
	}

	public static void ReusableResourceFound(this ILogger logger)
	{
		ReusableResourceFoundCore(logger);
	}

	public static void ReusableResourceNotFound(this ILogger logger)
	{
		ReusableResourceNotFoundCore(logger);
	}

	private static string GetOutput(ExecResult execResult)
	{
		var output = new StringBuilder(256);
		AppendOutput(output, "Stdout", execResult.Stdout);
		AppendOutput(output, "Stderr", execResult.Stderr);
		return output.ToString();
	}

	private static void AppendOutput(StringBuilder output, string name, string value)
	{
		if (string.IsNullOrEmpty(value))
		{
			return;
		}

		var lines = value
			.Split(LineEndings, StringSplitOptions.RemoveEmptyEntries)
			.Select(line => "    " + line);

		output.AppendLine();
		output.AppendLine(CultureInfo.CurrentCulture, $"  {name}: ");
		output.Append(string.Join(Environment.NewLine, lines));
	}
}
