// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Steps.Rest.Internal;
using GoldBull.Workflow.Store;

namespace GoldBull.Workflow.Steps.Rest.Published;

/// <summary>A stored version as a worker may use it: its definition, or why it may not be used.</summary>
/// <param name="Definition">The checked definition, or <see langword="null"/>.</param>
/// <param name="Refusal">Why the version is not used, or <see langword="null"/>. It quotes neither the document nor the store.</param>
/// <param name="Permanent">Whether the document itself is refused, so that the same hash is refused again.</param>
internal sealed record RestPublishedVersion(RestConnectorDefinition? Definition, string? Refusal, bool Permanent = false);

/// <summary>Reads the versions of a worker's own hub, checks each one and keeps the parsed definitions of a bounded number of them.</summary>
/// <remarks>The status is read on every call. A document travels and is parsed only until the worker holds the definition of its hash. A row is never trusted because the API wrote it.</remarks>
internal sealed class RestPublishedConnectors
{
	internal const int MAX_CACHED_VERSIONS = 128;
	internal const int MAX_CACHED_BYTES = 16 * 1024 * 1024;

	// PostgreSQL's undefined_function: the schema lacks the routine, which the provider reports as an ordinary store error.
	private const string UNDEFINED_ROUTINE = "42883";

	private readonly Lock _gate = new();
	private readonly Dictionary<(string Name, int Version), Entry> _cache = [];
	private readonly Queue<(string Name, int Version)> _order = new();
	private long _bytes;

	/// <summary>Reads one version.</summary>
	/// <exception cref="WorkAbortedException">The store could not be read and another delivery may succeed.</exception>
	public async Task<RestPublishedVersion> LoadAsync(IWorkflowStore store, string name, int version, CancellationToken cancellationToken)
	{
		if (store is not IWorkflowConnectorStore connectors)
		{
			return new RestPublishedVersion(null, "the store of the worker cannot read connectors.");
		}

		Entry? cached = Find(name, version);
		WorkflowConnectorVersion? row;
		try
		{
			row = await connectors.GetConnectorAsync(name, version, cached?.Sha256, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (IsFinal(exception))
		{
			return new RestPublishedVersion(null, "the store refuses access or cannot serve it.");
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception exception) when (exception is not (OutOfMemoryException or StackOverflowException))
		{
			// Nothing is recorded, so the step runs again on a later delivery. The message of the store is kept out of the log line.
			throw new WorkAbortedException($"The published connector '{name}' version {version} could not be read from the store ({exception.GetType().Name}).", exception);
		}

		if (row is null)
		{
			return new RestPublishedVersion(null, "the hub has no such version.");
		}

		if (row.Status is not (WorkflowConnectorStatus.Active or WorkflowConnectorStatus.Retired))
		{
			return new RestPublishedVersion(null, "the version is blocked.");
		}

		return cached is not null && string.Equals(cached.Sha256, row.Sha256, StringComparison.Ordinal)
			? new RestPublishedVersion(cached.Definition, null)
			: Read(name, version, row);
	}

	private static bool IsFinal(Exception exception)
		=> exception is WorkflowStoreConfigurationException or HubNotFoundException or WorkflowStoreException { ProviderErrorCode: UNDEFINED_ROUTINE };

	private RestPublishedVersion Read(string name, int version, WorkflowConnectorVersion row)
	{
		if (row.Document is not { Length: <= RestConnectorReader.MAX_DOCUMENT_BYTES } document
			|| !string.Equals(WorkflowConnectorVersion.ComputeSha256(document), row.Sha256, StringComparison.Ordinal))
		{
			return new RestPublishedVersion(null, "its document is missing, too large or does not match its SHA-256.", Permanent: true);
		}

		byte[] bytes = Encoding.UTF8.GetBytes(document);
		RestConnectorDefinition definition;
		try
		{
			definition = RestConnectorReader.Parse(bytes);
		}
		catch (RestConnectorDefinitionException exception)
		{
			// The loader names members and never a value.
			return new RestPublishedVersion(null, $"the worker refuses its document: {exception.Message}", Permanent: true);
		}

		if (!string.Equals(definition.Name, name, StringComparison.Ordinal) || definition.Version != version)
		{
			return new RestPublishedVersion(null, "its document states another name or version.", Permanent: true);
		}

		Keep((name, version), new Entry(row.Sha256, definition, bytes.Length));
		return new RestPublishedVersion(definition, null);
	}

	private Entry? Find(string name, int version)
	{
		lock (_gate)
		{
			return _cache.GetValueOrDefault((name, version));
		}
	}

	// The oldest entry goes first; an entry replaced keeps its place.
	private void Keep((string Name, int Version) key, Entry entry)
	{
		lock (_gate)
		{
			if (_cache.TryGetValue(key, out Entry? previous))
			{
				_bytes -= previous.Bytes;
			}
			else
			{
				_order.Enqueue(key);
			}

			_cache[key] = entry;
			_bytes += entry.Bytes;
			while ((_cache.Count > MAX_CACHED_VERSIONS || _bytes > MAX_CACHED_BYTES) && _order.TryDequeue(out (string Name, int Version) oldest))
			{
				if (_cache.Remove(oldest, out Entry? removed))
				{
					_bytes -= removed.Bytes;
				}
			}
		}
	}

	private sealed record Entry(string Sha256, RestConnectorDefinition Definition, int Bytes);
}
