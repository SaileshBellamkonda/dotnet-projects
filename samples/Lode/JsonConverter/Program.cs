// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Sample.JsonConverter;

try
{
	return args switch
	{
		[] => await DemoAsync().ConfigureAwait(false),
		["to-lode", string path] => await Converter.ToLodeAsync(path).ConfigureAwait(false),
		["to-json", string path] => await Converter.ToJsonAsync(path).ConfigureAwait(false),
		["format", string path, .. string[] flags] when flags.All(static flag => flag is "--compact" or "--sorted") =>
			await Converter.FormatAsync(path, flags.Contains("--compact"), flags.Contains("--sorted")).ConfigureAwait(false),
		_ => Usage(),
	};
}
catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
{
	await Console.Error.WriteLineAsync(exception.Message).ConfigureAwait(false);
	return 1;
}

static void Heading(string title) => Console.WriteLine($"== {title}");

static int Usage()
{
	Console.Error.WriteLine("usage: to-lode <file.json> | to-json <file.lode> | format <file.lode> [--compact] [--sorted]");
	return 2;
}

static async Task<int> DemoAsync(CancellationToken cancellationToken = default)
{
	string json = Path.Combine(AppContext.BaseDirectory, "demo.json");
	string lode = Path.Combine(AppContext.BaseDirectory, "demo.lode");

	Heading("to-lode demo.json");
	int first = await Converter.ToLodeAsync(json, cancellationToken).ConfigureAwait(false);
	Heading("to-json demo.lode");
	int second = await Converter.ToJsonAsync(lode, cancellationToken).ConfigureAwait(false);
	Heading("format demo.lode");
	int third = await Converter.FormatAsync(lode, compact: false, sorted: false, cancellationToken).ConfigureAwait(false);
	Heading("format demo.lode --compact --sorted");
	int fourth = await Converter.FormatAsync(lode, compact: true, sorted: true, cancellationToken).ConfigureAwait(false);
	return first | second | third | fourth;
}
