// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Internal;

/// <summary>A logger that writes nothing while the workflow replays what it already did.</summary>
/// <param name="context">The run whose replay silences the logger.</param>
/// <param name="logger">The logger written to otherwise.</param>
internal sealed class ReplaySafeLogger(WorkflowRunContext context, ILogger logger) : ILogger
{
	/// <inheritdoc/>
	public IDisposable? BeginScope<TState>(TState state)
		where TState : notnull
		=> logger.BeginScope(state);

	/// <inheritdoc/>
	/// <remarks>Reports every level disabled while replaying, so a source-generated log method does no work then either.</remarks>
	public bool IsEnabled(LogLevel logLevel) => !context.IsReplaying && logger.IsEnabled(logLevel);

	/// <inheritdoc/>
	public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
	{
		if (!context.IsReplaying)
		{
			logger.Log(logLevel, eventId, state, exception, formatter);
		}
	}
}
