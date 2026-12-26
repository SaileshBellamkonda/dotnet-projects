// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Xunit;

internal sealed class MessageSinkLogger(IMessageSink? messageSink) : Logger
{
	private readonly IMessageSink? _messageSink = messageSink;

	protected override void Log<TState>(TState state, Exception? exception, Func<TState, Exception?, string> formatter)
	{
		if (_messageSink == null)
		{
			return;
		}

		var message = GetMessage(state, exception, formatter);
		_messageSink.OnMessage(new DiagnosticMessage($"[testcontainers.org] {message}"));
	}

	public override bool Equals(object? obj)
	{
		if (ReferenceEquals(this, obj))
		{
			return true;
		}

		if (obj is MessageSinkLogger other)
		{
			return Equals(_messageSink, other._messageSink);
		}

		return false;
	}

	/// <summary>
	/// Returns the hash code of the message sink.
	/// </summary>
	/// <returns>
	/// The hash code of the underlying message sink, because the core library
	/// logs the runtime information once per runtime and logger.
	/// </returns>
	public override int GetHashCode() => _messageSink?.GetHashCode() ?? 0;
}
