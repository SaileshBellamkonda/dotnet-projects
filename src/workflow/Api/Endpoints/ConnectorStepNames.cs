// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Store;

namespace GoldBull.Workflow.Api.Endpoints;

/// <summary>Reads the step names of stored connector versions, once per document.</summary>
/// <remarks>
/// A list by a restricted caller needs the names of every version of the hub. A stored version never changes, and it is
/// found by the hash of its document, so the names are kept.
/// </remarks>
internal sealed class ConnectorStepNames
{
	private const int MAX_ENTRIES = 2000;

	private readonly Lock _gate = new();
	private readonly Dictionary<string, (string? Name, int Version, IReadOnlyList<string> StepNames)> _known = new(StringComparer.Ordinal);

	/// <summary>Gets the step names of a stored version, without a service key.</summary>
	/// <param name="store">The store that holds it.</param>
	/// <param name="validator">The validator that reads documents.</param>
	/// <param name="row">The version, with or without its document.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>The names, or <see langword="null"/> when the document is not the one the version names.</returns>
	public async Task<IReadOnlyList<string>?> GetAsync(
		IWorkflowConnectorStore store, IWorkflowConnectorValidator validator, WorkflowConnectorVersion row, CancellationToken cancellationToken)
	{
		// The names are kept by hash, so a document that is at hand is checked against the hash before they are used.
		if (row.Document is { } held && !Matches(held, row.Sha256))
		{
			return null;
		}

		(string? Name, int Version, IReadOnlyList<string> StepNames) found;
		bool cached;
		lock (_gate)
		{
			cached = _known.TryGetValue(row.Sha256, out found);
		}

		if (!cached)
		{
			string? document = row.Document
				?? (await store.GetConnectorAsync(row.Name, row.Version, cancellationToken: cancellationToken).ConfigureAwait(false))?.Document;
			if (document is null || !Matches(document, row.Sha256))
			{
				return null;
			}

			WorkflowConnectorValidation validation = validator.Validate(document);
			found = (validation.Name, validation.Version, validation.StepNames);
			lock (_gate)
			{
				if (_known.Count >= MAX_ENTRIES)
				{
					_known.Clear();
				}

				_known[row.Sha256] = found;
			}
		}

		// A document that says it is another connector names steps that this version does not run as.
		return string.Equals(found.Name, row.Name, StringComparison.Ordinal) && found.Version == row.Version ? found.StepNames : null;
	}

	private static bool Matches(string document, string sha256)
		=> string.Equals(WorkflowConnectorVersion.ComputeSha256(document), sha256, StringComparison.Ordinal);
}
