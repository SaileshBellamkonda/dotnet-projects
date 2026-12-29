// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics;

using Microsoft.Extensions.Logging;

namespace GoldBull.Apps.OpsRotaPlus.Server;

/// <summary>Everything a running host writes: each log line with its values and scopes, and each activity with its tags.</summary>
[ProviderAlias("Capture")]
internal sealed class Telemetry : ILoggerProvider, ISupportExternalScope
{
	private readonly ConcurrentQueue<string> _lines = new();
	private readonly ActivityListener _listener;
	private IExternalScopeProvider _scopes = new LoggerExternalScopeProvider();

	public Telemetry()
	{
		_listener = new ActivityListener
		{
			ShouldListenTo = static _ => true,
			Sample = static (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
			ActivityStopped = activity => _lines.Enqueue(string.Join(
				' ',
				[
					"activity", activity.Source.Name, activity.OperationName, activity.DisplayName, activity.StatusDescription,
					.. activity.TagObjects.Select(static tag => $"{tag.Key}={tag.Value}"),
					.. activity.Baggage.Select(static item => $"{item.Key}={item.Value}"),
					.. activity.Events.SelectMany(static entry => entry.Tags.Select(tag => $"{entry.Name}:{tag.Key}={tag.Value}")),
				])),
		};
		ActivitySource.AddActivityListener(_listener);
	}

	public IReadOnlyCollection<string> Lines => _lines;

	public ILogger CreateLogger(string categoryName) => new Writer(this, categoryName);

	public void SetScopeProvider(IExternalScopeProvider scopeProvider) => _scopes = scopeProvider;

	public void Dispose() => _listener.Dispose();

	private static string Describe(object? state) => state is IEnumerable<KeyValuePair<string, object?>> values
		? $"{state} {string.Join(' ', values.Select(static value => $"{value.Key}={value.Value}"))}"
		: state?.ToString() ?? string.Empty;

	private sealed class Writer(Telemetry owner, string category) : ILogger
	{
		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull => owner._scopes.Push(state);

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
		{
			List<string> line = [logLevel.ToString(), category, formatter(state, exception), Describe(state), exception?.ToString() ?? string.Empty];
			owner._scopes.ForEachScope(static (scope, parts) => parts.Add(Describe(scope)), line);
			owner._lines.Enqueue(string.Join(' ', line));
		}
	}
}
