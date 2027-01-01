// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

using GoldBull.Lode.Sample.Expressions;

// A document can call only the host functions that the program registers. This one reads from a fixed table, not from
// the process environment, so a document cannot read secrets.
Dictionary<string, string> settings = new(StringComparer.Ordinal) { ["region"] = "eu-west" };
LodeHostFunctions functions = new();
functions.Register("host.setting", (arguments, _) => ValueTask.FromResult<LodeNode>(
	arguments is [LodeString key] && settings.TryGetValue(key.Value, out string? value) ? new LodeString(value) : new LodeNull()));

string path = Path.Combine(AppContext.BaseDirectory, "main.lode");
byte[] text = await File.ReadAllBytesAsync(path).ConfigureAwait(false);
LodeEvaluationOptions options = new()
{
	SourceName = path,
	HostFunctions = functions,
	ImportResolver = new FolderImportResolver(AppContext.BaseDirectory),
};

Heading("main.lode, evaluated");
await EvaluateAsync(text, options).ConfigureAwait(false);

// Limits bound the work of a document. A breach is a diagnostic and there is no result.
Heading("the same document with a limit of 20 expression steps");
await EvaluateAsync(text, new LodeEvaluationOptions
{
	SourceName = "main.lode",
	HostFunctions = functions,
	ImportResolver = options.ImportResolver,
	Limits = new LodeLimits { MaxExpressionSteps = 20 },
}).ConfigureAwait(false);

Heading("an import from outside the folder");
await EvaluateAsync("%profile full\nimport \"../outside.lode\" as outside\nvalue: (outside.value)"u8.ToArray(), new LodeEvaluationOptions
{
	SourceName = "inline.lode",
	HostFunctions = functions,
	ImportResolver = options.ImportResolver,
}).ConfigureAwait(false);

return 0;

static void Heading(string title) => Console.WriteLine($"== {title}");

static async Task EvaluateAsync(ReadOnlyMemory<byte> utf8, LodeEvaluationOptions options, CancellationToken cancellationToken = default)
{
	LodeReadResult result = await LodeEvaluator.EvaluateAsync(utf8, options, cancellationToken).ConfigureAwait(false);
	foreach (LodeDiagnostic diagnostic in result.Diagnostics)
	{
		Console.WriteLine(string.Create(
			CultureInfo.InvariantCulture,
			$"{Path.GetFileName(diagnostic.Source)}:{diagnostic.Line}:{diagnostic.Column} {diagnostic.Code} {diagnostic.Message}"));
	}

	if (result.Document is { } document)
	{
		ArrayBufferWriter<byte> output = new();
		if (new LodeWriter(output).TryWrite(document, out _))
		{
			Console.Write(Encoding.UTF8.GetString(output.WrittenSpan));
		}
	}
}
