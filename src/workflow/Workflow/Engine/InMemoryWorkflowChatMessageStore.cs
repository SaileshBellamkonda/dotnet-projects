// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>Keeps chat message references in the memory of this process.</summary>
/// <remarks>
/// <para>
/// The entries are gone after a restart and no other process sees them, so a card posted earlier or by another worker is
/// not updated. An entry stays until it is removed. A full store drops the entry that was reserved first.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
public sealed class InMemoryWorkflowChatMessageStore : IWorkflowChatMessageStore
{
	/// <summary>The number of entries kept unless another one is given.</summary>
	public const int DEFAULT_CAPACITY = 10_000;

	private readonly Lock _sync = new();
	private readonly int _capacity;
	private readonly Dictionary<(string Provider, string ApprovalId), LinkedListNode<Entry>> _entries = [];

	// Oldest reservation first.
	private readonly LinkedList<Entry> _order = new();

	/// <summary>Initializes a new instance of the <see cref="InMemoryWorkflowChatMessageStore"/> class.</summary>
	/// <param name="capacity">The most entries kept.</param>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="capacity"/> is below 1.</exception>
	public InMemoryWorkflowChatMessageStore(int capacity = DEFAULT_CAPACITY)
	{
		ArgumentOutOfRangeException.ThrowIfLessThan(capacity, 1);
		_capacity = capacity;
	}

	/// <inheritdoc/>
	public Task<bool> TryReserveAsync(string provider, string approvalId, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrEmpty(provider);
		ArgumentException.ThrowIfNullOrEmpty(approvalId);
		if (cancellationToken.IsCancellationRequested)
		{
			return Task.FromCanceled<bool>(cancellationToken);
		}

		(string, string) key = (provider, approvalId);
		lock (_sync)
		{
			if (_entries.ContainsKey(key))
			{
				return Task.FromResult(false);
			}

			if (_entries.Count == _capacity)
			{
				_entries.Remove(_order.First!.Value.Key);
				_order.RemoveFirst();
			}

			_entries.Add(key, _order.AddLast(new Entry(key)));
			return Task.FromResult(true);
		}
	}

	/// <inheritdoc/>
	public Task<bool> SetAsync(string provider, string approvalId, string reference, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrEmpty(provider);
		ArgumentException.ThrowIfNullOrEmpty(approvalId);
		ArgumentException.ThrowIfNullOrEmpty(reference);
		if (cancellationToken.IsCancellationRequested)
		{
			return Task.FromCanceled<bool>(cancellationToken);
		}

		lock (_sync)
		{
			if (!_entries.TryGetValue((provider, approvalId), out LinkedListNode<Entry>? node))
			{
				return Task.FromResult(false);
			}

			node.Value.Reference = reference;
			return Task.FromResult(true);
		}
	}

	/// <inheritdoc/>
	public Task<string?> ReadAsync(string provider, string approvalId, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrEmpty(provider);
		ArgumentException.ThrowIfNullOrEmpty(approvalId);
		if (cancellationToken.IsCancellationRequested)
		{
			return Task.FromCanceled<string?>(cancellationToken);
		}

		lock (_sync)
		{
			return Task.FromResult(_entries.TryGetValue((provider, approvalId), out LinkedListNode<Entry>? node) ? node.Value.Reference : null);
		}
	}

	/// <inheritdoc/>
	public Task RemoveAsync(string provider, string approvalId, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrEmpty(provider);
		ArgumentException.ThrowIfNullOrEmpty(approvalId);
		if (cancellationToken.IsCancellationRequested)
		{
			return Task.FromCanceled(cancellationToken);
		}

		lock (_sync)
		{
			if (_entries.Remove((provider, approvalId), out LinkedListNode<Entry>? node))
			{
				_order.Remove(node);
			}
		}

		return Task.CompletedTask;
	}

	private sealed class Entry((string Provider, string ApprovalId) key)
	{
		public (string Provider, string ApprovalId) Key { get; } = key;

		public string? Reference { get; set; }
	}
}
