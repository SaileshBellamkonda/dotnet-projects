#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using GoldBull.Berth.Clients;
using GoldBull.Berth.Runtimes.Cli;
using GoldBull.Berth.Runtimes.Docker;
using GoldBull.Berth.Runtimes.Selection;

namespace GoldBull.Berth.Runtimes.Wslc;

/// <summary>
/// The image operations of the <c>wslc</c> command.
/// </summary>
/// <remarks>
/// <c>wslc</c> takes registry credentials from the credential store of the user only; no command takes a configuration of
/// its own, as <c>docker</c> does. The runtime does not write into that store: a pull runs with what it holds, and the
/// credentials of the request are not used. A refused pull says to run <c>wslc login</c>.
/// </remarks>
/// <param name="runtime">The runtime, which translates paths.</param>
/// <param name="runner">The runner that starts the commands.</param>
internal sealed class WslcImageCommands(IContainerRuntime runtime, ICliRunner runner) : IRuntimeImageOperations, IImageSaver
{
	private const string Executable = WslcCli.Executable;

	// Without the type, inspect also answers with a container, network or volume of the same name.
	private static readonly string[] Inspect = ["inspect", "--type", "image"];

	/// <inheritdoc />
	public async Task<IReadOnlyList<Models.ImagesListResponse>> ListAsync(FilterByProperty? filters, CancellationToken cancellationToken = default)
	{
		IReadOnlyList<string> inspections = await WslcCli.InspectListedAsync(runner, ["image", "ls", "--no-trunc", "--quiet"], Inspect, filters, CliResource.Image, cancellationToken)
			.ConfigureAwait(false);

		return [.. inspections.SelectMany(WslcJson.Elements).Select(DockerJson.ParseImageEntry)];
	}

	/// <inheritdoc />
	public async Task<Models.ImageInspectResponse> InspectAsync(string reference, CancellationToken cancellationToken = default)
	{
		CliResult result = await WslcCli.RunAsync(runner, [.. Inspect, reference], CliResource.Image, cancellationToken)
			.ConfigureAwait(false);

		return DockerJson.ParseImage(WslcJson.Elements(result.OutputText).Single());
	}

	/// <inheritdoc />
	public async Task PullAsync(Models.ImagesCreateParameters parameters, Models.AuthConfig? authConfig, IProgress<Models.JSONMessage>? progress, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(parameters);
		ArgumentException.ThrowIfNullOrEmpty(parameters.FromImage, nameof(parameters));

		if (!string.IsNullOrEmpty(parameters.Platform))
		{
			throw new RuntimeSettingNotSupportedException(runtime.Name, new SettingRejection($"{nameof(Models.ImagesCreateParameters)}.{nameof(parameters.Platform)}", SupportedByAnotherRuntime: true));
		}

		try
		{
			await RunPullAsync(parameters.FromImage, progress, cancellationToken)
				.ConfigureAwait(false);
		}
		catch (Models.DockerApiException exception) when (IsRefused(exception))
		{
			throw WithLoginHint(exception, parameters.FromImage);
		}
	}

	/// <inheritdoc />
	public Task DeleteAsync(string reference, CancellationToken cancellationToken = default)
		=> WslcCli.RunAsync(runner, ["image", "rm", "--force", reference], CliResource.Image, cancellationToken);

	/// <inheritdoc />
	public async Task BuildAsync(ImageBuildRequest request, IProgress<Models.JSONMessage>? progress, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		WslcBuildArguments.ThrowIfRejected(runtime.Name, request);

		// The command reads secrets from files; the folder is private to the user.
		DirectoryInfo? secrets = null;

		try
		{
			Dictionary<string, string> secretPaths = new(StringComparer.Ordinal);

			foreach ((string id, var secret) in request.Secrets ?? new Dictionary<string, Configurations.IResourceMapping>())
			{
				secrets ??= Directory.CreateTempSubdirectory("berth-");

				string path = Path.Combine(secrets.FullName, secretPaths.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));

				byte[] content = await secret.GetAllBytesAsync(cancellationToken)
					.ConfigureAwait(false);

				FileStream file = PrivateFile.Create(path, options: FileOptions.Asynchronous);

				await using (file.ConfigureAwait(false))
				{
					await file.WriteAsync(content, cancellationToken)
						.ConfigureAwait(false);
				}

				secretPaths.Add(id, runtime.ToRuntimePath(path));
			}

			using LineStream progressLines = new(line => progress?.Report(new Models.JSONMessage { Stream = line }));
			using TailStream error = new(progressLines);

			CliCommand command = new(Executable, WslcBuildArguments.Build(request, secretPaths)) { StandardInput = request.Context };

			int exitCode = await runner.RunAsync(command, Stream.Null, error, cancellationToken)
				.ConfigureAwait(false);

			progressLines.Complete();

			if (exitCode != 0)
			{
				throw CliError.ToException(CliResource.Image, new CliResult(exitCode, default, WithoutTrailer(error.Tail)));
			}
		}
		finally
		{
			secrets?.Delete(recursive: true);
		}
	}

	// wslc closes an error with its own code and a note about reporting issues; the failed step of a build is before them.
	private static byte[] WithoutTrailer(ReadOnlyMemory<byte> error)
		=> Encoding.UTF8.GetBytes(string.Join('\n', Encoding.UTF8.GetString(error.Span)
			.Split('\n')
			.Where(static line => !line.StartsWith("Error code: ", StringComparison.Ordinal) && !line.StartsWith("If this error was unexpected,", StringComparison.Ordinal))));

	// A registry also answers that a repository may not exist when it wants a login. ghcr.io names the refused request and
	// says no more than "denied".
	private static bool IsRefused(Models.DockerApiException exception)
		=> exception.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden
			|| exception.Message.Contains("may require", StringComparison.OrdinalIgnoreCase)
			|| exception.Message.Contains("\": denied", StringComparison.Ordinal);

	// The type and the status stay those of the refusal.
	private static Models.DockerApiException WithLoginHint(Models.DockerApiException refusal, string image)
	{
		// As docker does, the first part of a name is a registry if it has a dot or a port, or is localhost.
		string[] parts = image.Split('/', 2);
		string login = parts.Length == 2 && (parts[0].AsSpan().IndexOfAny('.', ':') >= 0 || parts[0] == "localhost")
			? "wslc login " + parts[0]
			: "wslc login";

		string message = $"{refusal.Message}\nThe wslc runtime pulls with the credentials of its own store only. Run '{login}' once, then try again.";

		return refusal is Models.DockerImageNotFoundException
			? new Models.DockerImageNotFoundException(refusal.StatusCode, message)
			: new Models.DockerApiException(refusal.StatusCode, message);
	}

	private async Task RunPullAsync(string image, IProgress<Models.JSONMessage>? progress, CancellationToken cancellationToken)
	{
		using LineStream output = new(line => progress?.Report(new Models.JSONMessage { Status = line }));
		using MemoryStream error = new();

		int exitCode = await runner.RunAsync(new CliCommand(Executable, ["pull", image]), output, error, cancellationToken)
			.ConfigureAwait(false);

		output.Complete();

		if (exitCode != 0)
		{
			throw CliError.ToException(CliResource.Image, new CliResult(exitCode, default, error.ToArray()));
		}
	}

	/// <inheritdoc />
	public Task SaveAsync(string reference, string filePath, CancellationToken cancellationToken = default)
		=> WslcCli.RunAsync(runner, ["save", "--output", filePath, reference], CliResource.Image, cancellationToken);
}
