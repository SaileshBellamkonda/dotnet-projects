#nullable enable

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

using GoldBull.Berth.Runtimes.Cli;
using GoldBull.Berth.Runtimes.Wsl;
using GoldBull.Berth.Runtimes.Wslc;

using Microsoft.Extensions.Logging;

namespace GoldBull.Berth.Runtimes.Selection;

/// <summary>
/// Moves a container that <c>wslc</c> cannot run to <c>wsl</c>, and the images built for it with it.
/// </summary>
internal static partial class RuntimeRouting
{
	/// <summary>
	/// The reason a container with a pause opt-in is moved.
	/// </summary>
	public const string Pause = "pause support";

	private static readonly ConcurrentDictionary<string, IContainerRuntime> BuiltImages = new(StringComparer.Ordinal);

	/// <summary>
	/// Gets what a container needs that <c>wslc</c> cannot do and <c>wsl</c> can.
	/// </summary>
	/// <param name="parameters">The container, as it would be created.</param>
	/// <param name="pauseSupport">Whether the builder declared that the container is paused.</param>
	/// <returns>The settings, none when the container runs on <c>wslc</c>.</returns>
	public static IReadOnlyList<string> GetReasons(Models.CreateContainerParameters parameters, bool pauseSupport)
	{
		ArgumentNullException.ThrowIfNull(parameters);

		Models.HostConfig? host = parameters.HostConfig;
		List<string> reasons = [];

		if (host?.Privileged == true)
		{
			reasons.Add("HostConfig.Privileged");
		}

		if (host?.ExtraHosts is { Count: > 0 })
		{
			reasons.Add("HostConfig.ExtraHosts");
		}

		if (!string.IsNullOrEmpty(host?.CgroupnsMode))
		{
			reasons.Add("HostConfig.CgroupnsMode");
		}

		if (pauseSupport)
		{
			reasons.Add(Pause);
		}

		return reasons;
	}

	/// <summary>
	/// Gets the runtime that creates a container.
	/// </summary>
	/// <param name="runtime">The runtime the container was given.</param>
	/// <param name="reasons">What the container needs that <c>wslc</c> cannot do.</param>
	/// <param name="getUnavailableReason">Returns why a runtime cannot be used, or <see langword="null" />.</param>
	/// <param name="get">Returns the runtime of a name.</param>
	/// <param name="logger">Receives the warning of a move.</param>
	/// <returns><c>wsl</c> for a <c>wslc</c> container with a reason, else <paramref name="runtime" />.</returns>
	/// <exception cref="InvalidOperationException">Thrown when the container has to move and <c>wsl</c> cannot be used.</exception>
	public static IContainerRuntime Route(IContainerRuntime runtime, IReadOnlyList<string> reasons, Func<string, Exception?> getUnavailableReason, Func<string, IContainerRuntime> get, ILogger logger)
	{
		ArgumentNullException.ThrowIfNull(runtime);
		ArgumentNullException.ThrowIfNull(reasons);
		ArgumentNullException.ThrowIfNull(getUnavailableReason);
		ArgumentNullException.ThrowIfNull(get);
		ArgumentNullException.ThrowIfNull(logger);

		if (reasons.Count == 0 || runtime.Name != WslcRuntime.RuntimeName)
		{
			return runtime;
		}

		string settings = string.Join(", ", reasons);
		Exception? failure = getUnavailableReason(WslRuntime.RuntimeName);

		if (failure is not null)
		{
			throw new InvalidOperationException($"The '{WslcRuntime.RuntimeName}' runtime cannot apply: {settings}. The '{WslRuntime.RuntimeName}' runtime, which can, is not available: {failure.Message}", failure);
		}

		LogRouted(logger, settings);
		return get(WslRuntime.RuntimeName);
	}

	/// <summary>
	/// Remembers that an image exists because it was built on a runtime.
	/// </summary>
	/// <param name="reference">The image.</param>
	/// <param name="runtime">The runtime that built it.</param>
	public static void Built(string reference, IContainerRuntime runtime) => BuiltImages[reference] = runtime;

	/// <summary>
	/// Copies an image to the runtime of a container, when it was built on one that can save it.
	/// </summary>
	/// <param name="reference">The image.</param>
	/// <param name="target">The runtime of the container.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task" /> that represents the asynchronous operation.</returns>
	public static async Task MoveImageAsync(string reference, IContainerRuntime target, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(target);

		if (!BuiltImages.TryGetValue(reference, out IContainerRuntime? source) || source.Name == target.Name
			|| source.Images is not IImageSaver saver || target.Images is not IImageLoader loader)
		{
			return;
		}

		string filePath = Path.Combine(Path.GetTempPath(), $"berth-image-{Path.GetRandomFileName()}.tar");

		try
		{
			// Made first, so that only the current user can read what is written into it.
			await PrivateFile.Create(filePath, FileAccess.Write, FileOptions.None).DisposeAsync().ConfigureAwait(false);

			await saver.SaveAsync(reference, filePath, cancellationToken)
				.ConfigureAwait(false);

			await loader.LoadAsync(filePath, cancellationToken)
				.ConfigureAwait(false);
		}
		finally
		{
			File.Delete(filePath);
		}
	}

	[LoggerMessage(Level = LogLevel.Warning, Message = "The container needs {Settings}, which wslc cannot do: it runs on the wsl runtime, where the registry policy and the monitoring of WSLC no longer apply")]
	private static partial void LogRouted(ILogger logger, string settings);
}
