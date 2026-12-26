// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Clients
{
	using System;
	using System.Collections.Generic;
	using System.Globalization;
	using System.Linq;
	using System.Text;
	using System.Threading;
	using System.Threading.Tasks;

	using GoldBull.Berth;
	using GoldBull.Berth.Runtimes.Cli;

	using JetBrains.Annotations;

	using Microsoft.Extensions.Logging;

	/// <summary>
	/// The base class of the operations on a container runtime.
	/// </summary>
	internal class RuntimeClient
	{
		private static readonly HashSet<int> ProcessedHashCodes = new HashSet<int>();

		private static readonly SemaphoreSlim RuntimeInitialized = new SemaphoreSlim(1, 1);

		/// <summary>
		/// Initializes a new instance of the <see cref="RuntimeClient" /> class.
		/// </summary>
		/// <param name="runtime">The container runtime.</param>
		/// <param name="logger">The logger.</param>
		protected RuntimeClient(IContainerRuntime runtime, ILogger logger)
		{
			Runtime = runtime;
			Logger = logger;
		}

		/// <summary>
		/// Gets the container runtime.
		/// </summary>
		[NotNull]
		protected IContainerRuntime Runtime { get; }

		/// <summary>
		/// Gets the logger.
		/// </summary>
		[NotNull]
		protected ILogger Logger { get; }

		/// <summary>
		/// Logs the container runtime information.
		/// </summary>
		/// <remarks>
		/// The method logs the information once per runtime and logger.
		/// </remarks>
		/// <param name="ct">Cancellation token.</param>
		/// <returns>Task that completes when the information has been logged.</returns>
		[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The information is only logged; failing to read it must not stop the caller.")]
		[System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1848:Use the LoggerMessage delegates", Justification = "The message is written once per failure; a generated method would give it an event id.")]
		public async Task LogContainerRuntimeInfoAsync(CancellationToken ct = default)
		{
			var hashCode = HashCode.Combine(Runtime, Logger);

			await RuntimeInitialized.WaitAsync(ct)
				.ConfigureAwait(false);

			try
			{
				if (ProcessedHashCodes.Contains(hashCode))
				{
					return;
				}

				var runtimeInfo = new StringBuilder();

				var byteUnits = new[] { "KB", "MB", "GB" };

				var dockerInfo = await Runtime.System.GetInfoAsync(ct)
					.ConfigureAwait(false);

				var dockerVersion = await Runtime.System.GetVersionAsync(ct)
					.ConfigureAwait(false);

				runtimeInfo.AppendLine("Connected to Docker:");

				runtimeInfo.Append("  Host: ");
				runtimeInfo.AppendLine(Runtime.EngineEndpoint is { } engine ? WithoutUserInfo(engine) : Runtime.Name);

				runtimeInfo.Append("  Server Version: ");
				runtimeInfo.AppendLine(dockerInfo.ServerVersion);

				runtimeInfo.Append("  Kernel Version: ");
				runtimeInfo.AppendLine(dockerInfo.KernelVersion);

				runtimeInfo.Append("  API Version: ");
				runtimeInfo.AppendLine(dockerVersion.APIVersion);

				runtimeInfo.Append("  Operating System: ");
				runtimeInfo.AppendLine(dockerInfo.OperatingSystem);

				runtimeInfo.Append("  Total Memory: ");
				if (dockerInfo.MemTotal is { } memory)
				{
					runtimeInfo.AppendFormat(CultureInfo.InvariantCulture, "{0:F} {1}", memory / Math.Pow(1024, byteUnits.Length), byteUnits[byteUnits.Length - 1]);
				}
				else
				{
					runtimeInfo.Append("unknown");
				}

				var labels = dockerInfo.Labels;
				if (labels != null && labels.Count > 0)
				{
					runtimeInfo.AppendLine();
					runtimeInfo.AppendLine("  Labels: ");
					runtimeInfo.Append(string.Join(Environment.NewLine, labels.Select(label => "    " + label)));
				}

				Logger.DockerRuntimeInfo(runtimeInfo.ToString());
			}
			catch (Exception e)
			{
				Logger.LogError(e, "Failed to retrieve Docker container runtime information");
			}
			finally
			{
				ProcessedHashCodes.Add(hashCode);
				RuntimeInitialized.Release();
			}
		}

		// The user and password of an engine address do not belong into a log.
		private static string WithoutUserInfo(Uri engine)
			=> engine.UserInfo.Length == 0 ? engine.ToString() : new UriBuilder(engine) { UserName = string.Empty, Password = string.Empty }.Uri.ToString();
	}
}
