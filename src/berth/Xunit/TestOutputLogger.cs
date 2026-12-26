// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Xunit;

internal sealed class TestOutputLogger(ITestOutputHelper? testOutputHelper) : Logger
{
	private readonly Stopwatch _stopwatch = Stopwatch.StartNew();

	protected override void Log<TState>(TState state, Exception? exception, Func<TState, Exception?, string> formatter)
	{
		if (testOutputHelper == null)
		{
			return;
		}

		var message = GetMessage(state, exception, formatter);
		testOutputHelper.WriteLine($@"[testcontainers.org {_stopwatch.Elapsed:hh\:mm\:ss\.fff}] {message}");
	}
}
