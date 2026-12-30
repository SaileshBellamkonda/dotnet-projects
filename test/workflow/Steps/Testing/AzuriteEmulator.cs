// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using DotNet.Testcontainers.Builders;

using Testcontainers.Azurite;

namespace GoldBull.Workflow.Steps.Testing;

/// <summary>One Azurite container, the Azure Storage emulator, for the tests that need a Blob service.</summary>
/// <remarks>
/// Without a Docker engine nothing starts and <see cref="SkipReason"/> says why, so that the caller can skip its tests; with
/// one, a failure to start is thrown.
/// </remarks>
public sealed class AzuriteEmulator : IAsyncDisposable
{
	// Azurite is under the MIT License
	private const string IMAGE = "mcr.microsoft.com/azure-storage/azurite:3.38.0@sha256:c26024d62bf4a5b88a40968afd217234c00e1fc9a4790dc6105d1ca7979f6eec";

	private readonly AzuriteContainer? _container;

	private AzuriteEmulator(AzuriteContainer? container, string? skipReason)
	{
		_container = container;
		SkipReason = skipReason;
	}

	/// <summary>Gets why no emulator runs, or <see langword="null"/> when one does.</summary>
	/// <value>Why no emulator runs, or <see langword="null"/> when one does.</value>
	public string? SkipReason { get; }

	/// <summary>Gets the connection string of the emulator, with its well known development account and key.</summary>
	/// <value>The connection string of the emulator, with its well known development account and key.</value>
	/// <exception cref="InvalidOperationException">Thrown when no emulator runs.</exception>
	public string ConnectionString => _container?.GetConnectionString() ?? throw new InvalidOperationException(SkipReason);

	/// <summary>Starts an emulator when a Docker engine answers.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the running emulator, or one that only says why there is none.</returns>
	public static async Task<AzuriteEmulator> StartAsync(CancellationToken cancellationToken = default)
	{
		DockerEngineStatus engine = await DockerEngineProbe.CheckAsync(cancellationToken).ConfigureAwait(false);
		if (!engine.IsAvailable)
		{
			return new AzuriteEmulator(null, engine.Reason ?? "No Docker engine is reachable.");
		}

		// The Azure SDK often asks for a newer service version than the emulator knows, which it refuses without this
		AzuriteContainer container = new AzuriteBuilder(IMAGE)
			.WithCommand("--skipApiVersionCheck")
			.Build();
		try
		{
			await container.StartAsync(cancellationToken).ConfigureAwait(false);
		}
		catch
		{
			await container.DisposeAsync().ConfigureAwait(false);
			throw;
		}

		return new AzuriteEmulator(container, null);
	}

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => _container?.DisposeAsync() ?? ValueTask.CompletedTask;
}
