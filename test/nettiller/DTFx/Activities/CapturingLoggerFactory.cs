// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx.Activities;

/// <summary>
/// An <see cref="ILoggerFactory"/> whose loggers all record into one <see cref="CapturingLogger"/>.
/// </summary>
/// <param name="capture">The recording logger.</param>
internal sealed class CapturingLoggerFactory(CapturingLogger capture) : ILoggerFactory
{
	/// <inheritdoc/>
	public ILogger CreateLogger(string categoryName) => capture.CreateLogger(categoryName);

	/// <inheritdoc/>
	public void AddProvider(ILoggerProvider provider)
	{
	}

	/// <inheritdoc/>
	public void Dispose()
	{
	}
}

/// <summary>
/// The typed logger that a host's logging registration provides, over an <see cref="ILoggerFactory"/>: it lets a component that asks for <c>ILogger&lt;T&gt;</c> (the Core client does) log into the recording
/// logger of <see cref="CapturingLoggerFactory"/> without the test project referencing the logging package that registers it.
/// </summary>
/// <typeparam name="T">The type whose full name is the category.</typeparam>
/// <param name="factory">The factory that creates the logger of the category.</param>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The service provider creates it, once for each ILogger<T> that a component requests.")]
internal sealed class CategoryLogger<T>(ILoggerFactory factory) : ILogger<T>
{
	private readonly ILogger _inner = factory.CreateLogger(typeof(T).FullName ?? typeof(T).Name);

	/// <inheritdoc/>
	public IDisposable? BeginScope<TState>(TState state)
		where TState : notnull
		=> _inner.BeginScope(state);

	/// <inheritdoc/>
	public bool IsEnabled(LogLevel logLevel) => _inner.IsEnabled(logLevel);

	/// <inheritdoc/>
	public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
		=> _inner.Log(logLevel, eventId, state, exception, formatter);
}
