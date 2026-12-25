// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Certificates.Types.Doubles;

/// <summary>The recording logger of the test kit as the logger of one type.</summary>
internal sealed class TypedLogger<T>(RecordingLogger inner) : ILogger<T>
{
	public IDisposable? BeginScope<TState>(TState state)
		where TState : notnull => inner.BeginScope(state);

	public bool IsEnabled(LogLevel logLevel) => inner.IsEnabled(logLevel);

	public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
		inner.Log(logLevel, eventId, state, exception, formatter);
}
