// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Docker.DotNet;
using Docker.DotNet.Models;

using DotNet.Testcontainers.Configurations;
using DotNet.Testcontainers.Containers;

namespace GoldBull.ContainerLab;

public static partial class ContainerLabEnvironment
{
	private const int DESTROY_MAX_ATTEMPTS = 2;

	/// <summary>
	/// Runs <c>containerlab destroy --cleanup</c> with a small bounded retry, logging (nowhere, today — a future
	/// piece may add a logger parameter) and swallowing every failure: this is defense-in-depth cleanup, never
	/// something a caller should have to handle. Testcontainers/Ryuk and <see cref="ContainerLabOrphanSweeper"/> are
	/// the real backstops regardless of whether this method's own retries succeed.
	/// </summary>
	/// <remarks>
	/// A non-zero <see cref="ExecResult.ExitCode"/> from the exec call is treated exactly like a thrown exception:
	/// both go through the same bounded retry/give-up/delay sequence below, rather than a non-zero exit being
	/// mistaken for success (the early Docker spike found <c>destroy --cleanup</c> failing this way, not just throwing,
	/// on at least one real Docker setup).
	/// </remarks>
	internal static async Task DestroyBestEffortAsync(Runner.ContainerLabHelperContainer helper, string topologyPath, CancellationToken cancellationToken)
	{
		for (int attempt = 1; attempt <= DESTROY_MAX_ATTEMPTS; attempt++)
		{
			try
			{
				ExecResult result = await helper.ExecAsync(WithContainerlabBinary(Runner.ContainerLabArgumentBuilder.BuildDestroy(topologyPath)), cancellationToken).ConfigureAwait(false);
				if (result.ExitCode == 0)
				{
					return;
				}
			}
			catch (Exception ex) when (ex is not OperationCanceledException)
			{
				// Falls through to the same give-up/delay tail below as a non-zero exit code: neither is treated as success.
			}

			if (attempt == DESTROY_MAX_ATTEMPTS)
			{
				return;
			}

			try
			{
				await Task.Delay(_destroyRetryDelay, cancellationToken).ConfigureAwait(false);
			}
			catch (OperationCanceledException)
			{
				return;
			}
		}
	}

	private static async Task RemoveSharedWorkdirBestEffortAsync(Runner.ContainerLabHelperContainer helper, string sharedWorkdirHostPath, CancellationToken cancellationToken)
	{
		try
		{
			await helper.ExecAsync(["rm", "-rf", sharedWorkdirHostPath], cancellationToken).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is not OperationCanceledException)
		{
			// Best-effort: a leaked workdir under the configured base path is a known, accepted risk.
			// ContainerLabOrphanSweeper deliberately does not cover this directory (see its own remarks) — only
			// containers and networks.
		}
	}
}
