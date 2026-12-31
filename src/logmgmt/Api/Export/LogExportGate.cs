// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

namespace GoldBull.LogMgmt.Api.Export;

/// <summary>Lets each caller run one export at a time.</summary>
internal sealed class LogExportGate
{
	private readonly ConcurrentDictionary<string, bool> _running = new(StringComparer.Ordinal);

	public bool TryEnter(string actor) => _running.TryAdd(actor, true);

	public void Leave(string actor) => _running.TryRemove(actor, out _);
}
