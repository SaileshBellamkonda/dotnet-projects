// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

using GoldBull.Workflow.Steps.Data.Internal;

using Microsoft.Extensions.Logging;

namespace GoldBull.Workflow.Steps.Data;

/// <summary>Keeps what the Database steps log, each entry with the whole text of its exception.</summary>
internal sealed class RecordingLogger : ILogger<DatabaseSteps>
{
	public ConcurrentQueue<string> Entries { get; } = new();

	public IDisposable? BeginScope<TState>(TState state)
		where TState : notnull => null;

	public bool IsEnabled(LogLevel logLevel) => true;

	public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
		=> Entries.Enqueue($"{formatter(state, exception)} {exception}");
}
