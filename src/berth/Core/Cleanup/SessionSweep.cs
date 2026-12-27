#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

using GoldBull.Berth.Clients;
using GoldBull.Berth.Containers;
using GoldBull.Berth.Models;
using GoldBull.Berth.Runtimes.Cli;

namespace GoldBull.Berth.Cleanup;

/// <summary>
/// Removes what sessions left whose process is gone.
/// </summary>
internal static class SessionSweep
{
	/// <summary>
	/// Removes the containers, networks, volumes and images of ended sessions from an engine.
	/// </summary>
	/// <remarks>
	/// Only what carries the owner label of this library and a session id is removed: a resource that is kept or reused
	/// has an empty session id.
	/// </remarks>
	/// <param name="runtime">The engine.</param>
	/// <param name="isOwnerGone">Tells whether the owner of a label value has ended.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task" /> that represents the asynchronous operation.</returns>
	public static async Task SweepAsync(IContainerRuntime runtime, Func<string, bool> isOwnerGone, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(runtime);
		ArgumentNullException.ThrowIfNull(isOwnerGone);

		FilterByProperty filters = new FilterByProperty().Add("label", ResourceReaper.SessionOwnerLabel);

		bool IsLeftOver(IDictionary<string, string>? labels)
			=> labels is not null
				&& labels.TryGetValue(ResourceReaper.SessionOwnerLabel, out string? owner)
				&& labels.TryGetValue(ResourceReaper.ResourceReaperSessionLabel, out string? session)
				&& Guid.TryParseExact(session, "D", out Guid id)
				&& id != Guid.Empty
				&& isOwnerGone(owner);

		foreach (ContainerListResponse container in await runtime.Containers.ListAsync(filters, cancellationToken).ConfigureAwait(false))
		{
			if (IsLeftOver(container.Labels))
			{
				await RemoveAsync(() => runtime.Containers.RemoveAsync(container.ID!, cancellationToken)).ConfigureAwait(false);
			}
		}

		foreach (NetworkResponse network in await runtime.Networks.ListAsync(filters, cancellationToken).ConfigureAwait(false))
		{
			if (IsLeftOver(network.Labels))
			{
				await RemoveAsync(() => runtime.Networks.DeleteAsync(network.ID!, cancellationToken)).ConfigureAwait(false);
			}
		}

		foreach (VolumeResponse volume in await runtime.Volumes.ListAsync(filters, cancellationToken).ConfigureAwait(false))
		{
			if (IsLeftOver(volume.Labels))
			{
				await RemoveAsync(() => runtime.Volumes.DeleteAsync(volume.Name!, cancellationToken)).ConfigureAwait(false);
			}
		}

		foreach (ImagesListResponse image in await runtime.Images.ListAsync(filters, cancellationToken).ConfigureAwait(false))
		{
			// The list has no labels.
			await RemoveAsync(async () =>
			{
				ImageInspectResponse inspection = await runtime.Images.InspectAsync(image.ID!, cancellationToken).ConfigureAwait(false);

				if (IsLeftOver(inspection.Config?.Labels))
				{
					await runtime.Images.DeleteAsync(image.ID!, cancellationToken).ConfigureAwait(false);
				}
			}).ConfigureAwait(false);
		}
	}

	// Another process may sweep at the same time, and a resource may be in use.
	private static async Task RemoveAsync(Func<Task> remove)
	{
		try
		{
			await remove()
				.ConfigureAwait(false);
		}
		catch (DockerApiException)
		{
		}
	}
}
