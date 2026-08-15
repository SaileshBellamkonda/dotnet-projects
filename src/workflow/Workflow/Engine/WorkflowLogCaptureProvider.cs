// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// The logger provider that hands what a workflow or a step logs to the workflow log store.
/// </summary>
/// <remarks>
/// It keeps only what is logged while a worker that captures (<see cref="WorkflowWorker.CaptureLogs"/>, on unless turned
/// off) runs a workflow turn or a step; every other log call passes it by.
/// <see cref="WorkflowServiceCollectionExtensions.AddWorkflowWorker"/> registers it. A host that clears the logging providers afterwards, builds its own logger factory, or replaces the
/// factory with one that ignores providers must add it itself, or nothing is captured.
/// <para>
/// <strong>What is kept</strong> is the level, category, event id and name, the formatted message and the exception.
/// Scopes and structured properties are not. A parameter classified on a <c>[LocalizedLoggerMessage]</c> method is
/// redacted before any provider sees it, so what is stored is the redacted text; an exception's own message is stored
/// as it is.
/// </para>
/// <para>
/// The host's filter rules apply, under the alias <c>WorkflowLogStore</c>: for example
/// <c>Logging:WorkflowLogStore:LogLevel:Default</c>.
/// </para>
/// </remarks>
[ProviderAlias("WorkflowLogStore")]
public sealed class WorkflowLogCaptureProvider : ILoggerProvider
{
	/// <inheritdoc/>
	public ILogger CreateLogger(string categoryName) => new CaptureLogger(categoryName);

	/// <inheritdoc/>
	/// <remarks>Holds nothing to release.</remarks>
	public void Dispose()
	{
	}

	/// <summary>The logger of one category.</summary>
	private sealed class CaptureLogger(string category) : ILogger
	{
		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull
			=> null;

		public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None && WorkflowLogScope.Current is not null;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
		{
			ArgumentNullException.ThrowIfNull(formatter);

			if (logLevel == LogLevel.None || WorkflowLogScope.Current is not { } scope)
			{
				return;
			}

			try
			{
				scope.Write(category, logLevel, eventId, formatter(state, exception), exception);
			}
			catch (Exception failure) when (!failure.IsFatal())
			{
				// A log call must never fail what makes it, and the logger factory would rethrow this to it.
			}
		}
	}
}
