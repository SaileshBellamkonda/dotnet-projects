// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api;

/// <summary>
/// A <see cref="FakeWorkflowStore"/> that also holds one connector version, records what was asked of it and counts
/// every write, so that a test sees a route that publishes or changes a status.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "Instantiated directly by test classes in this assembly; public for consistency with the other Fake* fixtures.")]
public sealed class FakeConnectorWorkflowStore : FakeWorkflowStore, IWorkflowConnectorPublishingStore
{
	/// <summary>The one version the store holds.</summary>
	public static WorkflowConnectorVersion Version { get; } = new()
	{
		Name = "crm",
		Version = 2,
		Status = WorkflowConnectorStatus.Retired,
		Sha256 = WorkflowConnectorVersion.ComputeSha256("{}"),
		Document = "{}",
		CreatedAt = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc),
		UpdatedAt = new DateTime(2026, 1, 3, 3, 4, 5, DateTimeKind.Utc),
	};

	/// <summary>Gets the arguments of the last read of one version.</summary>
	public (string Name, int Version, string? KnownSha256)? LastRead { get; private set; }

	/// <summary>Gets how often a publication or a status change reached the store.</summary>
	public int Writes { get; private set; }

	/// <summary>Gets what both reads throw instead of answering.</summary>
	public Exception? Failure { get; init; }

	/// <inheritdoc/>
	public Task<WorkflowConnectorVersion?> GetConnectorAsync(string name, int version, string? knownSha256 = null, CancellationToken cancellationToken = default)
	{
		if (Failure is not null)
		{
			return Task.FromException<WorkflowConnectorVersion?>(Failure);
		}

		LastRead = (name, version, knownSha256);
		return Task.FromResult(name == Version.Name && version == Version.Version
			? Version with { Document = knownSha256 == Version.Sha256 ? null : Version.Document }
			: null);
	}

	/// <inheritdoc/>
	public Task<IReadOnlyList<WorkflowConnectorVersion>> ListConnectorsAsync(CancellationToken cancellationToken = default)
		=> Failure is null
			? Task.FromResult<IReadOnlyList<WorkflowConnectorVersion>>([Version with { Document = null }])
			: Task.FromException<IReadOnlyList<WorkflowConnectorVersion>>(Failure);

	/// <inheritdoc/>
	public Task<WorkflowConnectorVersion> PublishConnectorAsync(WorkflowConnectorPublication publication, string? actor, CancellationToken cancellationToken = default)
	{
		Writes++;
		return Task.FromResult(Version);
	}

	/// <inheritdoc/>
	public Task<WorkflowConnectorVersion?> SetConnectorStatusAsync(string name, int version, WorkflowConnectorStatus status, string? actor, CancellationToken cancellationToken = default)
	{
		Writes++;
		return Task.FromResult<WorkflowConnectorVersion?>(Version);
	}
}
