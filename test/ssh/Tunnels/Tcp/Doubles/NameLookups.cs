// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.Tracing;

namespace GoldBull.Ssh.Tunnels.Tcp.Doubles;

/// <summary>The names the resolver of the runtime was asked for, anywhere in the process, while this exists.</summary>
internal sealed class NameLookups : EventListener
{
	private readonly ConcurrentQueue<string> _asked = new();

	public bool Asked(string name) => _asked.Contains(name, StringComparer.OrdinalIgnoreCase);

	protected override void OnEventSourceCreated(EventSource eventSource)
	{
		if (eventSource.Name == "System.Net.NameResolution")
		{
			EnableEvents(eventSource, EventLevel.Informational);
		}
	}

	protected override void OnEventWritten(EventWrittenEventArgs eventData)
	{
		if (eventData.EventName == "ResolutionStart" && eventData.Payload is [string name, ..])
		{
			_asked.Enqueue(name);
		}
	}
}
