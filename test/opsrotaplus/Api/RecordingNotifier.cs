// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

namespace GoldBull.OpsRotaPlus.Api;

/// <summary>A notifier that records what it was asked to tell, or fails.</summary>
internal sealed class RecordingNotifier : IOpsRotaPlusHandOverNotifier
{
	private readonly ConcurrentQueue<HandOverNotice> _notices = new();

	public Exception? Failure { get; set; }

	public IReadOnlyList<HandOverNotice> Notices => [.. _notices];

	public Task NotifyAsync(HandOverNotice notice, CancellationToken cancellationToken = default)
	{
		_notices.Enqueue(notice);

		return Failure is null ? Task.CompletedTask : Task.FromException(Failure);
	}
}
